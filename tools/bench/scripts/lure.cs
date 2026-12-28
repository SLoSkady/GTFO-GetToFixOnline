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
/// Шумовая приманка 47128 на стрельбище (нужен range.cs). Аргументы: «pack:НОМЕР:СКОЛЬКО» толпа бежит на меня мимо приманки;
/// «hurt» раненый враг возвращается ко мне; «near» я подхожу вплотную; «pickup» приманку подняли посреди работы;
/// «sleep» спящие рядом не просыпаются; «door» враги за закрытой дверью приманку не слышат, пока не сломают дверь.
/// </summary>
public static class Script
{
    private const uint Id = 47128;
    private static Vector3 _from, _way, _side;
    private static SentryGunInstance _siren;
    private static float _taken;
    private static readonly List<EnemyAgent> Pack = new();

    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        var range = (Vector3[])Bench.Memory["range"];
        (_from, _way) = (range[0], range[1]);
        _side = Vector3.Cross(Vector3.up, _way);
        foreach (string arg in Bench.Args)
        {
            Clear();
            yield return 0.4f;
            Bench.Log("## " + arg);
            string[] a = arg.Split(':');
            World.FullAmmo();
            yield return Put(_from + _way * 10);
            World.Place(_from, _way);
            yield return World.Wield(InventorySlot.GearMelee);
            yield return 1.2f;
            World.Blocked();
            _taken = 0;
            switch (a[0])
            {
                case "pack": yield return Crowd(uint.Parse(a[1]), int.Parse(a[2])); break;
                case "hurt": yield return Hurt(); break;
                case "near": yield return Near(); break;
                case "pickup": yield return Pickup(); break;
                case "sleep": yield return Sleep(); break;
                case "door": yield return Door(); break;
            }
        }
        Clear();
    }

    private static void Clear()
    {
        foreach (EnemyAgent old in World.Enemies()) World.Remove(old);
        foreach (var old in World.Placed()) World.Take(old);
        Pack.Clear();
    }

    private static IEnumerator Put(Vector3 spot)
    {
        World.Place(World.Floor(spot - _way * 1.5f), _way);
        yield return World.Equip(Id);
        World.Me.FPSCamera.SetLookDirection((_way + Vector3.down * 1.2f).normalized);
        yield return 0.3f;
        float began = Time.time;
        Keys.Hold(InputAction.Use);
        while (World.Placed().Count == 0 && Time.time < began + 4) yield return null;
        Keys.Release(InputAction.Use);
        if (World.Placed().Count == 0) throw new Exception("не поставилось");
        _siren = World.Placed()[^1].Cast<SentryGunInstance>();
        Bench.Log($"  поставлена за {Time.time - began:0.0} с, заряд {_siren.m_ammo:0.0}, секунда стоит {_siren.CostOfBullet:0.00}");
    }

    private static void Wave(uint kind, int count, float from, AgentMode mode = AgentMode.Agressive)
    {
        for (int i = 0; i < count; i++) Pack.Add(World.Spawn(kind, World.Floor(_from + _way * (from + i / 3 * 1.5f) + _side * (i % 3 - 1) * 1.4f), -_way, mode));
    }

    private static int Around(float radius) => Pack.Count(e => e != null && e.Alive && Vector3.Distance(e.Position, _siren.transform.position) < radius);

    /// <summary>Сколько урона пришло мне с начала проверки.</summary>
    private static float Taken() => _taken += World.Blocked();

    private static float ToMe(EnemyAgent e) => e == null || !e.Alive ? -1 : Vector3.Distance(e.Position, World.Me.Position);

    private static IEnumerator Crowd(uint kind, int count)
    {
        Wave(kind, count, 20);
        float began = Time.time, first = -1, empty = -1;
        for (int i = 0; Time.time < began + 60; i++)
        {
            float now = Time.time - began;
            if (i % 6 == 0) Bench.Log($"  {now:0} с: у приманки {Around(3)} из {count}, ближе всех ко мне {Pack.Min(ToMe):0.0} м, заряд {_siren.m_ammo:0.0}, урон мне {Taken():0.0}");
            if (i == 14) { World.Me.FPSCamera.SetLookDirection((_siren.transform.position + Vector3.up * 0.8f - World.Me.FPSCamera.Position).normalized); yield return 0.1f; Util.Shot("siren_" + kind); }
            if (empty < 0 && _siren.m_ammo < _siren.CostOfBullet) empty = now;
            if (first < 0 && Taken() > 0) first = now;
            if (empty >= 0 && now > empty + 8) break;
            yield return 0.5f;
        }
        Bench.Log($"  итог, враг {kind} x{count}: заряд кончился на {empty:0.0} с, первый удар по мне на {first:0.0} с, через 8 с у приманки осталось {Around(3)}, урон мне {Taken():0.0}");
    }

    private static IEnumerator Hurt()
    {
        Wave(13, 4, 18);
        yield return 5f;
        Bench.Log($"  у приманки {Around(3)} из 4");
        EnemyAgent victim = Pack[0];
        World.Limb(victim, victim.Damage.DamageLimbs[0].name).BulletDamage(3, World.Me, victim.Position, _way, _way, false, 1, 1, 0);
        Bench.Log($"  ранен один: здоровье {victim.Damage.Health:0.0} из {victim.Damage.HealthMax:0.0}");
        for (int i = 0; i < 5; i++) { yield return 1f; Bench.Log($"  через {i + 1} с: до раненого {ToMe(victim):0.0} м, у приманки {Around(3)}, состояние {victim.Locomotion.CurrentStateEnum}"); }
    }

    private static IEnumerator Near()
    {
        Wave(13, 3, 18);
        yield return 5f;
        Bench.Log($"  у приманки {Around(3)} из 3, стою в 10 м, урон 0");
        World.Place(World.Floor(_siren.transform.position - _way * 3), _way);
        for (int i = 0; i < 4; i++) { yield return 1f; Bench.Log($"  стою в 3 м, {i + 1} с: урон мне {Taken():0.0}, ближе всех {Pack.Min(ToMe):0.0} м"); }
    }

    private static IEnumerator Pickup()
    {
        Wave(13, 4, 18);
        yield return 5f;
        float charge = _siren.m_ammo;
        Bench.Log($"  у приманки {Around(3)} из 4, заряд {charge:0.0}");
        Vector3 spot = _siren.transform.position;
        World.Take(_siren);
        for (int i = 0; i < 5; i++) { yield return 1f; Bench.Log($"  подняли, {i + 1} с: у её места {Pack.Count(e => e != null && Vector3.Distance(e.Position, spot) < 3)}, урон мне {Taken():0.0}"); }
    }

    private static IEnumerator Door()
    {
        World.Take(_siren);
        yield return 0.5f;
        foreach (var door in UnityEngine.Object.FindObjectsOfType<LG_WeakDoor>().OrderBy(d => Vector3.Distance(d.transform.position, _from)))
        {
            var damage = door.m_destructionComp.TryCast<LG_WeakDoor_Destruction>();
            if (damage == null || damage.m_isDestroyed || door.LastStatus != eDoorStatus.Closed) continue;
            Vector3 at = door.transform.position, near = door.transform.forward;
            if (Vector3.Distance(at + near * 5, _from) > Vector3.Distance(at - near * 5, _from)) near = -near;
            if (Physics.Raycast(at + Vector3.up + near * 0.8f, near, 6, LayerManager.MASK_WORLD) || Physics.Raycast(at + Vector3.up - near * 0.8f, -near, 5, LayerManager.MASK_WORLD)) continue;
            _way = -near;
            yield return Put(at + near * 5);
            World.Place(World.Floor(at + near * 1.5f), -near);
            yield return World.Wield(InventorySlot.GearMelee);
            for (int i = 0; i < 3; i++) Pack.Add(World.Spawn(13, World.Floor(at - near * (3 + i)), near, AgentMode.Agressive));
            World.Place(World.Floor(at + near * 6.4f), -near);
            for (int i = 0; i < 24; i++)
            {
                yield return 1f;
                if (i % 2 == 0) Bench.Log($"  {i + 1} с: дверь {door.LastStatus}, здоровье {damage.m_health:0.0}, заряд {_siren.m_ammo:0.0}, у приманки {Around(3)}, урон мне {Taken():0.0}");
            }
            yield break;
        }
        Bench.Log("  закрытой двери с местом по обе стороны нет");
    }

    private static IEnumerator Sleep()
    {
        Wave(24, 3, 14, AgentMode.Hibernate);
        yield return 6f;
        Bench.Log($"  через 6 с: {string.Join(", ", Pack.Select(e => e.Locomotion.CurrentStateEnum))}, заряд {_siren.m_ammo:0.0}");
    }
}
