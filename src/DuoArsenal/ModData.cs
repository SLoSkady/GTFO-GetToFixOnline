using System;
using System.IO;
using System.Reflection;
using EWC.API;
using ExtraToolCustomization.ToolData;

namespace DuoArsenal;

/// <summary>Свойства нашего оружия для ExtraWeaponCustomization: у мода есть готовый вход для чужих папок.</summary>
internal static class WeaponData
{
    public static void Load(bool liveEdit)
    {
        string folder = Path.Combine(Plugin.DataFolder, "ewc");
        if (Directory.Exists(folder)) DataAPI.ReadDirectory(folder, liveEdit);
    }
}

/// <summary>
/// Наши мины и турели для ExtraToolCustomization. Официального входа для чужих папок у мода нет, поэтому зовём его
/// собственный метод чтения файла. Если в новой версии мода метод переименуют, в логе будет понятная ошибка.
/// </summary>
internal static class ToolData
{
    public static void Load()
    {
        ReadAll<MineData>("mine");
        ReadAll<SentryData>("sentry");
    }

    private static void ReadAll<T>(string kind) where T : IToolData
    {
        string folder = Path.Combine(Plugin.DataFolder, "etc", kind);
        if (!Directory.Exists(folder)) return;
        try
        {
            _ = ToolDataManager.Current; // сначала мод читает свои файлы, потом добавляются наши
            MethodInfo read = typeof(ToolDataManager).GetMethod("ReadFileContent", BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new MissingMethodException("ToolDataManager.ReadFileContent");
            foreach (string file in Directory.GetFiles(folder, "*.json"))
                read.MakeGenericMethod(typeof(T)).Invoke(null, new object[] { file, File.ReadAllText(file) });
        }
        catch (Exception e) { Plugin.Logger.LogError($"ExtraToolCustomization не принял наши данные ({kind}): {e}"); }
    }
}
