using System;
using BepInEx.Configuration;
using Enemies;
using HarmonyLib;
using Player;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Враги не достают игроков сквозь стены.
/// 1. Рука. Перед ударом игра меряет только расстояние от кисти до игрока, а стену между ними не ищет.
/// 2. Язык. Стены он в полёте чувствует, но последние доли секунды перед ударом нет.
/// 3. Стрелок, прижатый к стене. Дуло торчит в стене или за ней, и снаряд вылетает с другой стороны.
/// Всё это решает хост, и работает оно для обоих игроков.
/// </summary>
internal static class FairHits
{
    private static bool _walls;
    private static EnemyAgent _shooter; // кто стреляет прямо сейчас

    internal static void Attach(Harmony harmony, ConfigFile config)
    {
        _walls = config.Bind("Fixes", "NoHitsThroughWalls", true,
            "Враги не бьют и не стреляют в игроков сквозь стены. Решает хост, у второго игрока настройка ничего не меняет.").Value;
        harmony.PatchAll(typeof(FairHits));
    }

    [HarmonyPatch(typeof(Dam_SyncedDamageBase), nameof(Dam_SyncedDamageBase.MeleeDamage)), HarmonyPrefix]
    private static bool Arm(Dam_SyncedDamageBase __instance, Agents.Agent __1)
    {
        if (!_walls || __1 == null) return true;
        bool honest = true;
        Gadgets.Guard("Удар рукой через стену", () =>
        {
            EnemyAgent enemy = __1.TryCast<EnemyAgent>();
            Dam_PlayerDamageBase victim = enemy == null ? null : __instance.TryCast<Dam_PlayerDamageBase>();
            // Только удары руками: паунсер, например, тем же путём ранит уже схваченного
            if (victim != null && enemy.Locomotion.CurrentStateEnum == ES_StateEnum.StrikerMelee) honest = CanReach(enemy, victim.Owner);
        });
        return honest;
    }

    [HarmonyPatch(typeof(MovingEnemyTentacleBase), nameof(MovingEnemyTentacleBase.CheckTargetInAttackTunnel)), HarmonyPostfix]
    private static void Tongue(MovingEnemyTentacleBase __instance, ref bool __result)
    {
        if (!_walls || !__result) return;
        bool honest = true;
        Gadgets.Guard("Удар языком через стену", () =>
        {
            if (__instance.m_owner != null && __instance.PlayerTarget != null) honest = CanReach(__instance.m_owner, __instance.PlayerTarget) || Touches(__instance);
        });
        __result = honest;
    }

    /// <summary>Язык умеет огибать углы. Если он весь прошёл по свободному месту, удар честный, даже когда напрямую игрока не видно.</summary>
    private static bool Touches(MovingEnemyTentacleBase tongue)
    {
        for (int i = 1; i < tongue.m_splineLength; i++)
            if (!Free(tongue.GetSplinePoint(i - 1), tongue.GetSplinePoint(i))) return false;
        return true;
    }

    /// <summary>
    /// Есть ли у врага свободный путь к телу игрока. Смотрим от середины и от плеч врага, на двух высотах, на голову, грудь, пояс и плечи игрока:
    /// достаточно одной свободной линии, поэтому тонкий столб или перила никого не спасут.
    /// </summary>
    private static bool CanReach(EnemyAgent enemy, PlayerAgent player)
    {
        Vector3 feet = enemy.Position, eye = enemy.EyePosition;
        Vector3 head = player.EyePosition, chest = player.TentacleTarget.position, belt = Vector3.Lerp(player.Position, head, 0.5f);
        Vector3 across = Vector3.Cross(Vector3.up, player.Position - feet).normalized;
        float reach = (eye.y - feet.y) * 0.2f; // плечи крупных врагов шире
        for (int from = 0; from < 6; from++)
        {
            Vector3 middle = from < 3 ? eye : Vector3.Lerp(feet, eye, 0.6f);
            Vector3 start = middle + across * (reach * (from % 3 == 0 ? 0 : from % 3 == 1 ? 1 : -1));
            if (from % 3 != 0 && !Free(middle, start)) continue; // само плечо в стене
            if (Free(start, head) || Free(start, chest) || Free(start, belt)) return true;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 shoulder = chest + across * (0.25f * side);
                if (Free(chest, shoulder) && Free(start, shoulder)) return true;
            }
        }
        return false;
    }

    /// <summary>Нет ли стены между точками. Смотрим в обе стороны: луч, начатый внутри стены, саму эту стену не видит.</summary>
    private static bool Free(Vector3 a, Vector3 b)
        => !Physics.Linecast(a, b, LayerManager.MASK_WORLD) && !Physics.Linecast(b, a, LayerManager.MASK_WORLD);

    [HarmonyPatch(typeof(EAB_ProjectileShooter), nameof(EAB_ProjectileShooter.FireAtAgent)), HarmonyPrefix]
    private static void Aim(EAB_ProjectileShooter __instance) => _shooter = _walls ? __instance.m_owner : null;

    [HarmonyPatch(typeof(EAB_ProjectileShooter), nameof(EAB_ProjectileShooter.FireAtAgent)), HarmonyPostfix]
    private static void Fired() => _shooter = null;

    /// <summary>Дуло оказалось в стене: выпускаем снаряд из середины стрелка, тогда он разобьётся об эту стену со своей стороны.</summary>
    [HarmonyPatch(typeof(ProjectileManager), nameof(ProjectileManager.WantToFireTargeting)), HarmonyPrefix]
    private static void Muzzle(ref Vector3 __2)
    {
        if (_shooter == null) return;
        Vector3 middle = _shooter.Position;
        middle.y = __2.y;
        if (!Free(middle, __2)) __2 = middle;
    }
}
