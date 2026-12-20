using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Collections.Generic;

internal static class MatchUI
{
    internal static RectTransform Box(Transform parent, string name, float x, float y, float w, float h, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.layer = parent.gameObject.layer;
        var image = go.GetComponent<Image>();
        image.color = color;
        var rect = image.rectTransform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    internal static TextMeshProUGUI Label(Transform parent, string value, float x, float y, float width, float size)
    {
        var go = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        var text = go.GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(parent, false);
        text.rectTransform.sizeDelta = new Vector2(width, size * 1.65f);
        text.rectTransform.anchoredPosition = new Vector2(x, y);
        text.font = BoardManager.Instance.CardViewPrefab.StatFont;
        text.fontSharedMaterial = text.font.material;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = size;
        text.raycastTarget = false;
        text.text = value;
        return text;
    }

    internal static Button Action(Transform parent, string name, float x, float y, UnityEngine.Events.UnityAction click)
    {
        var rect = Box(parent, name, x, y, 246, 60, new Color32(40, 67, 63, 255));
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();
        button.onClick.AddListener(click);
        Label(rect, name, 0, 0, 240, 26);
        return button;
    }
}

public class EternalSleepUI : MonoBehaviour
{
    public GameObject panel;
    public Button closeButton;
    public Button player1Button;
    public Transform cardsContainer;
    public CardView cardPrefab;
    private Button own, enemy;
    private enum Zone { Sleep, Book, Arcanum }
    private Zone zone;
    private TMP_Text heading;
    private Button book, arcanum, foreign;
    private static Sprite seal;
    private static Sprite mistSeal;
    private static Sprite halo;

    private static Sprite Disc(bool glow, bool mist = false)
    {
        const int size = 320;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float radius = new Vector2(x - 159.5f, y - 159.5f).magnitude;
            float alpha = glow ? Mathf.Clamp01((160 - radius) / 35f) : Mathf.Clamp01(159 - radius);
            float value = radius > 153 || (radius > 144 && radius < 147) ? .85f : .115f + .06f * radius / 160f;
            pixels[y * size + x] = glow ? new Color(.22f, 1, .75f, alpha * alpha * Mathf.Clamp01((radius - 118) / 5))
                : mist ? new Color(value + .23f, value + .25f, value + .28f, alpha)
                : new Color(value * .67f, value, value * .95f, alpha);
        }
        texture.SetPixels32(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
    }

    private Button ZoneButton(Transform parent, string caption, float x, float y, Zone target,
        Button existing = null, bool opponent = false)
    {
        if (!seal) seal = Disc(false);
        if (!halo) halo = Disc(true);
        var button = existing ? existing : MatchUI.Action(parent, caption, x, y, () => Open(target, opponent));
        var rect = (RectTransform)button.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = new Vector2(x,y);
        float diameter = target == Zone.Sleep ? 134 : 150;
        rect.sizeDelta = Vector2.one * diameter;
        button.image.sprite = seal;
        button.image.color = target == Zone.Arcanum ? new Color(.31f, .74f, .96f) :
            target == Zone.Book ? new Color(1f, .86f, .69f) : Color.white;
        if (target == Zone.Sleep)
        {
            if (!mistSeal) mistSeal = Disc(false, true);
            button.image.sprite = mistSeal;
        }
        var label = button.GetComponentInChildren<TMP_Text>();
        label.gameObject.SetActive(false);
        string icon = target == Zone.Book ? "EtherTome" : target == Zone.Sleep ? "VeilMark" : "TrenchMark";
        var symbol = MatchUI.Box(rect, icon, 0, 0, diameter * .66f, diameter * .66f, Color.white).GetComponent<Image>();
        symbol.sprite = Resources.Load<Sprite>(icon);
        if (target!=Zone.Book) symbol.rectTransform.sizeDelta=Vector2.one*diameter*.95f;
        symbol.raycastTarget = false;
        if (opponent && target == Zone.Arcanum)
        {
            button.transition = Selectable.Transition.None;
            button.interactable = false;
            button.image.raycastTarget = false;
            symbol.color = new Color(.74f,.85f,.88f);
        }
        if (opponent) return button;
        var light = MatchUI.Box(rect, "Ready", 0, 0, diameter * 1.28f, diameter * 1.28f, Color.white);
        var image = light.GetComponent<Image>();
        image.sprite = halo;
        image.raycastTarget = false;
        light.SetAsFirstSibling();
        light.gameObject.SetActive(false);
        return button;
    }

