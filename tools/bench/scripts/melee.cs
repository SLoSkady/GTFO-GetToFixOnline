using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using LevelGeneration;
using Player;
using UnityEngine;

/// <summary>
/// Ближний бой настоящими нажатиями. Аргументы: hit (урон, пена и отброс), push (толчок по группе), door (двери), lock (замки),
/// потом номера PlayerOfflineGear. Сначала нужен range.cs.
/// </summary>
public static class Script
{
    private static Vector3 _from, _way;

    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        World.NoFoam();
        var range = (Vector3[])Bench.Memory["range"];
        _from = range[0]; _way = range[1];
        var tests = Bench.Args.Where(a => !char.IsDigit(a[0])).ToArray();
        foreach (string id in Bench.Args.Where(a => char.IsDigit(a[0])))
        {
            foreach (var old in World.Enemies()) World.Remove(old);
            World.Place(_from, _way);
            yield return World.Equip(World.Gear(id));
            var gun = World.Item;
            var a = gun.MeleeArchetypeData;
            Bench.Log($"## {id} '{gun.PublicName}' / '{gun.ArchetypeName}': лёгкий {a.LightAttackDamage}, замах {a.ChargedAttackDamage}, двери x{a.LightEnvironmentMulti}/x{a.ChargedEnvironmentMulti}");
            foreach (string test in tests)
            {
                if (test == "hit") yield return Hit();
                if (test == "push") yield return Push();
                if (test == "door") yield return Door();
                if (test == "lock") yield return Lock();
            }
        }
        Keys.ReleaseAll();
        foreach (var old in World.Enemies()) World.Remove(old);
        World.NoFoam();
    }

    private static void Look(Vector3 at) => World.Me.FPSCamera.SetLookDirection((at - World.Me.FPSCamera.Position).normalized);

    private static IEnumerator Swing(bool charged, Func<Vector3> at)
    {
        Keys.Hold(InputAction.Fire);
        float until = Time.time + (charged ? 2.2f : 0.08f);
        do { Look(at()); yield return null; } while (Time.time < until);
        Keys.Release(InputAction.Fire);
        until = Time.time + (charged ? 0.7f : 0.6f);
        while (Time.time < until) { Look(at()); yield return null; }
    }

    private static IEnumerator Hit()
    {
        foreach (var (name, charged, part, id) in new[] { ("лёгкий, корпус", false, "Chest", 24u), ("замах, корпус", true, "Chest", 24u), ("замах, голова", true, "Head", 24u), ("замах, гигант", true, "Chest", 28u) })
        {
            var enemy = World.Spawn(id, World.Floor(_from + _way * (id == 28 ? 2.0f : part == "Head" ? 1.3f : 1.45f)), -_way);
            yield return 0.7f;
            var limb = World.Limb(enemy, part) ?? World.Limb(enemy, "Spine1");
            if (limb == null) { Bench.Log($"  {name}: нет части {part}: " + string.Join(",", enemy.Damage.DamageLimbs.Select(l => l.name))); World.Remove(enemy); continue; }
            enemy.Damage.HealthMax = enemy.Damage.Health = 2000;
            foreach (var each in enemy.Damage.DamageLimbs) each.m_health = each.m_healthMax = 2000;
            var body = limb.GetComponent<Collider>();
            yield return Swing(charged, () => body.bounds.center);
            string state = enemy.Locomotion.CurrentStateEnum.ToString();
            yield return 0.5f;
            Bench.Log($"  {name}: урон {2000 - enemy.Damage.Health:0.0}, после удара {state} -> {enemy.Locomotion.CurrentStateEnum}, пена {enemy.Damage.m_attachedGlueVolume:0.0} из {enemy.EnemyBalancingData.GlueTolerance:0}{(enemy.Damage.IsStuckInGlue ? ", застыл" : "")}");
            World.Remove(enemy);
            yield return 0.2f;
        }
    }

    private static IEnumerator Push()
    {
        Vector3 side = Vector3.Cross(Vector3.up, _way);
        var all = new List<EnemyAgent>();
        for (int i = -2; i <= 2; i++) all.Add(World.Spawn(24, World.Floor(_from + _way * 1.5f + side * i * 0.8f), -_way));
        yield return 0.8f;
        Look(_from + _way * 3 + Vector3.up * 1.2f);
        Keys.Hold(InputAction.Aim);
        yield return 0.15f;
        Keys.Release(InputAction.Aim);
        yield return 0.35f;
        Bench.Log("  толчок: " + string.Join(", ", all.Select((e, i) => $"{(i - 2) * 0.8f:0.0} м {e.Locomotion.CurrentStateEnum} (-{e.Damage.HealthMax - e.Damage.Health:0.0})")));
        foreach (var e in all) World.Remove(e);
        yield return 0.5f;
    }

    // Точка, с которой можно ударить по предмету: пол под ногами есть и ничто не заслоняет
    private static bool Stand(Vector3 thing, float far, out Vector3 feet)
    {
        foreach (int angle in new[] { 0, 45, 90, 135, 180, 225, 270, 315 })
        {
            feet = thing + Quaternion.Euler(0, angle, 0) * Vector3.forward * far;
            if (!Physics.Raycast(feet + Vector3.up * 0.5f, Vector3.down, out RaycastHit ground, 4, LayerManager.MASK_WORLD)) continue;
            feet = ground.point;
            Vector3 eye = feet + Vector3.up * 1.6f;
            if (Mathf.Abs(thing.y - feet.y - 1.1f) > 1.2f || Physics.CheckCapsule(feet + Vector3.up * 0.6f, feet + Vector3.up * 1.6f, 0.3f, LayerManager.MASK_WORLD)) continue;
            if (Physics.Linecast(eye, thing, out RaycastHit block, LayerManager.MASK_WORLD) && Vector3.Distance(block.point, thing) > 0.45f) continue;
            return true;
        }
        feet = thing;
        return false;
    }

    private static IEnumerator Door()
    {
        foreach (var door in UnityEngine.Object.FindObjectsOfType<LG_WeakDoor>().OrderBy(d => Vector3.Distance(d.transform.position, _from)))
        {
            var damage = door.m_destructionComp.TryCast<LG_WeakDoor_Destruction>();
            if (damage == null || damage.m_isDestroyed || damage.m_health < damage.m_healthMax || door.LastStatus != eDoorStatus.Closed) continue;
            Vector3 middle = door.transform.position + Vector3.up * 1.2f;
            float gap = 9;
            foreach (float far in new[] { 1.5f, -1.5f, 1f, -1f }) // игра ставит игрока по сетке, поэтому расстояние проверяем
            {
                World.Place(World.Floor(door.transform.position + door.transform.forward * far), -door.transform.forward * Mathf.Sign(far));
                yield return 0.5f;
                gap = Physics.Raycast(World.Me.FPSCamera.Position, middle - World.Me.FPSCamera.Position, out RaycastHit seen, 5) ? seen.distance : 9;
                if (gap is > 0.6f and < 1.4f) break;
            }
            if (gap is < 0.6f or > 1.4f) continue;
            var steps = new List<float>();
            foreach (bool charged in new[] { false, true })
                for (int i = 0; i < (charged ? 8 : 1) && !damage.m_isDestroyed; i++)
                {
                    float before = damage.m_health;
                    yield return Swing(charged, () => middle);
                    steps.Add(before - damage.m_health);
                }
            Bench.Log($"  дверь ({damage.m_healthMax:0} прочности): лёгкий снял {steps[0]:0.0}, удары с замахом {string.Join(", ", steps.Skip(1).Select(s => s.ToString("0.0")))}; {(damage.m_isDestroyed ? "сломана" : "стоит")}");
            yield break;
        }
        Bench.Log("  закрытых целых дверей не нашлось");
    }

    private static IEnumerator Lock()
    {
        int tried = 0;
        foreach (var weak in UnityEngine.Object.FindObjectsOfType<LG_WeakLockDamage>().OrderBy(d => Vector3.Distance(d.transform.position, _from)))
        {
            if (weak.Health <= 0 || weak.m_lock == null || weak.m_lock.Status != eWeakLockStatus.LockedMelee) continue;
            if (!Stand(weak.DamageTargetPos, 1.2f, out Vector3 feet)) continue;
            if (++tried > 3) break;
            World.Place(feet, (weak.DamageTargetPos - feet).normalized);
            yield return 0.6f;
            float start = weak.Health;
            int hits = 0;
            var steps = new List<float>();
            while (weak != null && weak.Health > 0 && hits++ < 6)
            {
                float before = weak.Health;
                yield return Swing(false, () => weak.DamageTargetPos);
                steps.Add(before - weak.Health);
                if (hits == 2 && steps.Sum() == 0) break; // до этого замка не достать, берём другой
            }
            if (steps.Sum() == 0) continue;
            Bench.Log($"  замок ({start:0.0} прочности): лёгкие удары {string.Join(", ", steps.Select(s => s.ToString("0.0")))}; {(weak.Health <= 0 ? "сбит" : "держится")}");
            yield break;
        }
        Bench.Log("  замок не достать");
    }
}
