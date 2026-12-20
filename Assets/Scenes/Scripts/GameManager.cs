using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Hand References")]
    public HandManager playerHand;
    public HandManager opponentHand;

    [Header("Deck UI")]
    public TextMeshProUGUI playerDeckCountText;
    public TextMeshProUGUI opponentDeckCountText;

    [Header("Turn & Board")]
    public TurnManager turnManager;
    public BoardManager boardManager;

    [Header("Player UI")]
    public TextMeshProUGUI playerHealthText;
    public TextMeshProUGUI playerActionPointsText;
    public TextMeshProUGUI opponentHealthText;
    public TextMeshProUGUI opponentActionPointsText;

    [SerializeField] private Button resetHandButton;
    [SerializeField] private Sprite actionPointsBackground;
    [SerializeField] private Sprite actionPointsFill;

    private ActionPointsView localPointsView;
    private ActionPointsView opponentPointsView;
    private ServerGameState currentState;
    private bool isInitialized = false;
    private int localPlayerId = 1;

    void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
        AttachHealth(boardManager.selfPortraitButton, playerHealthText);
        AttachHealth(boardManager.opponentPortraitButton, opponentHealthText);
        var canvas = playerHealthText.GetComponentInParent<Canvas>().rootCanvas;
        var background = canvas.transform.Find("Background");
        if (background)
        {
            var edges = MatchUI.Box(canvas.transform, "Vignette", 0, 0, 0, 0, Color.white);
            edges.SetSiblingIndex(background.GetSiblingIndex() + 1);
            edges.anchorMin = Vector2.zero;
            edges.anchorMax = Vector2.one;
            edges.offsetMin = edges.offsetMax = Vector2.zero;
            var image = edges.GetComponent<Image>();
            image.sprite = Resources.Load<Sprite>("TableEdges");
            image.raycastTarget = false;
        }
    }

    private static void AttachHealth(Button portrait, TextMeshProUGUI label)
    {
        var heart = MatchUI.Box(portrait.transform, "Health", -86, 0, 81, 81, Color.white);
        var image = heart.GetComponent<Image>();
        image.sprite = Resources.Load<Sprite>("VitalHeart");
        image.raycastTarget = false;
        var rect = label.rectTransform;
        rect.SetParent(heart, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
        rect.anchoredPosition = new Vector2(0, 4);
        rect.sizeDelta = new Vector2(64, 46);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.fontSize = 29;
        label.color = Color.white;
        label.raycastTarget = false;
    }

    void Start()
    {
        if (resetHandButton != null)
            resetHandButton.onClick.AddListener(OnResetHandClicked);

        if (GameDataManager.Instance == null || !GameDataManager.Instance.IsNetworkGame) return;

        GameClient.Instance.OnGameStateReceived += OnGameStateReceived;
        var pending = GameClient.Instance.GetPendingGameState();
        if (pending != null) OnGameStateReceived(pending);
    }

    private void OnGameStateReceived(ServerGameState state)
    {
        if (state == null) return;
        if (!isInitialized) InitializeFromState(state);
        else UpdateGameState(state);
        boardManager.eternalSleepUI.RefreshIndicators();
        boardManager.cardPreviewUI.RefreshSpell();
        if (state.Winner != 0 && !finished)
        {
            if (conceding && state.Winner==3-localPlayerId) { finished=true; ExitMatch(); }
            else ShowResult(state.Winner);
        }
    }

    private BattleJournal journal;
    public bool HistoryOpen => journal != null && journal.IsOpen;
    private bool finished;

    private void ShowResult(int winner)
    {
        bool won = winner == localPlayerId;
        bool draw = winner == ServerGameState.Draw;
        finished = true;
        if(escapePanel) escapePanel.gameObject.SetActive(false);
        journal?.Close();
        boardManager.DeactivateCurrent();
        boardManager.eternalSleepUI.Hide();
        turnManager.endTurnButton.interactable = false;
        var canvas = playerHealthText.GetComponentInParent<Canvas>().rootCanvas;
        var veil = MatchUI.Box(canvas.transform, "Match result", 0, 0, 0, 0, new Color32(3, 6, 9, 222));
        veil.anchorMin = Vector2.zero;
        veil.anchorMax = Vector2.one;
        Color color = draw ? Color.white : won ? CardView.Friendly : new Color32(227, 106, 102, 255);
        MatchUI.Label(veil, draw ? "Ничья" : won ? "Победа" : "Поражение", 0, 65, 900, 108).color = color;
        MatchUI.Box(veil, "Rule", 0, -24, 380, 2, color);
        var back = MatchUI.Action(veil, "Главное меню", 0, -115, ExitMatch);
        back.Select();
    }

    private void ExitMatch()
    {
        if (GameClient.Instance) GameClient.Instance.Disconnect();

        if (GameDataManager.Instance) GameDataManager.Instance.ResetGameData();
        SceneFade.Go("MainMenu");
    }

    public void InitializeFromState(ServerGameState state)
    {
        currentState = state;
        isInitialized = true;

        localPlayerId = GameDataManager.Instance.IsLocalPlayerOne ? 1 : 2;

        if (boardManager != null) 
        {
            boardManager.SetLocalPlayerId(localPlayerId);
            boardManager.UpdateAvatars(localPlayerId);
        }

        playerHand.SetPlayerId(localPlayerId);
        opponentHand.SetPlayerId(localPlayerId == 1 ? 2 : 1);

        if (localPlayerId == 2) boardManager.SwapSlots();

        if (actionPointsBackground != null && actionPointsFill != null && boardManager != null)
        {
            if (boardManager.selfPortraitButton != null && playerActionPointsText != null)
                localPointsView = ActionPointsView.Create(boardManager.selfPortraitButton, playerActionPointsText,
                    actionPointsBackground, actionPointsFill, true);
            if (boardManager.opponentPortraitButton != null && opponentActionPointsText != null)
                opponentPointsView = ActionPointsView.Create(boardManager.opponentPortraitButton, opponentActionPointsText,
                    actionPointsBackground, actionPointsFill, false);
        }

        UpdateHands(state);
        boardManager.UpdateBoard(state.board);
        journal = new BattleJournal(this, playerHealthText.GetComponentInParent<Canvas>().rootCanvas.transform, localPlayerId);
        journal.Receive(null,state);
        turnManager.SetCurrentPlayer(state.currentPlayerId);
        turnManager.SetRound(state.round);
        UpdateUI();
    }

    public void UpdateGameState(ServerGameState newState)
    {
        bool handWasReset = !currentState.GetPlayer(localPlayerId).hasResetHand &&
            newState.GetPlayer(localPlayerId).hasResetHand;
        var previous = currentState;
        currentState = newState;
        if (handWasReset && boardManager != null)
        {
            boardManager.DeactivateCurrent();
            boardManager.cardPreviewUI?.Hide();
            boardManager.StartDefaultMode();
        }
        UpdateUI();
        UpdateHands(newState);
        boardManager.UpdateBoard(newState.board, newState.lastCardHit);
        journal?.Receive(previous,newState);
        turnManager.SetCurrentPlayer(newState.currentPlayerId);
        turnManager.SetRound(newState.round);
        
        if (boardManager.eternalSleepUI != null && boardManager.eternalSleepUI.panel.activeSelf)
        {
            boardManager.eternalSleepUI.RefreshCurrentView();
        }
    }

    private void UpdateHands(ServerGameState state)
    {
        playerHand.UpdateHand(state.GetPlayer(localPlayerId).hand, playerDeckCountText?.transform.parent);
        opponentHand.UpdateHand(state.GetPlayer(3 - localPlayerId).hand, opponentDeckCountText?.transform.parent);

        playerHand.SetInteractable(true);
        playerHand.SetFace(true);
        opponentHand.SetInteractable(false);
        opponentHand.SetFace(false);
    }

    public void UpdateUI()
    {
        if (currentState == null) return;

        var local = localPlayerId == 1 ? currentState.player1 : currentState.player2;
        var opponent = localPlayerId == 1 ? currentState.player2 : currentState.player1;

        if (resetHandButton != null)
        {
            resetHandButton.gameObject.SetActive(!local.hasResetHand);
            resetHandButton.interactable = currentState.currentPlayerId == localPlayerId && local.CanResetHand();
        }

        if (playerHealthText) playerHealthText.text = local.health.ToString();
        if (localPointsView == null && playerActionPointsText) playerActionPointsText.text = $"ОД: {local.actionPoints}/5";
        if (opponentHealthText) opponentHealthText.text = opponent.health.ToString();
        if (opponentPointsView == null && opponentActionPointsText) opponentActionPointsText.text = $"ОД: {opponent.actionPoints}/5";
        if (playerDeckCountText) playerDeckCountText.text = local.deck.Count.ToString();
        if (opponentDeckCountText) opponentDeckCountText.text = opponent.deck.Count.ToString();
    }

    private void OnResetHandClicked()
    {
        if (currentState == null || currentState.currentPlayerId != localPlayerId ||
            !currentState.GetPlayer(localPlayerId).CanResetHand()) return;

        var client = GameClient.Instance;
        if (client != null && client.IsConnected)
            client.SendGameAction(new GameActionMessage { actionType = "ResetHand" });
    }

    RectTransform escapePanel;
    bool conceding;
    public bool MenuOpen => escapePanel && escapePanel.gameObject.activeSelf;

    void EscapeMenu()
    {
        if(conceding) return;
        if(boardManager.eternalSleepUI.IsOpen) {boardManager.eternalSleepUI.Hide();return;}
        if(HistoryOpen){journal.Close();return;}
        if(MenuOpen){escapePanel.gameObject.SetActive(false);return;}
        if(!escapePanel)
        {
            var root=playerHealthText.GetComponentInParent<Canvas>().rootCanvas;
            escapePanel=MatchUI.Box(root.transform,"Match menu",0,0,0,0,new Color32(2,7,12,212));
            escapePanel.anchorMin=Vector2.zero;
            escapePanel.anchorMax=Vector2.one;
            var frame=MatchUI.Box(escapePanel,"Menu",0,0,780,400,new Color32(11,28,34,252));
            MatchUI.Label(frame,"Меню матча",0,126,660,52);
            MatchUI.Label(frame,"При выходе вам засчитают поражение. Вернуться нельзя.",0,40,740,23);
            MatchUI.Action(frame,"Продолжить",-154,-72,EscapeMenu);
            var leave=MatchUI.Action(frame,"Сдаться и выйти",154,-72,()=>
            {
#if UNITY_EDITOR
                if(GameClient.Instance.SandboxActive){ GameClient.Instance.ExitSandbox(); return; }
#endif
                if(conceding) return;
                conceding=true;
                GameClient.Instance.Concede();
            });
            leave.image.color=new Color32(99,41,48,255);
        }
        escapePanel.gameObject.SetActive(true);
    }
    RectTransform waitPanel;
    TMP_Text waitLabel;
    private void LateUpdate()
    {
        var link = GameClient.Instance;
        if (!SceneFade.Busy && !finished && isInitialized && link && !link.IsConnected)
        {
            ExitMatch();
            return;
        }
        if (link && link.Paused && !finished && isInitialized)
        {
            if (!waitPanel)
            {
                var canvas = playerHealthText.GetComponentInParent<Canvas>().rootCanvas;
                waitPanel = MatchUI.Box(canvas.transform,"Reconnect",0,0,0,0,new Color32(2,10,14,227));
                waitPanel.anchorMin=Vector2.zero;
                waitPanel.anchorMax=Vector2.one;
                waitLabel=MatchUI.Label(waitPanel,"",0,0,1100,46);
                waitLabel.rectTransform.sizeDelta=new Vector2(1100,260);
            }
            waitPanel.SetAsLastSibling();
            waitPanel.gameObject.SetActive(true);
            int sec=link.Seconds;
            waitLabel.text=$"Ожидание соперника\n{sec/60:00}:{sec%60:00}";
        }
        else if(waitPanel) waitPanel.gameObject.SetActive(false);
        if (!finished && isInitialized && !SceneFade.Busy && Input.GetKeyDown(KeyCode.Escape) &&
            (!boardManager.SacrificeUI || boardManager.SacrificeUI.CancelFrame!=Time.frameCount))
        {
            if(boardManager.ChoosingTarget){boardManager.DeactivateCurrent();boardManager.StartDefaultMode();}
            else EscapeMenu();
        }
        if(MenuOpen) escapePanel.SetAsLastSibling();
        if (currentState == null) return;
        localPointsView?.Display(currentState.GetPlayer(localPlayerId).actionPoints, boardManager.PreviewActionPointCost);
        opponentPointsView?.Display(currentState.GetPlayer(3 - localPlayerId).actionPoints, 0);
    }

    public ServerGameState GetCurrentState() => currentState;
    public bool IsGameInitialized() => isInitialized;

    void OnDestroy()
    {
        if (resetHandButton != null) resetHandButton.onClick.RemoveListener(OnResetHandClicked);
        if (GameClient.Instance != null)
            GameClient.Instance.OnGameStateReceived -= OnGameStateReceived;
        if (Instance == this) Instance = null;
    }
}
