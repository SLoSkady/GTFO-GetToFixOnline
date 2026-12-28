using Agents;
using HarmonyLib;
using Player;
using UnityEngine;
using UnityEngine.AI;

namespace DuoArsenal;

/// <summary>
/// Крюк-кошка. Подтягивает своего игрока к точке, на которую он смотрит. Двигает его обычный контроллер игры, поэтому стены и двери
/// его держат, а напарник видит полёт через обычную сеть движения.
/// Сетка путей есть в игре и на крышах за пределами уровня, поэтому крюк цепляется только туда, куда можно дойти и пешком.
/// </summary>
internal static class Hook
{
    private const int AnyArea = -1; // все области сетки путей
    private const float Shortest = 4, Above = 0.5f, Arrived = 0.5f; // метры
    private const float StuckAfter = 0.4f, Longest = 3, SoftLanding = 1.5f; // секунды

    private sealed class Flight
    {
        public Vector3 Anchor, Goal;
        public float Speed, Began, Moved, Best = float.MaxValue;
        public LineRenderer Rope;
    }

    private static Flight _flight;
    private static NavMeshPath _path;
    private static Vector3 _anchor, _landing;
    private static bool _ready;
    private static float _nextLook, _softUntil;

    // Как у дефибриллятора: вместо места для мины ищем цель и показываем подсказку
    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.Update)), HarmonyPrefix]
    private static bool Aim(MineDeployerFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data is not { Kind: "hook" }) return true;
        Gadgets.Guard("Крюк", () =>
        {
            PlayerAgent owner = __instance.Owner;
            __instance.Sound?.UpdatePosition(__instance.transform.position);
            __instance.m_placementIndicator.SetVisible(false);
            if (Clock.Time >= _nextLook) // путь пешком считать дорого, десяти раз в секунду хватает
            {
                _nextLook = Clock.Time + 0.1f;
                _ready = __instance.CanWield && owner != null && Loaded && Find(owner, data.Radius);
            }
            bool ready = _ready && _flight == null;
            if (ready)
            {
                __instance.m_interactPlaceItem.InteractionMessage = $"{data.Put}: {Vector3.Distance(owner.Position, _landing):0} м";
                owner.FPItemHolder.DontRelax();
            }
            __instance.m_interactPlaceItem.ManualUpdateWithCondition(ready, owner, ready);
            if (ready && !__instance.m_lastCanPlace) __instance.Sound?.Post(AK.EVENTS.DEPLOYER_BEEP_TARGET_ACQUIRED);
            __instance.m_lastCanPlace = ready;
        });
        return false;
    }

    [HarmonyPatch(typeof(MineDeployerFirstPerson), nameof(MineDeployerFirstPerson.PlaceMine)), HarmonyPrefix]
    private static bool Throw(MineDeployerFirstPerson __instance)
    {
        Gadgets.Data data = Gadgets.Of(__instance.GearIDRange);
        if (data is not { Kind: "hook" }) return true;
        Gadgets.Guard("Бросок крюка", () =>
        {
            PlayerAgent owner = __instance.Owner;
            if (_flight != null || owner == null || !Loaded || !Find(owner, data.Radius)) return;
            PlayerBackpackManager.LocalBackpack.AmmoStorage.UpdateBulletsInPack(AmmoType.Class, -1);
            data.Play(__instance.Sound);
            _flight = new Flight { Anchor = _anchor, Goal = _landing + Vector3.up * Above, Speed = data.Speed, Began = Clock.Time, Moved = Clock.Time, Rope = Rope() };
        });
        return false;
    }

    private static bool Loaded => PlayerBackpackManager.LocalBackpack.AmmoStorage.GetBulletsInPack(AmmoType.Class) >= 1;

    /// <summary>Куда смотрит игрок и где он там встанет.</summary>
    private static bool Find(PlayerAgent owner, float range)
    {
        Vector3 eye = owner.FPSCamera.Position;
        if (!Physics.Raycast(eye, owner.FPSCamera.Forward, out RaycastHit hit, range, LayerManager.MASK_WORLD) || hit.distance < Shortest) return false;
        Vector3 near = hit.point + hit.normal * 0.4f;
        // Пол рядом с точкой, а если попали в торец площадки, то площадка над ним
        if (!NavMesh.SamplePosition(near, out NavMeshHit floor, 1.5f, AnyArea)
            && !NavMesh.SamplePosition(near + Vector3.up * 1.2f - hit.normal, out floor, 1.4f, AnyArea)) return false;
        if (Vector3.Distance(floor.position, owner.Position) < Shortest) return false;
        if (!NavMesh.SamplePosition(owner.Position, out NavMeshHit feet, 2, AnyArea)) return false;
        _path ??= new NavMeshPath();
        if (!NavMesh.CalculatePath(feet.position, floor.position, AnyArea, _path) || _path.status != NavMeshPathStatus.PathComplete) return false;
        _anchor = hit.point;
        _landing = floor.position;
        return true;
    }

    [HarmonyPatch(typeof(PlayerLocomotion), "Update"), HarmonyPostfix]
    private static void Fly(PlayerLocomotion __instance)
    {
        if (_flight == null && _softUntil == 0 || !__instance.m_owner.IsLocallyOwned) return;
        bool going = false;
        Gadgets.Guard("Полёт на крюке", () => going = _flight != null ? Step(__instance) : Settle(__instance));
        if (going) return;
        if (_flight?.Rope != null) Object.Destroy(_flight.Rope.gameObject);
        _flight = null;
    }

    /// <summary>Один кадр полёта. Возвращает false, когда пора отпустить трос.</summary>
    private static bool Step(PlayerLocomotion legs)
    {
        PlayerAgent owner = legs.m_owner;
        float now = Clock.Time;
        Vector3 left = _flight.Goal - owner.Position;
        float distance = left.magnitude;
        if (distance < _flight.Best - 0.03f)
        {
            _flight.Best = distance;
            _flight.Moved = now;
        }
        legs.DisableFallDamageTemporarily = true;
        bool free = legs.m_currentStateEnum is PlayerLocomotion.PLOC_State.Stand or PlayerLocomotion.PLOC_State.Crouch or PlayerLocomotion.PLOC_State.Run
            or PlayerLocomotion.PLOC_State.Jump or PlayerLocomotion.PLOC_State.Fall or PlayerLocomotion.PLOC_State.Land;
        if (!free || distance < Arrived || now > _flight.Moved + StuckAfter || now > _flight.Began + Longest)
        {
            _softUntil = now + SoftLanding;
            owner.ForcePlayerNoiseChange(Agent.NoiseType.LoudLanding); // приземление слышат спящие рядом
            return false;
        }
        legs.m_verticalVelocity = legs.m_horizontalVelocity = Vector3.zero;
        PlayerCharacterController body = owner.PlayerCharacterController;
        Vector3 before = body.transform.position, step = left / distance * Mathf.Min(_flight.Speed * Time.deltaTime, distance);
        body.ManualMoveToWithCollision(step);
        // Взгляд проходит над ящиком, а ноги в него упираются: лезем вверх, пока не станет свободно
        if ((body.transform.position - before).sqrMagnitude < step.sqrMagnitude * 0.3f) body.ManualMoveToWithCollision(Vector3.up * step.magnitude);
        if (_flight.Rope != null)
        {
            Transform view = owner.FPSCamera.transform;
            _flight.Rope.SetPosition(0, view.position + view.forward * 0.5f + view.right * 0.25f - view.up * 0.3f);
            _flight.Rope.SetPosition(1, _flight.Anchor);
        }
        return true;
    }

    /// <summary>Защита от падения держится до посадки. Игра снимает её сама только после падения, поэтому снимаем и мы.</summary>
    private static bool Settle(PlayerLocomotion legs)
    {
        if (Clock.Time < _softUntil || legs.m_currentStateEnum is PlayerLocomotion.PLOC_State.Fall or PlayerLocomotion.PLOC_State.Jump) return true;
        legs.DisableFallDamageTemporarily = false;
        _softUntil = 0;
        return true;
    }

    private static LineRenderer Rope()
    {
        var rope = new GameObject("DuoArsenal_Rope").AddComponent<LineRenderer>();
        rope.material = new Material(Shader.Find("Unlit/Color")) { color = new Color(0.03f, 0.028f, 0.025f) };
        rope.startWidth = rope.endWidth = 0.02f;
        rope.positionCount = 2;
        rope.SetPosition(0, _anchor);
        rope.SetPosition(1, _anchor);
        return rope;
    }
}
