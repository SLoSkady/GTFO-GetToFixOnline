using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using GameData;
using Gear;
using Player;
using SNetwork;
using UnityEngine;

/// <summary>
/// Проверка особых механик наших пушек настоящими выстрелами. Сначала нужен range.cs.
/// Аргументы: ping (метка), regen (патроны восстанавливаются), burn (поджог), boom (взрыв), spin (раскрутка и скорость ходьбы),
/// heal (лечение напарника, на боте), armor (броня танка), poison (яд).
/// </summary>
public static class Script
{
    private static Vector3 _from, _way;

    public static IEnumerator Run()
    {
        World.God();
        var range = (Vector3[])Bench.Memory["range"];
        _from = range[0]; _way = range[1];
        foreach (var old in World.Enemies()) World.Remove(old);
        foreach (string test in Bench.Args)
        {
            World.Place(_from, _way);
            Bench.Log("## " + test);
            switch (test)
            {
                case "ping": yield return Ping(); break;
                case "regen": yield return Regen(); break;
                case "burn": yield return Burn(47109, 4, 3, 5f); break;
                case "poison": yield return Burn(47112, 20, 1, 8f); break;
                case "boom": yield return Boom(); break;
                case "spin": yield return Spin(); break;
                case "heal": yield return Heal(); break;
                case "armor": yield return Armor(); break;
                default: Bench.Log("нет такой проверки"); break;
            }
            Keys.ReleaseAll();
            foreach (var old in World.Enemies()) World.Remove(old);
            yield return 0.3f;
        }
    }

    // Метка: должна появиться у того, в кого попали, и не появиться у соседа
    private static IEnumerator Ping()
    {
        yield return World.Equip(47105);
        var hit = Target(24, 12, 0);
        var near = Target(24, 12, 2.5f);
        yield return 0.8f;
        bool before = hit.IsTagged;
        yield return Shoot(hit, "Chest", 1);
        yield return 0.3f;
        Bench.Log($"  до выстрела метка {before}, после: {hit.IsTagged} (таймер {hit.EnemyTaggedTimer:0.0}), у соседа {near.IsTagged}");
        Util.Shot("effect_ping");
        yield return 0.3f;
    }

    private static IEnumerator Regen()
    {
        yield return World.Equip(47106);
        var gun = World.Item.Cast<BulletWeapon>();
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage.StandardAmmo;
        gun.SetCurrentClip(7);
        World.Me.FPSCamera.SetLookDirection((_way + Vector3.up * 0.3f).normalized);
        yield return 0.2f;
        Keys.Tap(InputAction.Fire, 2);
        yield return 0.6f;
        int clip = gun.GetCurrentClip();
        float pack = ammo.AmmoInPack, start = Time.time;
        Bench.Log($"  после очереди: магазин {clip}, в сумке {pack:0.0}");
        int seen = clip;
        while (Time.time - start < 16)
        {
            if (gun.GetCurrentClip() != seen) { seen = gun.GetCurrentClip(); Bench.Log($"  через {Time.time - start:0.0} с: магазин {seen}, в сумке {ammo.AmmoInPack:0.0}"); }
            yield return null;
        }
        // За спиной тоже должно восстанавливаться
        yield return World.Wield(InventorySlot.GearMelee);
        int away = gun.GetCurrentClip();
        yield return 7f;
        Bench.Log($"  за спиной 7 с: было {away}, стало {gun.GetCurrentClip()}, в сумке {ammo.AmmoInPack:0.0}");
    }

    private static IEnumerator Burn(uint id, float distance, int shots, float seconds)
    {
        yield return World.Equip(id);
        var enemy = Target(24, distance, 0);
        yield return 0.8f;
        Tough(enemy, 500);
        yield return Shoot(enemy, "Chest", 1);
        float start = Time.time, first = 500 - enemy.Damage.Health;
        Bench.Log($"  сразу после попадания потеряно {first:0.00}");
        Util.Shot("effect_burn_" + id);
        for (int i = 0; i < seconds * 2; i++)
        {
            yield return 0.5f;
            Bench.Log($"  через {Time.time - start:0.0} с потеряно {500 - enemy.Damage.Health:0.00}");
        }
        for (int i = 1; i < shots; i++) yield return Shoot(enemy, "Chest", 1);
        if (shots < 2) yield break;
        float before = enemy.Damage.Health;
        yield return seconds;
        Bench.Log($"  ещё {shots - 1} выстрела подряд: всего потеряно {500 - enemy.Damage.Health:0.00} (после последнего догорело {before - enemy.Damage.Health:0.00})");
    }

