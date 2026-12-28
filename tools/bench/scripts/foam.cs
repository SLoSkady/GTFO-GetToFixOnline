using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DuoArsenal.TestBench;
using Enemies;
using ExtraToolCustomization.ToolData;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Подбор пенной мины: ставим её на стену, перед ней группа из шести врагов, считаем, сколько застыло.
/// Аргументы: варианты вида шарики:угол:скорость_мин:скорость_макс:пауза, например 30:26:5:13:0.06. Нужен range.cs.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        var range = (Vector3[])Bench.Memory["range"];
        World.Place(range[0], range[1]);
        yield return 0.4f;
        World.Wall(range[0], out Vector3 wall, out Vector3 normal, out float free);
        Bench.Log($"стена: перед ней свободно {free:0} м");
        Vector3 side = Vector3.Cross(Vector3.up, normal);
        yield return World.Equip(47121);
        foreach (string arg in Bench.Args)
        {
            var part = arg.Split(':').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            foreach (var old in World.Placed()) World.Take(old);
            foreach (var old in World.Enemies()) World.Remove(old);
            World.FullAmmo();
            World.NoFoam();
            var data = ToolDataManager.GetOfflineData<MineData>(47121) ?? throw new Exception("ETC не знает мину 47121");
            data.FoamData.BubbleCount = (int)part[0]; data.FoamData.BubbleAngle = part[1];
            data.FoamData.BubbleSpeedMin = part[2]; data.FoamData.BubbleSpeedMax = part[3]; data.FoamData.BubbleBatchCooldown = part[4];
            World.Place(World.Floor(wall + normal * 1.2f), -normal);
            yield return 0.6f;
            Keys.Hold(InputAction.Use);
            float until = Time.time + 4;
            while (World.Placed().Count == 0 && Time.time < until) yield return null;
            Keys.Release(InputAction.Use);
            if (World.Placed().Count == 0) { Bench.Log(arg + ": не поставилась"); continue; }
            var mine = World.Placed()[0].Cast<MineDeployerInstance>();
            Vector3 at = mine.transform.position;
            World.Place(World.Floor(at + side * 3.5f + normal * 0.6f), normal);
            var all = new List<EnemyAgent>();
            for (int i = 0; i < 6; i++) all.Add(World.Spawn(i == 5 ? 28u : 24u, World.Floor(at + normal * (2f + i * 1.2f) + side * (i % 2 == 0 ? 0.5f : -0.7f)), -normal));
            yield return 1.2f;
            mine.WantItemAction(World.Me, SyncedItemAction_New.Trigger);
            string log = "";
            for (int t = 1; t <= 3; t++)
            {
                yield return 1.2f;
                log += $" | {t * 1.2f:0.0} с: {all.Count(e => e.Damage.IsStuckInGlue)} из 6";
            }
            Bench.Log($"{arg}{log} | пена {string.Join(" ", all.Select(e => $"{e.Damage.m_attachedGlueVolume:0.0}"))}");
            Util.Shot("foam_" + arg.Replace(':', '_'));
            yield return 0.2f;
        }
        foreach (var old in World.Enemies()) World.Remove(old);
        World.NoFoam();
    }
}
