using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Делают ли наши гаджеты то, что обещают. Сначала нужен range.cs.
/// Аргументы: vita (лечит), cache (патроны), echo (метки), pup (турель стреляет и не бьёт своих), sector (направленная мина),
/// web (пенная мина), pulse (дефибриллятор).
/// </summary>
public static class Script
{
    private static Vector3 _from, _way;

    public static IEnumerator Run()
    {
        World.God();
        var range = (Vector3[])Bench.Memory["range"];
        _from = range[0]; _way = range[1];
        foreach (string test in Bench.Args)
        {
            foreach (var old in World.Enemies()) World.Remove(old);
            foreach (var old in World.Placed()) World.Take(old);
            World.Place(_from, _way);
            yield return 0.4f;
            Bench.Log("## " + test);
            switch (test)
            {
                case "vita": yield return Vita(); break;
                case "cache": yield return Cache(); break;
                case "echo": yield return Echo(); break;
                case "pup": yield return Turret(); break;
                case "sector": yield return Sector(); break;
                case "web": yield return Web(); break;
                case "pulse": yield return Pulse(); break;
                default: Bench.Log("нет такой проверки"); break;
            }
            Keys.ReleaseAll();
        }
        foreach (var old in World.Enemies()) World.Remove(old);
        foreach (var old in World.Placed()) World.Take(old);
    }

    /// <summary>Взять гаджет и поставить его перед собой. Возвращает поставленный предмет через Bench.Memory["item"].</summary>
    private static IEnumerator Put(uint id, Vector3 look)
    {
        yield return World.Equip(id);
        World.Me.FPSCamera.SetLookDirection(look.normalized);
        yield return 0.3f;
        int before = World.Placed().Count;
        Keys.Hold(InputAction.Use);
        float until = Time.time + 4;
        while (World.Placed().Count == before && Time.time < until) yield return null;
        Keys.Release(InputAction.Use);
        yield return 0.1f;
        if (World.Placed().Count == before) throw new Exception("не поставилось");
        Bench.Memory["item"] = World.Placed()[^1];
    }

    private static Vector3 Down => _way + Vector3.down * 1.6f;

    private static IEnumerator Vita()
    {
        yield return Put(47123, Down);
        var gun = ((ItemEquippable)Bench.Memory["item"]).Cast<SentryGunInstance>();
        var me = World.Me.Damage;
        me.Health = me.HealthMax * 0.3f;
        for (int i = 0; i < 6; i++) { Bench.Log($"  рядом, {i} с: здоровье {100 * me.Health / me.HealthMax:0.0} %, заряд {gun.m_ammo:0.0}"); yield return 1f; }
        me.Health = me.HealthMax * 0.72f;
        yield return 4f;
        Bench.Log($"  с 72 % за 4 с: {100 * me.Health / me.HealthMax:0.0} % (предел 75), заряд {gun.m_ammo:0.0}");
        World.Place(_from - _way * 0 + _way * 9, _way);
        me.Health = me.HealthMax * 0.5f;
        float charge = gun.m_ammo;
        yield return 3f;
        Bench.Log($"  в 8 м за 3 с: {100 * me.Health / me.HealthMax:0.0} %, заряд {charge:0.0} -> {gun.m_ammo:0.0}");
        Bench.Log($"  подпись при подъёме: '{gun.m_interactPickup.InteractionMessage}'");
        me.Health = me.HealthMax;
        // Подъём должен вернуть остаток заряда
        float left = gun.m_ammo;
        World.Take(gun);
        yield return 0.8f;
        Bench.Log($"  поднял: в маяке было {left:0.0}, в инструменте {PlayerBackpackManager.LocalBackpack.AmmoStorage.ClassAmmo.AmmoInPack:0.0}");
    }

    private static IEnumerator Cache()
    {
        yield return Put(47124, Down);
        var gun = ((ItemEquippable)Bench.Memory["item"]).Cast<SentryGunInstance>();
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        ammo.StandardAmmo.AmmoInPack = 40; ammo.SpecialAmmo.AmmoInPack = 20;
        float a = 40, b = 20, start = gun.m_ammo;
        for (int i = 0; i < 6; i++) { Bench.Log($"  рядом, {i} с: основное {ammo.StandardAmmo.AmmoInPack:0.0}, специальное {ammo.SpecialAmmo.AmmoInPack:0.0}, заряд {gun.m_ammo:0.0}"); yield return 1f; }
        Bench.Log($"  обмен: {start - gun.m_ammo:0.0} заряда -> {ammo.StandardAmmo.AmmoInPack - a:0.0} и {ammo.SpecialAmmo.AmmoInPack - b:0.0} (один набор для инструментов 30 заряда, один патронный набор 90 и 90)");
        World.FullAmmo();
        yield return 0.5f;
        float charge = gun.m_ammo;
        yield return 3f;
        Bench.Log($"  с полным запасом за 3 с: заряд {charge:0.0} -> {gun.m_ammo:0.0}");
    }

