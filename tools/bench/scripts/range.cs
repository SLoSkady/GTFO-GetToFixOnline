using System.Collections;
using DuoArsenal.TestBench;
using UnityEngine;

/// <summary>Найти на уровне самую длинную ровную линию и запомнить её как тир (Bench.Memory "range"): откуда стрелять и куда.</summary>
public static class Script
{
    public static IEnumerator Run()
    {
        World.God();
        foreach (var enemy in World.Enemies()) World.Remove(enemy);
        Vector3 from = World.Me.Position, way = Vector3.forward;
        float best = 0;
        int points = 0;
        var random = new System.Random(1);
        foreach (var node in AIGraph.AIG_CourseNode.s_allNodes)
        {
            var spots = node.m_nodeCluster.m_reachableNodes;
            for (int i = 0; i < 25 && spots.Count > 0; i++)
            {
                Vector3 feet = World.Floor(spots[random.Next(spots.Count)].Position);
                Vector3 look = World.LongestLine(feet, out float length);
                points++;
                if (length > best) { best = length; from = feet; way = look; }
                if (points % 5 == 0) yield return null;
            }
        }
        Bench.Memory["range"] = new[] { from, way };
        World.Place(from, way);
        yield return 1f;
        Bench.Log($"точек проверено {points}, линия {best} м из {from.ToString()} в сторону {way.ToString()}, узел {World.Me.CourseNode.NodeID}, врагов {World.Enemies().Count}");
        for (float d = 5; d <= best; d += 5) Bench.Log($"  {d} м: узел {World.NodeAt(World.Floor(from + way * d)).NodeID}");
        Util.Shot("range");
        yield return 0.4f;
    }
}
