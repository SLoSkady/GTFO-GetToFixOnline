using System;
using System.Collections;
using System.Diagnostics;
using CellMenu;
using DuoArsenal.TestBench;
using LevelGeneration;
using Player;
using UnityEngine;

/// <summary>Из лобби на уровень: «Готово», «Опустить подъёмник», ускоренная генерация, пропуск поездки, ожидание управления.</summary>
public static class Script
{
    public static IEnumerator Run()
    {
        float start = Time.realtimeSinceStartup;
        string last = "";
        int frame = 0;
        while (GameStateManager.CurrentStateName != eGameStateName.InLevel && Time.realtimeSinceStartup - start < 50)
        {
            if (Util.State != last) Bench.Log($"{Time.realtimeSinceStartup - start:0.0} s: {last = Util.State}");
            if (GameStateManager.CurrentStateName == eGameStateName.Lobby)
            {
                var page = CM_PageLoadout.Current;
                if (!GameStateManager.IsPlayerReady(SNetwork.SNet.LocalPlayer)) { if (frame % 60 == 0) page.OnReadyButtonClicked(); }
                else if (frame % 60 == 30) Util.Click(page.m_dropButton);
            }
            else if (GameStateManager.CurrentStateName == eGameStateName.Generating && LG_Factory.Current != null && !LG_Factory.BuildDone && frame % 2 == 0)
            {
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 300 && !LG_Factory.BuildDone) LG_Factory.Current.Update();
            }
            else if (GameStateManager.CurrentStateName is eGameStateName.ReadyToStopElevatorRide or eGameStateName.StopElevatorRide && frame % 30 == 0)
                ElevatorRide.SkipPreReleaseSequence();
            frame++;
            yield return null;
        }
        Bench.Log($"{Time.realtimeSinceStartup - start:0.0} s: {Util.State}");
        if (GameStateManager.CurrentStateName != eGameStateName.InLevel) throw new Exception("Уровень ещё не готов: " + LG_Factory.Current.m_currentBatchName);
        yield return 1f;
        var me = PlayerManager.GetLocalPlayerAgent();
        Bench.Log($"player: alive {me.Alive}, position {me.Position.ToString()}, health {me.Damage.Health}/{me.Damage.HealthMax}, wielded {me.Inventory.WieldedItem?.PublicName}");
        Util.Shot("level");
        yield return 0.3f;
    }
}