    private void Open(Zone target, bool opponent = false)
    {
        if (opponent && target == Zone.Arcanum && !BoardManager.Instance.State.GetPlayer(BoardManager.Instance.LocalPlayerId).sight) return;
        zone = target;
        waiting=false;
        int local = BoardManager.Instance.LocalPlayerId;
        OpenForPlayer(opponent ? 3 - local : local);
    }

    public void RefreshIndicators()
    {
        var board = BoardManager.Instance;
        if (!book || !board || board.State == null) return;
        var local = board.State.GetPlayer(board.LocalPlayerId);
        if(foreign){
            foreign.interactable=local.sight;
            foreign.image.raycastTarget=local.sight;
            foreign.image.color=local.sight?Color.white:new Color(.31f,.74f,.96f);
        }
        if(IsOpen && zone==Zone.Arcanum && owner!=board.LocalPlayerId && !local.sight) Hide();
        player1Button.transform.Find("Ready").gameObject.SetActive(local.eternalSleep.Exists(c => c.sleepTimer <= 0));
        book.transform.Find("Ready").gameObject.SetActive(local.etherBook.Exists(c => c.ReadyToCast));
        arcanum.transform.Find("Ready").gameObject.SetActive(local.arcanum.Exists(c => c.ReadyToCast));
    }
    private TMP_Text status;
    private ScrollRect scroll;
    private RectTransform backdrop;
    private int owner;
    private readonly List<CardView> views = new List<CardView>();
    public bool IsOpen => panel && panel.activeSelf;

    void Awake()
    {
        panel.SetActive(false);
        player1Button.onClick.AddListener(() =>
        {
            if (IsOpen) Hide();
            else Open(Zone.Sleep);
        });
    }

    void Start()
    {
        var canvas = player1Button.GetComponentInParent<Canvas>().rootCanvas;
        ZoneButton(canvas.transform, "Вечный сон", 666, 0, Zone.Sleep, player1Button);
        book = ZoneButton(canvas.transform, "Книга Этера", 668, -211, Zone.Book);
        arcanum = ZoneButton(canvas.transform, "Арканум", 139, -375, Zone.Arcanum);
        foreign=ZoneButton(canvas.transform, "Арканум соперника", 139, 375, Zone.Arcanum, opponent: true);
        RefreshIndicators();
        backdrop = MatchUI.Box(canvas.transform, "Sleep backdrop", 0, 0, 0, 0, new Color32(2, 6, 9, 70));
        backdrop.anchorMin = Vector2.zero;
        backdrop.anchorMax = Vector2.one;
        backdrop.gameObject.AddComponent<Button>().onClick.AddListener(Hide);
        backdrop.gameObject.SetActive(false);
        var rect = (RectTransform)panel.transform;
        rect.SetParent(canvas.transform, false);
        panel.SetActive(true);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
        rect.anchoredPosition = new Vector2(338, 0);
        rect.sizeDelta = new Vector2(1080, 776);
        var background = panel.GetComponent<Image>();
        background.sprite = null;
        background.color = new Color32(10, 20, 23, 252);
        closeButton.gameObject.SetActive(false);
        heading = MatchUI.Label(rect, "Вечный сон", 0, 328, 600, 46);
        own = MatchUI.Action(rect, "Свои", -270, 250, () => ChangeTab(false));
        enemy = MatchUI.Action(rect, "Вражеские", 0, 250, () => ChangeTab(true));
        dismiss = MatchUI.Action(rect, "Закрыть", 270, 250, Hide);
        status = MatchUI.Label(rect, "", 0, -343, 1050, 23);

        var viewport = MatchUI.Box(rect, "Cards", 0, -51, 1000, 508, new Color32(3, 10, 13, 210));
        BuildIris(rect);
        viewportRect=viewport;
        viewport.gameObject.AddComponent<RectMask2D>();
        scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.scrollSensitivity = 55;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        var content = (RectTransform)cardsContainer;
        content.GetComponent<HorizontalLayoutGroup>().enabled = false;
        content.SetParent(viewport, false);
        content.gameObject.SetActive(true);
        content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
        content.anchoredPosition = Vector2.zero;
        scroll.content = content;
        panel.SetActive(false);
    }

    RectTransform iris, viewportRect, track, thumb;
    Image irisImage;
    CanvasGroup aperture, backgroundFade;
    Button dismiss;
    float openedAt, focus;
    bool inspecting, waiting;
    readonly List<GameObject> captions = new List<GameObject>();

