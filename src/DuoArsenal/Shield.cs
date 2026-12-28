using System;
using System.Collections.Generic;
using System.Reflection;
using Agents;
using AIGraph;
using Enemies;
using GameData;
using Gear;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Player;
using SNetwork;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Складной щит. В игре остался недоделанный переносной барьер (предмет 157). Его прочность, преграда на пути врагов и сеть
/// работают, а поставить его из слота инструмента, поднять обратно и увидеть что-то кроме серых заготовок нельзя.
/// Здесь доделано недостающее. Ставит и убирает щит обычная сеть предметов игры, прочность считает хост.
/// </summary>
internal static class Shield
{
    private const float HalfWidth = 1.5f, BrokenStays = 2.5f, Glow = 6, HitGlow = 16;
    private const string Glass = "LG_BioscanHoloMat_Quad"; // материал биосканера: светится там, где касается рамки и пола
    private static readonly Color Worn = new(1f, 0.55f, 0.08f), Failing = new(1f, 0.12f, 0.08f);

    private sealed class State
    {
        public Gadgets.Data Data;
        public BarrierInstance Shield;
        public Material Energy;
        public EffectLight Light;
        public float LastHealth = -1, NextPressure, NextSound, FlashUntil, BrokenAt = -1;
        public bool Taken;
    }

    private static readonly Dictionary<int, State> States = new();
    private static Material _glass;
    private static bool _ownHit; // сейчас засчитывается пуля или удар игрока

    // ---------- щит в руках ----------

    [HarmonyPatch(typeof(BarrierFirstPerson), nameof(BarrierFirstPerson.Setup)), HarmonyPostfix]
    private static void Ready(BarrierFirstPerson __instance, ItemDataBlock data)
    {
        if (data == null || Gadgets.ById(data.persistentID) is not { Kind: "shield" } ours) return;
        Gadgets.Guard("Щит в руках", () =>
        {
            __instance.m_isConsumable = false;
            __instance.m_interactPlaceItem.InteractDuration = ours.Hold;
            Transform dummy = __instance.transform.Find("Cube"); // белый куб вместо модели
            if (dummy != null) dummy.gameObject.SetActive(false);
        });
    }

    [HarmonyPatch(typeof(BarrierFirstPerson), nameof(BarrierFirstPerson.CheckCanPlace)), HarmonyPostfix]
    private static void NeedCharge(BarrierFirstPerson __instance, ref bool __result)
    {
        if (__result && Gadgets.Of(__instance.GearIDRange) is { Kind: "shield" } && Charge.GetBulletsInPack(AmmoType.Class) < 1) __result = false;
    }

    // Своя установка: у игры на этом месте ошибка, щит появляется только у того, кто его ставит
    [HarmonyPatch(typeof(BarrierFirstPerson), nameof(BarrierFirstPerson.PlaceOnGround)), HarmonyPrefix]
    private static bool Build(BarrierFirstPerson __instance)
    {
        if (Gadgets.Of(__instance.GearIDRange) is not { Kind: "shield" } data) return true;
        Gadgets.Guard("Установка щита", () =>
        {
            PlayerAgent owner = __instance.Owner;
            if (owner == null || Charge.GetBulletsInPack(AmmoType.Class) < 1) return;
            Vector3 look = owner.FPSCamera.Forward;
            look.y = 0;
            if (look.sqrMagnitude < 0.01f) look = owner.transform.forward;
            var item = new pItemData { itemID_gearCRC = data.Id };
            ItemReplicationManager.SpawnItem(item, null, ItemMode.Instance, __instance.m_placePos, Quaternion.LookRotation(look.normalized), owner.CourseNode, owner);
            Charge.UpdateBulletsInPack(AmmoType.Class, -1);
        });
        return false;
    }

    private static PlayerAmmoStorage Charge => PlayerBackpackManager.LocalBackpack.AmmoStorage;

    // ---------- щит на полу ----------

    [HarmonyPatch(typeof(BarrierInstance), nameof(BarrierInstance.Setup)), HarmonyPostfix]
    private static void Placed(BarrierInstance __instance, ItemDataBlock data)
    {
        if (data == null || Gadgets.ById(data.persistentID) is not { Kind: "shield" } ours) return;
        Gadgets.Guard("Вид щита", () =>
        {
            foreach (int key in new List<int>(States.Keys)) if (States[key].Shield == null) States.Remove(key);
            var state = new State { Data = ours, Shield = __instance };
            States[__instance.GetInstanceID()] = state;
            Dress(state);
            Interact_Timed pickup = __instance.m_interactPickup;
            pickup.InteractDuration = ours.Hold;
            pickup.ExternalPlayerCanInteract = (Func<PlayerAgent, bool>)(player => !state.Taken && state.BrokenAt < 0 && Carries(player));
            __instance.Sound?.UpdatePosition(__instance.transform.position);
            ours.Play(__instance.Sound);
        });
    }