    private static IEnumerator Echo()
    {
        var near = new List<EnemyAgent>();
        foreach (float d in new[] { 8f, 14f, 19f, 24f }) near.Add(World.Spawn(24, World.Floor(_from + _way * d), -_way));
        yield return 1.5f;
        yield return Put(47126, Down);
        var gun = ((ItemEquippable)Bench.Memory["item"]).Cast<SentryGunInstance>();
        Vector3 at = gun.transform.position;
        foreach (float wait in new[] { 2f, 4f, 5f })
        {
            yield return wait;
            Bench.Log("  метки: " + string.Join(", ", near.Select(e => $"{Vector3.Distance(at, e.Position):0} м {(e.IsTagged ? "есть" : "нет")}{(e.AI.Mode == AgentMode.Hibernate ? "" : " (проснулся)")}")) + $", заряд {gun.m_ammo:0.0}");
        }
        World.Me.FPSCamera.SetLookDirection(_way);
        yield return 0.3f;
        Util.Shot("echo");
        yield return 0.3f;
        foreach (var e in near) World.Remove(e);
        yield return 1f;
        float charge = gun.m_ammo;
        yield return 6f;
        Bench.Log($"  без врагов за 6 с: заряд {charge:0.0} -> {gun.m_ammo:0.0}");
    }

    // Второй номер это обычная турель игры: на ней видно, что проверка вообще ловит урон по своим
    private static IEnumerator Turret()
    {
        foreach (uint id in new uint[] { 47122, 24 })
        {
            foreach (var old in World.Enemies()) World.Remove(old);
            foreach (var old in World.Placed()) World.Take(old);
            World.Place(_from, _way);
            yield return 0.5f;
            yield return Put(id, Down);
            float placed = Time.time;
            var gun = ((ItemEquippable)Bench.Memory["item"]).Cast<SentryGunInstance>();
            World.Place(_from - _way * 1.2f, _way);
            var enemy = World.Spawn(13, World.Floor(_from + _way * 9), -_way, AgentMode.Agressive);
            enemy.Damage.HealthMax = enemy.Damage.Health = 2000;
            foreach (var limb in enemy.Damage.DamageLimbs) limb.m_health = limb.m_healthMax = 2000;
            float charge = gun.m_ammo, until = Time.time + 6, first = 0;
            while (Time.time < until)
            {
                if (first == 0 && gun.m_ammo < charge) { first = Time.time; Util.Shot("pup_fire_" + id); }
                yield return null;
            }
            float shots = (charge - gun.m_ammo) / gun.CostOfBullet;
            Bench.Log($"  {id}: первый выстрел через {first - placed:0.00} с, за {Time.time - first:0.0} с урон {2000 - enemy.Damage.Health:0.0}, выстрелов {shots:0} из {charge / gun.CostOfBullet:0}");
            // Свой на линии огня: стоим вплотную перед стволом, пока враг далеко
            World.Remove(enemy);
            World.Place(World.Floor(gun.transform.position + _way * 1.2f), _way);
            enemy = World.Spawn(13, World.Floor(_from + _way * 13), -_way, AgentMode.Agressive);
            enemy.Damage.HealthMax = enemy.Damage.Health = 2000;
            World.Blocked();
            charge = gun.m_ammo;
            float mine = 0;
            until = Time.time + 4;
            while (Time.time < until && Vector3.Distance(enemy.Position, World.Me.Position) > 3.5f) { mine += World.Blocked(); yield return null; }
            Bench.Log($"    стою перед стволом: турель сделала {(charge - gun.m_ammo) / gun.CostOfBullet:0} выстрелов, урон мне {mine:0.00}");
        }
    }

    private static IEnumerator Row(uint id, float[] along, float side)
    {
        var all = new List<EnemyAgent>();
        foreach (float d in along) all.Add(World.Spawn(id, World.Floor(_from + _way * d + Vector3.Cross(Vector3.up, _way) * side), -_way));
        Bench.Memory["row" + side] = all;
        yield return null;
    }