    Material fibres, ash;
    void EnsureAperture()
    {
        if(!aperture && !panel.TryGetComponent(out aperture)) aperture=panel.AddComponent<CanvasGroup>();
    }
    void OnDestroy()
    {
        if(fibres) Destroy(fibres);
        if(ash) Destroy(ash);
    }
    void BuildIris(RectTransform rect)
    {
        EnsureAperture();
        backgroundFade=backdrop.gameObject.AddComponent<CanvasGroup>();
        iris=MatchUI.Box(backdrop,"Peripheral fibres",0,0,0,0,Color.white);
        iris.anchorMin=Vector2.zero;
        iris.anchorMax=Vector2.one;
        irisImage=iris.GetComponent<Image>();
        irisImage.raycastTarget=false;
        irisImage.color=new Color32(255,255,255,176);
        var shader=Resources.Load<Shader>("IrisCurrent");
        if(shader)
        {
            fibres=new Material(shader);
            irisImage.material=fibres;
            ash=new Material(shader);
            ash.SetFloat("_Ash",1);
        }
        foreach(var tab in new[]{own,enemy})
            MatchUI.Box(tab.transform,"Underline",0,-36,168,2,Color.white).GetComponent<Image>().raycastTarget=false;
        var cross=MatchUI.Box(backdrop,"Close zone",-98,-82,86,86,Color.clear);
        cross.anchorMin=cross.anchorMax=Vector2.one;
        cross.gameObject.AddComponent<Button>().onClick.AddListener(Hide);
        foreach(int angle in new[]{45,-45})
        {
            var line=MatchUI.Box(cross,"Stroke",0,0,37,3,new Color32(209,232,238,245));
            line.localRotation=Quaternion.Euler(0,0,angle);
            line.GetComponent<Image>().raycastTarget=false;
        }
        track=MatchUI.Box(rect,"Scroll rail",483,-76,3,436,new Color32(131,168,177,49));
        thumb=MatchUI.Box(track,"Scroll thumb",0,0,4,50,Color.white);
        track.GetComponent<Image>().raycastTarget=thumb.GetComponent<Image>().raycastTarget=false;
        track.gameObject.SetActive(false);
    }

    void ChangeTab(bool second)
    {
        waiting=second;
        int local=BoardManager.Instance.LocalPlayerId;
        OpenForPlayer(zone==Zone.Arcanum ? owner : second ? 3-local : local);
    }

    void StyleZone(bool first)
    {
        EnsureAperture();
        bool full=zone!=Zone.Book;
        bool sea=zone==Zone.Arcanum;
        var rect=(RectTransform)panel.transform;
        iris.gameObject.SetActive(full);
        backdrop.Find("Close zone").gameObject.SetActive(full);
        dismiss.gameObject.SetActive(!full);
        panel.GetComponent<Image>().color=full?Color.clear:new Color32(10,20,23,252);
        backdrop.GetComponent<Image>().color=new Color32(1,6,10,full?(byte)165:(byte)110);
        if(first)
        {
            focus=0;
            openedAt=Time.unscaledTime;
        }
        inspecting=false;
        if(full) irisImage.sprite=Resources.Load<Sprite>(sea?"TrenchIris":"VeilIris");
        heading.rectTransform.sizeDelta=new Vector2(840,132);
        heading.rectTransform.anchoredPosition=new Vector2(0,full?337:328);
        heading.fontSize=full?86:46;
        heading.color=sea?new Color32(129,224,235,255):new Color32(213,226,231,255);
        status.rectTransform.anchoredPosition=new Vector2(0,full?-365:-343);
        status.rectTransform.sizeDelta=new Vector2(960,70);
        foreach(var b in new[]{own,enemy})
        {
            bool second=b==enemy;
            var r=(RectTransform)b.transform;
            r.anchoredPosition=new Vector2(full?(second?143:-143):(second?0:-218),full?216:250);
            r.sizeDelta=new Vector2(full?270:198,full?70:52);
            var text=b.GetComponentInChildren<TMP_Text>();
            text.text=sea?(second?"В ожидании":"Готовые"):(second?"Вражеские":"Свои");
            text.fontSize=full?39:26;
            text.rectTransform.sizeDelta=r.sizeDelta;
        }
        dismiss.GetComponent<RectTransform>().anchoredPosition=new Vector2(218,250);
        viewportRect.anchoredPosition=new Vector2(0,full?-76:-51);
        viewportRect.sizeDelta=full?new Vector2(926,448):new Vector2(1000,508);
        viewportRect.GetComponent<Image>().color=full?Color.clear:new Color32(3,10,13,210);
        if(full) AnimateIris();
        else
        {
            rect.localScale=Vector3.one;
            rect.anchoredPosition=new Vector2(338,0);
            aperture.alpha=backgroundFade.alpha=1;
        }
    }

