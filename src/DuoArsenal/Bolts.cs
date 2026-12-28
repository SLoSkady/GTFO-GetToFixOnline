using System.Collections.Generic;
using Agents;
using Enemies;
using EWC.API;
using EWC.CustomWeapon.Properties.Traits.CustomProjectile.Components;
using EWC.Utils;
using Gear;
using GTFO.API;
using HarmonyLib;
using Player;
using SNetwork;
using UnityEngine;
using UnityEngine.AI;

namespace DuoArsenal;

/// <summary>
/// Болты арбалета. Их всегда ровно пять, и каждый где-то есть: в арбалете, в колчане, в полёте или там, куда попал. Сумка с патронами
/// новых не даёт. Болт остаётся торчать в стене или во враге, из убитого врага выпадает, хозяин поднимает его, когда подходит.
/// Если к болту не подойти (потолок, пропасть), он падает в ближайшее место, куда подойти можно: потерять болт нельзя.
/// Решает всё машина хозяина. Напарнику уходят короткие сообщения «болт теперь здесь», чтобы он видел то же самое.
/// </summary>
internal static class Bolts
{
    private const string Event = "DuoArsenal_Bolt";
    private const int AnyArea = -1; // все области сетки путей
    private const float Length = 0.6f, InWall = 0.08f, InBody = 0.17f; // метры: сам болт и насколько он входит в стену и в тело
    private const float ArmLength = 2.1f; // выше этого торчащий в стене болт с пола не достать
    private const float Settle = 0.5f; // секунды: чуть-чуть болт видно, даже если стрелять в упор
    private const float LongestFlight = 10;
    private static readonly float[] Search = { 0.7f, 2, 4, 8, 15 }; // метры: где искать пол, до которого можно дойти

    private enum Where : byte { Gone, Wall, Floor, Body }

    /// <summary>Сообщение о болте. Остриё и направление: в мире, а у болта во враге относительно его части тела.</summary>
    private struct News
    {
        public byte Number, Place, Limb;
        public pEnemyAgent Enemy;
        public Vector3 Tip, Way;
    }

    private sealed class Bolt
    {
        public News News;
        public float Since;
        public GameObject Look;
        public Dam_EnemyDamageLimb Limb; // во враге: часть тела, а ниже место в мире, где болт был в последний раз
        public Vector3 Seen, SeenWay;
        public Vector3 FallFrom; // падение: только вид
        public Quaternion FallTurn;
        public float FallTime;
        public Transform Wall; // дальше только у хозяина: во что воткнулся (дверь может уехать) и метка на экране
        public Vector3 OnWall, WallTip;
        public eDimensionIndex Dimension;
        public NavMarker Marker;
        public bool Marked;
    }

    private static readonly Dictionary<(ulong Owner, byte Number), Bolt> All = new();
    private static readonly Dictionary<ushort, float> Flying = new(); // наши болты в полёте: номер снаряда и время выстрела
    private static NavMeshPath _path;

    internal static void Attach(Harmony harmony)
    {
        harmony.PatchAll(typeof(Bolts));
        ProjectileAPI.OnProjectileSpawned += shot => Gadgets.Guard("Выстрел болтом", () => { if (IsMine(shot)) Flying[shot.SyncID] = Clock.Time; });
        ProjectileAPI.OnProjectilePostHit += (shot, target) => Gadgets.Guard("Попадание болта", () => Land(shot, target));
        ProjectileAPI.OnProjectileDestroyed += shot => Gadgets.Guard("Болт без цели", () => Miss(shot));
        NetworkAPI.RegisterEvent<News>(Event, (owner, news) => Gadgets.Guard("Болт напарника", () => Show(owner, news)));
        LevelAPI.OnLevelCleanup += Clear;
    }

    // ---------------------------------------------------------------- колчан

    /// <summary>Арбалет в спецслоте своего игрока.</summary>
    private static BulletWeapon Crossbow(out Gadgets.Data data)
    {
        data = null;
        PlayerBackpack backpack = PlayerBackpackManager.LocalBackpack;
        if (backpack == null || !backpack.TryGetBackpackItem(InventorySlot.GearSpecial, out BackpackItem item) || item?.Instance == null) return null;
        data = Gadgets.Of(item.GearIDRange);
        return data is { Kind: "bolt" } ? item.Instance.TryCast<BulletWeapon>() : null;
    }

    private static bool IsMine(EWCProjectileComponentBase shot)
        => shot.IsManaged && Crossbow(out _) is { } gun && shot.Settings.CWC != null && shot.Settings.CWC.Weapon.Component.Pointer == gun.Pointer;

