using System;
using System.Collections;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Снимки пушки от первого лица: в руках, в прицеле, середина перезарядки. Плюс цифры, которые игра взяла из наших блоков.
/// Аргументы: номера PlayerOfflineGear.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        if (Bench.Memory.TryGetValue("range", out object known)) World.Place(((Vector3[])known)[0], ((Vector3[])known)[1]); // там светло
        foreach (string arg in Bench.Args)
        {
            yield return World.Equip(World.Gear(arg));
            var me = World.Me;
            ItemEquippable item = World.Item;
            if (item == null) { Bench.Log(arg + ": в руках ничего нет"); continue; }
            var a = item.ArchetypeData;
            Bench.Log($"## {arg} '{item.PublicName}' / '{item.ArchetypeName}', магазин {item.GetCurrentClip()}/{item.GetMaxClip()}"
                + (a == null ? "" : $", урон {a.Damage}, блок {a.persistentID}, режим {a.FireMode}, перезарядка {item.ReloadTime}"));
            Util.Shot(arg.Replace(":", "_").Replace(",", "_") + "_hip");
            yield return 0.4f;
            Keys.Hold(InputAction.Aim);
            yield return 1.2f;
            Bench.Log($"  прицел: включён {me.FPItemHolder.ItemAimTrigger}, поле зрения {me.FPSCamera.m_camera.fieldOfView:0.0}, центр прицела на экране {Where(item.SightLookAlign, me)}");
            Util.Shot(arg.Replace(":", "_").Replace(",", "_") + "_aim");
            yield return 0.4f;
            Keys.Release(InputAction.Aim);
            yield return 0.5f;
            var gun = item.TryCast<BulletWeapon>();
            if (gun == null) continue;
            gun.SetCurrentClip(0);
            Keys.Tap(InputAction.Reload);
            float start = Time.realtimeSinceStartup;
            yield return gun.ReloadTime * 0.45f;
            Util.Shot(arg.Replace(":", "_").Replace(",", "_") + "_reload");
            while (gun.GetCurrentClip() == 0 && Time.realtimeSinceStartup - start < gun.ReloadTime + 3) yield return null;
            Bench.Log($"  перезарядка: {Time.realtimeSinceStartup - start:0.00} с, магазин {gun.GetCurrentClip()}/{gun.GetMaxClip()}");
            yield return 0.3f;
        }
        Keys.ReleaseAll();
    }

    // Где на экране оказывается точка прицеливания: у выровненного прицела это центр (0.50, 0.50)
    private static string Where(Transform point, PlayerAgent me)
    {
        if (point == null) return "нет точки";
        Vector3 at = me.FPItemHolder.m_ItemLayerCamera.WorldToViewportPoint(point.position + point.forward * 0.3f);
        return $"({at.x:0.000}, {at.y:0.000})";
    }
}
