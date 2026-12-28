using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using AIGraph;
using Enemies;
using EWC.CustomWeapon;
using EWC.CustomWeapon.ComponentWrapper;
using EWC.CustomWeapon.Enums;
using GTFO.API;
using Il2CppInterop.Runtime;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace DuoArsenal;

/// <summary>
/// Пламя огнемёта. В файлах игры остались языки огня от вырезанного разработчиками огнемёта (эффект «горящий персонаж» и
/// деталь BurnableSkinnedMesh на каждом враге). Из них рисуем струю от ствола, пока стрелок жмёт спуск, и огонь на телах,
/// которых она коснулась. Это только картинка, каждый игрок рисует её у себя, урон считает EWC.
/// </summary>
internal static class Flames
{
    // Подобрано по снимкам: огонь яркий, но врага сквозь него видно
    private static float Bright = 0.25f, Lamp = 0.24f, PerSecond = 50, Step = 0.7f, Cone = 0.055f, Near = 0.38f, Far = 0.95f, Life = 0.36f;
    private static float Root = 0.4f, RootLife = 0.25f, RootSpeed = 8, Merge = 5, Own = 0.6f;
    private const float Touch = 0.8f, Afterburn = 1.5f;
    private const int MostParticles = 900, MostBurning = 14;

    private sealed class Jet
    {
        public CustomWeaponComponent Gun;
        public Gadgets.Data Data;
        public EffectLight Light;
        public float Start, Until, Debt, NextTouch, NextFlicker;
    }

    /// <summary>Сгусток огня: летит сам и оставляет за собой языки пламени. Aside: насколько ствол в стороне от линии прицела.</summary>
    private struct Blob
    {
        public Vector3 From, Way, Aside, Wall;
        public float Speed, Gone, Left, NextPuff;
        public Color Color;

        public Vector3 At => From + Way * Gone + Aside * (1 - Mathf.SmoothStep(0, 1, Gone / Merge));
    }

    private sealed class Burn
    {
        public EnemyAgent Enemy;
        public Fx_BurningEffect Fire;
        public Color Color;
        public float Until;
        public bool Dead;
    }

    private static readonly Dictionary<IntPtr, Jet> Jets = new();
    private static readonly List<Blob> Blobs = new();
    private static readonly Dictionary<IntPtr, Burn> Burns = new();
    private static readonly List<IntPtr> Over = new();
    private static ParticleSystem _fire;
    private static Fx_BurningEffect _sample;
    private static Material _paint;
    private static float _nextSearch;

    // Поиск огня в памяти занимает 0,1 с. На загрузке уровня этого не видно, а на первом выстреле игра бы дёрнулась
    internal static void Attach() => LevelAPI.OnBuildDone += () => Gadgets.Guard("Заготовка пламени", () => Ready());

    /// <summary>Огнемёт выпустил снаряд: струя живёт до следующего. Нет, если огня в памяти игры не нашлось.</summary>
    internal static bool Feed(CustomWeaponComponent gun, Gadgets.Data data)
    {
        if (!Ready()) return false;
        if (!Jets.TryGetValue(gun.Pointer, out Jet jet)) Jets[gun.Pointer] = jet = new Jet { Gun = gun, Data = data };
        if (Time.time > jet.Until) (jet.Start, jet.Debt) = (Time.time, 1);
        jet.Until = Time.time + 0.24f;
        return true;
    }

