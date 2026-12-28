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
using UnityEngine.AI;

/// <summary>
/// Крюк-кошка 47129 (нужен range.cs). Аргументы: «fly» броски на площадки, вниз и вдаль; «refuse» куда цепляться нельзя и пустой заряд;
/// «switch» смена оружия в полёте; «stun» оглушение в полёте; «noise» слышит ли посадку спящий.
/// </summary>
public static class Script
{
    private const uint Id = 47129;
    private struct Spot { public Vector3 From, Hit, Land; public float Rise, Far; }
    private static List<Spot> _spots;

    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        foreach (EnemyAgent old in World.Enemies()) World.Remove(old);
        yield return World.Equip(Id);
        yield return Search();
        foreach (string arg in Bench.Args)
        {
            World.FullAmmo();
            Bench.Log("## " + arg);
            switch (arg)
            {
                case "fly": foreach (Spot s in _spots) yield return Throw(s, false); break;
                case "refuse": yield return Refuse(); break;
                case "switch": yield return Throw(_spots[0], true); break;
                case "stun": yield return Stun(); break;
                case "noise": yield return Noise(); break;
            }
        }
        var range = (Vector3[])Bench.Memory["range"];
        World.Place(range[0], range[1]);
    }

    private static MineDeployerFirstPerson Tool => World.Item.TryCast<MineDeployerFirstPerson>();
    private static PlayerAmmoStorage Charge => PlayerBackpackManager.LocalBackpack.AmmoStorage;

    /// <summary>Площадки уровня, куда можно и дойти, и допрыгнуть крюком: выше, ниже и далеко на том же полу.</summary>
    private static IEnumerator Search()
    {
        var range = (Vector3[])Bench.Memory["range"];
        var path = new NavMeshPath();
        var found = new List<Spot>();
        for (int gx = -2; gx <= 4; gx++)
        for (int gz = 0; gz <= 11; gz++)
        {
            if (!NavMesh.SamplePosition(range[0] + new Vector3(gx * 5, 0, gz * 5), out NavMeshHit stand, 1.5f, -1)) continue;
            Vector3 eye = stand.position + Vector3.up * 1.6f;
            for (int yaw = 0; yaw < 360; yaw += 20)
            for (int pitch = -20; pitch <= 40; pitch += 10)
            {
                Vector3 look = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
                if (!Physics.Raycast(eye, look, out RaycastHit hit, 19, LayerManager.MASK_WORLD) || hit.distance < 7) continue;
                if (!NavMesh.SamplePosition(hit.point + hit.normal * 0.4f, out NavMeshHit nav, 1.4f, -1)) continue;
                if (!NavMesh.CalculatePath(stand.position, nav.position, -1, path) || path.status != NavMeshPathStatus.PathComplete) continue;
                found.Add(new Spot { From = stand.position, Hit = hit.point, Land = nav.position, Rise = nav.position.y - stand.position.y, Far = Vector3.Distance(nav.position, stand.position) });
            }
            if (gz % 3 == 0) yield return null;
        }
        IEnumerable<Spot> Best(Func<Spot, bool> want, Func<Spot, float> by, int count) => found.Where(want).OrderByDescending(by)
            .GroupBy(s => (Mathf.Round(s.Land.x / 4), Mathf.Round(s.Land.z / 4))).Select(g => g.First()).Take(count);
        _spots = Best(s => s.Rise > 2, s => s.Rise, 4).Concat(Best(s => s.Rise < -2, s => -s.Rise, 2)).Concat(Best(s => Mathf.Abs(s.Rise) < 0.4f, s => s.Far, 7)).ToList();
        Bench.Log($"мест найдено {found.Count}, беру {_spots.Count}");
    }

    private static IEnumerator Aim(Spot s)
    {
        World.Place(s.From, s.Hit - s.From);
        yield return 0.6f;
        for (int i = 0; i < 20; i++) { World.Me.FPSCamera.SetLookDirection((s.Hit - World.Me.FPSCamera.Position).normalized); yield return null; }
    }

    private static IEnumerator Throw(Spot s, bool swap)
    {
        yield return Aim(s);
        var me = World.Me;
        if (Vector3.Distance(me.Position, s.From) > 2) { Bench.Log("  игра поставила меня не туда, пропуск"); yield break; }
        float charge = Charge.GetInventorySlotAmmo(AmmoType.Class).AmmoInPack;
        string text = Tool.m_interactPlaceItem.InteractionMessage; bool ready = Tool.m_lastCanPlace;
        World.Blocked();
        Keys.Hold(InputAction.Use);
        float began = Time.time, moved = -1, done = -1; Vector3 start = me.Position, last = start;
        bool shot = false;
        while (Time.time < began + 5)
        {
            yield return null;
            float step = Vector3.Distance(me.Position, last); last = me.Position;
            if (moved < 0 && Vector3.Distance(me.Position, start) > 0.4f) { moved = Time.time; Keys.Release(InputAction.Use); if (swap) Keys.Tap(InputAction.SelectStandard); }
            if (moved > 0 && !shot && Time.time > moved + 0.35f) { shot = true; Util.Shot("hook"); }
            if (moved > 0 && Time.time > moved + 0.3f && step < 0.01f) { done = Time.time; break; }
        }
        Keys.ReleaseAll();
        bool soft = me.Locomotion.DisableFallDamageTemporarily;
        yield return 2.2f;
        Bench.Log($"  подъём {s.Rise:0.0}, даль {s.Far:0.0}, подсказка «{text}» {ready}: " + (moved < 0 ? "НЕ ПОЛЕТЕЛ" : $"полёт {done - moved:0.0} с, до места {Vector3.Distance(me.Position, s.Land):0.0} м, урон {World.Blocked():0.0}, заряд {charge:0} -> {Charge.GetInventorySlotAmmo(AmmoType.Class).AmmoInPack:0}, {me.Locomotion.m_currentStateEnum}, защита от падения {soft} -> {me.Locomotion.DisableFallDamageTemporarily}, в руках {World.Item?.PublicName}, тросов {UnityEngine.Object.FindObjectsOfType<LineRenderer>().Count(r => r.name == "DuoArsenal_Rope")}"));
        if (swap) yield return World.Equip(Id);
    }

    /// <summary>Игру перехватывает другое состояние (оглушение, захват): крюк обязан отпустить сразу.</summary>
    private static IEnumerator Stun()
    {
        Spot s = _spots.OrderByDescending(x => x.Far).First();
        yield return Aim(s);
        var me = World.Me;
        Vector3 start = me.Position;
        Keys.Hold(InputAction.Use);
        for (float t = Time.time; Time.time < t + 3 && Vector3.Distance(me.Position, start) < 3;) yield return null;
        Keys.ReleaseAll();
        me.Locomotion.ChangeState(PlayerLocomotion.PLOC_State.Stunned);
        yield return null;
        yield return null;
        int ropes = UnityEngine.Object.FindObjectsOfType<LineRenderer>().Count(r => r.name == "DuoArsenal_Rope");
        Vector3 there = me.Position;
        var state = me.Locomotion.m_currentStateEnum;
        yield return 0.7f;
        Vector3 moved = me.Position - there; moved.y = 0;
        Bench.Log($"  оглушён в {Vector3.Distance(there, start):0.0} м от старта ({state}), тросов {ropes}, дальше сдвинуло вбок на {moved.magnitude:0.0} м");
        yield return 2.5f;
        Bench.Log($"  потом: {me.Locomotion.m_currentStateEnum}, защита от падения {me.Locomotion.DisableFallDamageTemporarily}");
        if (me.Locomotion.m_currentStateEnum == PlayerLocomotion.PLOC_State.Stunned) me.Locomotion.ChangeState(PlayerLocomotion.PLOC_State.Stand);
    }

    private static IEnumerator Refuse()
    {
        Spot s = _spots[0];
        yield return Aim(s);
        Bench.Log($"  обычное место: {Tool.m_lastCanPlace}");
        World.Me.FPSCamera.SetLookDirection((Vector3.up + World.Me.transform.forward * 0.15f).normalized);
        yield return 0.4f;
        Physics.Raycast(World.Me.FPSCamera.Position, World.Me.FPSCamera.Forward, out RaycastHit roof, 50, LayerManager.MASK_WORLD);
        Bench.Log($"  потолок в {roof.distance:0} м: {Tool.m_lastCanPlace}");
        World.Me.FPSCamera.SetLookDirection((Vector3.down + World.Me.transform.forward * 0.4f).normalized);
        yield return 0.4f;
        Bench.Log($"  пол под ногами: {Tool.m_lastCanPlace}");
        InventorySlotAmmo pack = Charge.GetInventorySlotAmmo(AmmoType.Class);
        pack.AmmoInPack = 10;
        yield return Aim(s);
        Bench.Log($"  заряд 10 из нужных {pack.CostOfBullet:0}: {Tool.m_lastCanPlace}");
        World.FullAmmo();
    }

    private static IEnumerator Noise()
    {
        Spot s = _spots[0];
        foreach (float away in new[] { 3f, 6f, 12f })
        {
            if (!NavMesh.SamplePosition(s.Land + (s.Land - s.From).normalized * away, out NavMeshHit near, 4, -1)) { Bench.Log($"  в {away} м за площадкой нет пола"); continue; }
            EnemyAgent sleeper = World.Spawn(24, near.position, s.From - s.Land);
            yield return 0.5f;
            yield return Throw(s, false);
            yield return 2f;
            Bench.Log($"  спящий в {Vector3.Distance(sleeper.Position, World.Me.Position):0.0} м: {sleeper.Locomotion.CurrentStateEnum}, режим {sleeper.AI.Mode}");
            World.Remove(sleeper);
            yield return 0.3f;
        }
    }
}
