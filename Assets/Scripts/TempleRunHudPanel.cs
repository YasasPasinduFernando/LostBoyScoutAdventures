using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Restyles the existing top-left HUD into a compact adventure-game panel.
/// It reuses the current GameManager text/sliders and only adjusts presentation.
/// </summary>
public class TempleRunHudPanel : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;

    [Header("Panel Layout")]
    [SerializeField] private Vector2 panelPosition = new Vector2(14f, -14f);
    [SerializeField] private Vector2 panelSize = new Vector2(260f, 152f);
    [SerializeField] private float topPadding = 12f;
    [SerializeField] private float sidePadding = 16f;
    [SerializeField, Tooltip("Pushes Hunger/Water/Energy rows downward inside the panel.")]
    private float statRowsTopPadding = 12f;

    [Header("Text Sizes")]
    [SerializeField] private float dayNightFontSize = 24f;
    [SerializeField] private float stateFontSize = 16f;
    [SerializeField] private float statLabelFontSize = 12f;

    [Header("Stat Labels")]
    [SerializeField] private string hungerLabel = "Hunger";
    [SerializeField] private string waterLabel = "Water";
    [SerializeField] private string energyLabel = "Energy";

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        ApplyStyle();
    }

    private void ApplyStyle()
    {
        if (gameManager == null || gameManager.dayNightText == null) return;

        Canvas canvas = gameManager.dayNightText.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        RectTransform panelRect = EnsurePanel(canvas.transform);
        StyleTopTexts();
        float rowStart = 76f + statRowsTopPadding;
        StyleSlider(panelRect, gameManager.hungerSlider, hungerLabel, new Color(0.95f, 0.73f, 0.22f), rowStart);
        StyleSlider(panelRect, gameManager.waterSlider, waterLabel, new Color(0.34f, 0.8f, 1f), rowStart + 26f);
        StyleSlider(panelRect, gameManager.energySlider, energyLabel, new Color(0.6f, 0.95f, 0.45f), rowStart + 52f);
    }

    private RectTransform EnsurePanel(Transform parent)
    {
        Transform existing = parent.Find("TempleRunHudPanel");
        GameObject panelObject = existing != null ? existing.gameObject : new GameObject("TempleRunHudPanel");
        if (existing == null) panelObject.transform.SetParent(parent, false);
        panelObject.transform.SetAsFirstSibling();

        RectTransform rect = panelObject.GetComponent<RectTransform>();
        if (rect == null) rect = panelObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = panelPosition;
        rect.sizeDelta = panelSize;

        Image bg = panelObject.GetComponent<Image>();
        if (bg == null) bg = panelObject.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.11f, 0.16f, 0.72f);

        Outline outline = panelObject.GetComponent<Outline>();
        if (outline == null) outline = panelObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.55f, 0.67f, 0.82f, 0.22f);
        outline.effectDistance = new Vector2(1f, -1f);

        EnsureAccent(panelObject.transform);

        return rect;
    }

    private void StyleTopTexts()
    {
        float stateWidth = Mathf.Max(80f, panelSize.x - sidePadding * 2f);
        StyleText(gameManager.dayNightText, new Vector2(sidePadding, -topPadding), new Vector2(120f, 28f), dayNightFontSize, new Color(0.97f, 0.99f, 1f));
        StyleText(gameManager.stateText, new Vector2(sidePadding, -(topPadding + 30f)), new Vector2(stateWidth, 34f), stateFontSize, new Color(0.85f, 0.92f, 0.98f));

        gameManager.dayNightText.alignment = TextAlignmentOptions.Left;
        gameManager.stateText.alignment = TextAlignmentOptions.TopLeft;
    }

    private void StyleText(TextMeshProUGUI text, Vector2 anchoredPos, Vector2 size, float fontSize, Color color)
    {
        if (text == null) return;
        RectTransform rect = text.rectTransform;
        rect.SetParent(rect.parent, false);
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = anchoredPos;
        rect.sizeDelta = size;

        text.fontSize = fontSize;
        text.color = color;
        text.enableWordWrapping = true;
        text.characterSpacing = 1f;

        Outline outline = text.GetComponent<Outline>();
        if (outline == null) outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.45f);
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private void StyleSlider(RectTransform panelRect, Slider slider, string label, Color fillColor, float y)
    {
        if (slider == null) return;

        RectTransform sliderRect = slider.GetComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0f, 1f);
        sliderRect.anchorMax = new Vector2(0f, 1f);
        sliderRect.pivot = new Vector2(0f, 1f);
        float labelWidth = 70f;
        float labelGap = 6f;
        float barWidth = Mathf.Max(90f, panelSize.x - sidePadding * 2f - labelWidth - labelGap);
        sliderRect.anchoredPosition = new Vector2(sidePadding + labelWidth + labelGap, -y);
        sliderRect.sizeDelta = new Vector2(barWidth, 14f);

        Image bg = slider.targetGraphic as Image;
        if (bg != null) bg.color = new Color(1f, 1f, 1f, 0.14f);

        if (slider.fillRect != null)
        {
            Image fill = slider.fillRect.GetComponent<Image>();
            if (fill != null) fill.color = fillColor;
        }

        Transform handle = slider.transform.Find("Handle Slide Area");
        if (handle != null) handle.gameObject.SetActive(false);

        EnsureSliderLabel(panelRect, label, y, fillColor);
    }

    private void EnsureSliderLabel(RectTransform panelRect, string label, float y, Color color)
    {
        Transform existing = panelRect.Find(label + "Label");
        GameObject labelObject = existing != null ? existing.gameObject : new GameObject(label + "Label");
        if (existing == null) labelObject.transform.SetParent(panelRect, false);

        RectTransform rect = labelObject.GetComponent<RectTransform>();
        if (rect == null) rect = labelObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(sidePadding, -y - 2f);
        rect.sizeDelta = new Vector2(70f, 18f);

        TextMeshProUGUI text = labelObject.GetComponent<TextMeshProUGUI>();
        if (text == null) text = labelObject.AddComponent<TextMeshProUGUI>();
        text.text = label;
        text.fontSize = statLabelFontSize;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = color;
        text.enableWordWrapping = false;
        text.overflowMode = TextOverflowModes.Overflow;
        text.enableAutoSizing = false;
    }

    private void EnsureAccent(Transform parent)
    {
        Transform existing = parent.Find("TopAccent");
        GameObject accentObject = existing != null ? existing.gameObject : new GameObject("TopAccent");
        if (existing == null) accentObject.transform.SetParent(parent, false);

        RectTransform rect = accentObject.GetComponent<RectTransform>();
        if (rect == null) rect = accentObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -2f);
        rect.offsetMin = new Vector2(sidePadding, -6f);
        rect.offsetMax = new Vector2(-sidePadding, 0f);
        rect.sizeDelta = new Vector2(0f, 3f);

        Image img = accentObject.GetComponent<Image>();
        if (img == null) img = accentObject.AddComponent<Image>();
        img.color = new Color(0.37f, 0.78f, 1f, 0.8f);
    }
}
