using System;
using System.Collections;
using CellMenu;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>В лобби: открыть список оружия, найти в нём пушку по номеру, выбрать её и снять экран. Аргументы: номера PlayerOfflineGear.</summary>
public static class Script
{
    public static IEnumerator Run()
    {
        var bar = CM_PageLoadout.Current.m_playerLobbyBars[PlayerManager.GetLocalPlayerSlotIndex()];
        foreach (string arg in Bench.Args)
        {
            GearIDRange gear = null;
            if (!GearManager.TryGetGear("OfflineGear_ID_" + arg, out gear)) { Bench.Log(arg + ": нет в игре"); continue; }
            InventorySlot slot = World.SlotOf(gear);
            bar.ShowWeaponSelectionPopup(slot, bar.m_inventorySlotItems[slot].transform);
            yield return 1f;
            CM_InventorySlotItem found = null;
            int count = 0;
            foreach (var content in bar.m_popupScrollWindow.ContentItems)
            {
                var item = content.transform.GetComponent<CM_InventorySlotItem>();
                if (item == null) continue;
                count++;
                if (item.m_gearID != null && item.m_gearID.m_checksum == gear.m_checksum) found = item;
            }
            Bench.Log($"{arg}: слот {slot}, в списке {count}, наша {(found == null ? "НЕ НАЙДЕНА" : "есть")}");
            if (found == null) continue;
            bar.OnWeaponSlotItemSelected(found);
            yield return 1f;
            Bench.Log($"  класс '{found.GearArchetypeName}', название '{found.GearPublicName}', описание '{found.GearDescription}'");
            Util.Shot("lobby_" + arg);
            yield return 0.4f;
        }
    }
}
