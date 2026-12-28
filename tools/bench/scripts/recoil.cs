using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DuoArsenal.TestBench;
using Gear;
using UnityEngine;

/// <summary>
/// Насколько отдача уводит ствол: одно нажатие (очередь) и полсекунды автоматического огня в прицеле, без возврата мышью.
/// Сначала нужен range.cs. Аргументы: номера пушек. Среднее по трём попыткам, в градусах от первой пули.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        var range = (Vector3[])Bench.Memory["range"];
        foreach (string arg in Bench.Args)
        {
            World.Place(range[0], range[1]);
            yield return World.Equip(uint.Parse(arg));
            var gun = World.Item.Cast<BulletWeapon>();
            var a = gun.ArchetypeData;
            bool auto = a.FireMode == eWeaponFireMode.Auto;
            Keys.Hold(InputAction.Aim);
            yield return 0.8f;
            var tries = new List<float[]>();
            for (int round = 0; round < 3; round++)
            {
                gun.SetCurrentClip(gun.GetMaxClip());
                World.Me.FPSCamera.SetLookDirection(range[1]);
                yield return 0.7f;
                var rays = new List<Vector3>();
                int clip = gun.GetCurrentClip();
                Vector3 last = World.Me.FPSCamera.CameraRayDir;
                Keys.Hold(InputAction.Fire);
                float stop = Time.time + a.SpecialChargetupTime + (auto ? 0.6f : 0.45f);
                while (Time.time < stop)
                {
                    yield return null;
                    if (gun.GetCurrentClip() < clip) { rays.Add(last); clip = gun.GetCurrentClip(); }
                    last = World.Me.FPSCamera.CameraRayDir;
                    if (!auto && rays.Count > 0) Keys.Release(InputAction.Fire);
                }
                Keys.Release(InputAction.Fire);
                tries.Add(rays.Select(r => Vector3.Angle(rays[0], r)).ToArray());
            }
            Keys.Release(InputAction.Aim);
            int shots = tries.Min(t => t.Length);
            var mean = Enumerable.Range(0, shots).Select(i => tries.Average(t => t[i])).ToArray();
            Bench.Log($"{arg} {gun.PublicName}: разброс в прицеле {a.AimSpread}, увод по пулям {string.Join(" ", mean.Select(m => m.ToString("0.00")))} град.; на 12 м последняя уходит на {12 * Mathf.Tan(mean[^1] * Mathf.Deg2Rad) * 100:0} см");
        }
        Keys.ReleaseAll();
    }
}
