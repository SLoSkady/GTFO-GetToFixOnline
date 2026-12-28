using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using AssetShards;
using GameData;
using Gear;
using GTFO.API;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DuoArsenal;

/// <summary>
/// Свои 3D-модели оружия. tools/models.py заранее превращает скачанную модель в файл data/models/имя.dam (сетки и
/// картинки), а здесь из него собирается деталь, какую ждёт игра. За основу берётся родная деталь: её скелет, анимации
/// стрельбы и перезарядки, хват рук. Её собственные сетки убираются, наши вешаются на те же кости.
/// Собирается при первом появлении оружия, дальше игра копирует готовое.
/// </summary>
public static class Models
{
    private const string Prefix = "DuoArsenal/", MagSuffix = "_mag";

    /// <summary>Имена наших отдельных кусков (болт, тетива) и точек внутри модели начинаются с этого.</summary>
    public const string Mark = "DA_";

    // Поворот правой кисти на пистолетной рукоятке, как у родных прикладов (Stock_Precision_2_GripAlign)
    private static readonly Quaternion Grip = new(-0.50f, 0.47f, 0.55f, 0.47f);

    private static readonly Dictionary<string, string> Files = new();
    private static readonly Dictionary<string, Transform> Ready = new(); // собранные образцы: само оружие и его магазин
    private static GameObject _shelf;
    private static int _refreshed;

    internal static void Attach(Harmony harmony)
    {
        string folder = Path.Combine(Plugin.DataFolder, "models");
        if (!Directory.Exists(folder)) return;
        foreach (string file in Directory.GetFiles(folder, "*.dam")) Files[Path.GetFileNameWithoutExtension(file)] = file;
        harmony.Patch(AccessTools.Method(typeof(GearPartSpawner.PartSpawnData), nameof(GearPartSpawner.PartSpawnData.LoadAssets)),
            prefix: new HarmonyMethod(typeof(Models), nameof(BeforeLoad)));
        Plugin.Logger.LogInfo($"Свои модели: {Files.Count}");
    }

    // Игра собирается взять деталь: к этому моменту загружены файлы всех деталей оружия, в том числе родной основы
    private static void BeforeLoad(GearPartSpawner.PartSpawnData __instance)
    {
        string wanted = __instance.general?.Model;
        if (wanted == null || !wanted.StartsWith(Prefix) || AssetAPI.ContainsAsset(wanted)) return;
        string name = wanted[Prefix.Length..];
        if (name.EndsWith(MagSuffix)) name = name[..^MagSuffix.Length];
        try { Build(name); }
        catch (Exception e) { Plugin.Logger.LogError($"Модель {name} не собралась: {e}"); }
    }

    /// <summary>Отдельный кусок собранной модели: болт, граната. "strela/Bolt", "gl6_mag/Cartridge1".</summary>
    public static GameObject Piece(string path)
    {
        string[] split = path.Split('/');
        return Ready.TryGetValue(split[0], out Transform model) ? (Find(model, Mark + split[1], false) ?? Find(model, split[1], false))?.gameObject : null;
    }

    /// <summary>
    /// Для подгонки пака: собрать модель заново из свежего файла, не перезапуская игру. Новая модель появится, когда оружие
    /// соберут ещё раз. Подхватывает всё, кроме новых видов точек: их список лежит в блоках.
    /// </summary>
    public static void Refresh(string name, string file)
    {
        string fresh = $"{name}#{++_refreshed}";
        Files[fresh] = file;
        void Rename(GearPartGeneralData general, string suffix)
        {
            string known = general?.Model ?? "";
            if (known == Prefix + name + suffix || known.StartsWith(Prefix + name + "#") && known.EndsWith(suffix) && known.EndsWith(MagSuffix) == (suffix != ""))
                general.Model = Prefix + fresh + suffix;
        }
        foreach (GearFrontPartDataBlock block in GearFrontPartDataBlock.GetAllBlocks()) Rename(block.General, "");
        foreach (GearMagPartDataBlock block in GearMagPartDataBlock.GetAllBlocks()) Rename(block.General, MagSuffix);
    }

    private static void Build(string name)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        (JsonNode head, byte[] data) = Read(Files[name]);
        string basePath = GearFrontPartDataBlock.GetBlock((uint)head["front"]).General.Model;
        GameObject origin = AssetShardManager.GetLoadedAsset(basePath, false)?.TryCast<GameObject>()
            ?? throw new InvalidOperationException("нет родной детали " + basePath);

        if (_shelf == null)
        {
            _shelf = new GameObject("DuoArsenal_Models");
            _shelf.SetActive(false);
            Object.DontDestroyOnLoad(_shelf);
        }
        GameObject model = Object.Instantiate(origin, _shelf.transform, false);
        model.name = name;
        Place(model.transform, Vector3.zero, Quaternion.identity);
        model.transform.localScale = Vector3.one;