    /// <summary>Поднять щит может тот, у кого в слоте инструмента такой же: ему и вернётся заряд.</summary>
    private static bool Carries(PlayerAgent player)
        => player != null && player.Owner != null && PlayerBackpackManager.TryGetItem(player.Owner, InventorySlot.GearClass, out BackpackItem tool)
           && tool != null && Gadgets.Of(tool.GearIDRange) is { Kind: "shield" };

    /// <summary>Тёмная рамка и прозрачные светящиеся панели вместо серых заготовок.</summary>
    private static void Dress(State state)
    {
        Transform root = state.Shield.transform;
        Material metal = null;
        foreach (BarrierDamage part in state.Shield.m_dmgs)
        {
            var plate = part.GetComponent<MeshRenderer>();
            if (plate == null) continue;
            if (metal == null)
            {
                metal = new Material(plate.sharedMaterial) { color = new Color(0.09f, 0.1f, 0.11f) };
                metal.SetFloat("_Metallic", 0.75f);
                metal.SetFloat("_Glossiness", 0.45f);
                Material glass = FindGlass();
                state.Energy = new Material(glass != null ? glass : metal);
                state.Energy.SetFloat("_BehindWallIntensity", 0);
            }
            plate.sharedMaterial = state.Energy;
            Mesh cube = part.GetComponent<MeshFilter>().sharedMesh;
            Bar(part.transform, cube, metal, new Vector3(0, -0.47f, 0), new Vector3(1, 0.09f, 2.4f));
            Bar(part.transform, cube, metal, new Vector3(0, 0.49f, 0), new Vector3(1, 0.025f, 1.3f));
            Bar(part.transform, cube, metal, new Vector3(-0.485f, 0, 0), new Vector3(0.03f, 1, 1.5f));
            Bar(part.transform, cube, metal, new Vector3(0.485f, 0, 0), new Vector3(0.03f, 1, 1.5f));
        }
        foreach (MeshRenderer leg in state.Shield.m_anim.GetComponentsInChildren<MeshRenderer>(true))
            if (leg.name.StartsWith("Leg")) leg.sharedMaterial = metal;

        var holder = new GameObject("DuoArsenal_Light");
        holder.transform.SetParent(root, false);
        holder.transform.localPosition = new Vector3(0, 0.5f, 0);
        state.Light = holder.AddComponent<EffectLight>();
        state.Light.Setup();
        state.Light.Range = 3.5f;
        state.Light.UpdateVisibility(true);
    }

    private static void Bar(Transform plate, Mesh cube, Material metal, Vector3 at, Vector3 size)
    {
        var bar = new GameObject("DuoArsenal_Bar");
        bar.transform.SetParent(plate, false);
        bar.transform.localPosition = at;
        bar.transform.localScale = size;
        bar.AddComponent<MeshFilter>().sharedMesh = cube;
        bar.AddComponent<MeshRenderer>().sharedMaterial = metal;
    }

