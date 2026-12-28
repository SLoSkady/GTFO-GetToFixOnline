using CellMenu;
using DuoArsenal.TestBench;

/// <summary>Где сейчас игра: состояние, открытая страница меню, шаг заставки.</summary>
public static class Script
{
    public static object Run()
    {
        var gui = MainMenuGuiLayer.Current;
        Bench.Log("state: " + Util.State);
        Bench.Log("page: " + (gui == null ? "-" : gui.m_currentPageEnum.ToString()));
        if (gui?.PageIntro != null) Bench.Log("intro step: " + gui.PageIntro.m_step);
        Bench.Log("lobby: " + (SNetwork.SNet.IsInLobby ? SNetwork.SNet.Lobby.Name : "no") + ", master: " + SNetwork.SNet.IsMaster);
        Util.Shot("state");
        return null;
    }
}