    /// <summary>Раз в кадр.</summary>
    internal static void Tick()
    {
        if (_fire == null) return;
        Over.Clear();
        foreach (var (key, jet) in Jets)
        {
            if (jet.Gun == null || jet.Gun.Owner?.MuzzleAlign == null)
            {
                if (jet.Light != null) Object.Destroy(jet.Light.gameObject);
                Over.Add(key);
            }
            else Pour(jet);
        }
        foreach (IntPtr key in Over) Jets.Remove(key);

        for (int i = Blobs.Count - 1; i >= 0; i--)
        {
            Blob blob = Blobs[i];
            blob.Gone += blob.Speed * Time.deltaTime;
            float far = Mathf.Clamp01(blob.Gone / 10);
            if (blob.Gone >= blob.Left)
            {
                for (int n = blob.Wall == Vector3.zero ? 0 : 2; n > 0; n--) // разлетается по стене
                    Puff(blob.At, Vector3.ProjectOnPlane(Random.insideUnitSphere, blob.Wall) * 3.5f + blob.Wall * 0.8f, Mathf.Lerp(0.5f, Far, far), Life * 1.3f, blob.Color);
                Blobs.RemoveAt(i);
                continue;
            }
            if (blob.Gone >= blob.NextPuff)
            {
                blob.NextPuff = blob.Gone + Step * Random.Range(0.7f, 1.3f);
                float fast = Mathf.Min(blob.Speed * Mathf.Lerp(0.5f, 0.15f, far), (blob.Left - blob.Gone) / Life); // язык гаснет у стены, а не за ней
                Puff(blob.At, blob.Way * fast + Random.insideUnitSphere * 0.5f + Vector3.up * far, Mathf.Lerp(Near, Far, Mathf.Sqrt(far)), Life, blob.Color);
            }
            Blobs[i] = blob;
        }

        Over.Clear();
        foreach (var (key, burn) in Burns) if (!Keep(burn)) Over.Add(key);
        foreach (IntPtr key in Over) Burns.Remove(key);
    }

    // ---------------------------------------------------------------- струя

    private static void Pour(Jet jet)
    {
        bool on = Time.time < jet.Until;
        if (jet.Light != null) jet.Light.UpdateVisibility(on);
        if (!on) return;
        IOwnerComp owner = jet.Gun.Owner;
        float speed = jet.Data.Speed, left = jet.Data.Radius;
        Vector3 eye = owner.FirePos, way = owner.FireDir, muzzle = Muzzle(owner), wall = Vector3.zero;
        if (Physics.Raycast(eye, way, out RaycastHit hit, left, LayerManager.MASK_WORLD)) (left, wall) = (hit.distance - 0.15f, hit.normal);
        float ahead = Mathf.Max(Vector3.Dot(muzzle - eye, way), 0), over = ahead + 0.15f - left;
        if (over > 0) (ahead, muzzle) = (ahead - over, muzzle - way * over); // стрелок упёрся стволом в стену
        Vector3 from = eye + way * ahead;
        left -= ahead;

        // На свою струю стрелок смотрит вдоль, языки складываются и закрывают цель: ему рисуем слабее
        Color color = jet.Data.Light, stream = owner.IsType(OwnerType.Local) ? color * Own : color;
        jet.Debt += Time.deltaTime * PerSecond;
        for (; jet.Debt >= 1; jet.Debt--)
        {
            Vector3 aim = (way + Random.insideUnitSphere * Cone).normalized;
            Blobs.Add(new Blob { From = from, Way = aim, Aside = muzzle - from, Gone = Random.value * speed * Time.deltaTime, Speed = speed * Random.Range(0.9f, 1.1f), Left = left, Wall = wall, Color = stream });
            Puff(muzzle, way * Mathf.Min(RootSpeed, left / RootLife) + Random.insideUnitSphere * 0.4f, Root, RootLife, color); // огонь у самого ствола
        }

        if (jet.Light == null) jet.Light = NewLight(color);
        jet.Light.transform.position = from + way * Mathf.Min(left * 0.6f, 3.5f);
        if (Time.time >= jet.NextFlicker)
        {
            jet.NextFlicker = Time.time + 0.05f;
            jet.Light.Intensity = Lamp * Random.Range(0.75f, 1.1f);
        }

        if (Time.time < jet.NextTouch) return;
        jet.NextTouch = Time.time + 0.1f;
        float front = Mathf.Min((Time.time - jet.Start) * speed, left);
        AIG_CourseNode node = owner.CourseNode;
        if (node == null) return;
        var near = new Il2CppSystem.Collections.Generic.List<EnemyAgent>();
        AIG_CourseNode.GetEnemiesInNodes(node, 2, near);
        foreach (EnemyAgent enemy in near)
        {
            if (enemy == null || !enemy.Alive || enemy.AimTarget == null) continue;
            Vector3 there = enemy.AimTarget.position - from;
            float along = Mathf.Clamp(Vector3.Dot(there, way), 0, front);
            if ((there - way * along).magnitude < Touch) Ignite(enemy, jet.Data);
        }
    }

