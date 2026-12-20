#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class GameClient
{
    GameServer lab;
    int side;
    public bool SandboxActive {get; private set;}
    public int SandboxSide => side;
    public bool UnlimitedPoints;
    public ServerGameState SandboxState => SandboxActive ? lab.gameState : null;
    public bool CanStartSandbox => !isConnected && !isConnecting &&
        (SandboxActive || SceneManager.GetActiveScene().name=="MainMenu");

    public void BeginSandbox(int[] ids)
    {
        if(!CanStartSandbox) return;
        if(!lab) lab=gameObject.AddComponent<GameServer>();
        lab.classConfigs.Clear();
        for(int i=0;i<4;i++)
        {
            var config=CardLibrary.Instance.GetClassConfig(ids[i]);
            lab.lobbyState.Picks(i/2)[i%2]=ids[i];
            var cards=config.GenerateAllCards();
            foreach(var c in cards) c.cardId=System.Guid.NewGuid().ToString("N");
            lab.classConfigs[ids[i]]=cards.ToArray();
        }
        lab.gameState=lab.BuildGameState();
        SandboxActive=true;
        SwitchSandbox(1);
    }

    ServerGameState Snapshot() => JsonUtility.FromJson<ServerGameState>(
        JsonUtility.ToJson(lab.gameState.ForPlayer(side)));

    public void SwitchSandbox(int id)
    {
        if(!SandboxActive || id<1 || id>2) return;
        side=id;
        lab.gameState.currentPlayerId=side;
        if(!GameDataManager.Instance) new GameObject("GameDataManager").AddComponent<GameDataManager>();
        GameDataManager.Instance.SetNetworkGameData(lab.lobbyState.Picks(side-1),lab.lobbyState.Picks(2-side),side==1);
        pendingGameState=Snapshot();
        SceneFade.Go("GameScene");
    }

    public void RefreshSandbox()
    {
        if(SandboxActive) OnGameStateReceived?.Invoke(Snapshot());
    }

    public void KillSandbox(BoardPosition pos)
    {
        if(!SandboxActive) return;
        lab.DevKill(side,pos);
        RefreshSandbox();
    }

    void SandboxAction(GameActionMessage action)
    {
        var state=lab.gameState;
        int points=state.GetPlayer(side).actionPoints;
        if(UnlimitedPoints) state.GetPlayer(side).actionPoints=100;
        lab.HandleGameAction(side,action);
        if(UnlimitedPoints) state.GetPlayer(side).actionPoints=points;
        if(state.currentPlayerId!=side) SwitchSandbox(state.currentPlayerId);
        else RefreshSandbox();
    }

    public void ExitSandbox()
    {
        if(!SandboxActive) return;
        Disconnect();
        GameDataManager.Instance.ResetGameData();
        SceneFade.Go("MainMenu");
    }
}
#endif

