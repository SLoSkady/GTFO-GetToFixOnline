using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace DuoArsenal;

/// <summary>
/// Вход мода. Рядом с DLL лежит папка data с готовыми файлами пака: здесь они раздаются тем, кто умеет их читать:
/// блоки игры (через MTFO), свойства оружия (EWC), мины и турели (ETC), положение деталей (GearPartCustomization).
/// Гаджеты со своим поведением (медмаяк, ящик, сонар, дефибриллятор) работают на нашем коде: см. Gadgets.
/// Исправления ударов и снарядов врагов: см. FairHits.
/// Файлы Arsenality и других модов не меняются: всё добавляется в памяти при запуске.
/// </summary>
[BepInPlugin(Id, "DuoArsenal", PackVersion.Value)]
[BepInDependency("com.dak.MTFO")]
[BepInDependency("dev.gtfomodding.gtfo-api")]
[BepInDependency("Dinorush.ExtraWeaponCustomization")]
[BepInDependency("Dinorush.ExtraToolCustomization")]
[BepInDependency("com.Mccad.GearPartCustomization")]
public sealed class Plugin : BasePlugin
{
    public const string Id = "SLoSkady.DuoArsenal";

    internal static ManualLogSource Logger;

    /// <summary>Папка с данными пака.</summary>
    public static string DataFolder { get; private set; }

    /// <summary>Короткий отпечаток всех файлов данных: у двух игроков он должен совпадать.</summary>
    public static string DataHash { get; private set; }

    public override void Load()
    {
        Logger = Log;
        DataFolder = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "data");
        if (!Directory.Exists(DataFolder))
        {
            Log.LogError("Нет папки data рядом с DuoArsenal.dll: пак установлен не полностью");
            return;
        }
        DataHash = HashOf(DataFolder);
        bool liveEdit = Config.Bind("Dev", "LiveEdit", false, "Reread data/ewc while the game runs. Only for making the pack.").Value;

        var harmony = new Harmony(Id);
        Blocks.Attach();
        WeaponData.Load(liveEdit);
        ToolData.Load();
        PartTransforms.Attach(harmony);
        Models.Attach(harmony);
        Gadgets.Attach(harmony);
        FairHits.Attach(harmony, Config);
        Log.LogMessage($"DuoArsenal {PackVersion.Value}, data {DataHash}");
    }

    private static string HashOf(string folder)
    {
        using var sha = SHA256.Create();
        var all = new StringBuilder();
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
            all.Append(Path.GetRelativePath(folder, file).Replace('\\', '/')).Append(Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(file))));
        return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(all.ToString())))[..8].ToLowerInvariant();
    }
}
