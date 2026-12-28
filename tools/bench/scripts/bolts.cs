using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using DuoArsenal.TestBench;
using Enemies;
using GameData;
using Gear;
using LevelGeneration;
using Player;
using UnityEngine;

/// <summary>
/// Болты арбалета: торчат, выпадают, подбираются, и их всегда пять. Сначала нужен range.cs.
/// Аргументы: какие проверки делать (wall ceiling body kill door pack all), без них все.
/// </summary>
public static class Script
{
    private static readonly Type Bolts = typeof(DuoArsenal.Models).Assembly.GetType("DuoArsenal.Bolts");
    private static Vector3 _from, _way;
    private static BulletWeapon _gun;
    private static int _bad;

    public static IEnumerator Run()
    {
        World.God();
        foreach (EnemyAgent enemy in World.Enemies()) World.Remove(enemy);
        (_from, _way) = (((Vector3[])Bench.Memory["range"])[0], ((Vector3[])Bench.Memory["range"])[1]);
        World.Place(_from, _way);
        yield return World.Equip(47113);
        _gun = World.Item.TryCast<BulletWeapon>();
        yield return Ready();
        State("начало");
        var tests = new Dictionary<string, Func<IEnumerator>> { ["wall"] = Wall, ["ceiling"] = Ceiling, ["body"] = Body, ["kill"] = Kill, ["door"] = Door, ["pack"] = Pack };
        foreach (var (name, test) in tests)
        {
            if (Bench.Args.Length > 0 && Array.IndexOf(Bench.Args, name) < 0 && Array.IndexOf(Bench.Args, "all") < 0) continue;
            Bench.Log("## " + name);
            yield return Ready();
            yield return test();
        }
        Keys.ReleaseAll();
        Bench.Log(_bad == 0 ? "ВСЁ СОШЛОСЬ" : $"НЕ СОШЛОСЬ: {_bad}");
    }

    // ---------------------------------------------------------------- проверки

    private static IEnumerator Wall()
    {
        World.Wall(_from, out Vector3 point, out Vector3 normal, out _);
        Vector3 feet = World.Floor(point + normal * 5);
        World.Place(feet, -normal);
        yield return 0.5f;
        yield return Shoot(World.Floor(point + normal * 0.3f) + Vector3.up * 1.2f - normal * 0.3f);
        Check("болт в стене", Places() == "Wall");
        Util.Shot("bolt_wall");
        yield return 0.3f;
        GameObject look = Look(0);
        World.Place(World.Floor(point + normal * 2.4f + Vector3.Cross(Vector3.up, normal) * 0.8f), -normal);
        yield return 0.3f;
        World.Me.FPSCamera.SetLookDirection((look.transform.position - World.Me.FPSCamera.Position).normalized);
        yield return 0.4f;
        Util.Shot("bolt_wall_near");
        yield return 0.3f;
        Check("издалека не поднимается", Places() == "Wall");
        yield return Come(look.transform.position);
        State("подошёл");
        Check("поднят", Places() == "" && Total() == 5);
        yield return Ready();
    }

    private static IEnumerator Ceiling()
    {
        World.Place(_from, _way);
        yield return 0.4f;
        yield return Shoot(World.Me.FPSCamera.Position + (Vector3.up + _way * 1.6f).normalized * 10); // не над собой: упавший под ноги сразу поднимется
        yield return 1.2f;
        State("в потолок");
        Check("упал на пол", Places() == "Floor");
        GameObject look = Look(0);
        if (look == null) yield break;
        Bench.Log($"  лежит в {Vector3.Distance(look.transform.position, World.Me.Position):0.0} м, выше ног на {look.transform.position.y - World.Me.Position.y:0.00}");
        World.Place(World.Floor(look.transform.position - _way * 2.2f), _way);
        yield return 0.2f;
        World.Me.FPSCamera.SetLookDirection((look.transform.position - World.Me.FPSCamera.Position).normalized);
        yield return 0.4f;
        Util.Shot("bolt_floor");
        yield return 0.3f;
        yield return Come(look.transform.position);
        Check("поднят", Places() == "" && Total() == 5);
        yield return Ready();
    }