    // Сумка с патронами и наш ящик спрашивают, нужны ли игроку патроны. Хозяину арбалета нужны только обычные
    [HarmonyPatch(typeof(PlayerBackpackManager), nameof(PlayerBackpackManager.NeedWeaponAmmo)), HarmonyPostfix]
    private static void OnlyStandard(SNet_Player __0, ref bool __result)
    {
        if (!__result || !PlayerBackpackManager.TryGetBackpack(__0, out PlayerBackpack backpack)) return;
        if (!backpack.TryGetBackpackItem(InventorySlot.GearSpecial, out BackpackItem item) || Gadgets.Of(item?.GearIDRange) is not { Kind: "bolt" }) return;
        __result = !backpack.AmmoStorage.StandardAmmo.IsFull;
    }

    /// <summary>Раз в кадр на каждой машине.</summary>
    internal static void Tick(PlayerAgent me)
    {
        foreach (Bolt bolt in All.Values) Move(bolt);
        if (GameStateManager.CurrentStateName != eGameStateName.InLevel) return;
        BulletWeapon gun = Crossbow(out Gadgets.Data data);
        bool held = gun != null && me.Inventory.WieldedItem is { } item && item.Pointer == gun.Pointer;
        int outside = 0;
        if (All.Count > 0)
            foreach (var ((owner, number), bolt) in new List<KeyValuePair<(ulong, byte), Bolt>>(All))
            {
                if (owner != me.Owner.Lookup) continue;
                bool lost = gun == null || bolt.Dimension != me.DimensionIndex; // сменили оружие или ушли в другое измерение
                if (lost || bolt.Limb == null && InReach(me, bolt, data))
                {
                    if (!lost) data.Play(me.Sound);
                    Tell(me, new News { Number = number, Place = (byte)Where.Gone });
                    continue;
                }
                outside++;
                if (Loosened(bolt)) Fall(me, number, bolt);
                Mark(bolt, held, data);
            }
        foreach (var (id, since) in new List<KeyValuePair<ushort, float>>(Flying)) if (Clock.Time > since + LongestFlight) Flying.Remove(id);
        if (gun == null) return;
        // Закон пяти: в колчане столько, сколько не хватает до пяти. Так не страшны ни сумки, ни начало уровня, ни загрузка чекпоинта
        PlayerAmmoStorage storage = PlayerBackpackManager.LocalBackpack.AmmoStorage;
        int left = Mathf.Max(0, data.Count - gun.GetCurrentClip() - outside - Flying.Count), have = storage.GetBulletsInPack(AmmoType.Special);
        if (left != have) storage.UpdateBulletsInPack(AmmoType.Special, left - have);
    }

    private static bool InReach(PlayerAgent me, Bolt bolt, Gadgets.Data data)
    {
        if (Clock.Time < bolt.Since + Mathf.Max(Settle, bolt.FallTime)) return false;
        Vector3 tail = bolt.News.Tip - bolt.News.Way * Length, way = tail - me.Position;
        if (way.y is < -1 or > 2.6f) return false;
        way.y = 0;
        return way.magnitude < data.Radius && (way.magnitude < data.Radius / 2 || Gadgets.Clear(me.EyePosition, tail));
    }

    // ---------------------------------------------------------------- куда попал

    private static void Land(EWCProjectileComponentBase shot, IDamageable target)
    {
        if (!Flying.Remove(shot.SyncID)) return;
        PlayerAgent me = PlayerManager.GetLocalPlayerAgent();
        HitData hit = shot.Hitbox.HitData;
        Vector3 at = hit.hitPos, way = hit.fireDir;
        Dam_EnemyDamageLimb limb = target?.TryCast<Dam_EnemyDamageLimb>();
        EnemyAgent enemy = limb?.m_base?.Owner;
        bool sticks = enemy != null && enemy.Alive && !limb.IsDestroyed;
        if (sticks)
        {
            var news = new News { Place = (byte)Where.Body, Limb = (byte)limb.m_limbID, Tip = limb.transform.InverseTransformPoint(at + way * InBody), Way = limb.transform.InverseTransformDirection(way) };
            news.Enemy.Set(enemy);
            Tell(me, news, true);
            return;
        }
        Bolt bolt = Tell(me, new News { Place = (byte)Where.Wall, Tip = at + way * InWall, Way = way }, true);
        if (bolt == null) return;
        if (target?.GetBaseAgent() != null || !Handy(me, at + hit.RayHit.normal * 0.35f)) { Fall(me, bolt.News.Number, bolt); return; }
        bolt.Wall = hit.gameObject.transform;
        bolt.OnWall = bolt.Wall.InverseTransformPoint(at);
        bolt.WallTip = at;
    }

    private static void Miss(EWCProjectileComponentBase shot)
    {
        if (!Flying.Remove(shot.SyncID)) return;
        PlayerAgent me = PlayerManager.GetLocalPlayerAgent();
        if (Tell(me, new News { Place = (byte)Where.Wall, Tip = shot.Position, Way = shot.Dir }, true) is { } bolt) Fall(me, bolt.News.Number, bolt);
    }

