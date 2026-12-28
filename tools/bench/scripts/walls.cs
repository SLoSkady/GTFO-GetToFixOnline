using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Agents;
using DuoArsenal.TestBench;
using Enemies;
using Gear;
using HarmonyLib;
using LevelGeneration;
using Player;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Бьют ли враги сквозь стены (нужен range.cs). Стена это обычный куб на слое стен, поставленный точно между врагом и игроком.
/// Аргументы: «size» размеры мишени игрока и снарядов; «arm:ВРАГ:ДАЛЬНОСТЬ:ТОЛЩИНА:ВЫСОТА:РАЗ» удары рукой, толщина 0 значит без стены;
/// «tongue:ВРАГ:ДАЛЬНОСТЬ:ТОЛЩИНА:ВЫСОТА:РАЗ:ПОЗЖЕ» язык, стена вырастает через ПОЗЖЕ секунд после его выстрела, как будто игрок шагнул за угол;
/// «graze:СНАРЯД» снаряды без доворота летят мимо игрока на разном расстоянии от оси тела;
/// «hide:СНАРЯД:СКОРОСТЬ:ГЛУБИНА:РАЗ:СТЕНА» пока снаряд летит, игрок бежит с открытого места за край стены на ГЛУБИНУ, стена в СТЕНА м от него;
/// «corner:arm|tongue:ВРАГ:ДАЛЬНОСТЬ:ГЛУБИНА:РАЗ:СТЕНА» враг начал удар, игрок убегает за край стены на ГЛУБИНУ;
/// «through:ВРАГ:ДО СТЕНЫ:ТОЛЩИНА:РАЗ» стрелок стоит вплотную к стене и стреляет очередью в игрока за ней;
/// «door:ВРАГ:СКОЛЬКО:СЕКУНД:ДО ДВЕРИ» враги ломятся в закрытую дверь сами, игрок стоит за ней, дверь не ломается;
/// «fight:СЕКУНД» обычная драка на открытом месте: шесть страйкеров, гигант и два шутера;
/// «rooms:МЕСТ:СЕКУНД:СЛУЧАЙ» драка в случайных местах уровня, в ответе каждый удар, который фикс не пустил, и что стояло между;
/// «chase:СЕКУНД:СЛУЧАЙ» игрок бегает по комнатам и за углы, враги гонятся за ним, ответ такой же;
/// «partner» и «me» перед «arm» и «tongue»: вместо игрока бьют бота, он для хоста такой же чужой игрок, как напарник;
/// «crouch» и «stand» перед другими: игрок сидит или стоит; «pole:ШИРИНА» вместо стены 4 м столб; «fix:on» и «fix:off» наш фикс. В ответе сколько ударов прошло и сколько из них сквозь стену.
/// </summary>
public static class Script
{
    private static readonly List<string> Hits = new(), Stops = new();
    private static Vector3 _from, _way, _side, _spot;
    private static EnemyAgent _enemy;
    private static PlayerAgent _bot; // кого бьют вместо игрока
    private static float _lost;
    private static GameObject _wall;
    private static bool _frozen, _reached;
    private static float _wide = 4;
    private static float _launched;
    private static int _through;
    private static string _landed = "";

