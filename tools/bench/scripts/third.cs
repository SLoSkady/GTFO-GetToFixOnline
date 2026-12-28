using System;
using System.Collections;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>Вид от третьего лица: бот получает пушку в руки, камера смотрит на него сбоку.  Аргументы: номера снаряжения.</summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        yield return World.NeedBot();
        PlayerAgent bot = World.Bot();
        foreach (PlayerAgent each in PlayerManager.PlayerAgentsInLevel) // пусть стоят на месте и не заслоняют камеру
            if (each != null && each.Owner.IsBot) each.GetComponent<PlayerAIBot>()?.SetEnabled(false);
        yield return World.Wield(InventorySlot.GearMelee);
        if (!World.Me.Inventory.FlashlightEnabled) Keys.Tap(InputAction.Flashlight);
        foreach (string arg in Bench.Args)
        {
            GearManager.TryGetGear("OfflineGear_ID_" + arg, out GearIDRange gear);
            InventorySlot slot = World.SlotOf(gear);
            PlayerBackpackManager.EquipBotGear(bot.Owner, gear);
            float until = Time.realtimeSinceStartup + 8;
            while (Time.realtimeSinceStartup < until)
            {
                if (PlayerBackpackManager.TryGetItem(bot.Owner, slot, out BackpackItem item) && item.Instance != null && item.GearIDRange != null && item.GearIDRange.m_checksum == gear.m_checksum
                    && item.Instance.Cast<ItemEquippable>().m_gearSpawnComplete) break;
                yield return 0.1f;
            }
            bot.Sync.WantsToWieldSlot(slot, false);
            yield return 1.2f;
            // Встаём сбоку от бота там, где свободно и нет стены за камерой
            Vector3 chest = bot.Position + Vector3.up * 1.3f, right = bot.transform.right;
            if (Physics.Raycast(chest, right, 2.2f, LayerManager.MASK_WORLD)) right = -right;
            World.Place(World.Floor(bot.Position + right * 1.6f), -right);
            yield return 0.3f;
            World.Me.FPSCamera.SetLookDirection((bot.Position + Vector3.up * 1.3f - World.Me.FPSCamera.Position).normalized);
            yield return 0.1f;
            Bench.Log($"{arg}: бот держит {bot.Inventory.WieldedSlot} '{bot.Inventory.WieldedItem?.PublicName}'");
            Util.Shot(arg + "_third");
            yield return 0.4f;
        }
        foreach (PlayerAgent each in PlayerManager.PlayerAgentsInLevel) // без разума бот потом не падает и ломает другие проверки
            if (each != null && each.Owner.IsBot) each.GetComponent<PlayerAIBot>()?.SetEnabled(true);
    }
}
