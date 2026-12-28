using System.Collections.Generic;
using EWC.API;
using EWC.CustomWeapon;
using EWC.CustomWeapon.Properties.Traits.CustomProjectile.Components;
using EWC.Utils;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Как выглядят наши выстрелы. Снаряды EWC это светящиеся шарики врагов: на болт и гранату надеваем куски своих моделей.
/// У электропушки между точками попадания рисуем молнию. Работает одинаково у обоих игроков: EWC сообщает о снаряде каждому.
/// </summary>
internal static class Shots
{
    private const string Holder = "DA_Shot";
    private const float ArcTime = 0.2f, ArcStep = 0.35f, ArcSpread = 0.11f, ArcLight = 0.3f;

    private sealed class Arc
    {
        public LineRenderer Core, Glow;
        public EffectLight Light;
        public Vector3 From, To;
        public float Born = -1, NextShape;
    }

    private static readonly List<Arc> Arcs = new();
    private static Material _line;

    internal static void Attach()
    {
        ProjectileAPI.OnProjectileSpawned += shot => Gadgets.Guard("Вид снаряда", () => Dress(shot));
        FireShotAPI.OnShotFired += (hit, from, to, gun) => Gadgets.Guard("Молния", () => Strike(from, to, gun));
    }

    // ---------------------------------------------------------------- снаряды

    // Снаряды берутся из общего запаса и достаются разным пушкам, поэтому наряд надо и снимать
    private static void Dress(EWCProjectileComponentBase shot)
    {
        Transform body = shot.transform, worn = body.Find(Holder);
        CustomWeaponComponent gun = shot.Settings.CWC;
        Gadgets.Data data = gun == null ? null : Gadgets.Of(gun.Weapon.Component.GearIDRange);
        string wanted = data?.Shot ?? "";
        bool flame = data?.Kind == "flame" && Flames.Feed(gun, data); // без огня пусть будут видны сами снаряды
        if (worn != null && worn.GetChild(0).name != wanted)
        {
            Object.DestroyImmediate(worn.gameObject);
            worn = null;
        }
        if (worn == null && wanted != "" && Models.Piece(wanted) is { } sample)
        {
            worn = new GameObject(Holder).transform;
            worn.SetParent(body, false);
            GameObject copy = Copy(sample, worn);
            copy.name = wanted;
            if (!wanted.EndsWith("/Bolt")) Center(copy); // болт приставлен к снаряду остриём, остальное серединой
        }
        // Родной снаряд это комок огня со следом. Под нашей моделью остаётся только след, у огнемёта ничего: струю рисует Flames.
        // Не трогаем enabled: им управляет сама игра
        foreach (Renderer own in body.GetComponentsInChildren<Renderer>(true))
            if (worn == null || !own.transform.IsChildOf(worn)) own.forceRenderingOff = flame || worn != null && own.TryCast<TrailRenderer>() == null;
        if (worn != null) worn.localScale = Vector3.one / Mathf.Max(shot.Settings.ModelScale, 0.01f);
    }

    /// <summary>Копия куска модели, которую можно показать в мире: без сдвига, остриём по Z.</summary>
    internal static GameObject Copy(GameObject sample, Transform parent)
    {
        GameObject copy = Object.Instantiate(sample, parent, false);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        copy.transform.localScale = Vector3.one;
        foreach (Transform one in copy.GetComponentsInChildren<Transform>(true)) one.gameObject.layer = 0;
        copy.SetActive(true);
        return copy;
    }

    private static void Center(GameObject piece)
    {
        MeshFilter shape = piece.GetComponentInChildren<MeshFilter>(true);
        if (shape != null) piece.transform.localPosition = -shape.sharedMesh.bounds.center;
    }

    // ---------------------------------------------------------------- молнии

    private static void Strike(Vector3 from, Vector3 to, CustomWeaponComponent gun)
    {
        if (gun == null || Gadgets.Of(gun.Weapon.Component.GearIDRange) is not { Kind: "arc" } data) return;
        // Первый отрезок игра считает от глаз, а видно его должно быть от ствола
        if ((from - gun.Owner.FirePos).sqrMagnitude < 0.3f && gun.Owner.MuzzleAlign != null) from = gun.Owner.MuzzleAlign.position;
        if ((to - from).magnitude > 40) to = from + (to - from).normalized * 40;
        Arc arc = Arcs.Find(a => a.Born < 0);
        if (arc == null) Arcs.Add(arc = NewArc(data.Light));
        arc.From = from;
        arc.To = to;
        arc.Born = Time.time;
        arc.NextShape = 0;
        arc.Light.transform.position = to;
        arc.Light.UpdateVisibility(true);
        arc.Core.enabled = arc.Glow.enabled = true;
    }

    private static Arc NewArc(Color color)
    {
        var holder = new GameObject("DuoArsenal_Arc");
        Object.DontDestroyOnLoad(holder);
        if (_line == null) _line = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color")) { hideFlags = HideFlags.HideAndDontSave };
        LineRenderer Line(string name, float width, Color tint)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(holder.transform, false);
            line.sharedMaterial = _line;
            line.startWidth = line.endWidth = width;
            line.startColor = line.endColor = tint;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }
        var arc = new Arc { Core = Line("core", 0.022f, Color.Lerp(color, Color.white, 0.75f)), Glow = Line("glow", 0.06f, new Color(color.r, color.g, color.b, 0.35f)) };
        var lamp = new GameObject("light");
        lamp.transform.SetParent(holder.transform, false);
        arc.Light = lamp.AddComponent<EffectLight>();
        arc.Light.Setup();
        arc.Light.Color = color;
        arc.Light.Range = 4;
        return arc;
    }

    /// <summary>Раз в кадр: молния дрожит и гаснет.</summary>
    internal static void Tick()
    {
        foreach (Arc arc in Arcs)
        {
            if (arc.Born < 0) continue;
            float age = (Time.time - arc.Born) / ArcTime;
            if (age >= 1 || arc.Core == null)
            {
                arc.Born = -1;
                if (arc.Core == null) continue;
                arc.Core.enabled = arc.Glow.enabled = false;
                arc.Light.UpdateVisibility(false);
                continue;
            }
            arc.Light.Intensity = ArcLight * (1 - age);
            if (Time.time < arc.NextShape) continue;
            arc.NextShape = Time.time + 0.03f;
            int points = Mathf.Clamp((int)(Vector3.Distance(arc.From, arc.To) / ArcStep), 2, 60) + 1;
            arc.Core.positionCount = arc.Glow.positionCount = points;
            for (int i = 0; i < points; i++)
            {
                Vector3 at = Vector3.Lerp(arc.From, arc.To, i / (points - 1f));
                if (i > 0 && i < points - 1) at += Random.insideUnitSphere * ArcSpread;
                arc.Core.SetPosition(i, at);
                arc.Glow.SetPosition(i, at);
            }
        }
        Arcs.RemoveAll(a => a.Core == null);
    }
}