    /// <summary>
    /// Ствол там, где его видит глаз. Оружие в своих руках игра рисует отдельной камерой с узким углом: на экране ствол втрое
    /// дальше от прицела, чем в мире. Огонь рисует камера мира, поэтому точку раздвигаем во столько же раз.
    /// </summary>
    private static Vector3 Muzzle(IOwnerComp owner)
    {
        Vector3 at = owner.MuzzleAlign.position;
        FPSCamera camera = owner.IsType(OwnerType.Local) ? owner.Player?.FPSCamera : null;
        if (camera == null || camera.m_itemCamera == null) return at;
        Transform eye = camera.m_camera.transform;
        Vector3 seen = eye.InverseTransformPoint(at);
        float wider = Mathf.Tan(camera.m_camera.fieldOfView * Mathf.Deg2Rad / 2) / Mathf.Tan(camera.m_itemCamera.fieldOfView * Mathf.Deg2Rad / 2);
        return eye.TransformPoint(new Vector3(seen.x * wider, seen.y * wider, seen.z));
    }

    private static void Puff(Vector3 at, Vector3 speed, float size, float life, Color color)
    {
        var puff = new ParticleSystem.EmitParams { m_PositionSet = true, m_VelocitySet = true, m_StartSizeSet = true, m_StartLifetimeSet = true, m_StartColorSet = true, m_RotationSet = true };
        puff.m_Particle.m_Position = at;
        puff.m_Particle.m_Velocity = speed;
        puff.m_Particle.m_StartSize = Vector3.one * (size * Random.Range(0.8f, 1.25f));
        puff.m_Particle.m_Lifetime = puff.m_Particle.m_StartLifetime = life * Random.Range(0.7f, 1.2f);
        puff.m_Particle.m_StartColor = color * Random.Range(0.7f, 1f);
        puff.m_Particle.m_Rotation = new Vector3(0, 0, Random.Range(0f, 360f));
        _fire.Emit(puff, 1);
    }

    // ---------------------------------------------------------------- горящие тела

    private static void Ignite(EnemyAgent enemy, Gadgets.Data data)
    {
        if (Burns.TryGetValue(enemy.Pointer, out Burn burn))
        {
            burn.Until = Time.time + data.Hold;
            return;
        }
        SkinnedMeshRenderer skin = Burns.Count < MostBurning ? enemy.GetComponentInChildren<BurnableSkinnedMesh>(true)?.m_skinnedMesh : null;
        if (skin == null) return;
        var fire = Object.Instantiate(_sample.gameObject, enemy.transform).GetComponent<Fx_BurningEffect>();
        fire.gameObject.SetActive(true);
        ParticleSystem.ShapeModule shape = fire.m_particleForMesh.shape;
        shape.skinnedMeshRenderer = skin;
        fire.m_particleForMesh.Play();
        foreach (ParticleSystem one in fire.m_allParticlesToPlay) one.Play();
        data.Play(enemy.Sound);
        Burns[enemy.Pointer] = new Burn { Enemy = enemy, Fire = fire, Until = Time.time + data.Hold, Color = data.Light };
    }