    private static IEnumerator Boom()
    {
        yield return World.Equip(47111);
        var all = new Dictionary<float, EnemyAgent>();
        foreach (float side in new[] { 0f, 1.5f, 2.5f, 3.5f, 4.5f, 6.5f }) all[side] = Target(24, 14, side);
        yield return 0.8f;
        foreach (var e in all.Values) Tough(e, 500);
        yield return Shoot(all[0], "Chest", 1);
        yield return 1.5f;
        Vector3 at = all[0].Position;
        Bench.Log("  взрыв у первого: " + string.Join(", ", all.Values.Select(e => $"{Vector3.Distance(at, e.Position):0.0} м -> {500 - e.Damage.Health:0.0}")));
        // Опасность для себя: режим бога считает урон, который не пропустил
        foreach (var old in World.Enemies()) World.Remove(old);
        yield return 0.2f;
        World.Blocked();
        World.Me.FPSCamera.SetLookDirection((_way + Vector3.down * 0.9f).normalized);
        yield return 0.2f;
        var gun = World.Item.Cast<BulletWeapon>();
        gun.SetCurrentClip(gun.GetMaxClip());
        float health = World.Me.Damage.Health;
        Keys.Tap(InputAction.Fire, 2);
        yield return 0.25f;
        Util.Shot("effect_boom");
        yield return 1f;
        Bench.Log($"  выстрел под ноги: здоровье {health:0.0} -> {World.Me.Damage.Health:0.0}, урон, который остановил режим бога: {World.Blocked():0.00} (здоровье игрока 25)");
    }

    private static IEnumerator Spin()
    {
        yield return World.Equip(47110);
        var gun = World.Item.Cast<BulletWeapon>();
        gun.SetCurrentClip(gun.GetMaxClip());
        yield return Walk("  идём без стрельбы", 1.2f);
        World.Place(_from, _way);
        yield return 0.4f;
        World.Me.FPSCamera.SetLookDirection((_way + Vector3.up * 0.3f).normalized);
        Keys.Hold(InputAction.Fire);
        var times = new List<float>();
        int left = gun.GetCurrentClip();
        float stop = Time.time + 4.5f;
        while (Time.time < stop)
        {
            if (gun.GetCurrentClip() < left) { times.Add(Time.time); left = gun.GetCurrentClip(); }
            yield return null;
        }
        for (int i = 0; i + 1 < times.Count; i += Math.Max(1, times.Count / 10))
            Bench.Log($"  {times[i] - times[0]:0.00} с: пауза {times[i + 1] - times[i]:0.000}");
        World.Place(_from, _way);
        yield return Walk("  идём и стреляем", 1.2f);
        Keys.Release(InputAction.Fire);
        yield return 1f;
        World.Place(_from, _way);
        yield return 0.3f;
        yield return Walk("  снова без стрельбы", 1.2f);
    }

    private static IEnumerator Walk(string name, float seconds)
    {
        Keys.Axis(InputAction.MoveVertical, 1);
        yield return 0.5f;
        Vector3 start = World.Me.Position;
        float t = Time.time;
        yield return seconds;
        Bench.Log($"{name}: {Vector3.Distance(start, World.Me.Position) / (Time.time - t):0.00} м/с");
        Keys.Axis(InputAction.MoveVertical, 0);
        yield return 0.3f;
    }

