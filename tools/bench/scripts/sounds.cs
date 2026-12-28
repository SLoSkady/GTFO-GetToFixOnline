using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DuoArsenal.TestBench;
using GameData;
using Gear;
using HarmonyLib;
using UnityEngine;

/// <summary>
/// Есть ли у звука содержание: тест идёт без громкости, поэтому меряем, сколько секунд событие проигрывается. Пустое кончается сразу.
/// Аргументы: имена событий игры (R8_SPARK_SHOWER) или номера наших пушек (47101): тогда проверяются выстрел в её режиме огня и перезарядка.
/// </summary>
public static class Script
{
    private const float Limit = 1.6f, Empty = 0.06f;
    private static readonly string[] Modes = { "eventOnSemiFire", "eventOnBurstFire", "eventOnAutoFireStart" };
    private static readonly string[] Partner = { "", "eventOnSyncedBurst", "eventOnSyncedAuto" };

    public static IEnumerator Run()
    {
        var single = new List<(string, uint)>();
        foreach (string arg in Bench.Args)
        {
            if (!uint.TryParse(arg, out _))
            {
                single.Add((arg, AccessTools.Property(typeof(AK.EVENTS), arg)?.GetValue(null) is uint id ? id : 0));
                continue;
            }
            GearIDRange gear = World.Gear(arg);
            WeaponAudioDataBlock audio = GameDataBlockBase<WeaponAudioDataBlock>.GetBlock(gear.GetCompID(eGearComponent.AudioSetting));
            int mode = Math.Min((int)gear.GetCompID(eGearComponent.FireMode), 2);
            Bench.Log($"## {arg} {gear.PublicGearName}: набор звуков {audio?.persistentID} {audio?.name}, режим огня {mode}");
            if (audio == null) continue;
            var events = new List<(string, uint)>();
            foreach (var property in typeof(WeaponAudioDataBlock).GetProperties())
            {
                string kind = property.Name;
                bool shot = kind.StartsWith(Modes[mode]) || Partner[mode] != "" && kind.StartsWith(Partner[mode]);
                if (!shot && kind != "eventReload") continue;
                var names = new List<string>();
                if (property.GetValue(audio) is string one) names.Add(one);
                else if (property.GetValue(audio) is Il2CppSystem.Collections.Generic.List<string> many) foreach (string name in many) names.Add(name);
                if (names.All(string.IsNullOrWhiteSpace)) Bench.Log($"  {kind.Replace("eventOn", "")}: НЕТ НИ ОДНОГО ЗВУКА");
                foreach (string name in names)
                    if (!string.IsNullOrWhiteSpace(name)) events.Add(($"{kind.Replace("eventOn", "")} {name.Trim()}", AkSoundEngine.GetIDFromString(name.Trim())));
            }
            yield return Measure(events);
        }
        if (single.Count > 0) yield return Measure(single);
    }

    private static IEnumerator Measure(List<(string Name, uint Id)> events)
    {
        var players = events.Select(_ => new CellSoundPlayer(World.Me.Position)).ToList();
        float start = Time.realtimeSinceStartup;
        var playing = events.Select((e, i) => e.Id == 0 ? 0 : players[i].Post(e.Id, true)).ToList();
        var took = events.Select(_ => -1f).ToList();
        while (Time.realtimeSinceStartup - start < Limit && took.Any(t => t < 0))
        {
            for (int i = 0; i < events.Count; i++)
                if (took[i] < 0 && (playing[i] == 0 || AkSoundEngine.GetEventIDFromPlayingID(playing[i]) == 0)) took[i] = Time.realtimeSinceStartup - start;
            yield return null;
        }
        for (int i = 0; i < events.Count; i++)
        {
            string result = playing[i] == 0 ? "НЕ ПРОИГРЫВАЕТСЯ" : took[i] < 0 ? $"дольше {Limit} с" : took[i] < Empty ? $"ПУСТО ({took[i]:0.00} с)" : $"{took[i]:0.00} с";
            Bench.Log($"  {events[i].Name}: {result}");
            players[i].Stop();
            players[i].Recycle();
        }
    }
}
