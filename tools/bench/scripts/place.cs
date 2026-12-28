using System;
using System.Collections;
using System.Linq;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Гаджеты, которые ставятся на пол: берём в руки, ставим удержанием кнопки «Использовать», снимаем со стороны, печатаем заряд до и после.
/// Сначала нужен range.cs. Аргументы: номера гаджетов; слово tree добавляет список деталей установленного предмета.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        var range = (Vector3[])Bench.Memory["range"];
        bool tree = Bench.Args.Contains("tree");
        foreach (string arg in Bench.Args.Where(a => a != "tree"))
        {
            World.Place(range[0], range[1]);
            foreach (var old in World.Placed()) World.Take(old);
            yield return 0.5f;
            yield return World.Equip(uint.Parse(arg));
            var tool = World.Item;
            var ammo = PlayerBackpackManager.LocalBackpack.AmmoStorage.ClassAmmo;
            Bench.Log($"## {arg} '{tool.PublicName}' / '{tool.ArchetypeName}' {tool.GetIl2CppType().Name}, заряд {ammo.AmmoInPack:0.0} из {ammo.AmmoMaxCap:0}, цена {ammo.CostOfBullet:0.000}, штук {ammo.BulletsInPack}");
            Util.Shot(arg + "_hand");
            yield return 0.3f;
            float before = ammo.AmmoInPack;
            World.Me.FPSCamera.SetLookDirection((range[1] + Vector3.down * 1.6f).normalized);
            yield return 0.3f;
            float start = Time.time;
            Keys.Hold(InputAction.Use);
            while (World.Placed().Count == 0 && Time.time - start < 5) yield return null;
            Keys.Release(InputAction.Use);
            var placed = World.Placed();
            if (placed.Count == 0) { Bench.Log("  не поставилось за 5 секунд"); continue; }
            Bench.Log($"  поставлено за {Time.time - start:0.00} с, заряд {before:0.0} -> {ammo.AmmoInPack:0.0}");
            yield return 3.5f;
            var item = placed[0];
            Vector3 at = item.transform.position;
            Bench.Log($"  {item.GetIl2CppType().Name} на {Vector3.Distance(at, World.Me.Position):0.0} м" + (item.TryCast<SentryGunInstance>() is { } s ? $", внутри заряд {s.Ammo:0.0} из {s.AmmoMaxCap:0}, цена выстрела {s.CostOfBullet:0.00}" : ""));
            World.Place(World.Floor(at + Vector3.Cross(range[1], Vector3.up) * 0.9f - range[1] * 0.9f), range[1]);
            yield return World.Wield(InventorySlot.GearMelee);
            World.Me.FPSCamera.SetLookDirection((at + Vector3.up * 0.35f - World.Me.FPSCamera.Position).normalized);
            yield return 0.3f;
            Util.Shot(arg + "_placed");
            yield return 0.3f;
            if (tree) Tree(item.transform, 0);
        }
    }

    private static void Tree(Transform t, int depth)
    {
        if (depth > 7) return;
        string parts = string.Join(",", t.GetComponents<Component>().Where(c => c != null).Select(c => c.GetIl2CppType().Name).Where(n => n != "Transform"));
        Bench.Log(new string(' ', depth * 2 + 2) + t.name + (t.gameObject.activeSelf ? "" : " (выкл)") + (parts.Length > 0 ? " [" + parts + "]" : ""));
        for (int i = 0; i < t.childCount; i++) Tree(t.GetChild(i), depth + 1);
    }
}
