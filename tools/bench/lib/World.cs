using System;
using System.Collections;
using System.Collections.Generic;
using Agents;
using AIGraph;
using DuoArsenal.TestBench;
using Enemies;
using GameData;
using Gear;
using HarmonyLib;
using Player;
using UnityEngine;

/// <summary>Действия на уровне: выдать снаряжение, взять в руки, переставить игрока, поставить и убрать врагов.</summary>
public static class World
{
    public static PlayerAgent Me => PlayerManager.GetLocalPlayerAgent();

    public static ItemEquippable Item => Me.Inventory.WieldedItem;

    /// <summary>
    /// Нельзя получить урон: только для проверок. Собственный режим бога игры в обычной версии выключен,
    /// поэтому перехватываем учёт урона у своего игрока.
    /// </summary>
    public static void God()
    {
        if (!Bench.Memory.ContainsKey("god"))
        {
            Bench.Memory["god"] = true;
            foreach (var method in typeof(Dam_PlayerDamageBase).GetMethods())
                if (method.Name == "OnIncomingDamage" && method.DeclaringType == typeof(Dam_PlayerDamageBase))
                    new Harmony("duoarsenal.bench.god").Patch(method, prefix: new HarmonyMethod(typeof(World), nameof(NoDamage)));
        }
        Me.Damage.Health = Me.Damage.HealthMax;
    }

    private static bool NoDamage(Dam_PlayerDamageBase __instance) => __instance.Owner == null || !__instance.Owner.IsLocallyOwned || __instance.Owner.Owner.IsBot;

    /// <summary>Выдать себе пушку по номеру блока PlayerOfflineGear и взять её в руки.</summary>
    public static IEnumerator Equip(uint offlineId)
    {
        if (!GearManager.TryGetGear("OfflineGear_ID_" + offlineId, out GearIDRange gear)) throw new Exception("В игре нет снаряжения " + offlineId);
        InventorySlot slot = SlotOf(gear);
        Me.Sync.WantsToWieldSlot(slot == InventorySlot.GearMelee ? InventorySlot.GearStandard : InventorySlot.GearMelee, false);
        yield return 0.4f;
        PlayerBackpackManager.EquipLocalGear(gear);
        float until = Time.realtimeSinceStartup + 10;
        while (Time.realtimeSinceStartup < until)
        {
            BackpackItem item = PlayerBackpackManager.GetLocalItem(slot);
            if (item != null && item.Instance != null && item.GearIDRange != null && item.GearIDRange.PlayfabItemInstanceId == gear.PlayfabItemInstanceId
                && item.Instance.Cast<ItemEquippable>().m_gearSpawnComplete) break;
            yield return null;
        }
        yield return 0.2f;
        yield return Wield(slot);
    }

    public static InventorySlot SlotOf(GearIDRange gear)
    {
        uint item = gear.GetCompID(eGearComponent.BaseItem);
        return GameDataBlockBase<ItemDataBlock>.GetBlock(item).inventorySlot;
    }

    public static IEnumerator Wield(InventorySlot slot)
    {
        Me.Sync.WantsToWieldSlot(slot, false);
        float until = Time.realtimeSinceStartup + 5;
        while (Me.Inventory.WieldedSlot != slot && Time.realtimeSinceStartup < until) yield return null;
        yield return 1.2f;
    }

    /// <summary>Поставить игрока в точку и повернуть взгляд.</summary>
    public static void Place(Vector3 feet, Vector3 look)
    {
        Me.TryWarpTo(Me.DimensionIndex, feet, look, false);
        Me.FPSCamera.SetLookDirection(look);
    }

    /// <summary>Самая длинная ровная свободная линия от точки: тир для стрельбы на разных дистанциях.</summary>
    public static Vector3 LongestLine(Vector3 feet, out float length, int step = 5)
    {
        Vector3 chest = feet + Vector3.up * 1.1f, best = Vector3.forward;
        length = 0;
        for (int degrees = 0; degrees < 360; degrees += step)
        {
            Vector3 way = Quaternion.Euler(0, degrees, 0) * Vector3.forward;
            float free = Physics.SphereCast(chest, 0.45f, way, out RaycastHit wall, 80f, LayerManager.MASK_WORLD) ? wall.distance : 80f;
            if (free <= length) continue;
            float floor = 0;
            for (float d = 1; d < free; d += 1) // под всей линией должен быть пол на той же высоте
            {
                if (!Physics.Raycast(chest + way * d, Vector3.down, out RaycastHit ground, 4f, LayerManager.MASK_WORLD) || Mathf.Abs(ground.point.y - feet.y) > 0.4f) break;
                floor = d;
            }
            if (floor > length) { length = floor; best = way; }
        }
        return best;
    }

    /// <summary>Точка на полу рядом с заданной.</summary>
    public static Vector3 Floor(Vector3 near)
        => Physics.Raycast(near + Vector3.up, Vector3.down, out RaycastHit ground, 5f, LayerManager.MASK_WORLD) ? ground.point : near;

    public static Dam_EnemyDamageLimb Limb(EnemyAgent enemy, string name)
    {
        foreach (Dam_EnemyDamageLimb limb in enemy.Damage.DamageLimbs) if (limb.name == name) return limb;
        return null;
    }

    public static AIG_CourseNode NodeAt(Vector3 position)
    {
        return AIG_CourseNode.TryGetCourseNode(Me.DimensionIndex, position, 6f, out AIG_CourseNode node) ? node : Me.CourseNode;
    }

    public static EnemyAgent Spawn(uint id, Vector3 position, Vector3 look, AgentMode mode = AgentMode.Hibernate)
    {
        look.y = 0;
        return EnemyAllocator.Current.SpawnEnemy(id, NodeAt(position), mode, position, Quaternion.LookRotation(look), null, 0);
    }

    public static List<EnemyAgent> Enemies()
    {
        var found = new List<EnemyAgent>();
        foreach (EnemyAgent enemy in UnityEngine.Object.FindObjectsOfType<EnemyAgent>())
            if (enemy != null && enemy.Alive) found.Add(enemy);
        return found;
    }

    /// <summary>Убрать врага без следа (не убийство: лут и очки не считаются).</summary>
    public static void Remove(EnemyAgent enemy)
    {
        if (enemy != null) enemy.Sync.Replicator.Despawn();
    }
}