    private static Material FindGlass()
    {
        if (_glass == null)
            foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Material>()))
                if (found.name == Glass) { _glass = found.TryCast<Material>(); break; }
        return _glass;
    }

    [HarmonyPatch(typeof(BarrierInstance), nameof(BarrierInstance.Update)), HarmonyPostfix]
    private static void Live(BarrierInstance __instance)
    {
        if (!States.TryGetValue(__instance.GetInstanceID(), out State state)) return;
        Gadgets.Guard("Работа щита", () =>
        {
            float now = Clock.Time;
            _ownHit = false; // если попадание оборвалось ошибкой, пометка не должна остаться
            if (SNet.IsMaster)
            {
                if (__instance.Alive && now >= state.NextPressure)
                {
                    state.NextPressure = now + state.Data.Tick;
                    float damage = Pressure(__instance, state.Data) * state.Data.Tick;
                    if (damage > 0) __instance.ApplyDamage(damage);
                }
                if (state.BrokenAt >= 0 && now > state.BrokenAt + BrokenStays && !state.Taken)
                {
                    state.Taken = true;
                    ItemReplicationManager.DeSpawn(__instance.Replicator);
                    return;
                }
            }
            Show(state, now);
        });
    }

    /// <summary>
    /// Кто упёрся в щит, тот на него давит: каждый проснувшийся враг рядом снимает за секунду долю своего полного здоровья.
    /// Без этого ряд врагов стоял бы за щитом минутами: бьёт по нему только тот, кто ближе всех. Кто в пене, не давит.
    /// </summary>
    private static float Pressure(BarrierInstance shield, Gadgets.Data data)
    {
        AIG_CourseNode node = shield.m_courseNode;
        if (node == null) return 0;
        float sum = 0;
        var near = new Il2CppSystem.Collections.Generic.List<EnemyAgent>();
        AIG_CourseNode.GetEnemiesInNodes(node, 2, near); // 1 это только своя комната, а щит обычно стоит на пороге двух
        foreach (EnemyAgent enemy in near)
        {
            if (enemy == null || !enemy.Alive || enemy.AI.Mode != AgentMode.Agressive || enemy.Locomotion.CurrentStateEnum == ES_StateEnum.StuckInGlue) continue;
            Vector3 at = shield.transform.InverseTransformPoint(enemy.Position);
            float aside = Mathf.Max(0, Mathf.Abs(at.x) - HalfWidth);
            if (Mathf.Abs(at.y) < 2 && aside * aside + at.z * at.z < data.Radius * data.Radius) sum += enemy.Damage.HealthMax * data.Amount;
        }
        return sum;
    }

    /// <summary>Цвет, свет и звук есть у обоих игроков: прочность приходит от хоста.</summary>
    private static void Show(State state, float now)
    {
        BarrierInstance shield = state.Shield;
        float health = shield.Health, part = shield.HealthRel;
        shield.m_anim.SetFloat(shield.m_animHealthId, shield.Alive ? 1 : 0); // иначе пластины падают раньше, чем щит сломан
        if (!shield.Alive)
        {
            if (state.BrokenAt >= 0) return;
            state.BrokenAt = now;
            shield.m_interactPickup.SetActive(false);
            state.Light.Intensity = 0;
            state.Energy.SetFloat("_Intensity", 0);
            shield.Sound?.Post(AK.EVENTS.IMPLANTSHIELDDEPLOYLOOPEND, shield.transform.position);
            return;
        }
        if (health != state.LastHealth)
        {
            if (state.LastHealth >= 0)
            {
                state.FlashUntil = now + 0.12f;
                if (now >= state.NextSound)
                {
                    state.NextSound = now + 1;
                    shield.Sound?.Post(AK.EVENTS.IMPLANTSMALLPERSONALSHIELDDEFLECT, shield.transform.position);
                }
            }
            state.LastHealth = health;
            Color color = part > 0.6f ? state.Data.Light : part > 0.3f ? Worn : Failing;
            state.Energy.SetColor("_ColorA", color);
            state.Light.Color = color;
            state.Light.Intensity = 0.6f;
            Interact_Timed pickup = shield.m_interactPickup;
            pickup.InteractionMessage = $"{state.Data.Take} ({Mathf.CeilToInt(part * 100)} %)";
            if (pickup.IsSelected) pickup.OnSelectedChange(true, PlayerManager.GetLocalPlayerAgent(), true); // обновить подпись на экране
        }
        state.Energy.SetFloat("_Intensity", now < state.FlashUntil ? HitGlow : Glow);
    }

    // Подъём: игра попробовала бы положить щит в слот расходников. Возвращаем заряд по остатку прочности, предмет убирает хост
    [HarmonyPatch(typeof(BarrierInstance), nameof(BarrierInstance.SyncedPickup)), HarmonyPrefix]
    private static bool TakeBack(BarrierInstance __instance, PlayerAgent agent)
    {
        if (!States.TryGetValue(__instance.GetInstanceID(), out State state)) return true;
        Gadgets.Guard("Подъём щита", () =>
        {
            if (state.Taken) return;
            state.Taken = true;
            if (agent != null && agent.IsLocallyOwned)
                Charge.UpdateAmmoInPack(AmmoType.Class, Charge.GetInventorySlotAmmo(AmmoType.Class).CostOfBullet * __instance.HealthRel);
            if (SNet.IsMaster) ItemReplicationManager.DeSpawn(__instance.Replicator);
        });
        return false;
    }

    // ---------- свои пули и удары щит не портят ----------
    // Отличить пулю в самом щите нельзя: у всех двенадцати видов урона там один и тот же машинный код

    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.BulletHit)), HarmonyPrefix]
    private static void ShotBegins() => _ownHit = true;

    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.BulletHit)), HarmonyPostfix]
    private static void ShotEnds() => _ownHit = false;

    /// <summary>Болт и дротик летят через EWC и бьют мимо BulletHit игры. Не нашли метод в новой версии EWC: щит будет терять от них прочность.</summary>
    internal static void SpareFromProjectiles(Harmony harmony)
    {
        MethodInfo hit = typeof(EWC.API.DataAPI).Assembly.GetType("EWC.CustomWeapon.Properties.Traits.CustomProjectile.Components.EWCProjectileHitbox")
            ?.GetMethod("BulletHit", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (hit != null) harmony.Patch(hit, new HarmonyMethod(typeof(Shield), nameof(ShotBegins)), new HarmonyMethod(typeof(Shield), nameof(ShotEnds)));
        else Plugin.Logger.LogWarning("Складной щит: снаряды EWC не распознаны, болт арбалета будет его портить");
    }

    [HarmonyPatch(typeof(MeleeWeaponFirstPerson), nameof(MeleeWeaponFirstPerson.DoAttackDamage)), HarmonyPrefix]
    private static void SwingBegins() => _ownHit = true;

    [HarmonyPatch(typeof(MeleeWeaponFirstPerson), nameof(MeleeWeaponFirstPerson.DoAttackDamage)), HarmonyPostfix]
    private static void SwingEnds() => _ownHit = false;

    [HarmonyPatch(typeof(BarrierDamage), nameof(BarrierDamage.ProcessIncomingDamage)), HarmonyPrefix]
    private static bool Spare(BarrierDamage __instance) => !_ownHit || __instance.m_barrier == null || !States.ContainsKey(__instance.m_barrier.GetInstanceID());
}