    /// <summary>Держать болт больше нечему: враг умер, часть тела оторвана, дверь открылась или разбита.</summary>
    private static bool Loosened(Bolt bolt)
    {
        switch ((Where)bolt.News.Place)
        {
            case Where.Body:
                return bolt.Limb == null || bolt.Limb.IsDestroyed || bolt.Limb.m_base == null || bolt.Limb.m_base.Owner == null || !bolt.Limb.m_base.Owner.Alive;
            case Where.Wall:
                return bolt.Wall == null || !bolt.Wall.gameObject.activeInHierarchy || (bolt.Wall.TransformPoint(bolt.OnWall) - bolt.WallTip).sqrMagnitude > 0.001f;
            default:
                return false;
        }
    }

    /// <summary>Можно ли достать болт, стоя на полу под ним.</summary>
    private static bool Handy(PlayerAgent me, Vector3 at)
        => Physics.Raycast(at, Vector3.down, out RaycastHit under, ArmLength + 0.35f, LayerManager.MASK_WORLD)
            && NavMesh.SamplePosition(under.point, out NavMeshHit floor, Search[0], AnyArea) && Reachable(me, floor.position);

    private static bool Reachable(PlayerAgent me, Vector3 spot)
    {
        if (!NavMesh.SamplePosition(me.Position, out NavMeshHit feet, 2, AnyArea)) return true; // хозяин в прыжке или в лифте: не проверить
        _path ??= new NavMeshPath();
        return NavMesh.CalculatePath(feet.position, spot, AnyArea, _path) && _path.status == NavMeshPathStatus.PathComplete;
    }

    private static void Fall(PlayerAgent me, byte number, Bolt bolt)
    {
        bool fromBody = bolt.News.Place == (byte)Where.Body; // враг сам пришёл туда, где умер: значит, дойти можно
        Vector3 from = fromBody ? bolt.Seen : bolt.News.Tip - bolt.News.Way * 0.4f, way = fromBody ? bolt.SeenWay : bolt.News.Way;
        Vector3 under = Physics.Raycast(from, Vector3.down, out RaycastHit ground, 40, LayerManager.MASK_WORLD) ? ground.point : from;
        Vector3 spot = me.Position;
        foreach (float radius in Search)
            if (NavMesh.SamplePosition(under, out NavMeshHit near, radius, AnyArea) && (fromBody || Reachable(me, near.position)))
            {
                spot = near.position;
                break;
            }
        Vector3 up = Vector3.up;
        if (Physics.Raycast(spot + Vector3.up * 0.8f, Vector3.down, out ground, 1.8f, LayerManager.MASK_WORLD)) (spot, up) = (ground.point, ground.normal);
        way = Vector3.ProjectOnPlane(way, up);
        way = way.sqrMagnitude > 0.01f ? way.normalized : Vector3.ProjectOnPlane(Vector3.right, up).normalized;
        spot += up * 0.02f;
        if (!Gadgets.Clear(spot + up * 0.1f, spot + up * 0.1f + way * (Length / 2))) way = -way; // остриём в стену лежать не должен
        Tell(me, new News { Number = number, Place = (byte)Where.Floor, Tip = spot + way * (Length / 2), Way = way });
    }

    /// <summary>Записать у себя и сообщить напарнику. Новому болту достаётся первый свободный номер.</summary>
    private static Bolt Tell(PlayerAgent me, News news, bool fresh = false)
    {
        ulong owner = me.Owner.Lookup;
        if (fresh)
        {
            while (All.ContainsKey((owner, news.Number))) news.Number++;
            Crossbow(out Gadgets.Data data);
            if (news.Number >= (data?.Count ?? 0)) return null;
        }
        Show(owner, news);
        NetworkAPI.InvokeEvent(Event, news);
        if (!All.TryGetValue((owner, news.Number), out Bolt bolt)) return null;
        bolt.Dimension = me.DimensionIndex;
        return bolt;
    }

    // ---------------------------------------------------------------- вид: одинаков у хозяина и у напарника

