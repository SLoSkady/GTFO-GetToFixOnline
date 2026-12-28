using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using DuoArsenal.TestBench;
using SNetwork;
using UnityEngine;

/// <summary>
/// Прервать вылазку и вернуться в лобби, как кнопкой «Завершить экспедицию». После этого drop.cs заходит на второй уровень подряд:
/// так видно, что переживает смену уровня. В команде 0 значит прервать, 1 провал, 2 успех. Успех нельзя: он уходит на сервер игры.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        Say("в уровне");
        SNet.Sync.SessionCommand(eSessionCommandType.TryEndPlaying, 0);
        for (float until = Time.realtimeSinceStartup + 40; GameStateManager.CurrentStateName is not (eGameStateName.Lobby or eGameStateName.NoLobby) && Time.realtimeSinceStartup < until;) yield return 0.3f;
        yield return 1.5f;
        Say("теперь " + GameStateManager.CurrentStateName);
        if (GameStateManager.CurrentStateName != eGameStateName.Lobby) throw new Exception("не вернулись в лобби");
    }

    private static void Say(string title)
    {
        Assembly ours = typeof(DuoArsenal.Models).Assembly;
        string Count(string type, string field) => $"{type}.{field} {((ICollection)ours.GetType("DuoArsenal." + type).GetField(field, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null)).Count}";
        Bench.Log($"{title}: " + string.Join(", ", new[] { Count("Bolts", "All"), Count("Flames", "Jets"), Count("Flames", "Burns"), Count("GunParts", "Guns") }));
    }
}
