using System;
using System.Collections;
using System.Globalization;
using DuoArsenal.TestBench;
using Enemies;
using GameData;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Стрельба по-настоящему (нажатие кнопки): урон в грудь и в голову на разных дистанциях против расчёта, темп огня очередью.
/// Сначала нужен range.cs. Аргументы: номера пушек, потом через d= дистанции (d=5,20,35) и e= номер врага (по умолчанию 24, спящий страйкер;
/// здоровье ему поднимаем, чтобы пережил выстрел и урон было видно целиком).
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        float[] distances = { 5, 20, 35 };
        uint target = 24;
        var guns = new System.Collections.Generic.List<uint>();
        foreach (string arg in Bench.Args)
        {
            if (arg.StartsWith("d=")) distances = Array.ConvertAll(arg.Substring(2).Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
            else if (arg.StartsWith("e=")) target = uint.Parse(arg.Substring(2));
            else guns.Add(uint.Parse(arg));
        }
        var range = (Vector3[])Bench.Memory["range"];
        var me = World.Me;
        foreach (uint id in guns)
        {
            World.Place(range[0], range[1]);
            yield return World.Equip(id);
            var gun = World.Item.TryCast<BulletWeapon>();
            if (gun == null) { Bench.Log(id + ": это не огнестрел"); continue; }
            var a = gun.ArchetypeData;
            Bench.Log($"## {id} {gun.PublicName}: урон {a.Damage}, точность {a.PrecisionDamageMulti}, спад {a.DamageFalloff.x}-{a.DamageFalloff.y}, дроби {Mathf.Max(1, a.ShotgunBulletCount)}, магазин {gun.GetMaxClip()}");
            var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
            int Rounds() => gun.GetCurrentClip() + ammo.GetBulletsInPack(gun.AmmoType); // у пулемёта с лентой магазин не меняется
            Keys.Hold(InputAction.Aim);
            yield return 0.7f;
            foreach (float d in distances)
                foreach (string part in new[] { "Chest", "Head" })
                {
                    gun.SetCurrentClip(gun.GetMaxClip());
                    var enemy = World.Spawn(target, World.Floor(range[0] + range[1] * d), -range[1]);
                    yield return 0.7f;
                    var limb = World.Limb(enemy, part);
                    if (limb == null) { Bench.Log($"  нет части {part}"); World.Remove(enemy); continue; }
                    enemy.Damage.HealthMax = 2000;
                    enemy.Damage.Health = 2000;
                    foreach (var each in enemy.Damage.DamageLimbs) each.m_health = each.m_healthMax = 2000;
                    Vector3 aim = limb.GetComponent<Collider>().bounds.center;
                    for (int i = 0; i < 4; i++) { Look(aim); yield return null; }
                    float dist = Vector3.Distance(me.FPSCamera.Position, aim);
                    int pellets = Mathf.Max(1, a.ShotgunBulletCount), rounds = pellets > 1 ? Mathf.Min(6, gun.GetMaxClip()) : 1; // дробь летит случайно: сравниваем среднее
                    float before = enemy.Damage.Health;
                    int clip = Rounds(), shots = 0;
                    for (int round = 0; round < rounds; round++)
                    {
                        int loaded = Rounds();
                        Keys.Hold(InputAction.Fire); // держим до первого выстрела: некоторым пушкам нужна раскрутка
                        float until = Time.realtimeSinceStartup + 1.5f + a.SpecialChargetupTime;
                        while (Rounds() == loaded && Time.realtimeSinceStartup < until) { Look(aim); yield return null; }
                        Keys.Release(InputAction.Fire);
                        // Очередь из трёх уводит ствол отдачей, поэтому целимся до последней пули
                        for (until = Time.realtimeSinceStartup + Mathf.Max(0.35f, a.ShotDelay + 0.1f); Time.realtimeSinceStartup < until;) { Look(aim); yield return null; }
                    }
                    shots = clip - Rounds();
                    yield return d / 40; // снаряд летит, а не попадает сразу
                    float lost = before - Mathf.Max(0, enemy.Damage.Health);
                    float fall = Mathf.Max(1 - Mathf.Clamp01((dist - a.DamageFalloff.x) / (a.DamageFalloff.y - a.DamageFalloff.x)), 0.1f);
                    float expected = a.Damage * pellets * shots * fall * (part == "Head" ? Mathf.Max(limb.m_weakspotDamageMulti * a.PrecisionDamageMulti, 1) : 1);
                    if (pellets > 1)
                    {
                        Bench.Log($"  {dist,5:0.0} м {part,-5} выстрелов {shots}: в среднем {lost / Mathf.Max(1, shots):0.00} за выстрел, это {100 * lost / expected:0} % от попадания всеми дробинами");
                        World.Remove(enemy);
                        continue;
                    }
                    string verdict = Mathf.Abs(lost - expected) <= expected * 0.03f + 0.02f ? "ok" : "ДРУГОЕ";
                    Bench.Log($"  {dist,5:0.0} м {part,-5} выстрелов {shots}: урон {lost:0.00}, расчёт {expected:0.00} {verdict}");
                    World.Remove(enemy);
                }
            // Темп: держим огонь, пока не кончится магазин или 3 секунды
            gun.SetCurrentClip(gun.GetMaxClip());
            Look(range[0] + range[1] * 60 + Vector3.up * 12);
            yield return 0.2f;
            float start = 0, last = 0;
            int left = Rounds(), first = left;
            Keys.Hold(InputAction.Fire);
            float stop = Time.realtimeSinceStartup + 3;
            while (Time.realtimeSinceStartup < stop && left > 0)
            {
                yield return null;
                int now = Rounds();
                if (now == left) continue;
                last = Time.time;
                if (start == 0) { start = last; first = now; }
                left = now;
            }
            Keys.Release(InputAction.Fire);
            yield return 0.3f;
            float gap = first > left ? (last - start) / (first - left) : 0;
            Bench.Log($"  очередь: {first - left + 1} выстрелов, пауза {gap:0.000} с (в блоке {a.ShotDelay})");
            Keys.Release(InputAction.Aim);
        }
        Keys.ReleaseAll();
    }

    private static void Look(Vector3 at) => World.Me.FPSCamera.SetLookDirection((at - World.Me.FPSCamera.Position).normalized);
}
