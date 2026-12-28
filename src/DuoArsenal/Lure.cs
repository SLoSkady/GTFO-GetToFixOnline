using System;
using System.Collections.Generic;
using Agents;
using AIGraph;
using Enemies;
using Gear;
using HarmonyLib;
using Player;
using UnityEngine;
using UnityEngine.AI;

namespace DuoArsenal;

/// <summary>
/// Шумовая приманка. Пока она работает, хост ведёт проснувшихся врагов к ней вместо их обычного поведения: они сбегаются и колотят её.
/// Ходят и бьют они состояниями самой игры, поэтому второй игрок видит то же самое без наших сообщений.
/// Раненый враг и враг, к которому подошли вплотную, снова нападает на игроков. Крупные боссы и летуны на шум не ведутся.
/// </summary>
internal static class Lure
{
    private const float Reach = 1.7f, Crowd = 2.6f; // ближе первого числа враг останавливается, ближе второго уже может ударить
    private const float Notice = 3; // игрока ближе трёх метров враг замечает
    private const float Boss = 200; // здоровье: танк, мамка и паунсер крепче, гиганты слабее
    private const float HurtMemory = 30, NoticeMemory = 5;

    private sealed class Captive
    {
        public SentryGunInstance Decoy;
        public EnemyAgent Enemy;
        public float Health, NextBlow, NextPath;
    }

    private static readonly Dictionary<IntPtr, Captive> Captives = new(); // по адресу мозга врага: его и обновляет игра
    private static readonly Dictionary<int, float> Ignoring = new(); // кто и до какого времени не поддаётся на шум

    /// <summary>Собирает врагов и отпускает лишних. Возвращает, во сколько раз быстрее обычного тает заряд: 0, если вести некого.</summary>
    internal static float Work(SentryGunInstance decoy, Gadgets.Data data)
    {
        foreach (IntPtr key in new List<IntPtr>(Captives.Keys))
        {
            Captive captive = Captives[key];
            EnemyAgent enemy = captive.Enemy;
            if (captive.Decoy != null && captive.Decoy.GetInstanceID() != decoy.GetInstanceID()) continue;
            if (enemy == null || !enemy.Alive || captive.Decoy == null || Vector3.Distance(enemy.Position, decoy.transform.position) > data.Radius * 1.3f) Release(key);
            else if (Noticed(enemy)) { Ignoring[enemy.GlobalID] = Clock.Time + NoticeMemory; Release(key); }
        }
        AIG_CourseNode node = decoy.CourseNode;
        if (node == null) return 0;
        foreach (EnemyAgent enemy in AIG_CourseGraph.GetReachableEnemiesInNodes(node, 3)) // за закрытую дверь шум не зовёт
        {
            if (enemy == null || !enemy.Alive || enemy.AI.Mode != AgentMode.Agressive || Captives.ContainsKey(enemy.AI.m_behaviour.Pointer)) continue;
            if (enemy.Damage.HealthMax > Boss || enemy.EnemyBehaviorData.IsFlyer) continue;
            if (Vector3.Distance(enemy.Position, decoy.transform.position) > data.Radius || Noticed(enemy)) continue;
            if (Ignoring.TryGetValue(enemy.GlobalID, out float until) && Clock.Time < until) continue;
            Captives[enemy.AI.m_behaviour.Pointer] = new Captive { Decoy = decoy, Enemy = enemy, Health = enemy.Damage.Health };
        }
        float drain = 0;
        foreach (Captive captive in Captives.Values)
        {
            if (captive.Decoy == null || captive.Decoy.GetInstanceID() != decoy.GetInstanceID()) continue;
            if (drain == 0) drain = 1;
            if (Vector3.Distance(captive.Enemy.Position, decoy.transform.position) < Crowd) drain += data.Amount;
        }
        return drain;
    }

    /// <summary>Приманка кончилась, её подняли или она исчезла: все её враги снова сами по себе.</summary>
    internal static void Stop(SentryGunInstance decoy)
    {
        foreach (IntPtr key in new List<IntPtr>(Captives.Keys))
            if (Captives[key].Decoy == null || Captives[key].Decoy.GetInstanceID() == decoy.GetInstanceID()) Release(key);
        if (Captives.Count == 0) Ignoring.Clear();
    }

    private static void Release(IntPtr key)
    {
        EnemyAgent enemy = Captives[key].Enemy;
        Captives.Remove(key);
        if (enemy == null || !enemy.Alive) return;
        INavigation legs = enemy.AI.m_navMeshAgent;
        if (legs.enabled && legs.isOnNavMesh) legs.isStopped = false; // иначе враг так и останется стоять
    }

    private static bool Noticed(EnemyAgent enemy)
    {
        foreach (PlayerAgent player in PlayerManager.PlayerAgentsInLevel)
            if (player != null && player.Alive && Vector3.Distance(player.Position, enemy.Position) < Notice) return true;
        return false;
    }

    [HarmonyPatch(typeof(EnemyBehaviour), nameof(EnemyBehaviour.UpdateState)), HarmonyPrefix]
    private static bool Lead(EnemyBehaviour __instance)
    {
        if (Captives.Count == 0 || !Captives.TryGetValue(__instance.Pointer, out Captive captive)) return true;
        bool ours = false;
        Gadgets.Guard("Приманка ведёт врага", () => ours = Step(__instance.Pointer, captive));
        return !ours;
    }

    /// <summary>Один кадр врага у приманки. Возвращает false, если пора отдать его обычному поведению.</summary>
    private static bool Step(IntPtr key, Captive captive)
    {
        EnemyAgent enemy = captive.Enemy;
        if (captive.Decoy == null || enemy == null || !enemy.Alive) { Release(key); return false; }
        if (enemy.Damage.Health < captive.Health - 0.01f)
        {
            Ignoring[enemy.GlobalID] = Clock.Time + HurtMemory;
            Release(key);
            return false;
        }
        ES_StateEnum state = enemy.Locomotion.CurrentStateEnum;
        if (state != ES_StateEnum.PathMove && state != ES_StateEnum.StandStill) return true; // бьёт, кричит, лезет или в пене: пусть закончит
        INavigation legs = enemy.AI.m_navMeshAgent;
        if (!legs.enabled || !legs.isOnNavMesh) return true;
        Vector3 goal = captive.Decoy.transform.position, way = goal - enemy.Position;
        float distance = way.magnitude;
        way.y = 0;
        enemy.TargetLookDir = way.normalized;
        if (distance > Reach)
        {
            if (state != ES_StateEnum.PathMove) enemy.Locomotion.ChangeState(ES_StateEnum.PathMove);
            legs.isStopped = false;
            if (Clock.Time >= captive.NextPath)
            {
                captive.NextPath = Clock.Time + 1;
                legs.destination = goal;
            }
        }
        else legs.isStopped = true;
        if (distance < Reach || distance < Crowd && legs.velocity.sqrMagnitude < 0.2f) Blow(captive);
        return true;
    }

    private static void Blow(Captive captive)
    {
        if (Clock.Time < captive.NextBlow) return;
        captive.NextBlow = Clock.Time + UnityEngine.Random.Range(1.2f, 2.5f);
        EnemyAbility hit = captive.Enemy.AI.m_abilities.GetAbility(AgentAbility.Melee, 0);
        if (hit != null) captive.Enemy.Locomotion.StrikerMelee.ActivateState(hit); // у шутеров удара нет, они просто стоят рядом
    }
}