    private static void Show(ulong owner, News news)
    {
        All.TryGetValue((owner, news.Number), out Bolt bolt);
        if (news.Place == (byte)Where.Gone)
        {
            if (bolt != null) Remove(bolt);
            All.Remove((owner, news.Number));
            return;
        }
        if (bolt == null) All[(owner, news.Number)] = bolt = new Bolt { Seen = news.Tip, SeenWay = news.Way };
        if (bolt.Look == null) bolt.Look = NewLook(bolt.Seen, bolt.SeenWay); // первый раз, или исчез вместе с врагом
        bolt.News = news;
        bolt.Since = Clock.Time;
        bolt.Limb = null;
        bolt.Wall = null;
        bolt.FallTime = 0;
        Transform look = bolt.Look.transform;
        look.SetParent(null, true);
        look.localScale = Vector3.one;
        switch ((Where)news.Place)
        {
            case Where.Wall:
                look.SetPositionAndRotation(news.Tip, Quaternion.LookRotation(news.Way));
                break;
            case Where.Floor:
                bolt.FallFrom = look.position;
                bolt.FallTurn = look.rotation;
                bolt.FallTime = Mathf.Clamp(Mathf.Sqrt(Vector3.Distance(look.position, news.Tip) / 4.9f), 0.15f, 1);
                break;
            case Where.Body when news.Enemy.TryGet(out EnemyAgent enemy) && enemy != null && news.Limb < enemy.Damage.DamageLimbs.Length:
                bolt.Limb = enemy.Damage.DamageLimbs[news.Limb];
                look.SetParent(bolt.Limb.transform, false);
                look.localPosition = news.Tip;
                look.localRotation = Quaternion.LookRotation(news.Way);
                Vector3 size = bolt.Limb.transform.lossyScale;
                look.localScale = new Vector3(1 / Mathf.Max(size.x, 0.01f), 1 / Mathf.Max(size.y, 0.01f), 1 / Mathf.Max(size.z, 0.01f));
                break;
        }
    }

    private static void Move(Bolt bolt)
    {
        if (bolt.Limb != null)
        {
            bolt.Seen = bolt.Limb.transform.TransformPoint(bolt.News.Tip);
            bolt.SeenWay = bolt.Limb.transform.TransformDirection(bolt.News.Way);
        }
        if (bolt.FallTime == 0 || bolt.Look == null) return;
        float done = Mathf.Min(1, (Clock.Time - bolt.Since) / bolt.FallTime);
        Vector3 place = Vector3.Lerp(bolt.FallFrom, bolt.News.Tip, done);
        place.y = Mathf.Lerp(bolt.FallFrom.y, bolt.News.Tip.y, done * done); // падает с ускорением
        bolt.Look.transform.SetPositionAndRotation(place, Quaternion.Slerp(bolt.FallTurn, Quaternion.LookRotation(bolt.News.Way), done));
        if (done == 1) bolt.FallTime = 0;
    }

    /// <summary>Болт с тусклым огоньком на хвосте: в темноте GTFO чёрный прут на полу не найти.</summary>
    private static GameObject NewLook(Vector3 at, Vector3 way)
    {
        Gadgets.Data data = Gadgets.ByKind("bolt");
        var look = new GameObject("DuoArsenal_Bolt");
        look.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
        if (Models.Piece(data.Shot) is { } sample) Shots.Copy(sample, look.transform);
        var tail = new GameObject("light");
        tail.transform.SetParent(look.transform, false);
        tail.transform.localPosition = new Vector3(0, 0, -Length);
        EffectLight light = tail.AddComponent<EffectLight>();
        light.Setup();
        light.Color = data.Light;
        light.Range = 1.6f;
        light.Intensity = 0.22f;
        light.UpdateVisibility(true);
        return look;
    }

    /// <summary>Метка с расстоянием видна только хозяину и только с арбалетом в руках.</summary>
    private static void Mark(Bolt bolt, bool visible, Gadgets.Data data)
    {
        if (bolt.Look == null) return;
        if (bolt.Marker == null)
        {
            if (!visible) return;
            bolt.Marker = GuiManager.NavMarkerLayer.PrepareGenericMarker(bolt.Look);
            bolt.Marker.SetVisualStates(NavMarkerOption.Ammo | NavMarkerOption.Distance, NavMarkerOption.Ammo | NavMarkerOption.Distance, NavMarkerOption.Ammo, NavMarkerOption.Empty);
            bolt.Marker.SetColor(data.Light);
            bolt.Marker.SetIconScale(0.4f);
            bolt.Marked = false;
        }
        if (bolt.Marked == visible) return;
        bolt.Marker.SetVisible(visible);
        bolt.Marked = visible;
    }

    private static void Remove(Bolt bolt)
    {
        if (bolt.Marker != null) GuiManager.NavMarkerLayer.RemoveMarker(bolt.Marker);
        if (bolt.Look != null) Object.Destroy(bolt.Look);
    }

    // Загрузка чекпоинта: уровень вернулся назад, все пять болтов снова у хозяина
    [HarmonyPatch(typeof(CheckpointManager), nameof(CheckpointManager.OnRecallComplete)), HarmonyPostfix]
    private static void Clear() => Gadgets.Guard("Уборка болтов", () =>
    {
        foreach (Bolt bolt in All.Values) Remove(bolt);
        All.Clear();
        Flying.Clear();
    });
}