    public static IEnumerator Run()
    {
        World.God();
        World.NoBots();
        foreach (EnemyAgent old in World.Enemies()) World.Remove(old);
        var range = (Vector3[])Bench.Memory["range"];
        (_from, _way) = (range[0], range[1]);
        _side = Vector3.Cross(Vector3.up, _way);
        var harmony = new Harmony("duoarsenal.bench.walls");
        harmony.PatchAll(typeof(Script));
        yield return World.Crouch(false);
        try
        {
            foreach (string arg in Bench.Args)
            {
                foreach (EnemyAgent old in World.Enemies()) World.Remove(old); // от прошлой проверки никого не осталось
                yield return 0.2f;
                Bench.Log("## " + arg);
                string[] a = arg.Split(':');
                switch (a[0])
                {
                    case "crouch": yield return World.Crouch(true); break;
                    case "stand": yield return World.Crouch(false); break;
                    case "partner": yield return Partner(); break;
                    case "me": _bot = null; break;
                    case "fix": Fix(a[1] == "on"); break;
                    case "pole": _wide = float.Parse(a[1]); break;
                    case "rooms": yield return Rooms(int.Parse(a[1]), float.Parse(a[2]), int.Parse(a[3])); break;
                    case "chase": yield return Chase(float.Parse(a[1]), int.Parse(a[2])); break;
                    case "fight": yield return Fight(float.Parse(a[1])); break;
                    case "size": yield return Size(); break;
                    case "corner": yield return Corner(a[1] == "arm", uint.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]), int.Parse(a[5]), float.Parse(a[6])); break;
                    case "through": yield return Through(uint.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]), int.Parse(a[4])); break;
                    case "door": yield return Door(uint.Parse(a[1]), int.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4])); break;
                    case "graze": yield return Graze(int.Parse(a[1])); break;
                    case "hide": yield return Hide(int.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]), int.Parse(a[4]), float.Parse(a[5])); break;
                    case "arm": yield return Attack(false, uint.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]), int.Parse(a[5])); break;
                    case "tongue": yield return Attack(true, uint.Parse(a[1]), float.Parse(a[2]), float.Parse(a[3]), float.Parse(a[4]), int.Parse(a[5]), a.Length > 6 ? float.Parse(a[6]) : 0); break;
                }
            }
        }
        finally
        {
            harmony.UnpatchSelf();
            Fix(true);
            if (_wall != null) UnityEngine.Object.Destroy(_wall);
            World.Remove(_enemy);
            foreach (PlayerAgent each in PlayerManager.PlayerAgentsInLevel) if (each != null && each.Owner.IsBot) each.GetComponent<PlayerAIBot>()?.SetEnabled(true);
            World.NoBots();
        }
    }

    // ---- кого бьют ----

    private static PlayerAgent Victim => _bot == null ? World.Me : _bot;

    private static IEnumerator Partner()
    {
        yield return World.NeedBot();
        _bot = World.Bot();
        foreach (PlayerAgent each in PlayerManager.PlayerAgentsInLevel) if (each != null && each.Owner.IsBot) each.GetComponent<PlayerAIBot>()?.SetEnabled(false);
        Hold();
        yield return 1f;
        float feet = _bot.Position.y;
        Bench.Log($"  напарник: глаза {_bot.EyePosition.y - feet:0.00} м, прицел врагов {_bot.AimTarget.position.y - feet:0.00}, цель языка {_bot.TentacleTarget.position.y - feet:0.00}, от точки тира {Vector3.Distance(_bot.Position, _from):0.0} м");
    }

    /// <summary>Вернуть того, кого бьют, на место. Если это бот, сам игрок стоит в 5 м позади него, туда руки не достают.</summary>
    private static void Hold()
    {
        if (_bot == null) { World.Place(_from, _way); return; }
        _bot.TryWarpTo(_bot.DimensionIndex, _from, _way, false);
        World.Place(World.Floor(_from - _way * 5), _way);
    }

    /// <summary>Сколько урона дошло с прошлого вопроса. Боту здоровье сразу возвращаем, иначе он упадёт.</summary>
    private static float Taken()
    {
        float mine = World.Blocked();
        if (_bot == null) return mine;
        float lost = _bot.Damage.HealthMax - _bot.Damage.Health;
        _bot.Damage.Health = _bot.Damage.HealthMax;
        return lost;
    }

    /// <summary>Включить или выключить исправление из мода на ходу, настройки в файле не меняются.</summary>
    private static void Fix(bool on)
    {
        Type fix = AccessTools.TypeByName("DuoArsenal.FairHits");
        AccessTools.Field(fix, "_walls").SetValue(null, on);
    }

    // ---- что записываем ----

    [HarmonyPatch(typeof(EnemyBehaviour), nameof(EnemyBehaviour.UpdateState)), HarmonyPrefix]
    private static bool Freeze() => !_frozen;

    [HarmonyPatch(typeof(ES_StrikerAttack), nameof(ES_StrikerAttack.OnAttackPerform)), HarmonyPostfix]
    private static void Launched() => _launched = Time.time;

    [HarmonyPatch(typeof(Dam_SyncedDamageBase), nameof(Dam_SyncedDamageBase.MeleeDamage)), HarmonyPrefix]
    private static void Arm(Dam_SyncedDamageBase __instance, float __0, Agent __1) => Note("рука", __instance, __0, __1);

    /// <summary>Удар рукой не пропустил мод: запомнить, что было между врагом и игроком.</summary>
    [HarmonyPatch(typeof(Dam_SyncedDamageBase), nameof(Dam_SyncedDamageBase.MeleeDamage)), HarmonyPostfix]
    private static void ArmStopped(Dam_SyncedDamageBase __instance, Agent __1, bool __runOriginal)
    {
        var enemy = __1 == null ? null : __1.TryCast<EnemyAgent>();
        var target = __instance.TryCast<Dam_PlayerDamageBase>();
        if (!__runOriginal && enemy != null && target != null) Stops.Add("рука " + Between(enemy, target.Owner));
    }

    [HarmonyPatch(typeof(MovingEnemyTentacleBase), nameof(MovingEnemyTentacleBase.CheckTargetInAttackTunnel)), HarmonyPostfix, HarmonyPriority(Priority.First)]
    private static void TongueReached(bool __result) => _reached = __result;

    /// <summary>То же для языка: сама игра считала, что он достал, а мод не согласился.</summary>
    [HarmonyPatch(typeof(MovingEnemyTentacleBase), nameof(MovingEnemyTentacleBase.CheckTargetInAttackTunnel)), HarmonyPostfix, HarmonyPriority(Priority.Last)]
    private static void TongueStopped(MovingEnemyTentacleBase __instance, bool __result)
    {
        if (!_reached || __result) return;
        string cut = "";
        for (int i = 1; i < __instance.m_splineLength; i++)
        {
            Vector3 a = __instance.GetSplinePoint(i - 1), b = __instance.GetSplinePoint(i);
            bool there = Physics.Linecast(a, b, out RaycastHit first, LayerManager.MASK_WORLD), back = Physics.Linecast(b, a, out RaycastHit second, LayerManager.MASK_WORLD);
            if (there || back) cut += $" {i}/{__instance.m_splineLength - 1}:{(there && back ? $"{Vector3.Distance(first.point, second.point):0.00} м" : "конец внутри")} {(there ? first : second).collider.name}";
        }
        Stops.Add($"язык {Between(__instance.m_owner, __instance.PlayerTarget)}; язык режет участки{cut}");
    }

    private static string Between(EnemyAgent enemy, PlayerAgent player)
    {
        string what = Physics.Linecast(enemy.EyePosition, player.EyePosition, out RaycastHit wall, LayerManager.MASK_WORLD) ? $"{wall.collider.name} в {Vector3.Distance(wall.point, player.EyePosition):0.0} м от игрока" : "с этой стороны ничего";
        return $"{enemy.EnemyData.name} в {Vector3.Distance(enemy.Position, player.Position):0.0} м, выше на {enemy.Position.y - player.Position.y:0.0}: {what}";
    }

    [HarmonyPatch(typeof(Dam_SyncedDamageBase), nameof(Dam_SyncedDamageBase.TentacleAttackDamage)), HarmonyPrefix]
    private static void Tongue(Dam_SyncedDamageBase __instance, float __0, Agent __1) => Note("язык", __instance, __0, __1);

    [HarmonyPatch(typeof(ProjectileBase), nameof(ProjectileBase.Collision)), HarmonyPrefix]
    private static void Landed(ProjectileBase __instance, Ray __0, RaycastHit __1)
        => _landed = $"{__1.collider.name} (слой {LayerMask.LayerToName(__1.collider.gameObject.layer)}) в {Vector3.Distance(__1.point, World.Me.Position):0.0} м от меня, агент {(__1.collider.GetComponent<IDamageable>()?.GetBaseAgent() == null ? "нет" : "есть")}";

    private static void Note(string kind, Dam_SyncedDamageBase target, float damage, Agent source)
    {
        var me = target.TryCast<Dam_PlayerDamageBase>();
        var enemy = source == null ? null : source.TryCast<EnemyAgent>();
        if (me == null || enemy == null) return;
        bool eye = Free(enemy.EyePosition, me.Owner.EyePosition), aim = Free(enemy.EyePosition, me.Owner.AimTarget.position);
        if (!eye && !aim) _through++;
        Hits.Add($"{kind} {damage:0.0}{(kind == "язык" ? $" через {Time.time - _launched:0.00} с" : "")} (глаза {(eye ? "видны" : "нет")}, грудь {(aim ? "видна" : "нет")})");
    }

    private static bool Free(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, LayerManager.MASK_WORLD) && !Physics.Linecast(b, a, LayerManager.MASK_WORLD);

    // ---- проверки ----

    private static IEnumerator Size()
    {
        foreach (bool crouch in new[] { false, true })
        {
            yield return World.Crouch(crouch);
            yield return 0.5f;
            Vector3 feet = World.Me.Position;
            Bench.Log($"  {(crouch ? "сидя" : "стоя")}: глаза {World.Me.EyePosition.y - feet.y:0.00} м, камера {World.Me.FPSCamera.Position.y - feet.y:0.00}, точка прицеливания врагов {World.Me.AimTarget.position.y - feet.y:0.00}, для языка {World.Me.TentacleTarget.position.y - feet.y:0.00}");
            foreach (Collider part in World.Me.GetComponentsInChildren<Collider>(true))
            {
                if (!part.enabled || !part.gameObject.activeInHierarchy) continue;
                Bounds box = part.bounds;
                Bench.Log($"    {part.name} слой {LayerMask.LayerToName(part.gameObject.layer)}, {part.GetIl2CppType().Name}: ширина {box.size.x:0.00} x {box.size.z:0.00}, от {box.min.y - feet.y:0.00} до {box.max.y - feet.y:0.00} м, получает урон {(part.GetComponent<IDamageable>() != null ? "да" : "нет")}");
            }
        }
        yield return World.Crouch(false);
        int kind = -1;
        foreach (GameObject prefab in ProjectileManager.Current.m_projectilePrefabs)
        {
            kind++;
            var shot = prefab == null ? null : prefab.GetComponent<ProjectileTargeting>();
            if (shot == null) continue;
            Bench.Log($"  снаряд {(ProjectileType)kind}: скорость {shot.Speed:0.0} м/с, доворот {shot.TargetStrength:0.00}, в начале {shot.m_initialTargetStrength:0.00} на {shot.m_initialTargetingDuration:0.00} с после {shot.m_targetingDelay:0.00} с, всегда {shot.m_alwaysFollowTarget}, урон {shot.m_maxDamage:0.0}, заражение {shot.m_maxInfection:0.00}, уворот ближе {shot.m_checkEvasiveDis:0.0} м, сосуды {prefab.GetComponentsInChildren<Collider>(true).Length}");
        }
    }

    private static IEnumerator Attack(bool tongue, uint kind, float distance, float thick, float high, int times, float late = 0)
    {
        World.Remove(_enemy);
        Hold();
        yield return 0.4f;
        _spot = World.Floor(_from + _way * distance);
        _frozen = true;
        _enemy = World.Spawn(kind, _spot, -_way, AgentMode.Agressive);
        yield return 0.8f;
        Stand();
        AgentAbility type = tongue && _enemy.AI.m_abilities.HasAbility(AgentAbility.Ranged) ? AgentAbility.Ranged : AgentAbility.Melee; // у страйкера язык в слоте удара
        EnemyAbility ability = _enemy.AI.m_abilities.GetAbility(type, 0);
        if (ability == null)
        {
            string all = string.Join(", ", Enum.GetValues(typeof(AgentAbility)).Cast<AgentAbility>().Where(t => _enemy.AI.m_abilities.HasAbility(t)));
            Bench.Log($"  такого удара у врага нет, есть: {all}");
            _frozen = false;
            yield break;
        }
        if (thick > 0 && !tongue) Wall(_from + _way * (distance / 2), thick, high);
        Hits.Clear();
        _through = 0;
        Taken();
        _lost = 0;
        int done = 0;
        for (int i = 0; i < times; i++)
        {
            Hold();
            if (_enemy.Locomotion.CurrentStateEnum != ES_StateEnum.PathMove) _enemy.Locomotion.ChangeState(ES_StateEnum.PathMove);
            for (int k = 0; k < 12; k++) { Stand(); yield return null; }
            int before = Hits.Count;
            _launched = 0;
            if (tongue) _enemy.Locomotion.StrikerAttack.ActivateState(Victim, type, 0);
            else _enemy.Locomotion.StrikerMelee.ActivateState(ability);
            float start = Time.time;
            string states = "";
            while (Time.time - start < 4)
            {
                if (!states.EndsWith(_enemy.Locomotion.CurrentStateEnum.ToString())) states += $" {Time.time - start:0.0}:{_enemy.Locomotion.CurrentStateEnum}";
                if (tongue && thick > 0 && _wall == null && _launched > 0 && Time.time - _launched >= late) Wall(_from + _way * 1f, thick, high);
                _lost += Taken();
                if (Time.time - start > 0.5f && _enemy.Locomotion.CurrentStateEnum is not (ES_StateEnum.StrikerMelee or ES_StateEnum.StrikerAttack)) break;
                yield return null;
            }
            if (Hits.Count > before) done++;
            else if (i == 0) Bench.Log($"    первая атака мимо: состояния{states}, выстрел языка {(_launched > 0 ? $"через {_launched - start:0.0} с" : "не был")}");
            if (tongue && _wall != null) { UnityEngine.Object.Destroy(_wall); _wall = null; }
        }
        _frozen = false;
        if (_wall != null) { UnityEngine.Object.Destroy(_wall); _wall = null; }
        Bench.Log($"  {_enemy.EnemyData.name}: попал {done} из {times}, из попаданий сквозь стену {_through}, урон {_lost + Taken():0.0}, расстояние {Vector3.Distance(_enemy.Position, Victim.Position):0.0} м, того, кого бьют, унесло на {Vector3.Distance(Victim.Position, _from):0.0} м");
        foreach (var group in Hits.GroupBy(h => h)) Bench.Log($"    {group.Count()} x {group.Key}");
    }

    /// <summary>Какой ширины мишень у игрока для снарядов: выстрелы мимо на разном расстоянии, само расстояние меряем по пути снаряда.</summary>
    private static IEnumerator Graze(int kind)
    {
        World.Place(_from, _way);
        yield return 0.6f;
        float height = World.Me.TentacleTarget.position.y - World.Me.Position.y;
        var results = new List<(float gap, bool hit)>();
        for (int i = 0; i < 40; i++)
        {
            World.Place(_from, _way);
            World.Blocked();
            float off = (i % 2 == 0 ? 1 : -1) * (0.16f + i * 0.008f);
            ProjectileManager.WantToFireTargeting((ProjectileType)kind, null, World.Me.Position + Vector3.up * height + _way * 4 + _side * off, -_way, 1, 0);
            float gap = -1;
            bool hit = false;
            for (float t = 0, began = Time.time; t < 0.55f * 14.5f / Mathf.Min(14.5f, 10); t = Time.time - began)
            {
                yield return null;
                if (World.Blocked() > 0) hit = true;
                foreach (ProjectileTargeting shot in ProjectileManager.Current.m_projectiles)
                {
                    if (shot == null || !shot.enabled || Vector3.Dot(shot.m_myPos - World.Me.Position, _way) < 1) continue;
                    Vector3 to = World.Me.Position - shot.m_myPos, way = shot.m_myFwd;
                    to.y = way.y = 0;
                    gap = Vector3.Cross(way.normalized, to).magnitude;
                }
            }
            results.Add((gap, hit));
        }
        results.Sort();
        float farHit = results.Where(r => r.hit).Select(r => r.gap).DefaultIfEmpty(-1).Max(), nearMiss = results.Where(r => !r.hit).Select(r => r.gap).DefaultIfEmpty(-1).Min();
        Bench.Log($"  40 выстрелов {(ProjectileType)kind} на высоте {height:0.00} м: попаданий {results.Count(r => r.hit)}, самое дальнее попадание в {farHit:0.000} м от оси тела, самый близкий промах в {nearMiss:0.000} м");
    }

    /// <summary>
    /// Игрок убегает за край стены, пока снаряд летит. Стрелок стоит в 12 м прямо перед исходным местом, стена в AHEAD метрах от игрока.
    /// Бег начинается в случайный момент полёта. Нечестное попадание: снаряд дольше 0,1 с не видел игрока и всё равно прилетел в него.
    /// </summary>
    private static IEnumerator Hide(int kind, float speed, float deep, int times, float ahead)
    {
        Vector3 start = World.Floor(_from + _side * 0.6f);
        var random = new System.Random(7);
        int hits = 0, blind = 0;
        string notes = "";
        Wall(_from + _way * ahead - _side * 2f, 0.3f, 3f); // край стены на линии тира, игрок в 60 см от него на виду
        for (int i = 0; i < times; i++)
        {
            World.Place(start, _way);
            yield return 0.35f;
            Vector3 muzzle = start + _way * 12 + Vector3.up * 1.5f;
            World.Blocked();
            ProjectileManager.WantToFireTargeting((ProjectileType)kind, World.Me, muzzle, -_way, 1, 0);
            float began = Time.time, unseen = 0, wait = (float)random.NextDouble() * 0.5f;
            ProjectileTargeting shot = null;
            for (float t = 0; t < 1.8f; t = Time.time - began)
            {
                World.Place(World.Floor(start - _side * Mathf.Clamp(speed * (t - wait), 0, 0.6f + deep)), _way);
                if (shot == null) foreach (ProjectileTargeting any in ProjectileManager.Current.m_projectiles) if (any != null && any.enabled) shot = any;
                if (World.Blocked() > 0)
                {
                    hits++;
                    if (unseen > 0.1f) { blind++; notes += $" {unseen:0.00}"; }
                    break;
                }
                if (shot != null && t > 0.1f && !shot.enabled) break;
                if (shot != null && !Free(shot.m_myPos, World.Me.EyePosition) && !Free(shot.m_myPos, World.Me.AimTarget.position)) unseen += Time.deltaTime;
                yield return null;
            }
        }
        UnityEngine.Object.Destroy(_wall);
        _wall = null;
        Bench.Log($"  снаряд {(ProjectileType)kind}, бег {speed} м/с на {deep} м за край, стена в {ahead} м: попал {hits} из {times}, вслепую из-за стены {blind}{(blind > 0 ? ", секунд без видимости:" + notes : "")}");
    }

    /// <summary>Настоящий угол: в момент выстрела языка (или начала удара рукой) игрок бежит со скоростью 6 м/с за край стены.</summary>
    private static IEnumerator Corner(bool arm, uint kind, float distance, float deep, int times, float ahead)
    {
        World.Remove(_enemy);
        Vector3 start = World.Floor(_from + _side * 0.5f);
        World.Place(start, _way);
        Wall(_from + _way * ahead - _side * 2f, 0.3f, 3f); // край стены на линии тира
        yield return 0.4f;
        _spot = World.Floor(start + _way * distance);
        _frozen = true;
        _enemy = World.Spawn(kind, _spot, -_way, AgentMode.Agressive);
        yield return 0.8f;
        AgentAbility type = !arm && _enemy.AI.m_abilities.HasAbility(AgentAbility.Ranged) ? AgentAbility.Ranged : AgentAbility.Melee;
        EnemyAbility ability = _enemy.AI.m_abilities.GetAbility(type, 0);
        Hits.Clear();
        _through = 0;
        World.Blocked();
        int done = 0;
        float reached = 0;
        for (int i = 0; i < times; i++)
        {
            World.Place(start, _way);
            if (_enemy.Locomotion.CurrentStateEnum != ES_StateEnum.PathMove) _enemy.Locomotion.ChangeState(ES_StateEnum.PathMove);
            for (int k = 0; k < 15; k++) { Stand(); yield return null; }
            int before = Hits.Count;
            _launched = 0;
            if (arm) _enemy.Locomotion.StrikerMelee.ActivateState(ability);
            else _enemy.Locomotion.StrikerAttack.ActivateState(World.Me, type, 0);
            float begin = Time.time, run = 0;
            while (Time.time - begin < 3)
            {
                if (arm || _launched > 0) run += Time.deltaTime * 6;
                World.Place(World.Floor(start - _side * Mathf.Clamp(run, 0, 0.5f + deep)), _way);
                if (Time.time - begin > 0.5f && _enemy.Locomotion.CurrentStateEnum is not (ES_StateEnum.StrikerMelee or ES_StateEnum.StrikerAttack)) break;
                yield return null;
            }
            if (Hits.Count > before) done++;
            reached = Vector3.Distance(_enemy.Position, World.Me.Position);
        }
        _frozen = false;
        UnityEngine.Object.Destroy(_wall);
        _wall = null;
        Bench.Log($"  {_enemy.EnemyData.name}, {(arm ? "рука" : "язык")}: игрок убежал за угол на {deep} м, попал {done} из {times}, из ударов сквозь стену {_through}, урон {World.Blocked():0.0}, расстояние в конце {reached:0.0} м");
        foreach (var group in Hits.GroupBy(h => h)) Bench.Log($"    {group.Count()} x {group.Key}");
    }

    /// <summary>Обычная драка без стен: урон игроку с исправлением и без него должен быть одного порядка.</summary>
    private static IEnumerator Fight(float seconds)
    {
        World.Place(_from, _way);
        yield return 0.3f;
        var pack = new List<EnemyAgent>();
        for (int i = 0; i < 9; i++) pack.Add(World.Spawn(i < 6 ? 13u : i == 6 ? 16u : 11u, World.Floor(_from + _way * (9 + i / 3 * 2) + _side * (i % 3 - 1) * 1.3f), -_way, AgentMode.Agressive));
        Hits.Clear();
        _through = 0;
        World.Blocked();
        yield return seconds;
        Bench.Log($"  за {seconds} с: урон {World.Blocked():0.0}, рук {Hits.Count(h => h[0] == 'р')}, языков {Hits.Count(h => h[0] == 'я')}, из них сквозь стену {_through}, живых {pack.Count(e => e != null && e.Alive)}");
        foreach (EnemyAgent enemy in pack) World.Remove(enemy);
        yield return 0.5f;
    }

    /// <summary>Игрок стоит в случайном месте, к нему бегут гиганты, бегуны и страйкеры. Ищем удары, которые фикс остановил зря.</summary>
    private static IEnumerator Rooms(int places, float seconds, int seed)
    {
        var random = new System.Random(seed);
        var nodes = AIGraph.AIG_CourseNode.s_allNodes;
        int allowed = 0;
        float damage = 0;
        Stops.Clear();
        for (int i = 0; i < places; i++)
        {
            var spots = nodes[random.Next(nodes.Count)].m_nodeCluster.m_reachableNodes;
            if (spots.Count < 30) { i--; continue; }
            Vector3 feet = World.Floor(spots[random.Next(spots.Count)].Position);
            World.Place(feet, _way);
            yield return 0.4f;
            var near = new List<Vector3>();
            for (int k = 0; k < spots.Count; k++) { Vector3 at = spots[k].Position; if (Vector3.Distance(at, feet) is > 4 and < 9) near.Add(at); }
            var pack = new List<EnemyAgent>();
            foreach (uint kind in new uint[] { 16, 16, 30, 13, 13, 13 })
                if (near.Count > 0) { Vector3 at = World.Floor(near[random.Next(near.Count)]); pack.Add(World.Spawn(kind, at, feet - at, AgentMode.Agressive)); }
            Hits.Clear();
            World.Blocked();
            int before = Stops.Count;
            for (float t = 0, began = Time.time; t < seconds; t = Time.time - began)
            {
                if (Vector3.Distance(World.Me.Position, feet) > 0.6f) World.Place(feet, _way);
                yield return null;
            }
            float took = World.Blocked();
            damage += took;
            int passed = Hits.Count - Stops.Skip(before).Count(stop => stop[0] == 'р'); // остановленная рука тоже записана в Hits, а язык нет
            allowed += passed;
            Bench.Log($"  место {i + 1}: дошло рук {Hits.Count(h => h[0] == 'р') - (Hits.Count - passed)}, языков {Hits.Count(h => h[0] == 'я')}, остановлено {Stops.Count - before}, урон {took:0}");
            foreach (EnemyAgent enemy in pack) World.Remove(enemy);
        }
        Bench.Log($"  всего дошло {allowed}, остановлено {Stops.Count}, урон {damage:0}");
        foreach (string stop in Stops) Bench.Log("    остановлен " + stop);
    }

    /// <summary>Игрок бежит от врагов по настоящим дорогам уровня: именно так в игре и прячутся за угол.</summary>
    private static IEnumerator Chase(float seconds, int seed)
    {
        var random = new System.Random(seed);
        var nodes = AIGraph.AIG_CourseNode.s_allNodes;
        var spots = nodes[random.Next(nodes.Count)].m_nodeCluster.m_reachableNodes;
        while (spots.Count < 150) spots = nodes[random.Next(nodes.Count)].m_nodeCluster.m_reachableNodes;
        Vector3 feet = World.Floor(spots[random.Next(spots.Count)].Position);
        World.Place(feet, _way);
        yield return 0.4f;
        var pack = new List<EnemyAgent>();
        Hits.Clear();
        Stops.Clear();
        World.Blocked();
        var road = new List<Vector3>();
        float ran = 0;
        for (float t = 0, began = Time.time; t < seconds; t = Time.time - began)
        {
            pack.RemoveAll(e => e == null || !e.Alive || Vector3.Distance(e.Position, feet) > 25);
            while (pack.Count < 6)
            {
                Vector3 at = World.Floor(spots[random.Next(spots.Count)].Position);
                if (Vector3.Distance(at, feet) is < 4 or > 14) { at = feet - _way * 5; if (!NavMesh.SamplePosition(at, out NavMeshHit free, 4, -1)) break; at = free.position; }
                pack.Add(World.Spawn(pack.Count < 3 ? 16u : pack.Count < 4 ? 30u : 13u, at, feet - at, AgentMode.Agressive));
            }
            while (road.Count == 0)
            {
                Vector3 goal = spots[random.Next(spots.Count)].Position;
                var path = new NavMeshPath();
                if (Vector3.Distance(goal, feet) is < 5 or > 25 || !NavMesh.CalculatePath(feet, goal, -1, path) || path.status != NavMeshPathStatus.PathComplete) { yield return null; continue; }
                foreach (Vector3 corner in path.corners) road.Add(corner);
            }
            Vector3 next = road[0] - feet;
            next.y = 0;
            float step = 4.5f * Time.deltaTime;
            if (next.magnitude <= step + 0.05f) { feet = World.Floor(road[0]); road.RemoveAt(0); }
            else feet = World.Floor(feet + next.normalized * step);
            ran += step;
            World.Place(feet, next.sqrMagnitude > 0.01f ? next.normalized : _way);
            yield return null;
        }
        int arms = Hits.Count(h => h[0] == 'р') - Stops.Count(stop => stop[0] == 'р'), blind = Hits.Count(h => h.Contains("глаза нет, грудь нет"));
        Bench.Log($"  бег {ran:0} м за {seconds} с: дошло рук {arms}, языков {Hits.Count(h => h[0] == 'я')}, остановлено {Stops.Count}, ударов без прямой видимости всего {blind}, урон {World.Blocked():0}");
        foreach (string stop in Stops) Bench.Log("    остановлен: " + stop);
        foreach (EnemyAgent enemy in pack) World.Remove(enemy);
        yield return 0.5f;
    }

    private static IEnumerator Through(uint kind, float gap, float thick, int times)
    {
        World.Remove(_enemy);
        World.Place(_from, _way);
        yield return 0.4f;
        Wall(_from + _way * 2.5f, thick, 3f);
        _spot = World.Floor(_from + _way * (2.5f + thick / 2 + gap));
        _frozen = true;
        _enemy = World.Spawn(kind, _spot, -_way, AgentMode.Agressive);
        yield return 0.8f;
        var gun = _enemy.AI.m_abilities.GetAbility(AgentAbility.Ranged, 0).Cast<EAB_ProjectileShooter>();
        World.Blocked();
        int shots = 0, inside = 0, beyond = 0;
        float damage = 0, ahead = -9;
        var known = new HashSet<IntPtr>();
        for (int i = 0; i < times; i++)
        {
            if (_enemy.Locomotion.CurrentStateEnum != ES_StateEnum.PathMove) _enemy.Locomotion.ChangeState(ES_StateEnum.PathMove);
            for (int k = 0; k < 10; k++) { Stand(); yield return null; }
            _enemy.Locomotion.ShooterAttack.ActivateState(World.Me, AgentAbility.Ranged, 0);
            for (float t = 0, began = Time.time; t < 6; t = Time.time - began)
            {
                if (t > 1 && _enemy.Locomotion.CurrentStateEnum != ES_StateEnum.ShooterAttack && !gun.m_firing) break;
                World.Place(_from, _way);
                damage += World.Blocked();
                foreach (ProjectileTargeting shot in ProjectileManager.Current.m_projectiles)
                {
                    if (shot == null || !known.Add(shot.Pointer)) continue;
                    shots++;
                    float past = Vector3.Dot(_wall.transform.position - shot.m_lastPos, _way) + thick / 2; // сколько от ближней к врагу грани стены
                    ahead = Mathf.Max(ahead, past);
                    if (past > thick) beyond++; else if (past > 0) inside++;
                }
                yield return null;
            }
        }
        yield return 0.5f;
        damage += World.Blocked();
        _frozen = false;
        UnityEngine.Object.Destroy(_wall);
        _wall = null;
        Bench.Log($"  {_enemy.EnemyData.name} в {gap} м от стены толщиной {thick}: выстрелов {shots}, родились внутри стены {inside}, за ней {beyond}, дуло дальше грани на {ahead:0.00} м, снаряд {gun.m_type}, очередь {gun.m_burstCount}, урон {damage:0.0}");
    }

    private static IEnumerator Door(uint kind, int count, float seconds, float gap)
    {
        LG_WeakDoor door = null;
        LG_WeakDoor_Destruction body = null;
        Vector3 at = Vector3.zero, near = Vector3.zero;
        foreach (LG_WeakDoor any in UnityEngine.Object.FindObjectsOfType<LG_WeakDoor>().OrderBy(d => Vector3.Distance(d.transform.position, _from)))
        {
            body = any.m_destructionComp.TryCast<LG_WeakDoor_Destruction>();
            if (body == null || body.m_isDestroyed || any.LastStatus != eDoorStatus.Closed) continue;
            (at, near) = (any.transform.position, any.transform.forward);
            if (Vector3.Distance(at + near * 5, _from) > Vector3.Distance(at - near * 5, _from)) near = -near;
            if (Physics.Raycast(at + Vector3.up + near * 0.8f, near, 4, LayerManager.MASK_WORLD) || Physics.Raycast(at + Vector3.up - near * 0.8f, -near, 5, LayerManager.MASK_WORLD)) continue;
            door = any;
            break;
        }
        if (door == null) { Bench.Log("  закрытой двери с местом по обе стороны нет"); yield break; }
        float full = body.m_health;
        Vector3 feet = World.Floor(at + near * gap), side = Vector3.Cross(Vector3.up, near);
        World.Place(feet, -near);
        yield return 0.5f;
        var pack = new List<EnemyAgent>();
        for (int i = 0; i < count; i++) pack.Add(World.Spawn(kind, World.Floor(at - near * 4 + side * (i - (count - 1) / 2f)), near, AgentMode.Agressive));
        Hits.Clear();
        _through = 0;
        World.Blocked();
        float total = 0, nearest = 99, muzzle = -99, eye = -99;
        int shots = 0, crossed = 0;
        var known = new HashSet<IntPtr>();
        for (float t = 0, began = Time.time; t < seconds; t = Time.time - began)
        {
            body.m_health = full; // дверь держим целой, чтобы видеть только то, что проходит сквозь неё
            if (Vector3.Distance(World.Me.Position, feet) > 0.25f) World.Place(feet, -near);
            total += World.Blocked();
            foreach (EnemyAgent enemy in pack)
            {
                if (enemy == null || !enemy.Alive) continue;
                float gone = Vector3.Dot(enemy.Position - at, -near); // сколько метров от двери до середины врага
                nearest = Mathf.Min(nearest, gone);
                if (gone < 3) eye = Mathf.Max(eye, Vector3.Dot(enemy.EyePosition - at, near));
                var gun = enemy.AI.m_abilities.GetAbility(AgentAbility.Ranged, 0)?.TryCast<EAB_ProjectileShooter>();
                if (gun != null && gone < 3) muzzle = Mathf.Max(muzzle, Vector3.Dot(gun.GetFireAlign().position - at, near));
            }
            foreach (ProjectileTargeting shot in ProjectileManager.Current.m_projectiles)
            {
                if (shot == null || !known.Add(shot.Pointer)) continue;
                shots++;
                if (Vector3.Dot(shot.m_lastPos - at, near) > 0) crossed++;
            }
            yield return null;
        }
        Bench.Log($"  {count} x {pack[0].EnemyData.name}, дверь {door.LastStatus}, игрок в {gap} м за ней, {seconds} с: урон сквозь дверь {total:0.0}, ударов по игроку {Hits.Count}");
        Bench.Log($"    середина врага не ближе {nearest:0.00} м к двери, глаза заходят за плоскость двери на {eye:0.00} м, дуло на {muzzle:0.00} м, выстрелов {shots}, из них родились уже за дверью {crossed}");
        foreach (var group in Hits.GroupBy(h => h)) Bench.Log($"    {group.Count()} x {group.Key}");
        foreach (EnemyAgent enemy in pack) World.Remove(enemy);
        yield return 0.5f;
    }

    /// <summary>Держать врага на месте лицом к игроку: его собственные шаги испортили бы замер.</summary>
    private static void Stand()
    {
        _enemy.AI.m_navMeshAgent.Warp(_spot);
        _enemy.transform.position = _spot;
        _enemy.Position = _spot;
        _enemy.TargetLookDir = -_way;
        _enemy.transform.rotation = Quaternion.LookRotation(-_way);
    }

    /// <summary>Стена поперёк линии тира: ширина 4 м, на слое обычных стен.</summary>
    private static void Wall(Vector3 at, float thick, float high)
    {
        if (_wall != null) UnityEngine.Object.Destroy(_wall);
        _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _wall.name = "bench wall";
        _wall.layer = LayerMask.NameToLayer("Default_NoGraph");
        _wall.transform.position = World.Floor(at) + Vector3.up * (high / 2);
        _wall.transform.rotation = Quaternion.LookRotation(_way);
        _wall.transform.localScale = new Vector3(_wide, high, thick);
        Physics.SyncTransforms();
    }
}
