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
        if (!Bench.Memory.ContainsKey("blocked"))
        {
            Bench.Memory["blocked"] = 0f;
            var harmony = new Harmony("duoarsenal.bench.god");
            harmony.UnpatchSelf();
            foreach (var method in typeof(Dam_PlayerDamageBase).GetMethods())
                if (method.Name == "OnIncomingDamage" && method.DeclaringType == typeof(Dam_PlayerDamageBase))
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(World), nameof(NoDamage)));
        }
        Me.Damage.Health = Me.Damage.HealthMax;
    }

    private static bool NoDamage(Dam_PlayerDamageBase __instance, float __0)
    {
        if (__instance.Owner == null || !__instance.Owner.IsLocallyOwned || __instance.Owner.Owner.IsBot) return true;
        Bench.Memory["blocked"] = (float)Bench.Memory["blocked"] + __0;
        return false;
    }

    /// <summary>Сколько урона своему игроку остановил режим бога с прошлого вопроса.</summary>
    public static float Blocked()
    {
        float sum = Bench.Memory.TryGetValue("blocked", out object known) ? (float)known : 0;
        Bench.Memory["blocked"] = 0f;
        return sum;
    }

    /// <summary>Поставленные на уровне турели и мины.</summary>
    public static List<ItemEquippable> Placed()
    {
        var found = new List<ItemEquippable>();
        foreach (var gun in UnityEngine.Object.FindObjectsOfType<SentryGunInstance>()) if (gun.m_isDeployed) found.Add(gun);
        foreach (var mine in UnityEngine.Object.FindObjectsOfType<MineDeployerInstance>()) found.Add(mine);
        return found;
    }

    /// <summary>Поднять поставленный предмет обратно, как это делает игрок.</summary>
    public static void Take(ItemEquippable item)
    {
        if (item.TryCast<SentryGunInstance>() is { } gun) gun.m_sync.WantItemAction(Me, SyncedItemAction_New.PickUp);
        else if (item.TryCast<MineDeployerInstance>() is { } mine) mine.WantItemAction(Me, SyncedItemAction_New.PickUp);
    }

    /// <summary>Бот на уровне, если он есть: заменяет напарника в проверках.</summary>
    public static PlayerAgent Bot()
    {
        foreach (PlayerAgent agent in PlayerManager.PlayerAgentsInLevel) if (agent != null && agent.Owner.IsBot) return agent;
        return null;
    }

    /// <summary>Бот вместо напарника: разрешаем его во всех слотах, и через 5-8 секунд игра приводит его сама.</summary>
    public static IEnumerator NeedBot()
    {
        if (Bot() != null) yield break;
        SNetwork.SNet.Slots.SetSlotPermission(1, SNetwork.SNet_PlayerSlotManager.SlotPermission.Bot); // одного хватает, лишние лезут в кадр
        for (int i = 0; i < 150 && Bot() == null; i++) yield return 0.1f;
        if (Bot() == null) throw new Exception("Бот не появился");
        yield return 2f;
    }

    /// <summary>Убрать ботов: они мешают замерам. Вернутся сами, если снова разрешить их в слотах.</summary>
    public static void NoBots()
    {
        for (int i = 1; i < 4; i++) SNetwork.SNet.Slots.SetSlotPermission(i, SNetwork.SNet_PlayerSlotManager.SlotPermission.Human);
    }

    /// <summary>Убрать всю пену с уровня.</summary>
    public static void NoFoam()
    {
        foreach (GlueGunProjectile blob in UnityEngine.Object.FindObjectsOfType<GlueGunProjectile>()) blob.SyncDestroy();
    }

    /// <summary>
    /// Снаряжение по номеру блока PlayerOfflineGear. К номеру можно дописать замену деталей, чтобы примерить её без перезапуска:
    /// 47101:SightPart=20,MagPart=5
    /// </summary>
    public static GearIDRange Gear(string id)
    {
        string[] split = id.Split(':');
        if (!GearManager.TryGetGear("OfflineGear_ID_" + split[0], out GearIDRange gear)) throw new Exception("В игре нет снаряжения " + split[0]);
        if (split.Length == 1) return gear;
        var copy = new GearIDRange();
        foreach (eGearComponent part in Enum.GetValues<eGearComponent>())
            if (part > 0 && (int)part < gear.m_comps.Length) copy.SetCompID(part, gear.GetCompID(part));
        foreach (string change in split[1].Split(','))
            copy.SetCompID(Enum.Parse<eGearComponent>(change.Split('=')[0]), uint.Parse(change.Split('=')[1]));
        copy.PublicGearName = gear.PublicGearName;
        copy.PlayfabItemInstanceId = gear.PlayfabItemInstanceId;
        return copy;
    }

    /// <summary>Выдать себе пушку по номеру блока PlayerOfflineGear и взять её в руки.</summary>
    public static IEnumerator Equip(uint offlineId) => Equip(Gear(offlineId.ToString()));

    public static IEnumerator Equip(GearIDRange gear)
    {
        InventorySlot slot = SlotOf(gear);
        Me.Sync.WantsToWieldSlot(slot == InventorySlot.GearMelee ? InventorySlot.GearStandard : InventorySlot.GearMelee, false);
        yield return 0.4f;
        PlayerBackpackManager.EquipLocalGear(gear);
        float until = Time.realtimeSinceStartup + 10;
        while (Time.realtimeSinceStartup < until)
        {
            BackpackItem item = PlayerBackpackManager.GetLocalItem(slot);
            if (item != null && item.Instance != null && item.GearIDRange != null && item.GearIDRange.GetChecksum() == gear.GetChecksum()
                && item.Instance.Cast<ItemEquippable>().m_gearSpawnComplete) break;
            yield return null;
        }
        yield return 0.2f;
        FullAmmo();
        yield return Wield(slot);
    }

    /// <summary>Полный запас патронов во всех слотах: тесты расходуют его быстрее, чем игрок.</summary>
    public static void FullAmmo()
    {
        var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        foreach (var slot in new[] { ammo.StandardAmmo, ammo.SpecialAmmo, ammo.ClassAmmo }) slot.AmmoInPack = slot.AmmoMaxCap;
        ammo.NeedsSync = true;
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

    /// <summary>Присесть или встать. В настройках игрока приседание может быть и переключателем, поэтому смотрим на результат.</summary>
    public static IEnumerator Crouch(bool down)
    {
        for (int i = 0; i < 3 && Me.Locomotion.m_currentStateEnum == PlayerLocomotion.PLOC_State.Crouch != down; i++)
        {
            Keys.Tap(InputAction.Crouch, 4);
            yield return 0.6f;
        }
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

    /// <summary>Стена рядом с точкой, перед которой больше всего свободного места: для мин, которые бьют вдоль луча.</summary>
    public static void Wall(Vector3 feet, out Vector3 point, out Vector3 normal, out float free)
    {
        point = normal = Vector3.zero;
        free = 0;
        Vector3 eye = feet + Vector3.up * 1.6f;
        for (int angle = 0; angle < 360; angle += 5)
        {
            Vector3 way = Quaternion.Euler(0, angle, 0) * Vector3.forward;
            if (!Physics.Raycast(eye, way, out RaycastHit hit, 12, LayerManager.MASK_WORLD) || Mathf.Abs(hit.normal.y) > 0.1f) continue;
            float far = Physics.SphereCast(hit.point + hit.normal * 0.5f, 0.3f, hit.normal, out RaycastHit end, 40, LayerManager.MASK_WORLD) ? end.distance : 40;
            if (far > free) { free = far; point = hit.point; normal = hit.normal; }
        }
        if (free == 0) throw new Exception("Рядом нет ровной стены");
    }

    /// <summary>
    /// Стена, от которой вдоль нормали дальше всего тянется свободное место с полом. Ищем от нескольких точек линии тира:
    /// луч дальнобойной мины должен идти над полом, иначе врагов перед ней не расставить.
    /// </summary>
    public static void LongWall(Vector3 from, Vector3 way, out Vector3 point, out Vector3 normal, out float free)
    {
        point = normal = Vector3.zero;
        free = 0;
        for (float along = 0; along <= 40; along += 4)
        {
            Vector3 eye = Floor(from + way * along) + Vector3.up * 1.5f;
            for (int angle = 0; angle < 360; angle += 5)
            {
                Vector3 dir = Quaternion.Euler(0, angle, 0) * Vector3.forward;
                if (!Physics.Raycast(eye, dir, out RaycastHit hit, 12, LayerManager.MASK_WORLD) || Mathf.Abs(hit.normal.y) > 0.1f) continue;
                Vector3 start = hit.point + hit.normal * 0.5f;
                float open = Physics.SphereCast(start, 0.3f, hit.normal, out RaycastHit end, 40, LayerManager.MASK_WORLD) ? end.distance : 40, floor = 0;
                for (float d = 1; d < open; d += 1)
                {
                    if (!Physics.Raycast(start + hit.normal * d, Vector3.down, out RaycastHit ground, 3f, LayerManager.MASK_WORLD) || Mathf.Abs(ground.point.y - eye.y + 1.5f) > 0.6f) break;
                    floor = d;
                }
                if (floor > free) { free = floor; point = hit.point; normal = hit.normal; }
            }
        }
        if (free < 5) throw new Exception("Рядом нет стены со свободным местом перед ней");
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
