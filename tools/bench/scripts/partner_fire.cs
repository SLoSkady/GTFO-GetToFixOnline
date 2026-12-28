using System;
using System.Collections;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Как у меня выглядит стрельба напарника: бот держит пушку, а мы вызываем то, что делает игра, получив от напарника «я выстрелил».
/// Ошибки смотреть в логе между строками «##». Аргументы: номера снаряжения, можно с заменой деталей (47113:MuzzleFlash=0).
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        yield return World.NeedBot();
        PlayerAgent bot = World.Bot();
        foreach (PlayerAgent each in PlayerManager.PlayerAgentsInLevel)
            if (each != null && each.Owner.IsBot) each.GetComponent<PlayerAIBot>()?.SetEnabled(false);
        foreach (string arg in Bench.Args)
        {
            Bench.Log("## " + arg);
            GearIDRange gear = World.Gear(arg);
            InventorySlot slot = World.SlotOf(gear);
            PlayerBackpackManager.EquipBotGear(bot.Owner, gear);
            BulletWeaponSynced gun = null;
            float until = Time.realtimeSinceStartup + 8;
            while (gun == null && Time.realtimeSinceStartup < until)
            {
                if (PlayerBackpackManager.TryGetItem(bot.Owner, slot, out BackpackItem item) && item.Instance != null && item.GearIDRange != null && item.GearIDRange.m_checksum == gear.m_checksum
                    && item.Instance.Cast<ItemEquippable>().m_gearSpawnComplete) gun = item.Instance.TryCast<BulletWeaponSynced>();
                yield return 0.1f;
            }
            if (gun == null) { Bench.Log("  пушка у бота не появилась"); continue; }
            bot.Sync.WantsToWieldSlot(slot, false);
            yield return 1.2f;
            for (int i = 0; i < 3; i++)
            {
                try { gun.OnSyncFire(1); }
                catch (Exception e) { Bench.Log("  ОШИБКА " + e.Message.Split('\n')[0]); }
                yield return 0.3f;
            }
            Bench.Log($"  {gun.PublicName}: напарник выстрелил 3 раза, в руках {bot.Inventory.WieldedItem?.PublicName}, вспышка {(gun.m_muzzleFlash != null)}");
        }
        World.NoBots();
    }
}