    /// <summary>Живучий враг: болт остаётся в теле и ходит вместе с ним, а после смерти выпадает.</summary>
    private static IEnumerator Body()
    {
        World.Place(_from, _way);
        EnemyAgent enemy = World.Spawn(24, World.Floor(_from + _way * 6), -_way);
        yield return 0.8f;
        enemy.Damage.HealthMax = enemy.Damage.Health = 2000;
        foreach (var each in enemy.Damage.DamageLimbs) each.m_health = each.m_healthMax = 2000;
        yield return Shoot(World.Limb(enemy, "Chest").GetComponent<Collider>().bounds.center);
        State("в грудь живучему");
        Check("болт в теле", Places() == "Body" && enemy.Alive);
        GameObject look = Look(0);
        Vector3 before = look.transform.position;
        World.Place(World.Floor(_from + _way * 3.4f), _way);
        yield return 0.4f;
        World.Me.FPSCamera.SetLookDirection((enemy.EyePosition - Vector3.up * 0.4f - World.Me.FPSCamera.Position).normalized);
        yield return 0.4f;
        Util.Shot("bolt_body");
        yield return 1.5f; // просыпается и бежит к нам
        Check("ходит вместе с врагом", Vector3.Distance(before, look.transform.position) > 0.1f && Places() == "Body");
        Vector3 at = enemy.Position;
        enemy.Damage.Health = 1;
        enemy.Damage.BulletDamage(50, World.Me, enemy.Position + Vector3.up, _way, Vector3.up, false, 1, 1);
        yield return 1.5f;
        State("враг умер");
        Check("выпал", Places() == "Floor" && !enemy.Alive);
        look = Look(0);
        if (look != null) Bench.Log($"  упал в {Vector3.Distance(look.transform.position, at):0.0} м от места смерти");
        Util.Shot("bolt_dropped");
        yield return 0.3f;
        yield return Come(look.transform.position);
        Check("поднят", Places() == "" && Total() == 5);
        yield return Ready();
    }

    /// <summary>Обычный страйкер умирает от одного болта: болт должен оказаться на полу рядом.</summary>
    private static IEnumerator Kill()
    {
        foreach (uint id in new uint[] { 24, 26, 24, 24 })
        {
            World.Place(_from, _way);
            EnemyAgent enemy = World.Spawn(id, World.Floor(_from + _way * 8), -_way);
            yield return 0.8f;
            Vector3 at = enemy.Position;
            yield return Shoot(World.Limb(enemy, "Chest").GetComponent<Collider>().bounds.center);
            yield return 1.2f;
            GameObject look = Look(Count() - 1);
            State($"{enemy.EnemyData.name}: {(enemy.Alive ? "жив" : "убит")}");
            if (look != null) Bench.Log($"  болт в {Vector3.Distance(look.transform.position, at):0.0} м от врага");
            if (enemy.Alive) World.Remove(enemy);
            yield return Ready();
        }
        Check("четыре болта снаружи", Count() == 4 && Total() == 5);
        World.Place(World.Floor(_from + _way * 4), _way);
        yield return 0.6f;
        Util.Shot("bolt_four");
        yield return 0.3f;
        while (Count() > 0)
        {
            int before = Count();
            yield return Come(Look(0).transform.position);
            if (Count() == before) { Check("поднят", false); break; }
        }
        State("собрал всё");
        Check("все пять снова у меня", Total() == 5 && Count() == 0);
    }

    /// <summary>Болт в двери: дверь открылась, болт упал.</summary>
    private static IEnumerator Door()
    {
        LG_WeakDoor door = null;
        foreach (LG_WeakDoor each in UnityEngine.Object.FindObjectsOfType<LG_WeakDoor>())
            if (each.LastStatus == eDoorStatus.Closed && (door == null || (each.transform.position - _from).sqrMagnitude < (door.transform.position - _from).sqrMagnitude)) door = each;
        if (door == null) { Bench.Log("  закрытых дверей нет"); yield break; }
        foreach (int side in new[] { 1, -1 })
        {
            Vector3 normal = door.transform.forward * side, feet = World.Floor(door.transform.position + normal * 3 + Vector3.up);
            World.Place(feet, -normal);
            yield return 0.5f;
            yield return Shoot(door.transform.position + Vector3.up * 1.3f + door.transform.right * 0.4f);
            State($"дверь {door.name}, замок {door.WeakLocks?.Count}");
            Util.Shot("bolt_door");
            yield return 0.3f;
            if (Places() != "Wall") { yield return Come(Look(0).transform.position); yield return Ready(); continue; }
            Bench.Log("  воткнулся в " + Name(Wall(0)));
            door.AttemptOpenCloseInteraction(true);
            yield return 2.5f;
            State($"дверь {door.LastStatus}");
            Check("выпал из открытой двери", Places() == "Floor");
            yield return Come(Look(0).transform.position);
            Check("поднят", Places() == "" && Total() == 5);
            yield return Ready();
            break;
        }
    }

