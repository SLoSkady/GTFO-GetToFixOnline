using Agents;
using HarmonyLib;
using LevelGeneration;
using Player;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Инструмент спасателя против дверей. Игра считает урон двери по виду удара (лёгкий 1,5, с замахом 4) и не смотрит
/// на оружие, поэтому каждый его удар засчитываем несколько раз. Делает это тот, кто бьёт, тем же запросом к хосту,
/// что и обычный удар, так что дверь ломается одинаково у обоих игроков.
/// </summary>
internal static class Breach
{
    private static bool _repeating;

    [HarmonyPatch(typeof(LG_WeakDoor), nameof(LG_WeakDoor.AttemptDamage)), HarmonyPostfix]
    private static void Repeat(LG_WeakDoor __instance, eDoorDamageType type, Vector3 sourcePos, Agent sourceAgent)
    {
        if (_repeating || type is not (eDoorDamageType.MeleeWeaponLight or eDoorDamageType.MeleeWeaponHeavy)) return;
        PlayerAgent me = PlayerManager.GetLocalPlayerAgent();
        if (me == null || sourceAgent == null || sourceAgent.Pointer != me.Pointer) return;
        ItemEquippable tool = me.Inventory.WieldedItem;
        if (tool == null || Gadgets.Of(tool.GearIDRange) is not { Kind: "breach" } data) return;
        _repeating = true;
        Gadgets.Guard("Удар по двери", () =>
        {
            for (int hit = 1; hit < data.Hits && __instance.LastStatus != eDoorStatus.Destroyed; hit++)
                __instance.AttemptDamage(type, sourcePos, sourceAgent);
        });
        _repeating = false;
    }
}
