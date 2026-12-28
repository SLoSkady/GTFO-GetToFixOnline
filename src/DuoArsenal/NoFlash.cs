using Gear;
using HarmonyLib;

namespace DuoArsenal;

/// <summary>
/// Медвинтовка, арбалет, огнемёт и электропушка стреляют без порохового огня. В игре есть и пустой блок вспышки, но на него GTFO-API каждый раз
/// пишет в лог ошибку, поэтому берём обычную вспышку и убираем её, как только оружие собрано: и у себя, и в руках напарника.
/// </summary>
internal static class NoFlash
{
    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.OnGearSpawnComplete)), HarmonyPostfix]
    private static void Mine(BulletWeapon __instance) => Remove(__instance);

    [HarmonyPatch(typeof(BulletWeaponSynced), nameof(BulletWeaponSynced.OnGearSpawnComplete)), HarmonyPostfix]
    private static void Partner(BulletWeaponSynced __instance) => Remove(__instance);

    private static void Remove(BulletWeapon gun) => Gadgets.Guard("Вспышка выстрела", () =>
    {
        if (gun.m_muzzleFlash == null || Gadgets.Of(gun.GearIDRange) is not { Kind: "noflash" or "bolt" or "arc" or "flame" }) return;
        UnityEngine.Object.Destroy(gun.m_muzzleFlash.gameObject);
        gun.m_muzzleFlash = null;
    });
}
