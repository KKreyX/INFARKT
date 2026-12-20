using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LobbyManager : MonoBehaviour
{
    [System.Serializable]
    public class Side
    {
        public TMP_Text title, occupant;
        public GameObject firstPlate, secondPlate;
        public Button seat, ready;
        public TMP_Text first, second;
    }

    [System.Serializable]
    public class Choice
    {
        public ClassConfig config;
        public Button button;
    }

    public Side[] players;
    public Choice[] classes;
    public TMP_Text phase;
    public Button leave, send;
    public TMP_InputField input;
    public TMP_Text history;
    ScrollRect scroll;
    bool wasTyping;
    static readonly Color Mint = new Color32(121, 241, 182, 255);
    static readonly Color Coral = new Color32(255, 171, 175, 255);
    static readonly Color[] Team = { new Color32(147, 205, 184, 255), new Color32(223, 152, 144, 255) };

    GameClient client;
    LobbyGameState state = new LobbyGameState();
    int mine = -1;
    bool leaving;

    static readonly Color Ice = new Color32(210, 218, 196, 255);
    static readonly Color Pearl = new Color32(241, 232, 210, 255);
    static readonly Color Muted = new Color32(153, 182, 203, 255);
    static readonly Color Slate = new Color32(69, 76, 86, 255);
    static readonly Color Red = new Color32(133, 38, 58, 255);
    static readonly Color Ocean = new Color32(26, 43, 39, 248);
    static readonly Color Teal = new Color32(62, 97, 81, 255);

    void Start()
    {
        client = GameClient.Instance;
        var viewport = (RectTransform)history.transform.parent;
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = history.rectTransform;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30;
        input.onSubmit.AddListener(_ => SendChat());
        send.onClick.AddListener(SendChat);
        RenderChat();
        leave.onClick.AddListener(Leave);
        for (int i = 0; i < players.Length; i++)
        {
            int side = i;
            players[i].seat.onClick.AddListener(() => ChangeSeat(side));
            players[i].ready.onClick.AddListener(() => {
                if (mine == side && !state.Locked) client.SendReady(!state.playerReady[side]);
            });
        }
        foreach (var choice in classes)
        {
            var id = choice.config.classId;
            var title = choice.config.className;
            Caption(choice.button).text = title.Length > 15 ? title.Replace(" ", "\n") : title;
            choice.button.onClick.AddListener(() => {
                if (mine >= 0 && mine == state.Turn)
                    client.SendClassAction(state.Banning ? "ban" : "pick", id, state.step);
            });
        }
        if (client != null)
        {
            client.OnMessageReceived += Receive;
            client.OnDisconnected += Leave;
            client.OnConnectionFailed += Failed;
            if (client.LatestLobbyState != null) Receive(client.LatestLobbyState);
        }
        Refresh();
    }

    static TMP_Text Caption(Button button) => button.GetComponentInChildren<TMP_Text>(true);

    void ChangeSeat(int side)
    {
        if (!client || !client.IsConnected) return;
        int target = side == mine ? -1 : side;
        client.SendChangeRole(target < 0 ? "" : "player", target);
    }

    void Receive(NetworkMessage message)
    {
        if (leaving) return;
        if (message.type == "Chat") RenderChat();
        else if (message.type == "LobbyState")
        {
            var snapshot = JsonUtility.FromJson<LobbyStateMessage>(message.data);
            state = snapshot.gameState;
            mine = snapshot.currentPlayerSlot;
            Refresh();
        }
        else if (message.type == "StartGame")
        {
            leaving = true;
            var start = JsonUtility.FromJson<StartGameMessage>(message.data);
            GameDataManager.Instance.SetNetworkGameData(start.playerClasses,
                start.opponentClasses, start.playerNumber == 0);
            SceneFade.Go("GameScene");
        }
    }

    void Refresh()
    {
        bool connected = client && client.IsConnected && client.LatestLobbyState != null;
        phase.text = connected ? Instruction() : client ? "Подключение..." : "Выберите место";
        phase.color = state.Banning ? Coral : Ice;
        input.interactable = send.interactable = connected;
        for (int i = 0; i < players.Length; i++)
        {
            var side = players[i];
            bool occupied = state.playerExists[i], local = mine == i;
            bool ready = state.playerReady[i];
            side.title.text = state.Locked ? (local ? "Вы" : "Соперник") :
                i == 0 ? "Первый игрок" : "Второй игрок";
            side.title.color = Team[i];
            side.occupant.gameObject.SetActive(!state.Locked);
            side.occupant.text = !occupied ? "Свободно" : local ? "Ваше место" : "Занято";
            side.occupant.color = !occupied ? Mint : local ? Team[i] : Coral;
            side.seat.gameObject.SetActive(!state.Locked);
            side.seat.interactable = connected && !state.Locked && (!occupied || local);
            Caption(side.seat).text = local ? "Освободить место" :
                occupied ? "Соперник" : mine < 0 ? "Занять место" : "Перейти сюда";
            side.seat.image.color = !occupied ? new Color32(17, 101, 72, 255) :
                local ? new Color32(40, 78, 71, 255) : new Color32(123, 53, 65, 255);
            side.ready.gameObject.SetActive(occupied && !state.Locked);
            side.ready.interactable = local && !state.Locked;
            side.ready.image.color = ready ? new Color32(17, 107, 75, 255) :
                local ? new Color32(94, 47, 49, 255) : Slate;
            Caption(side.ready).text = local ? (ready ? "Отменить готовность" : "Готов") :
                (ready ? "Готов" : "Не готов");
            side.firstPlate.SetActive(state.Locked);
            side.secondPlate.SetActive(state.Locked);
            side.first.gameObject.SetActive(state.Locked);
            side.second.gameObject.SetActive(state.Locked);
            var picks = state.Picks(i);
            SetPick(side.first, picks[0], "Первый класс", Team[i]);
            SetPick(side.second, picks[1], "Второй класс", Team[i]);
        }
        foreach (var choice in classes)
        {
            var b = choice.button;
            int id = choice.config.classId;
            bool banned = state.Banned(id), picked = state.Taken(id);
            b.interactable = mine >= 0 && mine == state.Turn && !banned && !picked;
            b.image.color = Color.white;
            Caption(b).color = !state.Locked ? new Color32(192,186,172,255) : banned ? new Color32(255, 207, 211, 255) :
                picked ? new Color32(202, 206, 214, 255) : Pearl;
            var colors = b.colors;
            colors.normalColor = colors.disabledColor = !state.Locked ? new Color32(41,43,43,255) : banned ? Red : picked ? Slate : Ocean;
            colors.highlightedColor = colors.selectedColor = state.Banning ?
                new Color32(104, 49, 74, 255) : Teal;
            b.colors = colors;
        }
    }

    static void SetPick(TMP_Text label, int id, string empty, Color team)
    {
        label.text = id < 0 ? empty : CardLibrary.Instance.GetClassConfig(id).className;
        label.color = id < 0 ? Muted : team;
    }

    string Instruction()
    {
        if (mine < 0) return "Выберите место";
        if (!state.Locked)
        {
            if (!state.playerReady[mine]) return "Подтвердите готовность";
            return state.Seated ? "Ожидаем готовности соперника" : "Ожидаем второго участника";
        }
        if (state.Complete) return "Начинаем игру";
        if (state.Turn != mine) return state.Banning ? "Соперник запрещает класс" : "Соперник выбирает класс";
        return state.Banning ? "Запретите класс" : "Выберите класс";
    }

    void SendChat()
    {
        if (leaving || !client || !client.IsConnected || Input.GetKeyDown(KeyCode.Escape)) return;
        var text = input.text.Trim();
        if (text.Length == 0) return;
        client.SendMessage(new NetworkMessage { type = "Chat", data = text });
        input.SetTextWithoutNotify("");
        input.Select();
        input.ActivateInputField();
    }

    void RenderChat()
    {
        if (!client) return;
        var lines = new System.Text.StringBuilder();
        foreach (var msg in client.ChatHistory)
        {
            if (lines.Length > 0) lines.AppendLine();
            lines.Append(msg.sender == client.PlayerId ? "Вы: " : "Соперник: ").Append(msg.text);
        }
        history.richText = false;
        history.text = lines.ToString();
        history.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
            Mathf.Max(scroll.viewport.rect.height, history.preferredHeight + 4));
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 0f;
    }

    void Failed(string reason) => Leave();

    void Leave()
    {
        if (leaving) return;
        leaving = true;
        if (client) client.Disconnect();

        SceneFade.Go("MainMenu");
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (wasTyping || input.isFocused) input.DeactivateInputField();
            else Leave();
        }
        wasTyping = input.isFocused;
    }

    void OnDestroy()
    {
        if (!client) return;
        client.OnMessageReceived -= Receive;
        client.OnDisconnected -= Leave;
        client.OnConnectionFailed -= Failed;
    }
}


