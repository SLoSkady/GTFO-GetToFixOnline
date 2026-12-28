using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using GameData;
using Gear;
using GearPartCustomization;
using HarmonyLib;

namespace DuoArsenal;

/// <summary>
/// Положение, поворот и размер деталей наших моделей. Читает их GearPartCustomization, мы только добавляем свои записи.
/// Пушки другого игрока мод узнаёт по контрольной сумме набора деталей: её тоже сообщаем, иначе у напарника модель
/// выглядела бы несобранной.
/// </summary>
public static class PartTransforms
{
    private static readonly Type Manager = AccessTools.TypeByName("GearPartCustomization.GearPartTransformManager");
    private static List<GearPartTransformDatablock> _ours = new();

    internal static void Attach(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(GameDataInit), nameof(GameDataInit.Initialize)),
            postfix: new HarmonyMethod(typeof(PartTransforms), nameof(Reload)) { priority = Priority.Last });
        harmony.Patch(AccessTools.Method(typeof(GearManager), nameof(GearManager.LoadOfflineGearDatas)),
            postfix: new HarmonyMethod(typeof(PartTransforms), nameof(TellChecksums)));
    }

    /// <summary>Перечитать файл: во время настройки моделей это избавляет от перезапуска игры.</summary>
    public static void Reload()
    {
        try
        {
            string file = Path.Combine(Plugin.DataFolder, "transforms.json");
            if (!File.Exists(file)) return;
            var options = (JsonSerializerOptions)AccessTools.Field(Manager, "JsonSerializerOptions").GetValue(null);
            var settings = (Dictionary<uint, GearPartTransformDatablock>)AccessTools.Field(Manager, "Settings").GetValue(null);
            _ours = JsonSerializer.Deserialize<List<GearPartTransformDatablock>>(File.ReadAllText(file), options);
            foreach (GearPartTransformDatablock item in _ours) settings[item.OfflineID] = item;
            Plugin.Logger.LogInfo($"Положение деталей: {_ours.Count} моделей");
        }
        catch (Exception e) { Plugin.Logger.LogError("GearPartCustomization не принял наши модели: " + e); }
    }

    private static void TellChecksums()
    {
        try
        {
            var known = (Dictionary<uint, uint>)AccessTools.Field(Manager, "CheckSumLookup").GetValue(null);
            foreach (uint id in _ours.Select(item => item.OfflineID))
                if (GearManager.TryGetGear("OfflineGear_ID_" + id, out GearIDRange gear)) known[gear.m_checksum] = id;
                else Plugin.Logger.LogWarning($"Снаряжение {id} не появилось в игре");
        }
        catch (Exception e) { Plugin.Logger.LogError("Контрольные суммы моделей не переданы: " + e); }
    }
}