    private static IEnumerator Heal()
    {
        PlayerAgent bot = World.Bot();
        if (bot == null)
        {
            SNet.Slots.SetSlotPermission(1, SNet_PlayerSlotManager.SlotPermission.Bot);
            yield return 0.5f;
            PlayerManager.Current.SpawnBot();
            for (int i = 0; i < 100 && (bot = World.Bot()) == null; i++) yield return 0.1f;
            if (bot == null) throw new Exception("Бот не появился");
            yield return 2f;
        }
        bot.GetComponent<PlayerAIBot>()?.SetEnabled(false);
        yield return World.Equip(47112);
        var gun = World.Item.Cast<BulletWeapon>();
        gun.SetCurrentClip(gun.GetMaxClip());
        // Встаём в нескольких метрах от бота на свободной линии
        Vector3 way = World.LongestLine(bot.Position, out float free);
        float distance = Mathf.Min(free - 1, 8);
        World.Place(World.Floor(bot.Position + way * distance), -way);
        yield return 0.5f;
        bot.Damage.Health = bot.Damage.HealthMax * 0.3f;
        yield return 0.3f;
        for (int i = 0; i < 3; i++)
        {
            float before = bot.Damage.Health;
            Vector3 aim = bot.Position + Vector3.up * 1.1f;
            for (int k = 0; k < 4; k++) { World.Me.FPSCamera.SetLookDirection((aim - World.Me.FPSCamera.Position).normalized); yield return null; }
            Keys.Tap(InputAction.Fire, 2);
            yield return 1.2f;
            Bench.Log($"  выстрел {i + 1} с {distance:0.0} м: здоровье бота {before:0.00} -> {bot.Damage.Health:0.00} из {bot.Damage.HealthMax:0} ({100 * (bot.Damage.Health - before) / bot.Damage.HealthMax:0.0} %), магазин {gun.GetCurrentClip()}");
        }
        Util.Shot("effect_heal");
        yield return 0.3f;
    }

    private static IEnumerator Armor()
    {
        foreach (uint id in new uint[] { 47104, 47107, 30 })
        {
            World.Place(_from, _way);
            yield return World.Equip(id);
            var gun = World.Item.Cast<BulletWeapon>();
            var tank = Target(29, 14, 0);
            yield return 1f;
            foreach (var limb in tank.Damage.DamageLimbs)
                if (limb.m_armorDamageMulti < 1)
                {
                    float before = tank.Damage.Health;
                    yield return Shoot(tank, limb.name, 1);
                    yield return 0.2f;
                    Bench.Log($"  {gun.PublicName}: {limb.name} (броня x{limb.m_armorDamageMulti}) урон {before - tank.Damage.Health:0.00} из {gun.ArchetypeData.Damage}");
                    break;
                }
            World.Remove(tank);
            yield return 0.3f;
        }
    }

    private static EnemyAgent Target(uint id, float distance, float side)
        => World.Spawn(id, World.Floor(_from + _way * distance + Vector3.Cross(Vector3.up, _way) * side), -_way);

    private static void Tough(EnemyAgent enemy, float health)
    {
        enemy.Damage.HealthMax = enemy.Damage.Health = health;
        foreach (var limb in enemy.Damage.DamageLimbs) limb.m_health = limb.m_healthMax = health;
    }

    private static IEnumerator Shoot(EnemyAgent enemy, string part, int shots)
    {
        var gun = World.Item.Cast<BulletWeapon>();
        var limb = World.Limb(enemy, part);
        for (int i = 0; i < shots; i++)
        {
            gun.SetCurrentClip(gun.GetMaxClip());
            for (int k = 0; k < 4; k++) { Aim(limb); yield return null; }
            int clip = gun.GetCurrentClip();
            Keys.Hold(InputAction.Fire);
            float until = Time.time + 2;
            while (gun.GetCurrentClip() == clip && Time.time < until) { Aim(limb); yield return null; }
            Keys.Release(InputAction.Fire);
            for (until = Time.time + Mathf.Max(0.15f, i + 1 < shots ? gun.ArchetypeData.ShotDelay : 0); Time.time < until;) { Aim(limb); yield return null; }
        }
    }

    private static void Aim(Dam_EnemyDamageLimb limb)
        => World.Me.FPSCamera.SetLookDirection((limb.GetComponent<Collider>().bounds.center - World.Me.FPSCamera.Position).normalized);
}
