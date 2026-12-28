using System;
using System.Collections;
using Agents;
using DuoArsenal.TestBench;
using HarmonyLib;
using Player;
using UnityEngine;

/// <summary>
/// Помощь при ручной проверке, её вызывает меню tools/dev.cmd. Аргументы:
/// ammo (бесконечный запас, повторный вызов выключает), god (не получать урон, повторный вызов выключает),
/// give НОМЕР (выдать предмет), enemies НОМЕР СКОЛЬКО wave|sleep (враги в восьми метрах перед собой), clear (убрать врагов рядом).
/// </summary>
public static class Script
{
    private const string AmmoId = "duoarsenal.bench.ammo", GodId = "duoarsenal.bench.god";

    public static IEnumerator Run()
    {
        if (GameStateManager.CurrentStateName != eGameStateName.InLevel) { Bench.Log("Это работает только на уровне."); yield break; }
        switch (Bench.Args[0])
        {
            case "ammo":
                if (Bench.Memory.Remove("ammo")) { new Harmony(AmmoId).UnpatchSelf(); Bench.Log("Бесконечный запас выключен."); break; }
                Bench.Memory["ammo"] = true;
                var refill = new HarmonyMethod(typeof(Script), nameof(Refill));
                var harmony = new Harmony(AmmoId);
                harmony.Patch(AccessTools.Method(typeof(PlayerAmmoStorage), nameof(PlayerAmmoStorage.GetClipBulletsFromPack)), postfix: refill);
                harmony.Patch(AccessTools.Method(typeof(PlayerAmmoStorage), nameof(PlayerAmmoStorage.UpdateBulletsInPack)), postfix: refill);
                World.FullAmmo();
                Bench.Log("Бесконечный запас включён: магазин по-прежнему надо перезаряжать.");
                break;
            case "god":
                if (Bench.Memory.Remove("blocked")) { new Harmony(GodId).UnpatchSelf(); Bench.Log("Урон снова проходит."); break; }
                World.God();
                Bench.Log("Урон по тебе выключен.");
                break;
            case "give":
                yield return World.Equip(uint.Parse(Bench.Args[1]));
                PlayerBackpackManager.LocalBackpack.AmmoStorage.FillAllClips();
                Bench.Log("В руках: " + World.Item.PublicName);
                break;
            case "enemies":
                Enemies(uint.Parse(Bench.Args[1]), int.Parse(Bench.Args[2]), Bench.Args[3] == "wave" ? AgentMode.Agressive : AgentMode.Hibernate);
                break;
            case "clear":
                int removed = 0;
                foreach (var enemy in World.Enemies())
                    if (Vector3.Distance(enemy.Position, World.Me.Position) < 40) { World.Remove(enemy); removed++; }
                Bench.Log($"Убрано врагов: {removed}.");
                break;
            default:
                Bench.Log("Неизвестная команда " + Bench.Args[0]);
                break;
        }
    }

    private static void Enemies(uint id, int count, AgentMode mode)
    {
        Vector3 look = World.Me.FPSCamera.Forward;
        look.y = 0;
        look.Normalize();
        Vector3 side = Vector3.Cross(Vector3.up, look), chest = World.Me.Position + Vector3.up;
        float free = Physics.SphereCast(chest, 0.4f, look, out RaycastHit wall, 8.5f, LayerManager.MASK_WORLD) ? wall.distance - 0.5f : 8;
        if (free < 3) { Bench.Log("Впереди стена: повернись туда, где свободно хотя бы три метра."); return; }
        for (int i = 0; i < count; i++)
        {
            Vector3 at = World.Floor(World.Me.Position + look * (free - i / 3 * 1.2f) + side * (i % 3 - 1) * 1.3f);
            World.Spawn(id, at, -look, mode);
        }
        Bench.Log($"Врагов поставлено: {count}, до них {free:0} м.");
    }

    private static void Refill(PlayerAmmoStorage __instance)
    {
        if (__instance.Pointer != PlayerBackpackManager.LocalBackpack.AmmoStorage.Pointer) return;
        foreach (var slot in new[] { __instance.StandardAmmo, __instance.SpecialAmmo, __instance.ClassAmmo }) slot.AmmoInPack = slot.AmmoMaxCap;
    }
}
