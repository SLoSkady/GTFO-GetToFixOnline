using System;
using System.Collections;
using System.Linq;
using DuoArsenal.TestBench;
using Gear;
using Player;
using UnityEngine;

/// <summary>
/// Что увидит второй игрок: предмет на полу получает сообщение хоста о заряде и проходит обновление клиента.
/// Аргументы: номера турелей и гаджетов, которые ставятся на пол. Для сравнения годится обычная турель 24.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        var range = (Vector3[])Bench.Memory["range"];
        foreach (string id in Bench.Args)
        {
            foreach (var old in World.Placed()) World.Take(old);
            yield return 0.6f;
            World.Place(range[0], range[1]);
            yield return World.Equip(uint.Parse(id));
            World.Me.FPSCamera.SetLookDirection((range[1] + Vector3.down * 1.6f).normalized);
            yield return 0.3f;
            Keys.Hold(InputAction.Use);
            float until = Time.time + 5;
            while (World.Placed().Count == 0 && Time.time < until) yield return null;
            Keys.Release(InputAction.Use);
            yield return 1.5f;
            if (World.Placed().Count == 0) { Bench.Log(id + ": не поставилось"); continue; }

            var gun = World.Placed()[0].Cast<SentryGunInstance>();
            var sync = gun.m_sync.Cast<SentryGunInstance_Sync>();
            string Screen() => gun.m_screen?.TryCast<SentryGunScreen>()?.m_ammoText?.text ?? "нет";
            string before = $"{gun.m_ammo:0} (экран {Screen()})", steps = "";
            for (int i = 0; i < 3; i++)
            {
                sync.OnTargetingData(new pSentryGunSync_New { ammo = 78f - i * 10, targetDir = gun.transform.forward, scanning = id == "24" });
                try { gun.UpdateClient(); steps += $"{gun.m_ammo:0} "; }
                catch (Exception e) { steps += "ОШИБКА " + string.Join(" <- ", e.Message.Split('\n').Where(l => l.Contains("  at ")).Select(l => l.Trim().Split('(')[0])) + " "; }
                yield return null;
                yield return null;
                steps += $"(экран {Screen()}) ";
            }
            Bench.Log($"{id} {gun.PublicName}: было {before}, пришло 78, 68, 58, стало {steps}");
            World.Take(gun);
            yield return 0.8f;
            Bench.Log($"   после подъёма в инструменте {PlayerBackpackManager.LocalBackpack.AmmoStorage.ClassAmmo.AmmoInPack:0}");
        }
    }
}
