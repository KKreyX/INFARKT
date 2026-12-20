using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class BoardSlotView : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    public BoardPosition position;
    public int ownerId;
    public Color highlightFreeColor = Color.yellow;
    public Color highlightOccupiedColor = Color.red;

    private BoardManager boardManager;
    private Image selectionImage;
    private Image hitFlash;
    private TMPro.TextMeshProUGUI damageLabel;
    private Coroutine hitAnimation;
    private bool initialized;

    public void Initialize(BoardPosition pos, int owner, BoardManager manager)
    {
        position = pos;
        ownerId = owner;
        boardManager = manager;
        initialized = true;
        SetHighlightMode(false);
    }

    public void SetHighlightMode(bool active, Color? customColor = null, bool strong = false)
    {
        if (!initialized || boardManager == null) return;
        Color color = customColor ?? (active && boardManager.IsSlotFree(ownerId, position)
            ? highlightFreeColor : highlightOccupiedColor);
        CardGlow.Show(transform, ref selectionImage, active, color, strong);
    }

    public void ClearSlot()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
            if (transform.GetChild(i) != selectionImage?.transform && transform.GetChild(i) != hitFlash?.transform && transform.GetChild(i) != damageLabel?.transform)
                Destroy(transform.GetChild(i).gameObject);
        SetHighlightMode(false);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!initialized) return;
        boardManager.ShowMoveCost(this);
        boardManager.SetAttackTargetHover(this, true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (!initialized) return;
        boardManager.HideMoveCost(this);
        boardManager.SetAttackTargetHover(this, false);
    }

    public void PlayHit(int damage, int absorbed = 0)
    {
        if (hitFlash == null)
        {
            var flash = new GameObject("Hit Flash", typeof(RectTransform), typeof(Image));
            flash.layer = gameObject.layer;
            hitFlash = flash.GetComponent<Image>();
            hitFlash.raycastTarget = false;
            var rect = hitFlash.rectTransform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        if (damageLabel == null)
        {
            var label = new GameObject("Damage", typeof(RectTransform), typeof(Canvas), typeof(TMPro.TextMeshProUGUI));
            label.layer = gameObject.layer;
            var canvas = label.GetComponent<Canvas>();
            label.transform.SetParent(transform, false);
            canvas.overrideSorting = true;
            canvas.sortingOrder = 110;

            damageLabel = label.GetComponent<TMPro.TextMeshProUGUI>();
            damageLabel.raycastTarget = false;
            damageLabel.fontSize = 62f;
            damageLabel.fontStyle = TMPro.FontStyles.Bold;
            damageLabel.font = BoardManager.Instance.CardViewPrefab.StatFont;
            damageLabel.fontSharedMaterial = damageLabel.font.material;
            damageLabel.outlineWidth=.24f;
            damageLabel.alignment = TMPro.TextAlignmentOptions.Center;
            damageLabel.rectTransform.sizeDelta = new Vector2(180f, 72f);
        }

        damageLabel.rectTransform.sizeDelta = new Vector2(300, 165);
        damageLabel.text = damage < 0 ? $"<color=#74FFD1>+{-damage}</color>" : damage > 0 ? $"-{damage}" : absorbed == 0 ? "0" : "";
        if (absorbed > 0) damageLabel.text += (damage > 0 ? "\n" : "") + $"<size=39><color=#99E7FF>Броня -{absorbed}</color></size>";
        hitFlash.transform.SetAsLastSibling();
        if (hitAnimation != null) StopCoroutine(hitAnimation);
        hitAnimation = StartCoroutine(AnimateHit(damage, absorbed));
    }

    private System.Collections.IEnumerator AnimateHit(int damage, int absorbed)
    {
        const float duration = 1.15f;
        hitFlash.gameObject.SetActive(true);
        damageLabel.gameObject.SetActive(true);
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.unscaledDeltaTime)
        {
            float t = elapsed / duration;
            float fade = Mathf.Clamp01(1f - elapsed / 0.38f);
            damageLabel.transform.localScale=Vector3.one*(1+.34f*Mathf.Sin(Mathf.PI*Mathf.Clamp01(t*4)));
            damageLabel.rectTransform.anchoredPosition = new Vector2(0f, 8f + 128f * (1f - (1f - t) * (1f - t)));
            damageLabel.color = new Color(1f, 0.41f, 0.34f, Mathf.Clamp01((1f - t) * 2.5f));
            hitFlash.color = damage < 0 ? new Color(.2f, 1, .75f, .55f * fade) :
                absorbed > 0 ? new Color(.3f,.8f,1,.6f*fade) : new Color(1f, 0.3f + 0.55f * fade, 0.2f + 0.65f * fade, 0.65f * fade);
            yield return null;
        }
        hitFlash.gameObject.SetActive(false);
        damageLabel.gameObject.SetActive(false);
        hitAnimation = null;
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (initialized && boardManager != null)
            boardManager.OnSlotClicked(ownerId, position);
    }
}
