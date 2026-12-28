using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace DuoArsenal.TestBench;

/// <summary>
/// Испытательный стенд для профиля DuoArsenal-Dev. Пока игра запущена, забирает из папки готовые маленькие DLL
/// со скриптами и выполняет их: так проверки идут без перезапуска игры. Без аргумента --bench ничего не делает.
/// </summary>
[BepInPlugin("SLoSkady.DuoArsenal.TestBench", "DuoArsenal.TestBench", "0.1.0")]
public sealed class Plugin : BasePlugin
{
    internal static ManualLogSource Logger;

    public override void Load()
    {
        Logger = Log;
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "--bench");
        if (at < 0 || at + 1 >= args.Length)
        {
            Log.LogInfo("idle: the game was started without --bench");
            return;
        }
        Bench.Open(args[at + 1]);
        AddComponent<Runner>();
        Log.LogInfo("BENCH READY " + args[at + 1]);
    }
}

/// <summary>Компонент Unity: даёт стенду главный поток игры раз в кадр.</summary>
public sealed class Runner : MonoBehaviour
{
    public Runner(IntPtr pointer) : base(pointer) { }

    private void Start() => Application.runInBackground = true;

    private void Update() => Bench.Tick();
}

/// <summary>
/// Очередь скриптов. Скрипт это класс Script с методом Run: вернул значение, и работа закончена; вернул IEnumerator,
/// и он выполняется по шагам: yield null ждёт кадр, число ждёт секунды, Func&lt;bool&gt; ждёт условие.
/// </summary>
public static class Bench
{
    private sealed class Job
    {
        public string Name;
        public StreamWriter Out;
        public readonly Stack<IEnumerator> Steps = new();
        public float WakeAt;
        public Func<bool> Until;
    }

    private static string _in, _out;
    private static float _nextScan;
    private static readonly List<Job> Jobs = new();
    private static Job _current;

    /// <summary>Общая память между скриптами: живёт, пока запущена игра.</summary>
    public static readonly Dictionary<string, object> Memory = new();

    /// <summary>Аргументы текущего скрипта.</summary>
    public static string[] Args { get; private set; } = Array.Empty<string>();

    internal static void Open(string folder)
    {
        _in = Path.Combine(folder, "in");
        _out = Path.Combine(folder, "out");
        Directory.CreateDirectory(_in);
        Directory.CreateDirectory(_out);
        foreach (string old in Directory.GetFiles(_in)) File.Delete(old);
    }

    /// <summary>Строка в ответ скрипта (и в общий лог BepInEx).</summary>
    public static void Log(object text)
    {
        _current?.Out.WriteLine(text);
        Plugin.Logger.LogInfo(text);
    }

    internal static void Tick()
    {
        if (Time.realtimeSinceStartup >= _nextScan)
        {
            _nextScan = Time.realtimeSinceStartup + 0.1f;
            foreach (string file in Directory.GetFiles(_in, "*.dll").OrderBy(f => f)) Start(file);
        }
        foreach (Job job in Jobs.ToArray()) Step(job);
    }

    private static void Start(string file)
    {
        string name = Path.GetFileNameWithoutExtension(file);
        byte[] code;
        try { code = File.ReadAllBytes(file); }
        catch (IOException) { return; } // файл ещё дописывается или проверяется антивирусом: возьмём на следующем проходе
        string argsFile = Path.ChangeExtension(file, ".args");
        string[] args = File.Exists(argsFile) ? File.ReadAllLines(argsFile) : Array.Empty<string>();
        File.Delete(file);
        File.Delete(argsFile);

        var job = new Job { Name = name, Out = new StreamWriter(Path.Combine(_out, name + ".txt")) { AutoFlush = true } };
        _current = job;
        Args = args;
        try
        {
            Type type = Assembly.Load(code).GetTypes().First(t => t.Name == "Script");
            object result = type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            if (result is IEnumerator steps)
            {
                job.Steps.Push(steps);
                Jobs.Add(job);
            }
            else Finish(job, result);
        }
        catch (Exception e) { Fail(job, e); }
        finally { _current = null; }
    }

    private static void Step(Job job)
    {
        if (Time.realtimeSinceStartup < job.WakeAt) return;
        _current = job;
        try
        {
            if (job.Until != null)
            {
                if (!job.Until()) return;
                job.Until = null;
            }
            IEnumerator top = job.Steps.Peek();
            if (!top.MoveNext())
            {
                job.Steps.Pop();
                if (job.Steps.Count == 0) Finish(job, null);
                return;
            }
            switch (top.Current)
            {
                case IEnumerator inner: job.Steps.Push(inner); break;
                case Func<bool> until: job.Until = until; break;
                case float seconds: job.WakeAt = Time.realtimeSinceStartup + seconds; break;
                case int seconds: job.WakeAt = Time.realtimeSinceStartup + seconds; break;
            }
        }
        catch (Exception e) { Fail(job, e); }
        finally { _current = null; }
    }

    private static void Finish(Job job, object result)
    {
        if (result != null) Log(result);
        Close(job, "#DONE ok");
    }

    private static void Fail(Job job, Exception e)
    {
        while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
        Log(e);
        Close(job, "#DONE error");
    }

    private static void Close(Job job, string mark)
    {
        Jobs.Remove(job);
        job.Out.WriteLine(mark);
        job.Out.Dispose();
    }
}