        // Родные сетки убираем, материал корпуса остаётся образцом для наших
        var keep = head["keep"].AsArray().Select(k => (string)k).ToHashSet();
        MeshRenderer body = null;
        float largest = 0;
        MeshRenderer[] old = model.GetComponentsInChildren<MeshRenderer>(true).ToArray();
        foreach (MeshRenderer part in old)
        {
            float size = part.GetComponent<MeshFilter>()?.sharedMesh is { } mesh && part.sharedMaterial != null
                && part.sharedMaterial.HasProperty("_IsCustomGearMaterial") ? mesh.bounds.size.sqrMagnitude : 0;
            if (size > largest) (body, largest) = (part, size);
        }
        if (body == null) throw new InvalidOperationException("у родной детали нет материала оружия");
        Material sample = body.sharedMaterial;
        Transform root = body.transform.parent;
        int layer = body.gameObject.layer;
        foreach (MeshRenderer part in old.Where(part => !keep.Contains(part.name)))
        {
            Object.DestroyImmediate(part.GetComponent<MeshFilter>());
            Object.DestroyImmediate(part);
        }

        var paints = new Dictionary<string, Material>();
        foreach (var (number, look) in head["materials"].AsObject()) paints[number] = Paint(sample, look, data, name);

        JsonObject pivots = head["pivots"].AsObject(); // куски, которые крутятся: стволы, барабан
        Vector3 Pivot(string piece) => pivots[piece] is JsonArray at ? new Vector3((float)at[0], (float)at[1], (float)at[2]) : Vector3.zero;

        // Магазин и патроны в нём: отдельная деталь. Её начало совпадает с началом оружия, поэтому сдвигов не нужно
        GameObject mag = null;
        Transform InMag(string piece)
        {
            if (mag == null)
            {
                mag = new GameObject(name + MagSuffix) { layer = layer };
                mag.transform.SetParent(_shelf.transform, false);
            }
            return piece == "mag" ? mag.transform : Child(mag.transform, piece, layer);
        }

        foreach (JsonNode part in head["meshes"].AsArray())
        {
            string key = (string)part["bone"];
            bool inMag = key == "mag" || key.StartsWith("Cartridge"), named = key.Contains('@');
            Transform parent = root;
            if (inMag) parent = InMag(key);
            else if (named) // кусок с именем: его находит и двигает наш код
            {
                string[] halves = key.Split('@');
                parent = Child(halves[1] == "" ? root : Find(model.transform, halves[1]), Mark + halves[0], layer);
                Place(parent, Pivot(halves[0]), Quaternion.identity);
            }
            else if (key != "") parent = Find(model.transform, key);

            // Сетка магазина и патрона лежит прямо на их объекте: там её ищет игра
            GameObject holder = parent.gameObject;
            if (!inMag || holder.GetComponent<MeshFilter>() != null)
            {
                holder = new GameObject(Mark + "mesh") { layer = layer };
                holder.transform.SetParent(parent, false);
                if (!inMag && !named) Place(holder.transform, Vector3.zero, Quaternion.identity);
            }
            holder.AddComponent<MeshFilter>().sharedMesh = Shape(part, data, $"{name} {key}");
            holder.AddComponent<MeshRenderer>().sharedMaterial = paints[part["material"].ToString()];
        }

