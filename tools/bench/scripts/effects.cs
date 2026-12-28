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
/// Аргументы: homing (пули Kukri доворачивают), refund (Wirbel возвращает патроны за убийство), back (Stille в спину), wall (Гаусс сквозь стену),
/// ping (RK-12: метка и усиленный урон), regen (патроны R93 восстанавливаются), jump (толчок четырёхстволки), burn (огнемёт), spread (огонь
/// перекидывается), spin (раскрутка пулемёта и скорость ходьбы), boom (граната с отскоками), arc (молнии), heal (лечение напарника, на боте),
/// poison (яд), armor (броня танка).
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
                case "homing": yield return Homing(); break;
                case "refund": yield return Refund(); break;
                case "back": yield return Back(); break;
                case "wall": yield return Wall(); break;
                case "jump": yield return Jump(); break;
                case "spread": yield return Spread(); break;
                case "arc": yield return Arc(); break;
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
        foreach (var each in new[] { near, hit }) // первый раз и по помеченному
        {
            Tough(each, 500);
            yield return Shoot(each, "Hips", 1);
            yield return 0.2f;
            float first = 500 - each.Damage.Health;
            yield return Shoot(each, "Hips", 1);
            yield return 0.2f;
            Bench.Log($"  {(each == hit ? "помеченный" : "новый")}: первый выстрел {first:0.00}, второй {500 - first - each.Damage.Health:0.00}");
        }
    }

    // Целимся мимо на столько-то градусов: пуля должна довернуть
    private static IEnumerator Homing()
    {
        yield return World.Equip(47101);
        var gun = World.Item.Cast<BulletWeapon>();
        foreach (float distance in new[] { 10f, 20f })
        {
            var enemy = Target(24, distance, 0);
            yield return 0.7f;
            Tough(enemy, 900);
            Vector3 to = (World.Limb(enemy, "Chest").GetComponent<Collider>().bounds.center - World.Me.FPSCamera.Position).normalized;
            var line = new List<string>();
            foreach (float angle in new[] { 0f, 3f, 6f, 9f, 14f })
            {
                float health = enemy.Damage.Health;
                gun.SetCurrentClip(gun.GetMaxClip());
                for (int k = 0; k < 5; k++) { World.Me.FPSCamera.SetLookDirection(Quaternion.AngleAxis(angle, Vector3.up) * to); yield return null; }
                Keys.Hold(InputAction.Fire);
                float until = Time.time + 0.3f;
                while (Time.time < until) { World.Me.FPSCamera.SetLookDirection(Quaternion.AngleAxis(angle, Vector3.up) * to); yield return null; }
                Keys.Release(InputAction.Fire);
                yield return 0.15f;
                if (angle == 6 && distance == 20) Util.Shot("effect_homing");
                yield return distance / 50 + 0.2f;
                line.Add($"мимо на {angle}°: выстрелов {gun.GetMaxClip() - gun.GetCurrentClip()}, урон {health - enemy.Damage.Health:0.0}");
            }
            Bench.Log($"  {distance} м: " + string.Join("; ", line));
            World.Remove(enemy);
        }
    }

    private static IEnumerator Refund()
    {
        yield return World.Equip(47102);
        var gun = World.Item.Cast<BulletWeapon>();
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        for (int i = 0; i < 3; i++)
        {
            var enemy = Target(24, 5, 0);
            yield return 0.7f;
            gun.SetCurrentClip(i == 2 ? gun.GetMaxClip() : 25);
            int clip = gun.GetCurrentClip(), pack = ammo.GetBulletsInPack(AmmoType.Standard);
            Keys.Hold(InputAction.Fire);
            for (float until = Time.time + 3; enemy.Alive && Time.time < until;) { Aim(World.Limb(enemy, "Hips")); yield return null; }
            Keys.Release(InputAction.Fire);
            int left = gun.GetCurrentClip();
            yield return 0.3f;
            Bench.Log($"  страйкер {(enemy.Alive ? "жив" : "убит")}: магазин {clip} -> {gun.GetCurrentClip()} (в момент смерти {left}), запас {pack} -> {ammo.GetBulletsInPack(AmmoType.Standard)}");
        }
    }

    private static IEnumerator Back()
    {
        yield return World.Equip(47103);
        foreach (string part in new[] { "Hips", "Head" })
            foreach (bool back in new[] { false, true })
            {
                var enemy = World.Spawn(24, World.Floor(_from + _way * 8), back ? _way : -_way);
                yield return 0.7f;
                Tough(enemy, 500);
                yield return Shoot(enemy, part, 1);
                yield return 0.2f;
                Bench.Log($"  {part,-4} {(back ? "в спину" : "спереди")}: {500 - enemy.Damage.Health:0.00}");
                World.Remove(enemy);
            }
    }

    // Враг за стеной, до которого есть обход: Гаусс должен его достать, остальные нет
    private static IEnumerator Wall()
    {
        Vector3 spot = default, feet = default;
        float thick = 0;
        var random = new System.Random(5);
        var nodes = AIGraph.AIG_CourseNode.s_allNodes;
        for (int i = 0; i < 6000 && thick == 0; i++)
        {
            var places = nodes[random.Next(nodes.Count)].m_nodeCluster.m_reachableNodes;
            if (places.Count == 0) continue;
            Vector3 a = World.Floor(places[random.Next(places.Count)].Position), b = World.Floor(places[random.Next(places.Count)].Position);
            Vector3 eye = a + Vector3.up * 1.6f, chest = b + Vector3.up * 1.1f;
            float far = Vector3.Distance(eye, chest);
            if (far is < 5 or > 14 || Mathf.Abs(a.y - b.y) > 0.5f) continue;
            if (!Physics.Linecast(eye, chest, out RaycastHit near, LayerManager.MASK_WORLD) || !Physics.Linecast(chest, eye, out RaycastHit back, LayerManager.MASK_WORLD)) continue;
            float wall = Vector3.Distance(near.point, back.point);
            if (wall is > 0.2f and < 1.2f) (feet, spot, thick) = (a, b, wall);
            if (i % 200 == 0) yield return null;
        }
        if (thick == 0) { Bench.Log("  места за стеной не нашлось"); yield break; }
        Bench.Log($"  стена {thick:0.00} м, враг в {Vector3.Distance(feet, spot):0.0} м");
        foreach (uint id in new uint[] { 47104, 47105 })
        {
            World.Place(feet, spot - feet);
            yield return World.Equip(id);
            World.Place(feet, spot - feet);
            var enemy = World.Spawn(24, spot, feet - spot);
            yield return 0.7f;
            Tough(enemy, 500);
            float pressed = Time.time;
            yield return Shoot(enemy, "Chest", 1);
            yield return 0.2f;
            Bench.Log($"  {World.Item.PublicName}: урон {500 - enemy.Damage.Health:0.00} из {World.Item.ArchetypeData.Damage}");
            Util.Shot("effect_wall_" + id);
            yield return 0.2f;
            World.Remove(enemy);
        }
    }

    // Выстрел под ноги подбрасывает, выстрел вперёд толкает назад
    private static IEnumerator Jump()
    {
        yield return World.Equip(47108);
        var gun = World.Item.Cast<BulletWeapon>();
        foreach (var (name, way) in new[] { ("вперёд", _way), ("чуть вниз, как по сидящему", (Vector3.down * 0.5f + _way).normalized), ("под ноги", (Vector3.down * 3 + _way).normalized), ("прямо вниз", Vector3.down) })
        {
            World.Place(_from + _way * 8, _way);
            gun.SetCurrentClip(gun.GetMaxClip());
            yield return 0.6f;
            World.Me.FPSCamera.SetLookDirection(way);
            yield return 0.2f;
            Vector3 start = World.Me.Position;
            float top = start.y, far = 0;
            World.Blocked();
            Keys.Tap(InputAction.Fire, 2);
            for (float until = Time.time + 1.5f; Time.time < until;)
            {
                Vector3 now = World.Me.Position;
                top = Mathf.Max(top, now.y);
                far = Mathf.Max(far, Vector3.ProjectOnPlane(now - start, Vector3.up).magnitude);
                yield return null;
            }
            Bench.Log($"  {name}: подбросило на {top - start.y:0.00} м, сдвинуло на {far:0.00} м, магазин {gun.GetCurrentClip()}, урон от падения {World.Blocked():0.0}");
        }
    }

    // Огонь перекидывается с умершего на соседей
    private static IEnumerator Spread()
    {
        yield return World.Equip(47109);
        var all = new List<EnemyAgent>();
        foreach (float side in new[] { 0f, 1.3f, -2.2f, 3.6f }) all.Add(Target(24, 4.5f, side));
        yield return 0.7f;
        foreach (var each in all) Tough(each, 60);
        yield return Shoot(all[0], "Chest", 1);
        yield return 0.1f;
        all[0].Damage.Health = 1;
        yield return 0.6f;
        Util.Shot("effect_spread");
        yield return 4f;
        Bench.Log("  соседи: " + string.Join(", ", all.Skip(1).Select(e => $"{Vector3.Distance(all[0].Position, e.Position):0.0} м -> {60 - e.Damage.Health:0.0}")) + $"; первый {(all[0].Alive ? "жив" : "умер")}");
    }

    private static IEnumerator Arc()
    {
        yield return World.Equip(47130);
        var all = new List<EnemyAgent>();
        foreach (float side in new[] { 0f, 2f, -3f, 4.5f, -5.5f, 8f }) all.Add(Target(24, 9, side));
        yield return 0.7f;
        foreach (var each in all) Tough(each, 500);
        yield return Shoot(all[0], "Hips", 1);
        Util.Shot("effect_arc");
        yield return 0.5f;
        Bench.Log("  " + string.Join(", ", all.Select(e => $"{Vector3.Distance(all[0].Position, e.Position):0.0} м -> {500 - e.Damage.Health:0.0}")));
        for (int i = 1; i < all.Count; i++) World.Remove(all[i]);
        yield return Shoot(all[0], "Hips", 1);
        yield return 0.3f;
        Bench.Log($"  одиночке второй выстрел: всего {500 - all[0].Damage.Health:0.0}");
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
        yield return 3f;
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
        yield return 3f;
        Bench.Log($"  выстрел под ноги: здоровье {health:0.0} -> {World.Me.Damage.Health:0.0}, урон, который остановил режим бога: {World.Blocked():0.00} (здоровье игрока 25)");
    }

    private static IEnumerator Spin()
    {
        yield return World.Equip(47110);
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        int Left() => ammo.GetBulletsInPack(AmmoType.Special);
        yield return Walk("  идём без стрельбы", 1.2f);
        World.Place(_from, _way);
        yield return 0.4f;
        World.Me.FPSCamera.SetLookDirection((_way + Vector3.up * 0.3f).normalized);
        Keys.Hold(InputAction.Fire);
        var times = new List<float>();
        int left = Left();
        float stop = Time.time + 4.5f;
        while (Time.time < stop)
        {
            if (Left() < left) { times.Add(Time.time); left = Left(); }
            yield return null;
        }
        Bench.Log($"  за 4,5 с выстрелов {times.Count}, в запасе осталось {left}");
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
        yield return World.NeedBot();
        PlayerAgent bot = World.Bot();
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
        foreach (uint id in new uint[] { 47104, 47113, 30 })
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
            var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
            int Rounds() => gun.GetCurrentClip() + ammo.GetBulletsInPack(gun.AmmoType);
            int loaded = Rounds();
            Keys.Hold(InputAction.Fire);
            float until = Time.time + 2;
            while (Rounds() == loaded && Time.time < until) { Aim(limb); yield return null; }
            Keys.Release(InputAction.Fire);
            for (until = Time.time + Mathf.Max(0.15f, i + 1 < shots ? gun.ArchetypeData.ShotDelay : 0); Time.time < until;) { Aim(limb); yield return null; }
        }
    }

    private static void Aim(Dam_EnemyDamageLimb limb)
        => World.Me.FPSCamera.SetLookDirection((limb.GetComponent<Collider>().bounds.center - World.Me.FPSCamera.Position).normalized);
}
