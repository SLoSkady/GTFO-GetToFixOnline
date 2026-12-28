using System;
using System.Collections;
using System.IO;
using DuoArsenal.TestBench;
using Gear;
using Il2CppInterop.Runtime.InteropTypes.Arrays;

/// <summary>
/// Картинки пушек для подбора деталей (только в лобби). Аргумент: файл, в каждой строке имя, табуляция и GearJSON.
/// Сборки из файла не обязаны быть в игре: так варианты смотрятся без перезапуска. Делает tools/bench/looks.py.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        string folder = Path.Combine(Path.GetDirectoryName(Bench.Args[0]), "..", "icons");
        Directory.CreateDirectory(folder);
        foreach (string line in File.ReadAllLines(Bench.Args[0]))
        {
            string[] parts = line.Split('\t');
            if (parts.Length < 2) continue;
            var gear = new GearIDRange(parts[1]);
            if (parts.Length > 2) gear.PlayfabItemInstanceId = "OfflineGear_ID_" + parts[2];
            uint sum = gear.GetChecksum();
            string path;
            if (!GearIconRendering.TryGetGearIconFilePath(sum, out path)) GearManager.PostIconJobs(gear);
            float start = UnityEngine.Time.realtimeSinceStartup;
            while (!GearIconRendering.TryGetGearIconFilePath(sum, out path) && UnityEngine.Time.realtimeSinceStartup - start < 6) yield return 0.05f;
            if (path == null || !File.Exists(path)) { Bench.Log(parts[0] + ": картинка не получилась"); continue; }
            yield return 0.05f;
            File.Copy(path, Path.Combine(folder, parts[0] + ".png"), true);
            Bench.Log($"{parts[0]}: {sum}");
        }
    }
}
