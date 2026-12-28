using System;
using System.Collections;
using CellMenu;
using DuoArsenal.TestBench;
using GameData;
using SNetwork;
using UnityEngine;

/// <summary>
/// От запуска игры до приватного лобби: титульный экран, выбор рандауна в меню, экспедиция, лобби на одного.
/// Аргументы: номер рандауна, уровень (1 = A), номер экспедиции с нуля. Без аргументов это R1A1.
/// </summary>
public static class Script
{
    public static IEnumerator Run()
    {
        uint rundown = Bench.Args.Length > 0 ? uint.Parse(Bench.Args[0]) : 32u;
        var tier = (eRundownTier)(Bench.Args.Length > 1 ? int.Parse(Bench.Args[1]) : 1);
        int index = Bench.Args.Length > 2 ? int.Parse(Bench.Args[2]) : 0;
        float start = Time.realtimeSinceStartup;
        void Say(string text) => Bench.Log($"{Time.realtimeSinceStartup - start,5:0.0} s: {text}");

        for (; GameStateManager.CurrentStateName < eGameStateName.NoLobby; )
        {
            var intro = MainMenuGuiLayer.Current?.PageIntro;
            if (GameStateManager.CurrentStateName == eGameStateName.Offline && intro != null && intro.m_step == CM_IntroStep.WaitForInject)
            {
                Say("title screen passed");
                intro.EXT_PressInject(-1);
            }
            yield return 0.25f;
        }

        var gui = MainMenuGuiLayer.Current;
        var page = gui.PageRundownNew;
        yield return (Func<bool>)(() => page.m_cortexIntroIsDone && page.m_selectionIsRevealed);
        string key = RundownManager.GetLocalRundownKey(rundown);
        CM_RundownSelection pick = null;
        foreach (var item in page.m_rundownSelections) if (item.RundownKey == key) pick = item;
        Say($"menu is open, rundown {key}: {(pick != null ? "found" : "NOT FOUND")}");
        Util.Click(pick);
        yield return (Func<bool>)(() => page.m_rundownIsRevealed && !page.m_isRevealing);
        Say("rundown opened: " + page.m_currentRundownData?.name);
        yield return 0.5f;

        SNet.SessionHub.CreateHub(LobbyType.Private, true, SNet_SessionHub.eSessionType.Normal);
        yield return (Func<bool>)(() => GameStateManager.CurrentStateName == eGameStateName.Lobby);
        yield return 0.5f;
        RundownManager.MasterSelectActiveExpedition(eRundownKey.Local, tier, index, key, rundown);
        yield return 0.5f;
        gui.ChangePage(eCM_MenuPage.CMP_LOADOUT);
        yield return 2f;
        var exp = RundownManager.GetActiveExpeditionData();
        Say($"{Util.State}, in lobby {SNet.IsInLobby}, master {SNet.IsMaster}, '{exp.rundownKey.data}' {exp.tier} {exp.expeditionIndex}: {RundownManager.ActiveExpedition?.Descriptive?.PublicName}");
        Util.Shot("lobby");
        yield return 0.3f;
    }
}
