using System;
using System.IO;
using CellMenu;
using DuoArsenal.TestBench;
using UnityEngine;

/// <summary>Общие помощники тестовых скриптов: компилируются вместе с каждым скриптом.</summary>
public static class Util
{
    public static string State => GameStateManager.CurrentStateName.ToString();

    /// <summary>Нажать кнопку меню так, как это сделал бы щелчок мышью.</summary>
    public static void Click(CM_Item item)
    {
        if (item == null) throw new Exception("Кнопки нет");
        item.OnBtnPressCallback?.Invoke(item.ID);
    }

    /// <summary>Снимок окна игры в .work/bench/shots.</summary>
    public static void Shot(string name)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "shots");
        string[] args = Environment.GetCommandLineArgs();
        int at = Array.IndexOf(args, "--bench");
        if (at >= 0) folder = Path.Combine(args[at + 1], "shots");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, name + ".png");
        File.Delete(file);
        ScreenCapture.CaptureScreenshot(file);
        Bench.Log("shot " + file);
    }
}
