using Gear;
using HarmonyLib;
using Player;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Отдача четырёхстволки: выстрел почти под ноги подбрасывает стрелка выше обычного прыжка. Назад толкает EWC (Push), но вверх он
/// подбрасывал бы и от выстрела по приседшему врагу, а в воздухе GTFO стрелять не даёт. Поэтому подъём считаем сами и только при взгляде вниз.
/// </summary>
internal static class Recoil
{
    private const float Steep = 0.7f; // синус угла: примерно 45 градусов вниз

    [HarmonyPatch(typeof(Shotgun), nameof(Shotgun.Fire)), HarmonyPostfix]
    private static void Lift(Shotgun __instance)
    {
        if (Gadgets.Of(__instance.GearIDRange) is not { Kind: "recoil" } data) return;
        Gadgets.Guard("Отдача", () =>
        {
            PlayerAgent me = __instance.Owner;
            float down = -me.FPSCamera.Forward.y;
            if (down < Steep || me.Locomotion.m_currentStateEnum is PlayerLocomotion.PLOC_State.Jump or PlayerLocomotion.PLOC_State.Fall) return;
            me.Locomotion.ChangeState(PlayerLocomotion.PLOC_State.Jump, true);
            me.Locomotion.VerticalVelocity = Vector3.up * data.Speed * down;
        });
    }
}