        foreach (var (point, place) in head["points"].AsObject())
            Point(model.transform, root, point, place.AsArray().Select(n => (float)n).ToArray(), (bool)head["ownHand"]);
        if (mag != null)
        {
            Transform holder = Child(Find(model.transform, "a_Mag"), Mark + "Mag", layer);
            Place(holder, Pivot("mag"), Quaternion.identity);
            AssetAPI.RegisterAsset(Prefix + name + MagSuffix, mag);
            Ready[name.Split('#')[0] + MagSuffix] = mag.transform;
        }
        AssetAPI.RegisterAsset(Prefix + name, model);
        Ready[name.Split('#')[0]] = model.transform;
        Plugin.Logger.LogInfo($"Модель {name}: {(string)head["credit"]}, собрана за {clock.ElapsedMilliseconds} мс");
    }

    /// <summary>Точки, к которым игра крепит прицел, фонарь, руки и вспышку. Заданы в пространстве оружия.</summary>
    private static void Point(Transform model, Transform root, string point, float[] place, bool ownHand)
    {
        var where = new Vector3(place[0], place[1], place[2]);
        Quaternion? turn = place.Length > 3 ? Quaternion.Euler(place[3], place[4], place[5]) : null;
        if (point == "LeftHand" || point == "RightHand" && ownHand) // рука ездит вместе с анимацией родной детали, наша точка сдвинута относительно неё
        {
            Transform hand = Find(model, point);
            Place(Child(hand, Mark + point, 0), where, turn.HasValue ? turn.Value * hand.rotation : hand.rotation);
        }
        else if (point == "RightHand") Place(Child(root, Mark + point, 0), where, turn.HasValue ? turn.Value * Grip : Grip);
        else if (Find(model, point, false) is { } known) Place(known, where, turn ?? known.rotation);
        else Place(Child(root, Mark + point, 0), where, turn ?? Quaternion.identity);
    }

    private static void Place(Transform what, Vector3 where, Quaternion turn)
    {
        what.position = where;
        what.rotation = turn;
    }

    private static Transform Child(Transform parent, string name, int layer)
    {
        if (parent.Find(name) is { } known) return known;
        var child = new GameObject(name) { layer = layer };
        child.transform.SetParent(parent, false);
        return child.transform;
    }

    // Кости у разных деталей названы то a_Mag, то a_mag, то rig:a_Mag
    private static Transform Find(Transform model, string name, bool must = true)
    {
        foreach (Transform one in model.GetComponentsInChildren<Transform>(true))
            if (one.name[(one.name.IndexOf(':') + 1)..].Equals(name, StringComparison.OrdinalIgnoreCase)) return one;
        return must ? throw new InvalidOperationException("у родной детали нет точки " + name) : null;
    }

    // ---------------------------------------------------------------- файл .dam

    private static (JsonNode, byte[]) Read(string path)
    {
        byte[] file = File.ReadAllBytes(path);
        if (Encoding.ASCII.GetString(file, 0, 4) != "DAM1") throw new InvalidDataException("это не файл модели");
        int length = BitConverter.ToInt32(file, 4);
        JsonNode head = JsonNode.Parse(Encoding.UTF8.GetString(file, 8, length));
        byte[] data = new byte[(int)head["length"]];
        using var packed = new ZLibStream(new MemoryStream(file, 8 + length, file.Length - 8 - length), CompressionMode.Decompress);
        for (int at = 0, got; at < data.Length; at += got)
            if ((got = packed.Read(data, at, data.Length - at)) == 0) throw new InvalidDataException("файл модели обрезан");
        return (head, data);
    }

    private static Mesh Shape(JsonNode part, byte[] data, string name)
    {
        int points = (int)part["points"];
        JsonArray at = part["at"].AsArray();
        var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
        if (points > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.vertices = Copy<Vector3>(data, (int)at[0], points);
        mesh.normals = Copy<Vector3>(data, (int)at[1], points);
        mesh.uv = Copy<Vector2>(data, (int)at[2], points);
        mesh.triangles = Copy<int>(data, (int)at[3], (int)part["indices"]);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static unsafe Il2CppStructArray<T> Copy<T>(byte[] data, int at, int count) where T : unmanaged
    {
        var array = new Il2CppStructArray<T>(count);
        long size = (long)count * sizeof(T);
        if (at + size > data.Length) throw new InvalidDataException("сетка выходит за конец файла");
        fixed (byte* from = &data[at]) Buffer.MemoryCopy(from, (byte*)array.Pointer + 4 * IntPtr.Size, size, size);
        return array;
    }

    private static Material Paint(Material sample, JsonNode look, byte[] data, string name)
    {
        var paint = new Material(sample) { name = name, hideFlags = HideFlags.HideAndDontSave };
        paint.SetTexture("_MainTex", Picture(look["color"], data, false));
        paint.SetTexture("_MetallicGlossMap", Picture(look["metal"], data, true));
        paint.SetTexture("_BumpMap", look["normal"] is { } bumps ? Picture(bumps, data, true) : null);
        bool glows = look["glow"] != null;
        paint.SetFloat("_EnableEmissive", glows ? 1 : 0);
        if (glows)
        {
            paint.EnableKeyword("ENABLE_EMISSIVE");
            paint.SetTexture("_EmissiveMap", Picture(look["glow"], data, false));
            paint.SetColor("_EmissiveColor", Color.white * (float)look["glowPower"]);
        }
        return paint;
    }

    private static unsafe Texture2D Picture(JsonNode look, byte[] data, bool linear)
    {
        int size = (int)look["size"], at = (int)look["at"], length = (int)look["length"];
        TextureFormat format = (string)look["format"] switch { "bc7" => TextureFormat.BC7, "dxt5" => TextureFormat.DXT5, _ => TextureFormat.DXT1 };
        var picture = new Texture2D(size, size, format, true, linear) { anisoLevel = 8, hideFlags = HideFlags.HideAndDontSave };
        if (at + (long)length > data.Length) throw new InvalidDataException("картинка выходит за конец файла");
        fixed (byte* from = &data[at]) picture.LoadRawTextureData((IntPtr)from, length);
        picture.Apply(false, true);
        return picture;
    }
}
