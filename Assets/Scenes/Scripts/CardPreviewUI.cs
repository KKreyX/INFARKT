using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CardPreviewUI : MonoBehaviour
{
    [Header("Preview Area")]
    [SerializeField] private RectTransform previewContainer;
    [SerializeField] private CardView previewCardPrefab;
    [SerializeField] private float previewScale = 2.5f;

    [Header("Description")]
    [SerializeField] private TextMeshProUGUI descriptionText;
    [SerializeField] private Sprite descriptionBackground;
    [SerializeField] private Sprite scrollbarTrack;
    [SerializeField] private Sprite scrollbarThumb;

    private RectTransform panel;
    private TMP_Text titleText;
    private ScrollRect descriptionScroll;

    [Header("Optional")]
    [SerializeField] private CanvasGroup previewCanvasGroup;

    public TMP_FontAsset MoveLabelFont => descriptionText != null ? descriptionText.font : null;

    private CardView currentPreview;
    private string currentCardId = "";

    void Awake()
    {
        if (previewCardPrefab != null && previewContainer != null)
        {
            if (descriptionBackground != null) BuildDescriptionPanel();
            currentPreview = Instantiate(previewCardPrefab, panel != null ? panel : previewContainer);
            currentPreview.SetInteractable(false);

            foreach (var img in currentPreview.GetComponentsInChildren<Image>(true)) img.raycastTarget = false;
            foreach (var txt in currentPreview.GetComponentsInChildren<TextMeshProUGUI>(true)) txt.raycastTarget = false;

            var rt = currentPreview.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchoredPosition = panel != null ? new Vector2(-209f, 12f) : Vector2.zero;
                rt.localRotation = Quaternion.identity;
                rt.localScale = Vector3.one * (panel != null ? 1.44f : previewScale);
            }
        }
        Hide();
    }

    private CardView inspected;
    private Button castButton;
    private Card offeredSpell;
    private bool fromHand;

    public void OfferSpell(Card card, bool hand)
    {
        if (!panel) return;
        if (!castButton) castButton = MatchUI.Action(panel, "Применить", -209, -192, Cast);
        offeredSpell = card;
        fromHand = hand;
        castButton.gameObject.SetActive(true);
        RefreshSpell();
    }

    public void RefreshSpell()
    {
        if (offeredSpell == null) return;
        var board = BoardManager.Instance;
        var state = board.State;
        var player = state.GetPlayer(board.LocalPlayerId);
        var cards = fromHand ? player.hand : offeredSpell.isArcane ? player.arcanum : player.etherBook;
        var card = cards.Find(c => c.cardId == currentCardId);
        if (card == null || state.Winner != 0) { Hide(); return; }
        offeredSpell = card;
        bool turn = state.currentPlayerId == board.LocalPlayerId;
        bool affordable = player.actionPoints >= card.actionPointCost;
        castButton.interactable = turn && affordable && card.ReadyToCast;
        var caption = castButton.GetComponentInChildren<TMP_Text>();
        caption.fontSize = 21;
        caption.text = card.isArmed ? "Ожидает условия" : card.currentCooldown > 0 ?
            $"Перезарядка · {card.currentCooldown}" : !turn ? "Ход соперника" :
            !affordable ? "Не хватает ОД" : $"Применить · {card.actionPointCost} ОД";
    }

    private void Cast()
    {
        if (offeredSpell == null || !castButton.interactable || !GameClient.Instance) return;
        var spell=offeredSpell;
        var message=new GameActionMessage
        {
            actionType = fromHand ? "CastFromHand" : "Recast",
            cardId = offeredSpell.cardId
        };
        if (fromHand) BoardManager.Instance.CancelPendingPlacement();
        Hide();
        BoardManager.Instance.BeginPower(spell,message);
    }
    private int inspectedOwner;

    public void RefreshInspectedCard()
    {
        if (inspected && inspected.GetCurrentCard()?.cardId == currentCardId)
            Show(inspected.GetCurrentCard(), inspectedOwner, inspected);
    }

    public void Show(Card card, int owner = 0, CardView source = null)
    {
        if (card == null) { Hide(); return; }
        if (currentPreview == null) return;

        bool changedCard = !currentPreview.gameObject.activeSelf || currentCardId != card.cardId;
        offeredSpell = null;
        if (castButton) castButton.gameObject.SetActive(false);

        if (inspected && inspected != source) inspected.Inspect(null);
        inspected = source;
        inspectedOwner = owner;
        Color? tint = owner == 0 ? (Color?)null :
            owner == BoardManager.Instance.LocalPlayerId ? CardView.Friendly : CardView.Hostile;
        if (source) source.Inspect(tint);
        currentPreview.Inspect(tint);
        currentCardId = card.cardId;
        currentPreview.DisplayCard(card);
        currentPreview.gameObject.SetActive(true);

        if (descriptionText != null)
        {
            if (panel == null)
            {
                descriptionText.text = card.GetDisplayInfo();
            }
            else
            {
                panel.gameObject.SetActive(true);
                titleText.text = string.IsNullOrWhiteSpace(card.cardName) ? card.className : card.cardName;
                descriptionText.text = GetDescription(card);
                var viewport = descriptionScroll.viewport;
                float height = descriptionText.GetPreferredValues(descriptionText.text, viewport.rect.width, 0f).y;
                descriptionText.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,
                    Mathf.Max(viewport.rect.height, height + 8f));
                if (changedCard)
                {
                    descriptionScroll.StopMovement();
                    descriptionScroll.verticalNormalizedPosition = 1f;
                }
            }
        }

        if (previewCanvasGroup != null)
        {
            previewCanvasGroup.alpha = 1f;
            previewCanvasGroup.blocksRaycasts = true;
            previewCanvasGroup.interactable = true;
        }
    }

    private void BuildDescriptionPanel()
    {
        panel = CreateRect("Card Details", previewContainer, new Vector2(706f, 536f), new Vector2(-11f, 0f));
        var background = panel.gameObject.AddComponent<Image>();
        background.sprite = descriptionBackground;
        background.color = new Color32(16, 29, 32, 255);
        background.raycastTarget = false;

        var title = CreateRect("Name", panel, new Vector2(374f, 58f), new Vector2(124f, 218f));
        titleText = CreateText(title, 26f);
        titleText.alignment = TextAlignmentOptions.Center;
        titleText.fontStyle = FontStyles.Bold | FontStyles.Italic | FontStyles.Underline;
        titleText.enableAutoSizing = true;
        titleText.fontSizeMin = 12f;
        titleText.fontSizeMax = 26f;

        var viewport = CreateRect("Description viewport", panel, new Vector2(374f, 422f), new Vector2(124f, -30f));
        viewport.gameObject.AddComponent<Image>().color = Color.clear;
        viewport.GetComponent<CanvasRenderer>().cullTransparentMesh = false;
        viewport.gameObject.AddComponent<RectMask2D>();

        var content = CreateRect("Effects", viewport, Vector2.zero, Vector2.zero);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(0.5f, 1f);
        content.anchoredPosition = Vector2.zero;
        descriptionText = CreateText(content, 21f);

        var track = CreateRect("Scroll track", panel, new Vector2(15f, 422f), new Vector2(330f, -30f));
        var trackImage = track.gameObject.AddComponent<Image>();
        trackImage.sprite = scrollbarTrack;
        trackImage.color = new Color(1f, 1f, 1f, 0.78f);
        var slidingArea = CreateRect("Sliding area", track, Vector2.zero, Vector2.zero);
        slidingArea.anchorMin = Vector2.zero;
        slidingArea.anchorMax = Vector2.one;
        var handle = CreateRect("Scroll handle", slidingArea, Vector2.zero, Vector2.zero);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.sprite = scrollbarThumb;
        var scrollbar = track.gameObject.AddComponent<Scrollbar>();
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.handleRect = handle;
        scrollbar.targetGraphic = handleImage;

        descriptionScroll = panel.gameObject.AddComponent<ScrollRect>();
        descriptionScroll.viewport = viewport;
        descriptionScroll.content = content;
        descriptionScroll.horizontal = false;
        descriptionScroll.movementType = ScrollRect.MovementType.Clamped;
        descriptionScroll.verticalScrollbar = scrollbar;
        descriptionScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        descriptionScroll.scrollSensitivity = 26f;
    }

    private TextMeshProUGUI CreateText(RectTransform rect, float size)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        if (previewCardPrefab.StatFont != null) label.font = previewCardPrefab.StatFont;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.raycastTarget = false;
        return label;
    }

    private static RectTransform CreateRect(string label, Transform parent, Vector2 size, Vector2 position)
    {
        var child = new GameObject(label, typeof(RectTransform));
        child.layer = parent.gameObject.layer;
        var rect = (RectTransform)child.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static string GetDescription(Card card)
    {
        string active = "";
        string passive = card.passiveDescription;
        if (card.category == CardCategory.Spell)
        {
            active = JoinEffect(card.spellEffectName, card.spellEffectDescription);
            if (string.IsNullOrWhiteSpace(active)) active = card.abilityDescription;
            string kind = card.isArcane ? "Аркана" : "Заклинание";
            string details = $"<b><color=#8CDECF>{kind}</color></b>   {card.actionPointCost} ОД";
            if (card.cooldown > 0) details += $"\nПерезарядка в ходах — {card.cooldown}";
            if (card.hasArcaneAlternative)
                active += "\n\n" + JoinEffect(card.arcaneEffectName, card.arcaneEffectDescription);
            return details + "\n\n" + active;
        }
        else if (card.abilityType == AbilityType.Passive)
            passive = JoinEffect(card.specialAbilityName, card.abilityDescription);
        else
            active = JoinEffect(card.specialAbilityName, card.abilityDescription);

        if(card.abilityType==AbilityType.Active)
            active+=$"\n{card.SkillCost} ОД · Перезарядка {card.cooldown} · Осталось {card.currentCooldown}";
        if(card.statuses!=null) foreach(var status in card.statuses) active+="\n<color=#FFBF86>"+status+"</color>";
        if (string.IsNullOrWhiteSpace(active)) active = "—";
        if (string.IsNullOrWhiteSpace(passive)) passive = "—";
        return $"<b><color=#8CDECF>Активный</color> эффект:</b>\n{active}\n\n" +
               $"<b><color=#C1D498>Пассивный</color> эффект:</b>\n{passive}";
    }

    private static string JoinEffect(string title, string description) =>
        string.IsNullOrWhiteSpace(title) ? description : $"{title}\n{description}";

    public void HideIfShowing(string cardId)
    {
        if (currentCardId == cardId) Hide();
    }

    public void Hide()
    {
        offeredSpell = null;
        if (castButton) castButton.gameObject.SetActive(false);
        if (currentPreview != null) currentPreview.gameObject.SetActive(false);
        if (inspected) inspected.Inspect(null);
        inspected = null;
        currentCardId = "";
        if (panel != null) panel.gameObject.SetActive(false);
        if (descriptionText != null) descriptionText.text = "";
        if (previewCanvasGroup != null) previewCanvasGroup.alpha = 0f;
    }
}
