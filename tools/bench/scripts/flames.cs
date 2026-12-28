using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Как выглядит огнемёт 47109: снимки «имя_0…3» через полсекунды. Сначала range.cs. Аргументы: имя=flame, вид=перед|бок, врагов=3, м=6,
/// жизни=3000, прицел=да, стена=2.5 (стрелять в стену с этого расстояния) и любые числа Flames.cs, например Bright=0.2: так огонь подбирают без перезапуска.
/// </summary>
public static class Script
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    private static string Word(string key, string value) => Bench.Args.FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? value;
    private static float Get(string key, float value) => float.Parse(Word(key, value.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);

    public static IEnumerator Run()
    {
        World.God();
        foreach (EnemyAgent old in World.Enemies()) if (Vector3.Distance(old.Position, World.Me.Position) < 30) World.Remove(old);
        Type flames = typeof(DuoArsenal.Models).Assembly.GetType("DuoArsenal.Flames");
        foreach (string arg in Bench.Args)
            if (flames.GetField(arg.Split('=')[0], Any) is { IsLiteral: false } field && field.FieldType == typeof(float)) field.SetValue(null, float.Parse(arg.Split('=')[1], CultureInfo.InvariantCulture));
        if (flames.GetField("_paint", Any).GetValue(null) is Material paint && paint != null)
        {
            float b = (float)flames.GetField("Bright", Any).GetValue(null);
            paint.SetColor("_Color", new Color(b, b, b, 1));
        }
        var range = (Vector3[])Bench.Memory["range"];
        World.Place(range[0], range[1]);
        yield return World.Equip(47109);
        var gun = World.Item.Cast<BulletWeapon>();
        gun.SetCurrentClip(gun.GetMaxClip());
        bool side = Word("вид", "перед") == "бок";
        int count = (int)Get("врагов", 3);
        float d = Get("м", 6), life = Get("жизни", 3000);
        Vector3 right = Vector3.Cross(Vector3.up, range[1]);
        var enemies = new List<EnemyAgent>();
        for (int i = 0; i < count; i++) enemies.Add(World.Spawn(24, World.Floor(range[0] + range[1] * d + right * (i - (count - 1) / 2f) * 1.2f), -range[1]));
        yield return 0.6f;
        foreach (var e in enemies) e.Damage.HealthMax = e.Damage.Health = life;
        Vector3 aim = count > 0 ? World.Limb(enemies[count / 2], "Chest").transform.position : World.Me.FPSCamera.Position + range[1] * 10 + Vector3.up * Get("выше", 0);
        World.Me.FPSCamera.SetLookDirection((aim - World.Me.FPSCamera.Position).normalized);
        if (Get("стена", 0) > 0)
        {
            World.Wall(range[0], out Vector3 wall, out Vector3 normal, out float _);
            World.Place(World.Floor(wall + normal * Get("стена", 0)), -normal);
            yield return 0.4f;
            World.Me.FPSCamera.SetLookDirection(-normal);
        }
        if (Word("прицел", "") != "") { Keys.Hold(InputAction.Aim); yield return 0.8f; }
        yield return 0.2f;
        Keys.Hold(InputAction.Fire);
        float start = Time.time, next = 0.25f, slow = 0;
        int shotNo = 0, most = 0;
        while (Time.time < start + 2.4f)
        {
            if (Time.time > start + 1.4f) Keys.Release(InputAction.Fire);
            if (side)
            {
                World.Me.FPSCamera.enabled = false;
                var eye = World.Me.FPSCamera.m_camera.transform;
                eye.position = range[0] + range[1] * 4 + right * 5 + Vector3.up * 1.6f;
                eye.rotation = Quaternion.LookRotation(range[0] + range[1] * 4 + Vector3.up * 1.2f - eye.position);
            }
            if (Time.time > start + next && shotNo < 4) { Util.Shot($"{Word("имя", "flame")}_{shotNo++}"); next += 0.5f; }
            else slow = Mathf.Max(slow, Time.unscaledDeltaTime);
            if (flames.GetField("_fire", Any).GetValue(null) is ParticleSystem fire && fire != null) most = Mathf.Max(most, fire.particleCount);
            yield return null;
        }
        Keys.ReleaseAll();
        World.Me.FPSCamera.enabled = true;
        int blobs = ((ICollection)flames.GetField("Blobs", Any).GetValue(null)).Count, burns = ((ICollection)flames.GetField("Burns", Any).GetValue(null)).Count;
        Bench.Log($"частиц сразу до {most}, сгустков {blobs}, горят {burns}, живы {enemies.Count(e => e != null && e.Alive)}");
        yield return 3.5f;
        Bench.Log($"через 3,5 с: сгустков {((ICollection)flames.GetField("Blobs", Any).GetValue(null)).Count}, горят {((ICollection)flames.GetField("Burns", Any).GetValue(null)).Count}, эффектов в уровне {Object.FindObjectsOfType<Fx_BurningEffect>().Length}");
        foreach (var e in enemies) if (e != null) World.Remove(e);
    }
}