    private static bool Keep(Burn burn)
    {
        if (burn.Enemy == null || burn.Fire == null) return false;
        if (!burn.Dead && !burn.Enemy.Alive)
        {
            burn.Dead = true;
            burn.Until = Mathf.Min(burn.Until, Time.time + Afterburn);
            Vector3 middle = burn.Enemy.Position + Vector3.up;
            for (int i = 0; i < 26; i++) // огонь перекидывается на соседей
            {
                Vector3 way = Random.onUnitSphere;
                way.y = Mathf.Abs(way.y) * 0.5f;
                Puff(middle + way * 0.3f, way * Random.Range(3f, 7f), Random.Range(0.5f, 1f), 0.45f, burn.Color);
            }
        }
        if (Time.time < burn.Until) return true;
        foreach (ParticleSystem one in burn.Fire.GetComponentsInChildren<ParticleSystem>(true)) one.Stop();
        Object.Destroy(burn.Fire.gameObject, 1.2f);
        return false;
    }

    // ---------------------------------------------------------------- подготовка

    private delegate void SetMaxParticles(IntPtr module, int value);

    /// <summary>Образцы берём у игры один раз и держим у себя. Если уровень их не загрузил, пробуем снова при выстреле.</summary>
    private static bool Ready()
    {
        if (_fire != null && _sample != null) return true;
        if (Time.time < _nextSearch) return false;
        _nextSearch = Time.time + 10;
        Fx_BurningEffect origin = Resources.FindObjectsOfTypeAll(Il2CppType.Of<Fx_BurningEffect>()).Select(o => o.TryCast<Fx_BurningEffect>()).FirstOrDefault(e => !e.gameObject.scene.IsValid());
        ParticleSystemRenderer sparks = origin?.transform.Find("Embers (1)")?.GetComponent<ParticleSystemRenderer>();
        if (sparks == null) return false;

        var shelf = new GameObject("DuoArsenal_Flames");
        shelf.SetActive(false);
        Object.DontDestroyOnLoad(shelf);
        _sample = Object.Instantiate(origin.gameObject, shelf.transform).GetComponent<Fx_BurningEffect>();
        // Свой шейдер языков пламени яркость не меняет и слепит, поэтому их картинку рисуем шейдером искр
        ParticleSystemRenderer tongues = _sample.m_particleForMesh.GetComponent<ParticleSystemRenderer>();
        Material old = tongues.sharedMaterial;
        _paint = new Material(sparks.sharedMaterial) { name = "DuoArsenal_Flame", mainTexture = old.mainTexture, hideFlags = HideFlags.HideAndDontSave };
        _paint.SetColor("_Color", new Color(Bright, Bright, Bright, 1));
        foreach (ParticleSystemRenderer one in _sample.GetComponentsInChildren<ParticleSystemRenderer>(true))
            if (one.sharedMaterial.name == old.name) one.sharedMaterial = _paint;

        var jet = new GameObject("DuoArsenal_FlameJet");
        jet.SetActive(false);
        Object.DontDestroyOnLoad(jet);
        _fire = Object.Instantiate(_sample.m_particleForMesh.gameObject, jet.transform).GetComponent<ParticleSystem>();
        for (int i = _fire.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(_fire.transform.GetChild(i).gameObject);
        if (_fire.GetComponent<Fx_BurningEffect>() is { } extra) Object.DestroyImmediate(extra);
        _fire.transform.position = Vector3.zero;
        _fire.transform.rotation = Quaternion.identity;
        ParticleSystem.ShapeModule shape = _fire.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        ParticleSystem.EmissionModule emission = _fire.emission;
        emission.enabled = false;
        _fire.GetComponent<ParticleSystemRenderer>().maxParticleSize = 1;
        // Заготовка рассчитана на 20 частиц, а нужный метод из игры вырезан: зовём сам движок
        IntPtr self = _fire.Pointer;
        unsafe { IL2CPP.ResolveICall<SetMaxParticles>("UnityEngine.ParticleSystem/MainModule::set_maxParticles_Injected")((IntPtr)(&self), MostParticles); }
        jet.SetActive(true);
        _fire.Play();
        return true;
    }

    private static EffectLight NewLight(Color color)
    {
        var light = new GameObject("DuoArsenal_FlameLight").AddComponent<EffectLight>();
        Object.DontDestroyOnLoad(light.gameObject);
        light.Setup();
        light.Color = color;
        light.Range = 8;
        return light;
    }
}