    void AnimateIris()
    {
        float t=Time.unscaledTime-openedAt;
        if(track.gameObject.activeSelf)
        {
            float height=436*viewportRect.rect.height/scroll.content.rect.height;
            thumb.sizeDelta=new Vector2(4,height);
            thumb.anchoredPosition=new Vector2(0,(436-height)*(Mathf.Clamp01(scroll.verticalNormalizedPosition)-.5f));
        }
        float open=Application.isPlaying ? Mathf.SmoothStep(0,1,t/.42f) : 1;
        focus=Mathf.MoveTowards(focus,inspecting?1:0,Time.unscaledDeltaTime*4);
        var rect=(RectTransform)panel.transform;
        rect.anchoredPosition=new Vector2(342*Mathf.SmoothStep(0,1,focus),0);
        float fit=Mathf.Min(1,Mathf.Min(backdrop.rect.height/900f,backdrop.rect.width/1180f));
        rect.localScale=Vector3.one*Mathf.Lerp(.96f,1,open)*Mathf.Lerp(1,.86f,focus)*fit;
        EnsureAperture();
        aperture.alpha=open;
        backgroundFade.alpha=Mathf.Clamp01(open*2);
        iris.localScale=Vector3.one*(1.008f+.006f*Mathf.Sin(t*.83f)+.065f*(1-open));
    }

    static string Turns(int n)
    {
        int last=n%10;
        string word=n%100>=11 && n%100<=14 ? "ходов" : last==1 ? "ход" : last>=2 && last<=4 ? "хода" : "ходов";
        return n+" "+word;
    }


    void Update()
    {
        if (IsOpen && zone!=Zone.Book) AnimateIris();

    }

    public void OpenForPlayer(int playerId)
    {
        var board = BoardManager.Instance;
        if (board.State == null || board.State.Winner != 0 || board.IsSacrificeModeActive()) return;
        bool first = !IsOpen;
        if (first)
        {
            board.DeactivateCurrent();
            board.StartDefaultMode();
        }
        board.cardPreviewUI.Hide();
        owner = playerId;
        if (zone == Zone.Arcanum)
        {
            if(owner!=board.LocalPlayerId && !board.State.GetPlayer(board.LocalPlayerId).sight){ Hide(); return; }
            var stored=board.State.GetPlayer(owner).arcanum;
            if(first) waiting=stored.Count>0 && !stored.Exists(c=>c.ReadyToCast);
        }
        heading.text = zone == Zone.Sleep ? "Вечный сон" : zone == Zone.Book ? "Книга Этера" : "Арканум";
        backdrop.SetAsLastSibling();
        backdrop.gameObject.SetActive(true);
        board.cardPreviewUI.transform.SetAsLastSibling();
        panel.transform.SetAsLastSibling();
        panel.SetActive(true);
        StyleZone(first);
        RefreshCurrentView();
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1;
    }

    private static List<Card> FilterArcana(List<Card> cards,bool pending) => cards.FindAll(c=>c.ReadyToCast!=pending);

