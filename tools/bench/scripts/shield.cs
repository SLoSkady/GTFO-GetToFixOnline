using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using LevelGeneration;
using Player;
using SNetwork;
using UnityEngine;

/// <summary>
/// Складной щит 47127. Аргументы: «use» поставить, поднять, заряд и подписи; «own» свои пули и молот; «break» что остаётся от
/// сломанного; «capture» снимок уровня для входа игрока; «door:НОМЕР:СЕКУНД:СКОЛЬКО[:far]» враги против щита в узком проёме
/// (far: игрок ушёл далеко); «cover» спасает ли присевшего за щитом.
/// </summary>
public static class Script
{
    private const uint Id = 47127;
    private static BarrierInstance _shield;

    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        foreach (EnemyAgent old in World.Enemies()) World.Remove(old);
        foreach (string arg in Bench.Args)
        {
            Clear();
            yield return 0.4f;
            Bench.Log("## " + arg);
            string[] a = arg.Split(':');
            switch (a[0])
            {
                case "use": yield return Use(); break;
                case "own": yield return Own(); break;
                case "break": yield return Break(); break;
                case "capture": yield return Capture(); break;
                case "door": yield return Door(uint.Parse(a[1]), float.Parse(a[2]), int.Parse(a[3]), a.Length > 4); break;
                case "cover": yield return Cover(); break;
            }
        }
        Clear();
    }

    private static void Clear()
    {
        foreach (BarrierInstance old in UnityEngine.Object.FindObjectsOfType<BarrierInstance>()) ItemReplicationManager.DeSpawn(old.Replicator);
    }

    private static InventorySlotAmmo Charge => PlayerBackpackManager.LocalBackpack.AmmoStorage.ClassAmmo;

    private static IEnumerator Spawn(Vector3 position, Vector3 look)
    {
        _shield = null;
        ItemReplicationManager.SpawnItem(new pItemData { itemID_gearCRC = Id }, null, ItemMode.Instance, position, Quaternion.LookRotation(look), World.Me.CourseNode, World.Me);
        for (int i = 0; i < 40 && _shield == null; i++) { yield return 0.1f; _shield = UnityEngine.Object.FindObjectsOfType<BarrierInstance>().FirstOrDefault(); }
        if (_shield == null) throw new Exception("Щит не появился");
        yield return 0.3f;
    }

    private static IEnumerator Look(Vector3 at)
    {
        for (int k = 0; k < 10; k++) { World.Me.FPSCamera.SetLookDirection((at - World.Me.FPSCamera.Position).normalized); yield return null; }
    }

    /// <summary>Держать кнопку, пока щит не появится или не исчезнет.</summary>
    private static IEnumerator Hold(bool appear)
    {
        float start = Time.time;
        Keys.Hold(InputAction.Use);
        while (Time.time - start < 4 && UnityEngine.Object.FindObjectsOfType<BarrierInstance>().Any() != appear) yield return null;
        Keys.Release(InputAction.Use);
        float took = Time.time - start;
        yield return 0.5f;
        _shield = UnityEngine.Object.FindObjectsOfType<BarrierInstance>().FirstOrDefault();
        Bench.Log($"  {(appear ? "установка" : "подъём")}: {(_shield != null == appear ? $"готово за {took:0.0} с" : "НЕ ВЫШЛО")}, заряд {Charge.AmmoInPack:0.0} из {Charge.AmmoMaxCap:0}, штук {Charge.BulletsInPack}");
    }

    private static IEnumerator Use()
    {
        yield return World.Equip(Id);
        var tool = World.Item.Cast<BarrierFirstPerson>();
        Vector3 way = World.LongestLine(World.Me.Position, out _), side = Vector3.Cross(Vector3.up, way), home = World.Me.Position;
        for (int k = 0; k < 10; k++) { World.Me.FPSCamera.SetLookDirection((way + Vector3.down * 0.9f).normalized); yield return null; }
        yield return 0.6f;
        Bench.Log($"  в руках {tool.PublicName}, расходник {tool.m_isConsumable}, можно держать {tool.CanWield}, поставить {tool.m_lastCanPlace}, подсказка «{tool.m_interactPlaceItem.InteractionMessage}», белый куб виден {tool.transform.Find("Cube")?.gameObject.activeInHierarchy}");
        Util.Shot("shield_hold");
        yield return 0.3f;
        yield return Hold(true);
        if (_shield == null) yield break;
        Bench.Log($"  прочность {_shield.Health:0}, до меня {Vector3.Distance(_shield.transform.position, World.Me.Position):0.0} м, подпись «{_shield.m_interactPickup.InteractionMessage}», держать {_shield.m_interactPickup.InteractDuration:0.0} с");
        Util.Shot("shield_front");
        yield return 0.3f;
        World.Place(World.Floor(_shield.transform.position - way * 2.4f + side * 1.6f), way);
        yield return 0.4f;
        yield return Look(_shield.transform.position + Vector3.up * 0.4f);
        Util.Shot("shield_side");
        yield return 0.3f;
        // побитый щит возвращает меньше
        _shield.ApplyDamage(50);
        yield return 0.4f;
        Util.Shot("shield_worn");
        yield return 0.3f;
        Bench.Log($"  после 50 урона: прочность {_shield.Health:0}, подпись «{_shield.m_interactPickup.InteractionMessage}»");
        _shield.ApplyDamage(25);
        yield return 0.4f;
        Util.Shot("shield_failing");
        yield return 0.3f;
        World.Place(World.Floor(_shield.transform.position - way * 1.1f), way);
        yield return 0.4f;
        yield return Look(_shield.transform.position + Vector3.up * 0.4f);
        yield return 0.3f;
        yield return Hold(false);
        // без заряда не ставится
        World.Place(World.Floor(World.Me.Position - way * 1f), way);
        Charge.AmmoInPack = 40;
        for (int k = 0; k < 10; k++) { World.Me.FPSCamera.SetLookDirection((way + Vector3.down * 0.9f).normalized); yield return null; }
        yield return 0.4f;
        Bench.Log($"  заряд 40 из нужных 50: поставить можно {tool.m_lastCanPlace}");
        World.FullAmmo();
        for (int n = 0; n < 4; n++)
        {
            World.Place(World.Floor(home + way * (4 + 4 * n)), way);
            for (int k = 0; k < 10; k++) { World.Me.FPSCamera.SetLookDirection((way + Vector3.down * 0.9f).normalized); yield return null; }
            yield return 0.3f;
            int before = UnityEngine.Object.FindObjectsOfType<BarrierInstance>().Count;
            Keys.Hold(InputAction.Use);
            for (float t = 0; t < 1.6f && UnityEngine.Object.FindObjectsOfType<BarrierInstance>().Count == before; t += Time.deltaTime) yield return null;
            Keys.Release(InputAction.Use);
            yield return 0.4f;
        }
        Bench.Log($"  подряд с полного заряда: щитов {UnityEngine.Object.FindObjectsOfType<BarrierInstance>().Count}, заряд {Charge.AmmoInPack:0.0}");
        World.Place(home, way);
    }

    private static IEnumerator Own()
    {
        Vector3 way = World.LongestLine(World.Me.Position, out _);
        foreach (uint gun in new uint[] { 30, 47111, 47113 })
        {
            Clear();
            yield return 0.3f;
            yield return Spawn(World.Floor(World.Me.Position + way * (gun == 47111 ? 4 : 1.6f)), way);
            yield return World.Equip(gun);
            var weapon = World.Item.Cast<BulletWeapon>();
            float before = _shield.Health;
            for (int i = 0; i < 2; i++)
            {
                weapon.SetCurrentClip(weapon.GetMaxClip());
                yield return Look(_shield.transform.position + Vector3.up * 0.55f);
                Keys.Tap(InputAction.Fire, 2);
                yield return 0.7f;
            }
            Bench.Log($"  {weapon.PublicName}: выстрелов 2, прочность {before:0} -> {_shield.Health:0}");
        }
        Clear();
        yield return 0.3f;
        yield return Spawn(World.Floor(World.Me.Position + way * 1.6f), way);
        yield return World.Wield(InventorySlot.GearMelee);
        World.Place(World.Floor(_shield.transform.position - way * 1.1f), way);
        yield return 0.3f;
        yield return Look(_shield.transform.position + Vector3.up * 0.6f);
        float start = _shield.Health;
        Keys.Tap(InputAction.Fire, 2);
        yield return 1.4f;
        Bench.Log($"  {World.Item.PublicName}: прочность {start:0} -> {_shield.Health:0}");
    }

    private static IEnumerator Break()
    {
        Vector3 way = World.LongestLine(World.Me.Position, out _);
        yield return Spawn(World.Floor(World.Me.Position + way * 3f), way);
        yield return Look(_shield.transform.position + Vector3.up * 0.4f);
        _shield.ApplyDamage(95);
        yield return 0.5f;
        Bench.Log($"  прочность {_shield.Health:0}: стоит {_shield.m_dmgs[0].GetComponent<Collider>().bounds.max.y - _shield.transform.position.y > 0.8f}, преграда {_shield.m_navMeshObstacle.enabled && _shield.m_navMeshObstacle.gameObject.activeInHierarchy}");
        _shield.ApplyDamage(20);
        float start = Time.time;
        yield return 0.8f;
        Util.Shot("shield_broken");
        Bench.Log($"  сломан: жив {_shield.Alive}, преграда {_shield.m_navMeshObstacle.enabled}, поднять можно {_shield.m_interactPickup.IsActive}");
        while (_shield != null && Time.time - start < 6) yield return null;
        Bench.Log($"  исчез через {Time.time - start:0.0} с: {_shield == null}");
    }

    private static IEnumerator Capture()
    {
        Vector3 way = World.LongestLine(World.Me.Position, out _);
        yield return Spawn(World.Floor(World.Me.Position + way * 3f), way);
        SNet.Capture.CaptureGameState(eBufferType.Migration_A);
        yield return 1f;
        Bench.Log($"  снимок со щитом сделан, буфер есть {SNet.Capture.GotBuffer(eBufferType.Migration_A)}, щит на месте {_shield != null}");
        Clear();
        yield return 0.5f;
        SNet.Capture.CaptureGameState(eBufferType.Migration_A);
        yield return 1f;
        Bench.Log("  снимок после уборки щита сделан: ошибки смотри в LogOutput.log");
    }

    private static IEnumerator Door(uint kind, float seconds, int count, bool far)
    {
        Vector3 home = World.Me.Position;
        LG_WeakDoor door = UnityEngine.Object.FindObjectsOfType<LG_WeakDoor>().Where(d => d.name.Contains("4x4"))
            .OrderBy(d => Vector3.Distance(d.transform.position, Bench.Memory.TryGetValue("doorway", out object m) ? (Vector3)m : home)).First();
        Vector3 p = door.transform.position, f = door.transform.forward;
        Bench.Memory["doorway"] = p;
        if (Vector3.Dot(home - p, f) > 0) f = -f;
        World.Place(World.Floor(p - f * 4f), f);
        yield return 0.5f;
        for (int i = 0; i < 20 && door.LastStatus != eDoorStatus.Destroyed; i++) { door.AttemptDamage(eDoorDamageType.MeleeWeaponHeavy, World.Me.Position, World.Me); yield return 0.15f; }
        yield return 0.8f;
        yield return Spawn(World.Floor(p), f);
        World.Me.FPSCamera.SetLookDirection((f + Vector3.down * 0.1f).normalized);
        var pack = new List<EnemyAgent>();
        Vector3 side = Vector3.Cross(Vector3.up, f);
        for (int i = 0; i < count; i++) pack.Add(World.Spawn(kind, World.Floor(p + f * (7 + i / 2) + side * (i % 2 - 0.5f)), -f, AgentMode.Agressive));
        yield return 0.4f;
        if (far) World.Place(home, -f);
        World.Blocked();
        float start = Time.time, next = 3, broken = -1, first = -1;
        int through = 0;
        while (Time.time - start < seconds)
        {
            yield return null;
            float now = Time.time - start;
            if (broken < 0 && (_shield == null || !_shield.Alive)) broken = now;
            int over = pack.Count(e => e != null && e.Alive && Vector3.Dot(e.Position - p, f) < -0.5f);
            if (over > 0 && first < 0) first = now;
            through = Math.Max(through, over);
            if (broken >= 0 && now > broken + 4) break;
            if (now < next) continue;
            next += 3;
            Bench.Log($"  {now:0} с: прочность {(_shield == null ? 0 : _shield.Health):0}, прошли {over}");
            if (next < 8) Util.Shot("shield_door");
        }
        Bench.Log($"  итог, враг {kind} x{count}: {(broken < 0 ? "щит цел" : $"щит сломан на {broken:0.0} с")}, {(first < 0 ? "никто не прошёл" : $"первый прошёл на {first:0.0} с")}, всего прошли {through}, урон мне {World.Blocked():0.0}");
        foreach (EnemyAgent enemy in pack) World.Remove(enemy);
        World.Place(home, f);
        yield return 0.5f;
    }

    /// <summary>Присевший игрок и четверо стрелков в десяти метрах: сколько урона доходит со щитом и без него.</summary>
    private static IEnumerator Cover()
    {
        Vector3 way = World.LongestLine(World.Me.Position, out _), side = Vector3.Cross(Vector3.up, way), home = World.Me.Position;
        Keys.Hold(InputAction.Crouch);
        yield return 0.6f;
        foreach (bool with in new[] { false, true })
        {
            if (with) yield return Spawn(World.Floor(home + way * 0.9f), way);
            var pack = new List<EnemyAgent>();
            for (int i = 0; i < 4; i++) pack.Add(World.Spawn(11, World.Floor(home + way * 11 + side * (i * 1.5f - 2.2f)), -way, AgentMode.Agressive));
            yield return 0.5f;
            World.Blocked();
            for (float t = 0; t < 14; t += Time.deltaTime)
            {
                if (Vector3.Distance(World.Me.Position, home) > 0.4f) World.Place(home, way);
                yield return null;
            }
            Bench.Log($"  {(with ? "за щитом" : "без щита")}: за 14 с урон {World.Blocked():0.0} из 25 здоровья, щит {(_shield == null ? "нет" : _shield.Health.ToString("0"))}, присел {World.Me.Locomotion.m_currentStateEnum}");
            foreach (EnemyAgent enemy in pack) World.Remove(enemy);
            yield return 1f;
        }
        Keys.Release(InputAction.Crouch);
    }
}
