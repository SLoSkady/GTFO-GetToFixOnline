using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using UnityEngine;

/// <summary>
/// Кого будит выстрел: ряд спящих страйкеров на разных дистанциях, стреляем в противоположную сторону.
/// Сначала нужен range.cs. Аргументы: номера пушек.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        var range = (Vector3[])Bench.Memory["range"];
        Vector3 side = Vector3.Cross(range[1], Vector3.up);
        foreach (string arg in Bench.Args)
        {
            World.Place(range[0], range[1]);
            yield return World.Equip(uint.Parse(arg));
            var gun = World.Item.Cast<BulletWeapon>();
            foreach (var old in World.Enemies()) World.Remove(old);
            var sleepers = new Dictionary<float, EnemyAgent>();
            foreach (float d in new[] { 2f, 3.5f, 4.5f, 6f, 9f, 13f, 20f, 30f, 45f })
                sleepers[d] = World.Spawn(24, World.Floor(range[0] + range[1] * d + side * (sleepers.Count % 2 == 0 ? 0.6f : -0.6f)), range[1]);
            World.Me.FPSCamera.SetLookDirection((-range[1] + Vector3.up).normalized);
            yield return 2.5f; // дать врагам уснуть и забыть про наше появление
            Bench.Log($"## {arg} {gun.PublicName}: до выстрела спят {Asleep(sleepers)}");
            for (int shot = 1; shot <= 6; shot++)
            {
                gun.SetCurrentClip(gun.GetMaxClip());
                Keys.Tap(InputAction.Fire, 2);
                yield return 1.6f;
                Bench.Log($"  после выстрела {shot} спят: {Asleep(sleepers)}");
                if (sleepers.Values.All(e => e.AI.Mode != AgentMode.Hibernate)) break;
            }
            foreach (var old in World.Enemies()) World.Remove(old);
        }
        Keys.ReleaseAll();
    }

    private static string Asleep(Dictionary<float, EnemyAgent> all)
        => string.Join(" ", all.Where(p => p.Value.Alive && p.Value.AI.Mode == AgentMode.Hibernate).Select(p => p.Key + "м" + (p.Value.AI.m_detection.m_noiseDetectionOn ? "(!)" : "")));
}