    public void RefreshCurrentView()
    {
        if (!IsOpen) return;
        var board = BoardManager.Instance;
        var state = board.State;
        bool local = owner == board.LocalPlayerId;
        if(zone==Zone.Arcanum && !local && !state.GetPlayer(board.LocalPlayerId).sight){Hide();return;}
        bool second=zone==Zone.Arcanum ? waiting : !local;
        bool bookLayout=zone==Zone.Book;
        foreach(var b in new[]{own,enemy})
        {
            bool active=(b==enemy)==second;
            b.image.color=!bookLayout?Color.clear:!active?new Color32(35,44,45,255):
                b==own?new Color32(44,105,88,255):new Color32(125,53,56,255);
            b.GetComponentInChildren<TMP_Text>().color=bookLayout?Color.white:active?heading.color:new Color32(139,159,168,255);
            var line=b.transform.Find("Underline");
            line.gameObject.SetActive(!bookLayout && active);
            line.GetComponent<Image>().color=heading.color;
        }
        foreach(var caption in captions){caption.SetActive(false);Destroy(caption);}
        captions.Clear();
        var player = state.GetPlayer(owner);
        var cards = zone == Zone.Sleep ? player.eternalSleep : zone == Zone.Book ? player.etherBook : player.arcanum;
        if(zone==Zone.Arcanum) cards=FilterArcana(cards,waiting);
        foreach (var old in views)
        {
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
        }
        views.Clear();
        status.text = cards.Count == 0 ? "Здесь пока нет карт" : "";
        int columns=bookLayout?5:3;
        track.gameObject.SetActive(!bookLayout && cards.Count>columns);
        thumb.GetComponent<Image>().color=heading.color;
        int step=bookLayout?254:448;
        scroll.content.sizeDelta = new Vector2(viewportRect.sizeDelta.x, Mathf.Max(bookLayout?step*2:step, ((cards.Count + columns-1)/columns)*step));
        foreach (var card in cards)
        {
            var view = Instantiate(cardPrefab, cardsContainer);
            int i = views.Count;
            ((RectTransform)view.transform).anchorMin = ((RectTransform)view.transform).anchorMax = new Vector2(.5f, 1);
            int count=Mathf.Min(columns,cards.Count-(i/columns)*columns);
            float x=(i%columns-(count-1)*.5f)*(bookLayout?196:284);
            float y=-(i/columns)*step-(bookLayout?127:196);
            ((RectTransform)view.transform).anchoredPosition=new Vector2(x,y);
            views.Add(view);
            view.DisplayCard(card);
            if (bookLayout && local && card.currentCooldown > 0) view.SetSleepVisual(card.currentCooldown);
            view.SetInteractable(true);
            if(zone==Zone.Sleep && card.sleepTimer>0)
            {
                if(ash)
                    foreach(var img in view.GetComponentsInChildren<Image>(true)) img.material=ash;
                foreach(var label in view.GetComponentsInChildren<TMP_Text>(true))
                {
                    float luminance=label.color.grayscale;
                    label.color=new Color(luminance,luminance,luminance,label.color.a);
                }
                var digit=MatchUI.Label(view.transform,card.sleepTimer.ToString(),0,0,150,78);
                digit.color=Color.white;
                digit.fontStyle=FontStyles.Bold;
                digit.outlineColor=new Color32(4,10,14,255);
                digit.outlineWidth=.27f;
            }
            if(!bookLayout)
            {
                view.transform.localScale=Vector3.one*1.46f;
                string value=zone==Zone.Sleep ? (card.sleepTimer>0 ? Turns(card.sleepTimer) : "Готов") :
                    card.isArmed ? "Ожидает условия" : card.ReadyToCast ? "Готова" : Turns(card.currentCooldown);
                if(zone==Zone.Sleep && card.sleepTimer>0) value="";
                var caption=MatchUI.Label(cardsContainer,value,x,y-205,280,32);
                caption.rectTransform.anchorMin=caption.rectTransform.anchorMax=new Vector2(.5f,1);
                caption.rectTransform.anchoredPosition=new Vector2(x,y-205);
                caption.color=heading.color;
                captions.Add(caption.gameObject);
            }
            if (zone != Zone.Sleep && local)
            {
                if (card.ReadyToCast) view.SetActionGlow(CardView.Friendly);
                if (bookLayout && card.isArmed)
                {
                    var strip = MatchUI.Box(view.transform, "Armed", 0, 0, 160, 42, new Color32(8, 24, 26, 220));
                    strip.GetComponent<Image>().raycastTarget = false;
                    MatchUI.Label(strip, "Ожидает", 0, 0, 150, 21);
                }
            }
            else if (zone == Zone.Sleep && local && card.sleepTimer <= 0)
            {
                view.SetActionGlow(CardView.Friendly);
                status.text = "Воскрешение в свой ход за 2 ОД, для K и T за 3 ОД";
            }
            view.GetComponent<Button>().onClick.AddListener(() => Select(card));
        }
    }

    private void Select(Card card)
    {
        var board = BoardManager.Instance;
        inspecting=true;
        board.cardPreviewUI.Show(card, owner);
        if (zone != Zone.Sleep)
        {
            if (owner == board.LocalPlayerId)
                board.cardPreviewUI.OfferSpell(card, false);
            return;
        }
        if (owner != board.LocalPlayerId || card.sleepTimer > 0) return;
        if (board.State.currentPlayerId != owner) status.text = "Дождитесь своего хода";
        else if (!board.HasEmptySlot(owner)) status.text = "Нет свободной позиции";
        else if (board.State.GetPlayer(owner).actionPoints < ServerGameState.RevivalCost(card))
            status.text = "Недостаточно очков действия";
        else
        {
            Hide();
            board.StartRevivalMode(card);
        }
    }

    public void Hide()
    {
        if (backdrop) backdrop.gameObject.SetActive(false);
        panel.SetActive(false);
        BoardManager.Instance.cardPreviewUI.Hide();
    }
}
