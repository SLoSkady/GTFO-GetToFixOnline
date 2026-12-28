using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using MTFO.API;

namespace DuoArsenal;

/// <summary>
/// Добавляет наши блоки к блокам игры. MTFO сообщает, какой файл данных игра читает прямо сейчас (уже с правками
/// Arsenality), и дописывает в него всё, что мы положим в список. Один файл data/blocks/ИмяDataBlock.json = массив блоков.
/// </summary>
internal static class Blocks
{
    private static readonly Dictionary<string, List<string>> Ours = new();
    private static readonly Dictionary<string, HashSet<uint>> Ids = new();

    public static void Attach()
    {
        string folder = Path.Combine(Plugin.DataFolder, "blocks");
        foreach (string file in Directory.GetFiles(folder, "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            JsonArray list = JsonNode.Parse(File.ReadAllText(file)).AsArray();
            Ours[name] = list.Select(block => block.ToJsonString()).ToList();
            Ids[name] = list.Select(block => (uint)block["persistentID"]).ToHashSet();
        }
        MTFOGameDataAPI.OnGameDataContentLoad += Add;
        MTFOGameDataAPI.OnGameDataContentLoaded += Check;
    }

    // MTFO называет файл GameData_ArchetypeDataBlock, у нас он просто ArchetypeDataBlock
    private static string Key(string mtfoName)
    {
        string name = mtfoName.StartsWith("GameData_") ? mtfoName["GameData_".Length..] : mtfoName;
        return name.EndsWith("_bin") ? name[..^"_bin".Length] : name;
    }

    private static void Add(string name, string json, in List<string> extra)
    {
        if (!Ours.TryGetValue(Key(name), out List<string> blocks)) return;
        extra.AddRange(blocks);
        Plugin.Logger.LogInfo($"{Key(name)}: +{blocks.Count}");
    }

    // Номер блока должен быть единственным: если его занял другой мод, игра молча возьмёт только один из двух
    private static void Check(string name, string json)
    {
        if (!Ids.TryGetValue(Key(name), out HashSet<uint> ids)) return;
        try
        {
            foreach (var group in JsonNode.Parse(json)["Blocks"].AsArray().GroupBy(block => (uint)block["persistentID"]))
                if (ids.Contains(group.Key) && group.Count() > 1)
                    Plugin.Logger.LogError($"{Key(name)}: номер {group.Key} занят ещё одним модом");
        }
        catch (Exception e) { Plugin.Logger.LogWarning("Проверка номеров не удалась: " + e.Message); }
    }
}
