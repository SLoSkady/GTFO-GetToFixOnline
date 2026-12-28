using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Player;
using UnityEngine;

/// <summary>
/// Болты напарника: сообщение о болте упаковываем в байты и распаковываем так же, как GTFO-API, и отдаём плагину от чужого имени.
/// Проверяем, что болт встаёт в стену, в тело врага, на пол и исчезает, когда хозяин его поднял. Нужен range.cs.
/// </summary>
public static class Script
{
    private const ulong Friend = 76561190000000001;
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    private static readonly Type Bolts = typeof(DuoArsenal.Models).Assembly.GetType("DuoArsenal.Bolts"), News = Bolts.GetNestedType("News", Any);
    private static int _bad;

    public static IEnumerator Run()
    {
        World.God();
        foreach (EnemyAgent old in World.Enemies()) World.Remove(old);
        var range = (Vector3[])Bench.Memory["range"];
        Vector3 from = range[0], way = range[1];
        World.Place(from, way);
        yield return World.Wield(InventorySlot.GearMelee);
        Bench.Log($"размер сообщения {Marshal.SizeOf(News)} байт");
        EnemyAgent enemy = World.Spawn(24, World.Floor(from + way * 5), -way);
        yield return 0.8f;
        enemy.Damage.HealthMax = enemy.Damage.Health = 500;

        World.Wall(from, out Vector3 wall, out Vector3 normal, out _);
        Send(0, 1, wall - normal * 0.08f, -normal);
        Dam_EnemyDamageLimb chest = World.Limb(enemy, "Chest");
        Send(1, 3, chest.transform.InverseTransformPoint(chest.GetComponent<Collider>().bounds.center), chest.transform.InverseTransformDirection(way), enemy, (byte)chest.m_limbID);
        yield return 0.3f;
        GameObject inWall = Look(0), inBody = Look(1);
        Check("болт в стене", inWall != null && Vector3.Distance(inWall.transform.position, wall) < 0.2f);
        Check("болт в груди врага", inBody != null && inBody.transform.IsChildOf(chest.transform) && Vector3.Distance(inBody.transform.position, chest.GetComponent<Collider>().bounds.center) < 0.1f);
        World.Me.FPSCamera.SetLookDirection((inBody.transform.position - World.Me.FPSCamera.Position).normalized);
        yield return 0.3f;
        Util.Shot("partner_bolts");
        World.Place(World.Floor(inWall.transform.position + normal * 0.6f), -normal);
        yield return 1.2f;
        Check("чужой болт я не подбираю", Look(0) != null);

        // Враг умер раньше, чем пришло сообщение о падении
        enemy.Damage.Health = 1;
        enemy.Damage.BulletDamage(50, World.Me, enemy.Position + Vector3.up, way, Vector3.up, false, 1, 1);
        yield return 0.5f;
        Vector3 floor = World.Floor(from + way * 5) + Vector3.up * 0.02f;
        Send(1, 2, floor + way * 0.3f, way);
        yield return 1.3f;
        GameObject onFloor = Look(1);
        Check("болт упал на пол", onFloor != null && Vector3.Distance(onFloor.transform.position, floor + way * 0.3f) < 0.05f);
        Send(0, 0, default, way);
        Send(1, 0, default, way);
        yield return 0.2f;
        Check("подняты, у меня исчезли", inWall == null && onFloor == null && Look(0) == null && Look(1) == null);
        Bench.Log(_bad == 0 ? "ВСЁ СОШЛОСЬ" : $"НЕ СОШЛОСЬ: {_bad}");
    }

    private static void Send(byte number, byte place, Vector3 tip, Vector3 way, EnemyAgent enemy = null, byte limb = 0)
    {
        object news = Activator.CreateInstance(News);
        News.GetField("Number").SetValue(news, number);
        News.GetField("Place").SetValue(news, place);
        News.GetField("Limb").SetValue(news, limb);
        News.GetField("Tip").SetValue(news, tip);
        News.GetField("Way").SetValue(news, way);
        if (enemy != null)
        {
            var packed = new pEnemyAgent();
            packed.Set(enemy);
            News.GetField("Enemy").SetValue(news, packed);
        }
        // Как в GTFO-API: структура -> байты -> по сети -> байты -> структура
        int size = Marshal.SizeOf(News);
        IntPtr memory = Marshal.AllocHGlobal(size), other = Marshal.AllocHGlobal(size);
        Marshal.StructureToPtr(news, memory, false);
        var bytes = new byte[size];
        Marshal.Copy(memory, bytes, 0, size);
        Marshal.Copy(bytes, 0, other, size);
        object arrived = Marshal.PtrToStructure(other, News);
        Marshal.FreeHGlobal(memory);
        Marshal.FreeHGlobal(other);
        Bolts.GetMethod("Show", Any).Invoke(null, new[] { (object)Friend, arrived });
    }

    private static GameObject Look(byte number)
    {
        var all = (IDictionary)Bolts.GetField("All", Any).GetValue(null);
        object key = (Friend, number);
        return all.Contains(key) ? (GameObject)all[key].GetType().GetField("Look").GetValue(all[key]) : null;
    }

    private static void Check(string what, bool good)
    {
        if (!good) _bad++;
        Bench.Log($"  {(good ? "ok" : "ПЛОХО")}: {what}");
    }
}
