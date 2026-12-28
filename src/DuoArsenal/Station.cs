using System.Collections.Generic;
using AIGraph;
using Enemies;
using HarmonyLib;
using Player;
using SNetwork;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Медмаяк, патронный ящик, сонар и приманка. Это турель, которая не ищет врагов и не стреляет, а раз в секунду делает свою работу.
/// Установка, подъём, заряд, пополнение набором и показ у напарника остаются от турели, их сеть уже есть в игре.
/// Работает только хост: он один меняет здоровье и патроны и рассылает их теми же сообщениями, что и сама игра.
/// </summary>
internal static class Station
{
    private const float Dim = 0.25f, Bright = 1.4f; // свет в покое и во время работы

    private sealed class State
    {
        public float NextWork, NextSound, BusyUntil, LastCharge;
        public EffectLight Light;
        public Color Color;
    }

    private static readonly Dictionary<int, State> States = new();

    // Вместо поиска целей и стрельбы хост выполняет работу гаджета и рассылает остаток заряда
    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.UpdateMaster)), HarmonyPrefix]
    private static bool Work(SentryGunInstance __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null || !data.OnFloor) return true;
        Gadgets.Guard("Работа гаджета " + data.Id, () =>
        {
            State state = Of(__instance);
            if (__instance.m_isDeployed && Clock.Time >= state.NextWork)
            {
                state.NextWork = Clock.Time + data.Tick;
                Serve(__instance, data);
            }
            var sync = __instance.m_sync.Cast<SentryGunInstance_Sync>();
            sync.SetSyncData(false, false, false, __instance.m_ammo, __instance.transform.forward, false);
            sync.UpdateMaster();
        });
        return false;
    }

    // У второго игрока предмет только показывает заряд, который прислал хост. Обычное обновление турели здесь падало бы
    // с ошибкой каждый кадр: оно двигает свет сканера, а он у наших предметов выключен
    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.UpdateClient)), HarmonyPrefix]
    private static bool Receive(SentryGunInstance __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null || !data.OnFloor) return true;
        Gadgets.Guard("Приём заряда " + data.Id, () =>
        {
            var sync = __instance.m_sync.Cast<SentryGunInstance_Sync>();
            sync.UpdateClient();
            pSentryGunSync_New last = sync.LastSyncData;
            if (last.targetDir != Vector3.zero) __instance.m_ammo = last.ammo; // до первого сообщения хоста там одни нули
        });
        return false;
    }

    private static void Serve(SentryGunInstance gun, Gadgets.Data data)
    {
        float percent = gun.CostOfBullet; // цена одного процента (для сонара: одного сигнала)
        if (data.Kind == "lure")
        {
            // Единица на экране это секунда работы, пока у приманки никого нет
            if (gun.m_ammo < percent) Lure.Stop(gun);
            else gun.m_ammo = Mathf.Max(0, gun.m_ammo - Lure.Work(gun, data) * percent * data.Tick);
            return;
        }
        if (percent <= 0 || gun.m_ammo < percent) return;
        Vector3 from = gun.transform.position + Vector3.up * 0.6f;
        if (data.Kind == "sonar")
        {
            if (Ping(gun, data.Radius)) gun.m_ammo -= percent;
            return;
        }
        foreach (PlayerAgent player in PlayerManager.PlayerAgentsInLevel)
        {
            if (gun.m_ammo < percent) return;
            if (player == null || !player.Alive || Vector3.Distance(player.Position, gun.transform.position) > data.Radius) continue;
            if (!Gadgets.Clear(from, player.Position + Vector3.up)) continue;
            float part = Mathf.Min(data.Amount, gun.m_ammo / percent / 100);
            if (data.Kind == "heal")
            {
                Dam_PlayerDamageBase damage = player.Damage;
                part = Mathf.Min(part, data.Cap - damage.Health / damage.HealthMax);
                if (part <= 0.001f) continue;
                damage.SendSetHealth(damage.Health + part * damage.HealthMax);
            }
            else
            {
                if (!PlayerBackpackManager.NeedWeaponAmmo(player.Owner)) continue;
                PlayerBackpackManager.GiveAmmoToPlayer(player.Owner, part, part, 0);
            }
            gun.m_ammo -= part * 100 * percent;
        }
    }

    private static bool Ping(SentryGunInstance gun, float radius)
    {
        AIG_CourseNode node = gun.CourseNode;
        if (node == null) return false;
        var near = new Il2CppSystem.Collections.Generic.List<EnemyAgent>();
        AIG_CourseNode.GetEnemiesInNodes(node, 3, near); // в отличие от GetReachableEnemiesInNodes видит и за закрытой дверью
        bool any = false;
        foreach (EnemyAgent enemy in near)
        {
            if (enemy == null || !enemy.Alive || Vector3.Distance(enemy.Position, gun.transform.position) > radius) continue;
            ToolSyncManager.WantToTagEnemy(enemy);
            any = true;
        }
        return any;
    }

    // Свет, звук и число на экране есть у обоих игроков: клиент узнаёт о работе по убывающему заряду
    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.Update)), HarmonyPostfix]
    private static void Show(SentryGunInstance __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null || !data.OnFloor || !__instance.m_isDeployed) return;
        Gadgets.Guard("Вид гаджета " + data.Id, () =>
        {
            State state = Of(__instance);
            if (state.Light == null)
            {
                state.Color = data.Light;
                var holder = new GameObject("DuoArsenal_Light");
                holder.transform.SetParent(__instance.transform, false);
                holder.transform.localPosition = new Vector3(0, 0.7f, 0);
                state.Light = holder.AddComponent<EffectLight>();
                state.Light.Setup();
                state.Light.Color = state.Color;
                state.Light.Range = Mathf.Min(data.Radius, 5);
                state.Light.UpdateVisibility(true);
                state.LastCharge = __instance.m_ammo;
            }
            var visuals = __instance.m_visuals.Cast<SentryGunInstance_ScannerVisuals_Plane>();
            if (visuals.m_currentVisualStatus != eSentryGunStatus.Disabled) visuals.SetVisualStatus(eSentryGunStatus.Disabled, true);
            float charge = __instance.m_ammo;
            if (charge < state.LastCharge - 0.01f)
            {
                state.BusyUntil = Clock.Time + 1.3f;
                if (Clock.Time >= state.NextSound)
                {
                    state.NextSound = Clock.Time + data.Pause;
                    data.Play(__instance.Sound);
                }
            }
            if (charge != state.LastCharge && __instance.m_screen != null && __instance.CostOfBullet > 0)
                __instance.m_screen.SetAmmo(((int)(charge / __instance.CostOfBullet + 0.01f)).ToString());
            state.LastCharge = charge;
            bool empty = charge < __instance.CostOfBullet;
            state.Light.Intensity = empty ? 0 : Clock.Time < state.BusyUntil ? Mathf.Lerp(Dim, Bright, Mathf.PingPong(Clock.Time * 2, 1)) : Dim;
        });
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.OnGearSpawnComplete)), HarmonyPostfix]
    private static void NamePlaced(SentryGunInstance __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null || !data.OnFloor) return;
        Gadgets.Guard("Подпись гаджета " + data.Id, () =>
        {
            Interact_Timed pickup = __instance.m_interactPickup;
            pickup.InteractionMessage = data.Take;
            // Игрок уже смотрит на предмет, и на экране стоит подпись турели: просим показать её заново
            if (pickup.IsSelected) pickup.OnSelectedChange(true, PlayerManager.GetLocalPlayerAgent(), true);
        });
    }

    [HarmonyPatch(typeof(SentryGunFirstPerson), nameof(SentryGunFirstPerson.OnGearSpawnComplete)), HarmonyPostfix]
    private static void NameHeld(SentryGunFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null || !data.OnFloor) return;
        Gadgets.Guard("Подпись гаджета " + data.Id, () => __instance.m_interactPlaceItem.InteractionMessage = data.Put);
    }

    [HarmonyPatch(typeof(SentryGunInstance), nameof(SentryGunInstance.OnDestroy)), HarmonyPrefix]
    private static void Forget(SentryGunInstance __instance)
    {
        States.Remove(__instance.GetInstanceID());
        Gadgets.Guard("Уборка приманки", () => Lure.Stop(__instance));
    }

    private static State Of(SentryGunInstance gun)
    {
        int key = gun.GetInstanceID();
        if (!States.TryGetValue(key, out State state)) States[key] = state = new State();
        return state;
    }
}
