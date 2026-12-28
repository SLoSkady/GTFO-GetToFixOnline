using System.Collections.Generic;
using DuoArsenal.TestBench;
using HarmonyLib;
using UnityEngine;

/// <summary>
/// Нажатия кнопок игры из скрипта (огонь, прицел, перезарядка): подменяет ответы InputMapper, мышь и клавиатура не нужны.
/// Состояние лежит в Bench.Memory, потому что каждый скрипт это отдельная сборка со своими статическими полями.
/// </summary>
public static class Keys
{
    private const string Slot = "keys";

    // Кнопка -> кадр нажатия и кадр отпускания (int.MaxValue: ещё держим)
    private static Dictionary<InputAction, int[]> Map
    {
        get
        {
            if (Bench.Memory.TryGetValue(Slot, out object known)) return (Dictionary<InputAction, int[]>)known;
            var map = new Dictionary<InputAction, int[]>();
            Bench.Memory[Slot] = map;
            var harmony = new Harmony("duoarsenal.bench.keys");
            foreach (string suffix in new[] { "KeyMouse", "KeyMouseGamepad" })
            {
                harmony.Patch(AccessTools.Method(typeof(InputMapper), "GetButton" + suffix), postfix: new HarmonyMethod(typeof(Keys), nameof(Held)));
                harmony.Patch(AccessTools.Method(typeof(InputMapper), "GetButtonDown" + suffix), postfix: new HarmonyMethod(typeof(Keys), nameof(Down)));
                harmony.Patch(AccessTools.Method(typeof(InputMapper), "GetButtonUp" + suffix), postfix: new HarmonyMethod(typeof(Keys), nameof(Up)));
            }
            return map;
        }
    }

    public static void Hold(InputAction action) => Map[action] = new[] { Time.frameCount + 1, int.MaxValue };

    public static void Release(InputAction action)
    {
        if (Map.TryGetValue(action, out int[] at) && at[1] == int.MaxValue) at[1] = Time.frameCount + 1;
    }

    /// <summary>Нажать и отпустить через несколько кадров.</summary>
    public static void Tap(InputAction action, int frames = 3) => Map[action] = new[] { Time.frameCount + 1, Time.frameCount + 1 + frames };

    public static void ReleaseAll()
    {
        foreach (InputAction action in new List<InputAction>(Map.Keys)) Release(action);
    }

    private static void Held(InputAction __0, ref bool __result)
    {
        if (Map.TryGetValue(__0, out int[] at) && Time.frameCount >= at[0] && Time.frameCount < at[1]) __result = true;
    }

    private static void Down(InputAction __0, ref bool __result)
    {
        if (Map.TryGetValue(__0, out int[] at) && Time.frameCount == at[0]) __result = true;
    }

    private static void Up(InputAction __0, ref bool __result)
    {
        if (Map.TryGetValue(__0, out int[] at) && Time.frameCount == at[1]) __result = true;
    }

    // Оси движения (InputAction.MoveVertical и другие): значение держится, пока не поставят 0
    private static Dictionary<InputAction, float> Axes
    {
        get
        {
            if (Bench.Memory.TryGetValue("axes", out object known)) return (Dictionary<InputAction, float>)known;
            var axes = new Dictionary<InputAction, float>();
            Bench.Memory["axes"] = axes;
            var harmony = new Harmony("duoarsenal.bench.axes");
            foreach (string suffix in new[] { "KeyMouse", "KeyMouseGamepad" })
                harmony.Patch(AccessTools.Method(typeof(InputMapper), "GetAxis" + suffix), postfix: new HarmonyMethod(typeof(Keys), nameof(Moved)));
            return axes;
        }
    }

    public static void Axis(InputAction action, float value) => Axes[action] = value;

    private static void Moved(InputAction __0, ref float __result)
    {
        if (Axes.TryGetValue(__0, out float value) && value != 0) __result = value;
    }
}
