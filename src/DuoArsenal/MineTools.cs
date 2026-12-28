using Agents;
using HarmonyLib;
using Player;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Гаджеты на основе установщика мин. Пенная мина: тот же установщик, но ставит пенную начинку игры.
/// Дефибриллятор: вместо установки поднимает упавшего напарника. Подъём идёт обычным действием игры
/// (клиент просит, хост разрешает и сообщает всем), меняются только дальность и время.
/// </summary>
internal static class MineTools
{
    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.OnGearSpawnComplete)), HarmonyPostfix]
    private static void OnReady(MineDeployerFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data == null) return;
        Gadgets.Guard("Гаджет " + data.Id, () =>
        {
            if (data.Kind == "mine") __instance.m_mineIdToSpawn = data.Spawn;
            if (data.Kind == "revive") __instance.m_interactPlaceItem.InteractDuration = data.Hold;
        });
    }

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.Update)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Aim(MineDeployerFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data is not { Kind: "revive" }) return true;
        Gadgets.Guard("Дефибриллятор", () =>
        {
            PlayerAgent owner = __instance.Owner;
            __instance.Sound?.UpdatePosition(__instance.transform.position);
            __instance.m_placementIndicator.SetVisible(false);
            PlayerAgent patient = __instance.CanWield && owner != null ? Fallen(owner, data) : null;
            bool ready = patient != null;
            if (ready)
            {
                __instance.m_interactPlaceItem.InteractionMessage = $"{data.Put} {patient.PlayerName}";
                owner.FPItemHolder.DontRelax();
            }
            __instance.m_interactPlaceItem.ManualUpdateWithCondition(ready, owner, ready);
            if (ready && !__instance.m_lastCanPlace) __instance.Sound?.Post(AK.EVENTS.DEPLOYER_BEEP_TARGET_ACQUIRED);
            if (!ready && __instance.m_lastCanPlace) __instance.Sound?.Post(AK.EVENTS.DEPLOYER_BEEP_TARGET_LOST);
            __instance.m_lastCanPlace = ready;
        });
        return false;
    }

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.PlaceMine)), HarmonyPrefix, HarmonyPriority(Priority.First)]
    private static bool Fire(MineDeployerFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data is not { Kind: "revive" }) return true;
        Gadgets.Guard("Дефибриллятор", () =>
        {
            PlayerAgent owner = __instance.Owner, patient = Fallen(owner, data);
            if (patient == null) return;
            AgentReplicatedActions.PlayerReviveAction(patient, owner, owner.Position);
            PlayerBackpackManager.LocalBackpack.AmmoStorage.UpdateBulletsInPack(AmmoType.Class, -1);
            if (data.SoundId != 0) __instance.Sound?.Post(data.SoundId);
        });
        return false;
    }

    /// <summary>Упавший напарник, на которого смотрит игрок: ближе заданной дальности и не за стеной.</summary>
    internal static PlayerAgent Fallen(PlayerAgent owner, Gadgets.Data data)
    {
        PlayerAgent best = null;
        float bestAngle = data.Angle;
        Vector3 eye = owner.FPSCamera.Position, look = owner.FPSCamera.Forward;
        foreach (PlayerAgent player in PlayerManager.PlayerAgentsInLevel)
        {
            if (player == null || player.Pointer == owner.Pointer || player.Locomotion.m_currentStateEnum != PlayerLocomotion.PLOC_State.Downed) continue;
            Vector3 body = player.Position + Vector3.up * 0.4f;
            float angle = Vector3.Angle(look, body - eye);
            if (Vector3.Distance(eye, body) > data.Radius + 1 || angle > bestAngle || !Gadgets.Clear(eye, body)) continue; // +1 м: считаем от глаз
            best = player;
            bestAngle = angle;
        }
        return best;
    }
}
