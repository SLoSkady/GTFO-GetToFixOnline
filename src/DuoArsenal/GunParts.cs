using System.Collections.Generic;
using Gear;
using HarmonyLib;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Подвижные части наших моделей, которых нет в родных анимациях: крутятся стволы пулемёта, поворачивается барабан гранатомёта,
/// на арбалете видно болт и натянутую тетиву. Куски названы в рецепте модели (data/models), здесь они только двигаются.
/// </summary>
internal static class GunParts
{
    private const float FullSpin = 1500, SpinUp = 1.2f, SpinDown = 1.6f, DrumSpeed = 420; // градусы в секунду, секунды
    private const float BoltShows = 0.12f, StringPulled = 0.8f; // доли перезарядки: рука достаёт болт, тетива встаёт на замок

    private sealed class Parts
    {
        public Transform Barrels, Drum;
        public Quaternion Start;
        public GameObject Bolt, Pulled, Loose;
        public float Step, Speed, Angle, Target, LastShot = -10, ReloadBegan = -1;
        public int Clip = -1;
    }

    private static readonly Dictionary<int, Parts> Guns = new();

    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.OnGearSpawnComplete)), HarmonyPostfix]
    private static void Mine(BulletWeapon __instance) => Gadgets.Guard("Части оружия", () => Find(__instance, true));

    [HarmonyPatch(typeof(BulletWeaponSynced), nameof(BulletWeaponSynced.OnGearSpawnComplete)), HarmonyPostfix]
    private static void Partner(BulletWeaponSynced __instance) => Gadgets.Guard("Части оружия напарника", () => Find(__instance, false));

    private static void Find(BulletWeapon gun, bool mine)
    {
        if (Gadgets.Of(gun.GearIDRange) is not { } data) return;
        var parts = new Parts();
        foreach (Transform one in gun.GetComponentsInChildren<Transform>(true))
            switch (one.name)
            {
                case "DA_Barrels": parts.Barrels = one; break;
                case "DA_Mag" when data.Kind == "drum": parts.Drum = one; break;
                case "DA_Bolt": parts.Bolt = one.gameObject; break;
                case "DA_StringPulled": parts.Pulled = one.gameObject; break;
                case "DA_StringLoose": parts.Loose = one.gameObject; break;
            }
        if (parts.Loose != null) parts.Loose.SetActive(false);
        if ((parts.Barrels ?? parts.Drum) is { } round)
        {
            parts.Start = round.localRotation;
            parts.Step = data.Count > 0 ? 360f / data.Count : 0;
        }
        else if (!mine || parts.Bolt == null) return; // в руках напарника арбалет всегда заряжен
        Guns[gun.GetInstanceID()] = parts;
    }

    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.Update)), HarmonyPostfix]
    private static void Move(BulletWeapon __instance)
    {
        if (!Guns.TryGetValue(__instance.GetInstanceID(), out Parts parts)) return;
        Gadgets.Guard("Движение частей оружия", () =>
        {
            int clip = __instance.GetCurrentClip();
            if (parts.Barrels != null)
            {
                BulletWeaponArchetype trigger = __instance.m_archeType;
                Spin(parts, trigger != null && (trigger.m_firing || trigger.m_inChargeup));
            }
            if (parts.Drum != null) Turn(parts, clip);
            if (parts.Bolt != null) Load(parts, clip > 0, __instance.IsReloading, __instance.ReloadTime);
            parts.Clip = clip;
        });
    }

    // У напарника игра сообщает только о выстрелах: стволы крутятся, пока они идут
    [HarmonyPatch(typeof(BulletWeaponSynced), nameof(BulletWeaponSynced.Fire)), HarmonyPostfix]
    private static void PartnerShot(BulletWeaponSynced __instance)
    {
        if (!Guns.TryGetValue(__instance.GetInstanceID(), out Parts parts)) return;
        parts.LastShot = Clock.Time;
        parts.Target += parts.Step;
    }

    [HarmonyPatch(typeof(BulletWeaponSynced), nameof(BulletWeaponSynced.Update)), HarmonyPostfix]
    private static void MovePartner(BulletWeaponSynced __instance)
    {
        if (!Guns.TryGetValue(__instance.GetInstanceID(), out Parts parts)) return;
        if (parts.Barrels != null) Spin(parts, Clock.Time - parts.LastShot < 0.25f);
        else if (parts.Drum != null) Turn(parts, parts.Clip);
    }

    [HarmonyPatch(typeof(BulletWeapon), nameof(BulletWeapon.OnDestroy)), HarmonyPrefix]
    private static void Forget(BulletWeapon __instance) => Guns.Remove(__instance.GetInstanceID());

    private static void Spin(Parts parts, bool firing)
    {
        parts.Speed = Mathf.MoveTowards(parts.Speed, firing ? FullSpin : 0, FullSpin / (firing ? SpinUp : SpinDown) * Time.deltaTime);
        if (parts.Speed <= 0) return;
        parts.Angle = (parts.Angle + parts.Speed * Time.deltaTime) % 360;
        parts.Barrels.localRotation = parts.Start * Quaternion.Euler(0, 0, parts.Angle);
    }

    /// <summary>Выстрел: барабан поворачивается на одну камору, и к стволу подходит следующая граната.</summary>
    private static void Turn(Parts parts, int clip)
    {
        if (parts.Clip > clip) parts.Target += parts.Step * (parts.Clip - clip);
        else if (clip > parts.Clip && parts.Clip >= 0) parts.Angle = parts.Target = 0; // новый барабан стоит ровно
        if (parts.Angle == parts.Target) return;
        parts.Angle = Mathf.MoveTowards(parts.Angle, parts.Target, DrumSpeed * Time.deltaTime);
        parts.Drum.localRotation = parts.Start * Quaternion.Euler(0, 0, parts.Angle);
    }

    private static void Load(Parts parts, bool loaded, bool reloading, float time)
    {
        if (!reloading) parts.ReloadBegan = -1;
        else if (parts.ReloadBegan < 0) parts.ReloadBegan = Clock.Time;
        float done = reloading ? (Clock.Time - parts.ReloadBegan) / time : 0;
        Show(parts.Bolt, reloading ? done > BoltShows : loaded);
        bool pulled = reloading ? done > StringPulled : loaded;
        Show(parts.Pulled, pulled);
        Show(parts.Loose, !pulled);
    }

    private static void Show(GameObject part, bool visible)
    {
        if (part != null && part.activeSelf != visible) part.SetActive(visible);
    }
}