    // Мина смотрит вдоль коридора: ставим на стенку невозможно, поэтому берём пол и луч вдоль линии создаём взглядом в стену конца
    private static IEnumerator Sector()
    {
        // Ищем стену рядом с линией: мина крепится к ней и бьёт поперёк, расстояние считаем от мины
        Vector3 wall = Vector3.zero, normal = Vector3.zero;
        float best = 0;
        for (int angle = 0; angle < 360; angle += 5)
        {
            Vector3 dir = Quaternion.Euler(0, angle, 0) * Vector3.forward;
            if (!Physics.Raycast(World.Me.FPSCamera.Position, dir, out RaycastHit hit, 12, LayerManager.MASK_WORLD) || Mathf.Abs(hit.normal.y) > 0.1f) continue;
            float free = Physics.SphereCast(hit.point + hit.normal * 0.5f, 0.3f, hit.normal, out RaycastHit far, 40, LayerManager.MASK_WORLD) ? far.distance : 40;
            if (free > best) { best = free; wall = hit.point; normal = hit.normal; }
        }
        Bench.Log($"  стена найдена, перед ней свободно {best:0.0} м");
        World.Place(World.Floor(wall + normal * 1.2f), -normal);
        yield return 0.5f;
        yield return Put(47120, wall - World.Me.FPSCamera.Position);
        var mine = ((ItemEquippable)Bench.Memory["item"]).Cast<MineDeployerInstance>();
        Vector3 at = mine.transform.position, way = normal, side = Vector3.Cross(Vector3.up, way);
        World.Place(World.Floor(at + side * 3 + way * 0.5f), way);
        yield return 2.2f;
        var all = new Dictionary<string, EnemyAgent>();
        foreach (float d in new[] { 3f, 8f, 13f, 20f, 27f })
            if (d < best - 0.5f) foreach (float s in new[] { 0.6f, 2.4f }) all[$"{d} м вбок {s}"] = World.Spawn(24, World.Floor(at + way * d + side * s), -way);
        yield return 1f;
        foreach (var e in all.Values) { e.Damage.HealthMax = e.Damage.Health = 500; foreach (var limb in e.Damage.DamageLimbs) limb.m_health = limb.m_healthMax = 500; }
        Util.Shot("sector_before");
        yield return 0.3f;
        var trigger = World.Spawn(13, World.Floor(at + way * 6), -way, AgentMode.Agressive); // этот пересекает луч
        yield return 0.2f;
        mine.WantItemAction(World.Me, SyncedItemAction_New.Trigger);
        yield return 0.35f;
        Util.Shot("sector_boom");
        yield return 1.2f;
        Bench.Log("  урон: " + string.Join("; ", all.Select(p => $"{p.Key}: {500 - p.Value.Damage.Health:0}")));
    }

    private static IEnumerator Web()
    {
        yield return Put(47121, Down);
        var mine = ((ItemEquippable)Bench.Memory["item"]).Cast<MineDeployerInstance>();
        Bench.Log($"  начинка: {mine.m_detonation.Cast<Component>().GetIl2CppType().Name}");
        Vector3 at = mine.transform.position;
        World.Place(_from - _way * 3f, _way);
        var all = new List<EnemyAgent>();
        for (int i = 0; i < 6; i++)
        {
            float turn = i * 60 * Mathf.Deg2Rad;
            all.Add(World.Spawn(i == 5 ? 28u : 24u, World.Floor(at + new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn)) * (i % 2 == 0 ? 1f : 2f)), -_way));
        }
        yield return 1.2f;
        Util.Shot("web_before");
        yield return 0.2f;
        mine.WantItemAction(World.Me, SyncedItemAction_New.Trigger);
        for (int i = 0; i < 4; i++)
        {
            yield return 1f;
            Bench.Log($"  {i + 1} с: пена " + string.Join(", ", all.Select(e => $"{e.EnemyDataID}: {e.Damage.m_attachedGlueVolume:0.0}/{e.EnemyBalancingData.GlueTolerance:0} {(e.Damage.IsStuckInGlue ? "застыл" : e.Locomotion.CurrentStateEnum.ToString())}")));
        }
        Util.Shot("web_after");
        yield return 0.3f;
    }

    private static IEnumerator Pulse()
    {
        yield return World.NeedBot();
        PlayerAgent bot = World.Bot();
        yield return World.Equip(47125);
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage.ClassAmmo;
        Vector3 way = World.LongestLine(bot.Position, out float free);
        World.Place(World.Floor(bot.Position + way * Mathf.Min(free - 0.5f, 3.2f)), -way);
        yield return 0.5f;
        bot.Damage.OnIncomingDamage(100f, 100f, World.Me); // SendSetDead для бота падает с ошибкой внутри игры
        yield return 2.5f;
        Vector3 body = bot.Position + Vector3.up * 0.4f;
        World.Me.FPSCamera.SetLookDirection((body - World.Me.FPSCamera.Position).normalized);
        yield return 0.3f;
        var tool = World.Item.Cast<MineDeployerFirstPerson>();
        Bench.Log($"  бот: {bot.Locomotion.m_currentStateEnum}, жив {bot.Alive}, до него {Vector3.Distance(World.Me.Position, bot.Position):0.0} м, подсказка '{tool.m_interactPlaceItem.InteractionMessage}', заряд {ammo.AmmoInPack:0} ({ammo.BulletsInPack} разряда)");
        Util.Shot("pulse_before");
        yield return 0.2f;
        float start = Time.time;
        Keys.Hold(InputAction.Use);
        while (!bot.Alive && Time.time - start < 4) yield return null;
        Keys.Release(InputAction.Use);
        yield return 0.6f;
        Bench.Log($"  через {Time.time - start - 0.6f:0.00} с: {bot.Locomotion.m_currentStateEnum}, жив {bot.Alive}, здоровье {100 * bot.Damage.Health / bot.Damage.HealthMax:0} %, заряд {ammo.AmmoInPack:0}");
        Util.Shot("pulse_after");
        yield return 0.3f;
    }
}
