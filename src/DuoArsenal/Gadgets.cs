using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Gear;
using HarmonyLib;
using Player;
using UnityEngine;

namespace DuoArsenal;

/// <summary>
/// Наши предметы с собственным поведением. Числа лежат в data/gadgets.json, узнаём предмет по его категории снаряжения:
/// она одинакова у обоих игроков, поэтому и хост, и клиент понимают, что именно поставил напарник.
/// </summary>
public static class Gadgets
{
    /// <summary>Одна запись data/gadgets.json.</summary>
    public sealed class Data
    {
        public uint Id { get; set; }
        /// <summary>heal, ammo, sonar, lure: предметы на полу; revive: дефибриллятор; hook: крюк-кошка; mine: мина с другой начинкой;
        /// breach: лом для дверей; noflash: выстрел без вспышки; bolt: арбалет, болты которого подбирают; drum: крутящийся барабан;
        /// arc: выстрел молнией; flame: струя огня; recoil: выстрел под ноги подбрасывает.</summary>
        public string Kind { get; set; } = "";
        public float Radius { get; set; }
        /// <summary>Раз во сколько секунд предмет работает.</summary>
        public float Tick { get; set; } = 1;
        /// <summary>Доля здоровья или патронов за один раз. Один процент стоит одну единицу на экране предмета.
        /// У приманки: на сколько быстрее тает заряд от каждого врага рядом.</summary>
        public float Amount { get; set; }
        /// <summary>До какой доли здоровья лечит.</summary>
        public float Cap { get; set; } = 1;
        public float Angle { get; set; } = 180;
        public float Hold { get; set; } = 0.5f;
        /// <summary>Метров в секунду. У огнемёта radius это дальность струи, hold сколько секунд горит враг.</summary>
        public float Speed { get; set; }
        public uint Spawn { get; set; }
        /// <summary>Сколько раз двери засчитывается один удар.</summary>
        public int Hits { get; set; } = 1;
        /// <summary>Сколько всего болтов у арбалета или камор в барабане.</summary>
        public int Count { get; set; }
        /// <summary>Какой кусок модели надеть на летящий снаряд: "strela/Bolt".</summary>
        public string Shot { get; set; } = "";
        public string Color { get; set; } = "#FFFFFFFF";
        /// <summary>Имена звуковых событий игры через запятую, звучат вместе.</summary>
        public string Sound { get; set; } = "";
        /// <summary>Как часто звук повторяется, пока предмет на полу работает.</summary>
        public float Pause { get; set; } = 5;
        public string Take { get; set; } = "";
        public string Put { get; set; } = "";

        public bool OnFloor => Kind is "heal" or "ammo" or "sonar" or "lure";
        public Color Light => ColorUtility.TryParseHtmlString(Color, out Color c) ? c : UnityEngine.Color.white;
        internal void Play(CellSoundPlayer player)
        {
            _sounds ??= Array.ConvertAll(Sound.Split(','), name => AccessTools.Property(typeof(AK.EVENTS), name.Trim())?.GetValue(null) is uint id ? id : 0);
            foreach (uint sound in _sounds) if (sound != 0) player?.Post(sound);
        }

        private uint[] _sounds;
    }

    private static readonly Dictionary<uint, Data> All = new();

    internal static void Attach(Harmony harmony)
    {
        string file = Path.Combine(Plugin.DataFolder, "gadgets.json");
        if (!File.Exists(file)) return;
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        foreach (Data item in JsonSerializer.Deserialize<List<Data>>(File.ReadAllText(file), options)) All[item.Id] = item;
        harmony.PatchAll(typeof(Station));
        harmony.PatchAll(typeof(Lure));
        harmony.PatchAll(typeof(MineTools));
        harmony.PatchAll(typeof(Hook));
        harmony.PatchAll(typeof(Breach));
        harmony.PatchAll(typeof(NoFlash));
        harmony.PatchAll(typeof(GunParts));
        harmony.PatchAll(typeof(Recoil));
        harmony.PatchAll(typeof(Gadgets));
        Shots.Attach();
        Flames.Attach();
        Bolts.Attach(harmony);
        Plugin.Logger.LogInfo($"Предметы со своим поведением: {All.Count}");
    }

    /// <summary>Наш ли это гаджет.</summary>
    public static Data Of(GearIDRange gear)
        => gear != null && All.TryGetValue(gear.GetCompID(eGearComponent.Category), out Data item) ? item : null;

    /// <summary>То же по номеру предмета: у вещей, поставленных на пол как предмет, снаряжения нет.</summary>
    public static Data ById(uint item) => All.TryGetValue(item, out Data data) ? data : null;

    /// <summary>То же по роду поведения.</summary>
    public static Data ByKind(string kind) => All.Values.FirstOrDefault(item => item.Kind == kind);

    // Общий счётчик кадров для болтов, молний и пламени: у своего игрока ноги обновляются каждый кадр, что бы он ни делал
    [HarmonyPatch(typeof(PlayerLocomotion), "Update"), HarmonyPostfix]
    private static void EveryFrame(PlayerLocomotion __instance)
    {
        if (!__instance.m_owner.IsLocallyOwned) return;
        Guard("Болты", () => Bolts.Tick(__instance.m_owner));
        Guard("Молнии", Shots.Tick);
        Guard("Пламя", Flames.Tick);
    }

    /// <summary>Видно ли игрока из точки: стены мешают, враги и напарник нет.</summary>
    internal static bool Clear(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, LayerManager.MASK_WORLD);

    /// <summary>Ошибка в нашем коде не должна ломать игру: пишем в лог один раз и продолжаем.</summary>
    internal static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { if (Reported.Add(what)) Plugin.Logger.LogError($"{what}: {e}"); }
    }

    private static readonly HashSet<string> Reported = new();
}
