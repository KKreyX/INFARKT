using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public class MainMenuManager : MonoBehaviour
{
    [Header("Main Buttons")]
    public Button playButton;
    public Button classesButton;
    public Button rulesButton;
    public Button settingsButton;
    public Button exitButton;

    [Header("Play Submenu")]
    public GameObject playSubmenu;
    public Button createLobbyButton;
    public Button joinLobbyButton;

    public Button loreButton;
    public Button backButton;
    public TMP_Text notice;

    public Image focusWave;
    Button[] main, submenu;
    Button focused;
    Vector3 lastPointer = Vector3.positiveInfinity;
    float reveal;

    // Mouse and keyboard share the same selection so two labels never stay lit.
    void LateUpdate()
    {
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (events == null) return;
        var buttons = joinPanel.activeSelf ? joinActions : playSubmenu.activeSelf ? submenu : main;
        var pointer = Input.mousePosition;
        bool editing = joinPanel.activeSelf && events.currentSelectedGameObject == address.gameObject;
        GameObject hovered = null;
        if (editing || pointer != lastPointer)
        {
            lastPointer = pointer;
            foreach (var b in buttons)
            {
                if (!b.isActiveAndEnabled || !b.IsInteractable()) continue;
                if (!RectTransformUtility.RectangleContainsScreenPoint(
                        (RectTransform)b.transform, pointer)) continue;
                hovered = b.gameObject;
                break;
            }
            if (!editing && events.currentSelectedGameObject != hovered)
                events.SetSelectedGameObject(hovered);
        }
        if (!events.currentSelectedGameObject)
        {
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.Tab))
                buttons[0].Select();
            else if (Input.GetKeyDown(KeyCode.UpArrow))
                buttons[buttons.Length - 1].Select();
        }

        var selected = editing ? hovered : events.currentSelectedGameObject;
        var next = selected ? selected.GetComponent<Button>() : null;
        if (next && !(next.targetGraphic is TMP_Text)) next=null;
        if (next != focused)
        {
            focused = next;
            if (focused)
            {
                var label = (TMP_Text)focused.targetGraphic;
                var wave = focusWave.rectTransform;
                wave.SetParent(focused.transform, false);
                focusWave.enabled = true;
                wave.sizeDelta = new Vector2(Mathf.Clamp(label.preferredWidth + 90, 190, 526), 20);
                reveal = 0;
            }
        }
        float target = focused ? 1f : 0f;
        if (reveal == target) return;
        reveal = Mathf.MoveTowards(reveal, target, Time.unscaledDeltaTime / .16f);
        float t = Mathf.SmoothStep(0f, 1f, reveal);
        focusWave.canvasRenderer.SetAlpha(t);
        if (reveal == 0) focusWave.enabled = false;
        focusWave.rectTransform.localScale = new Vector3(.55f + .45f * t, 1, 1);
    }
    float noticeUntil;

    void Start()
    {
        var canvas = playButton.GetComponentInParent<Canvas>().rootCanvas;
        var veil = canvas.transform.Find("AbyssVeil");
        if (veil)
        {
            veil.GetComponent<Image>().sprite = Resources.Load<Sprite>("DeepWater");
            var currents = new GameObject("Light and plankton", typeof(RectTransform), typeof(CanvasRenderer), typeof(MenuCurrents));
            currents.layer = veil.gameObject.layer;
            var rect = (RectTransform)currents.transform;
            rect.SetParent(veil, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = Vector2.zero;
        }
        AddResume(canvas);
        joinActions = new[] { connectButton, joinBackButton };
        connectButton.onClick.AddListener(Connect);
        joinBackButton.onClick.AddListener(CloseJoin);
        address.onSubmit.AddListener(_ => Connect());
        address.onValueChanged.AddListener(_ => { if (!waiting) connectionStatus.text = ""; });
        submenu = new[] { createLobbyButton, joinLobbyButton, backButton };
        main = new[] { playButton, classesButton, rulesButton, loreButton, settingsButton, exitButton };
        playButton.onClick.AddListener(() => ShowPlay(true));
        backButton.onClick.AddListener(() => ShowPlay(false));
        foreach (var b in new[] { classesButton, rulesButton, loreButton, settingsButton })
            b.onClick.AddListener(ShowNotice);
        exitButton.onClick.AddListener(OnExitClicked);
        createLobbyButton.onClick.AddListener(OnCreateLobbyClicked);
        joinLobbyButton.onClick.AddListener(OnJoinLobbyClicked);
    }

    void ShowNotice()
    {
        notice.text = "Раздел в разработке";
        noticeUntil = Time.unscaledTime + 2.5f;
    }

    void ShowPlay(bool open)
    {
        notice.text = "";
        foreach (var b in main) b.gameObject.SetActive(!open);
        playSubmenu.SetActive(open);
        var events = UnityEngine.EventSystems.EventSystem.current;
        if (events != null)
        {
            events.SetSelectedGameObject(null);
            if (Input.GetMouseButtonUp(0) || Input.GetMouseButtonDown(0))
                lastPointer = Vector3.positiveInfinity;
            else
                (open ? createLobbyButton : playButton).Select();
        }
    }

    void Update()
    {
        if(SceneFade.Busy) return;
        if (noticeUntil > 0 && Time.unscaledTime >= noticeUntil)
        {
            noticeUntil = 0;
            notice.text = "";
        }
        if(returnButton) returnButton.gameObject.SetActive(matchAvailable && !joinPanel.activeSelf && !playSubmenu.activeSelf && !hosting);
        if (hosting)
        {
            if (Time.unscaledTime >= deadline || Input.GetKeyDown(KeyCode.Escape)) Failed(null);
            return;
        }
        if (joinPanel.activeSelf)
        {
            if (Input.GetKeyDown(KeyCode.Escape)) CloseJoin();
            else if (waiting && Time.unscaledTime >= deadline) Failed(null);
            else if (!waiting && Input.GetKeyDown(KeyCode.Tab))
            {
                if (address.isFocused) connectButton.Select();
                else { address.Select(); address.ActivateInputField(); }
            }
            return;
        }
        if (!playSubmenu.activeSelf) return;
        if (Input.GetKeyDown(KeyCode.Escape) || (Input.GetMouseButtonDown(0) &&
            !RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)playSubmenu.transform, Input.mousePosition)))
            ShowPlay(false);
    }

    private void OnExitClicked()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    bool hosting;

    private void OnCreateLobbyClicked()
    {
        if (waiting || hosting) return;
        // Создаем GameClient если его нет
        if (GameClient.Instance == null)
        {
            GameObject clientObj = new GameObject("GameClient");
            clientObj.AddComponent<GameClient>();
        }

        client = GameClient.Instance;
        hosting = true;
        createLobbyButton.interactable = joinLobbyButton.interactable = backButton.interactable = false;
        deadline = Time.unscaledTime + 12;
        StartCoroutine(StartLocal(false));
    }

    [Header("Join a lobby")]
    public GameObject joinPanel;
    public TMP_InputField address;
    public Button connectButton, joinBackButton;
    public TMP_Text connectionStatus;
    Button[] joinActions;
    GameClient client;
    bool waiting;
    float deadline;

    void OnJoinLobbyClicked()
    {
        if (hosting || waiting) return;
        client = GameClient.Instance;
        client.SetRemote();
        connectButton.interactable = address.interactable = true;
        playSubmenu.SetActive(false);
        joinPanel.SetActive(true);
        connectionStatus.text = "";
        lastPointer = Input.mousePosition;
        address.Select();
        address.ActivateInputField();
    }

    void CloseJoin()
    {
        if (waiting)
        {
            StopWaiting();
            client.Disconnect();
        }
        joinPanel.SetActive(false);
        ShowPlay(true);
        if (!Input.GetMouseButtonUp(0)) joinLobbyButton.Select();
    }

    static bool ValidAddress(string value)
    {
        var parts = value.Split('.');
        if (parts.Length != 4) return false;
        foreach (var part in parts)
            if (part.Length == 0 || part.Length > 3 ||
                (part.Length > 1 && part[0] == '0') ||
                !byte.TryParse(part, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out _)) return false;
        return true;
    }

    void Connect()
    {
        if (waiting || !joinPanel.activeSelf) return;
        var ip = address.text.Trim();
        if (!ValidAddress(ip))
        {
            ShowError("Проверьте адрес");
            return;
        }
        if (!client || client.IsConnected || client.IsConnecting)
        {
            ShowError("Не удалось подключиться");
            return;
        }
        connectionStatus.color = new Color32(124, 234, 229, 255);
        connectionStatus.text = "Подключение...";
        connectButton.interactable = address.interactable = false;
        BeginConnection(ip);
    }

    void BeginConnection(string ip)
    {
        waiting = true;
        deadline = Time.unscaledTime + 10f;
        client.OnConnected += Joined;
        client.OnConnectionFailed += Failed;
        client.OnDisconnected += ConnectionLost;
        client.ConnectToServer(ip);
    }

    bool matchAvailable;
    async void WatchMatch()
    {
        while(this && client && client.HasTicket)
        {
            bool available=await client.CheckMatch();
            if(!this) return;
            matchAvailable=available;
            await System.Threading.Tasks.Task.Delay(2500);
        }
        if(this) matchAvailable=false;
    }

    bool returning;
    Button returnButton;
    void AddResume(Canvas canvas)
    {
        client=GameClient.Instance;
        if(!client || !client.HasTicket) return;
        var rect=new GameObject("Return to match",typeof(RectTransform),typeof(Image),typeof(Button)).GetComponent<RectTransform>();
        rect.SetParent(canvas.transform,false);
        rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one;
        rect.anchoredPosition=new Vector2(-48,-44);
        rect.sizeDelta=new Vector2(365,72);
        rect.gameObject.SetActive(false);
        WatchMatch();
        returnButton=rect.GetComponent<Button>();
        returnButton.targetGraphic=rect.GetComponent<Image>();
        returnButton.image.color=new Color32(7,33,39,242);
        var label=new GameObject("Caption",typeof(RectTransform),typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect,false);
        label.rectTransform.anchorMin=Vector2.zero;
        label.rectTransform.anchorMax=Vector2.one;
        label.rectTransform.sizeDelta=Vector2.zero;
        var sample=playButton.GetComponentInChildren<TMP_Text>(true);
        if(sample) label.font=sample.font;
        label.fontSize=32;
        label.alignment=TextAlignmentOptions.Center;
        label.raycastTarget=false;
        label.text="Вернуться в матч";
        returnButton.onClick.AddListener(()=>
        {
            if(hosting || waiting || client.IsConnected || client.IsConnecting) return;
            hosting=returning=true;
            deadline=Time.unscaledTime+12;
            StartCoroutine(StartLocal(true));
        });
    }

    System.Collections.IEnumerator StartLocal(bool resume)
    {
        System.Diagnostics.Process proc=null;
        string ip=null,ready=null;
        try {proc=client.Prepare(resume,out ip,out ready);}
        catch(System.Exception ex){Debug.LogWarning(ex.Message);Failed(null);}
        if(!hosting) yield break;
        if(proc!=null)
        {
            using(proc)
            {
                while(hosting && !proc.HasExited)
                {
                    bool started=false;
                    try {started=System.IO.File.Exists(ready) && System.IO.File.ReadAllText(ready)==proc.Id.ToString();}
                    catch(System.IO.IOException){}
                    if(started) break;
                    yield return null;
                }
                if(!hosting) yield break;
                if(proc.HasExited){Failed(null);yield break;}
            }
        }
        BeginConnection(ip);
    }


    void StopWaiting()
    {
        waiting = false;
        if (!client) return;
        client.OnConnected -= Joined;
        client.OnConnectionFailed -= Failed;
        client.OnDisconnected -= ConnectionLost;
    }

    void ShowError(string message)
    {
        connectButton.interactable = address.interactable = true;
        connectionStatus.color = new Color32(255, 181, 168, 255);
        connectionStatus.text = message;
        address.Select();
        address.ActivateInputField();
    }

    void Joined(int id)
    {
        StopWaiting();
        SceneFade.Go("LobbyScene");
    }

    void ConnectionLost() => Failed(null);

    void Failed(string reason)
    {
        StopWaiting();
        client.Disconnect();
        if (hosting)
        {
            hosting = false;
            client.CancelResume();
            createLobbyButton.interactable = joinLobbyButton.interactable = backButton.interactable = true;
            notice.text = returning ? "Матч недоступен" : "Не удалось запустить сервер";
            returning = false;
            noticeUntil = Time.unscaledTime + 3f;
            return;
        }
        ShowError("Не удалось подключиться");
    }

    void OnDestroy()
    {
        if (waiting) StopWaiting();
    }
}