    /// <summary>Сумка с патронами: арбалету ничего, обычной пушке как всегда.</summary>
    private static IEnumerator Pack()
    {
        World.Place(_from, _way);
        yield return 0.4f;
        yield return Shoot(World.Me.FPSCamera.Position + (Vector3.up + _way * 1.6f).normalized * 10); // не над собой: упавший под ноги сразу поднимется
        yield return 1.2f;
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        ammo.StandardAmmo.AmmoInPack = ammo.StandardAmmo.AmmoMaxCap;
        yield return 0.2f;
        Check("обычные полны, сумка не нужна", !World.Me.NeedWeaponAmmo());
        ammo.StandardAmmo.AmmoInPack = 100;
        yield return 0.2f;
        Check("обычных мало, сумка нужна", World.Me.NeedWeaponAmmo());
        float before = ammo.StandardAmmo.AmmoInPack;
        World.Me.GiveAmmoRel(World.Me, 0.2f, 0.2f, 0);
        yield return 0.5f;
        State($"сумка: обычных было {before:0}, стало {ammo.StandardAmmo.AmmoInPack:0}");
        Check("болтов столько же", Total() == 5 && ammo.StandardAmmo.AmmoInPack > before);
        yield return Come(Look(0).transform.position);
        Check("поднят", Places() == "" && Total() == 5);
        yield return Ready();
    }

    // ---------------------------------------------------------------- действия

    private static IEnumerator Shoot(Vector3 at)
    {
        int outside = Count();
        for (int i = 0; i < 5; i++) { Aim(at); yield return null; }
        Keys.Tap(InputAction.Fire);
        for (int i = 0; i < 40 && _gun.GetCurrentClip() > 0; i++) { Aim(at); yield return null; }
        float until = Time.realtimeSinceStartup + 4;
        while (Count() == outside && Time.realtimeSinceStartup < until) yield return null;
        yield return 0.1f;
        if (Count() == outside) Check("выстрел оставил болт", false);
    }

    private static IEnumerator Ready()
    {
        yield return 0.3f;
        for (int i = 0; i < 3 && _gun.GetCurrentClip() == 0 && Reserve() > 0; i++)
        {
            Keys.Tap(InputAction.Reload);
            yield return 0.4f;
            while (_gun.IsReloading) yield return null;
            yield return 0.2f;
        }
    }

    /// <summary>Подойти к болту вплотную.</summary>
    private static IEnumerator Come(Vector3 to)
    {
        Vector3 feet = World.Floor(to);
        if (UnityEngine.AI.NavMesh.SamplePosition(feet, out var near, 2, -1)) feet = near.position;
        World.Place(feet, _way);
        yield return 1.2f;
    }

    private static void Aim(Vector3 at) => World.Me.FPSCamera.SetLookDirection((at - World.Me.FPSCamera.Position).normalized);

    // ---------------------------------------------------------------- что знает плагин

    private static IEnumerable Known()
        => (IEnumerable)Bolts.GetField("All", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null).GetType().GetProperty("Values").GetValue(Bolts.GetField("All", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null));

    private static object Field(object of, string name) => of.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(of);

    private static int Count() { int n = 0; foreach (object _ in Known()) n++; return n; }

    private static object At(int index) { foreach (object bolt in Known()) if (index-- == 0) return bolt; return null; }

    private static GameObject Look(int index) => At(index) is { } bolt ? (GameObject)Field(bolt, "Look") : null;

    private static Transform Wall(int index) => At(index) is { } bolt ? (Transform)Field(bolt, "Wall") : null;

    private static string Name(Transform thing) => thing == null ? "-" : (thing.parent != null ? thing.parent.name + "/" : "") + thing.name;

    private static string Places()
    {
        var names = new[] { "Gone", "Wall", "Floor", "Body" };
        var all = new List<string>();
        foreach (object bolt in Known()) all.Add(names[(byte)Field(Field(bolt, "News"), "Place")]);
        return string.Join(" ", all);
    }

    private static int Reserve() => PlayerBackpackManager.LocalBackpack.AmmoStorage.GetBulletsInPack(AmmoType.Special);

    /// <summary>Сколько болтов всего. В запас помещается четыре: пятый, пока арбалет пуст, появится после перезарядки.</summary>
    private static int Total()
    {
        int sum = _gun.GetCurrentClip() + Reserve() + Count();
        return sum == 4 && _gun.GetCurrentClip() == 0 && Count() == 0 ? 5 : sum;
    }

    private static void State(string title)
        => Bench.Log($"  {title}: в арбалете {_gun.GetCurrentClip()}, в колчане {Reserve()}, снаружи {Count()} [{Places()}], всего {Total()}");

    private static void Check(string what, bool good)
    {
        if (!good) _bad++;
        Bench.Log($"  {(good ? "ok" : "ПЛОХО")}: {what}{(good ? "" : $" (в арбалете {_gun.GetCurrentClip()}, в колчане {Reserve()}, снаружи [{Places()}])")}");
    }
}
