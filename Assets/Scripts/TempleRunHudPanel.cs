using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

/// <summary>
/// Restyles the existing top-left HUD into a compact, polished survival panel.
/// Reuses the GameManager's text fields and sliders, reparenting them inside a
/// single panel and laying everything out in panel-local coordinates so the
/// labels and bars align neatly. No Unity layout groups are used here so the
/// behaviour is fully deterministic regardless of layout-pass order.
/// </summary>
public class TempleRunHudPanel : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;

    [Header("Panel Layout")]
    [SerializeField] private Vector2 panelPosition = new Vector2(14f, -14f);
    [Tooltip("Width of the HUD panel. Height is auto-calculated from the content.")]
    [SerializeField] private float panelWidth = 290f;
    [Tooltip("Legacy panelSize field. Only the X component (width) is honoured; height is auto-sized.")]
    [FormerlySerializedAs("panelSize")]
    [SerializeField] private Vector2 legacyPanelSize = new Vector2(290f, 0f);
    [SerializeField] private float topPadding = 12f;
    [SerializeField] private float bottomPadding = 14f;
    [SerializeField] private float sidePadding = 14f;
    [SerializeField, Tooltip("Vertical gap between the day/night/rescue header and the stat bar section.")]
    private float headerToStatsGap = 12f;
    [SerializeField, Tooltip("Vertical gap between each stat row (hunger / water / energy).")]
    private float rowSpacing = 8f;

    [Header("Stat Row Layout")]
    [SerializeField, Tooltip("Width reserved for the stat label (Hunger/Water/Energy).")]
    private float statLabelWidth = 64f;
    [SerializeField, Tooltip("Horizontal gap between the stat label and its bar.")]
    private float statLabelGap = 8f;
    [SerializeField, Tooltip("Height of each bar/row. Increase for a thicker bar.")]
    private float statRowHeight = 22f;
    [SerializeField, Tooltip("Visual height of the bar fill area inside the row.")]
    private float barThickness = 18f;

    [Header("Text Sizes")]
    [SerializeField] private float dayNightFontSize = 24f;
    [SerializeField] private float stateFontSize = 16f;
    [SerializeField] private float statLabelFontSize = 14f;

    [Header("Stat Labels")]
    [SerializeField] private string hungerLabel = "Hunger";
    [SerializeField] private string waterLabel = "Water";
    [SerializeField] private string energyLabel = "Energy";

    [Header("Stat Colors")]
    [SerializeField] private Color hungerColor = new Color(0.95f, 0.73f, 0.22f);
    [SerializeField] private Color waterColor = new Color(0.34f, 0.8f, 1f);
    [SerializeField] private Color energyColor = new Color(0.6f, 0.95f, 0.45f);

    private RectTransform panelRect;

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();

        // Honour the legacy panelSize.x (the older inspector value) when the
        // designer left the new panelWidth at its default.
        if (legacyPanelSize.x > 1f && Mathf.Approximately(panelWidth, 290f))
        {
            panelWidth = legacyPanelSize.x;
        }

        ApplyStyle();
    }

    private void ApplyStyle()
    {
        if (gameManager == null || gameManager.dayNightText == null) return;

        Canvas canvas = gameManager.dayNightText.GetComponentInParent<Canvas>();
        if (canvas == null) return;

        // Heights derived from font sizes so the layout adapts when the
        // designer bumps font sizes in the inspector.
        const float accentThickness = 3f;
        const float accentGap = 2f;
        const float dayStateGap = 2f;
        float dayHeight = Mathf.Max(28f, dayNightFontSize * 1.25f);
        float stateHeight = Mathf.Max(20f, stateFontSize * 1.4f);
        float barsHeight = (statRowHeight * 3f) + (rowSpacing * 2f);
        float panelHeight =
            topPadding +
            accentThickness + accentGap +
            dayHeight + dayStateGap + stateHeight +
            headerToStatsGap +
            barsHeight +
            bottomPadding;

        panelRect = EnsurePanel(canvas.transform, panelHeight);

        float cursorY = -topPadding;
        cursorY -= EnsureAccentBar(panelRect, cursorY);
        cursorY -= 2f; // small gap after the accent line

        // Header texts
        ReparentText(gameManager.dayNightText, panelRect);
        StyleText(gameManager.dayNightText, dayNightFontSize, new Color(0.97f, 0.99f, 1f), FontStyles.Bold, TextAlignmentOptions.Left);
        PlaceText(gameManager.dayNightText, sidePadding, cursorY, panelWidth - sidePadding * 2f, dayHeight);
        cursorY -= dayHeight + 2f;

        ReparentText(gameManager.stateText, panelRect);
        StyleText(gameManager.stateText, stateFontSize, new Color(0.85f, 0.92f, 0.98f), FontStyles.Normal, TextAlignmentOptions.TopLeft);
        PlaceText(gameManager.stateText, sidePadding, cursorY, panelWidth - sidePadding * 2f, stateHeight);
        cursorY -= stateHeight;

        cursorY -= headerToStatsGap;

        // Stat rows: label and bar share the same row Y, vertically centred.
        cursorY = LayoutStatRow(cursorY, "HungerLabel", hungerLabel, gameManager.hungerSlider, hungerColor);
        cursorY -= rowSpacing;
        cursorY = LayoutStatRow(cursorY, "WaterLabel", waterLabel, gameManager.waterSlider, waterColor);
        cursorY -= rowSpacing;
        cursorY = LayoutStatRow(cursorY, "EnergyLabel", energyLabel, gameManager.energySlider, energyColor);

        RemoveStaleLegacyChildren(panelRect);
    }

    /// <summary>
    /// Returns the new cursor Y after laying out one (label + bar) row.
    /// </summary>
    private float LayoutStatRow(float rowTopY, string labelObjectName, string labelText, Slider slider, Color barColor)
    {
        if (slider == null) return rowTopY;

        // Label — anchored top-left of panel.
        TextMeshProUGUI label = EnsureLabel(panelRect, labelObjectName, labelText, barColor);
        PlaceLabel(label.rectTransform, sidePadding, rowTopY, statLabelWidth, statRowHeight);

        // Bar — anchored top-left of panel, to the right of the label.
        float barX = sidePadding + statLabelWidth + statLabelGap;
        float barWidth = Mathf.Max(60f, panelWidth - barX - sidePadding);
        float barTopY = rowTopY - (statRowHeight - barThickness) * 0.5f;

        ReparentSlider(slider, panelRect);
        StyleSlider(slider, barColor);

        RectTransform sr = slider.GetComponent<RectTransform>();
        sr.anchorMin = new Vector2(0f, 1f);
        sr.anchorMax = new Vector2(0f, 1f);
        sr.pivot = new Vector2(0f, 1f);
        sr.anchoredPosition = new Vector2(barX, barTopY);
        sr.sizeDelta = new Vector2(barWidth, barThickness);

        return rowTopY - statRowHeight;
    }

    // ---------------------------------------------------------------
    //  Panel
    // ---------------------------------------------------------------

    private RectTransform EnsurePanel(Transform parent, float height)
    {
        Transform existing = parent.Find("TempleRunHudPanel");
        GameObject panelObject = existing != null ? existing.gameObject : new GameObject("TempleRunHudPanel");
        if (existing == null) panelObject.transform.SetParent(parent, false);
        // Keep the panel at a sensible position in the canvas (in front of the
        // background sprite but behind floating HUD overlays). SetAsFirstSibling
        // would render the panel UNDER everything else, which can hide its bars.
        panelObject.transform.SetSiblingIndex(0);

        RectTransform rect = panelObject.GetComponent<RectTransform>();
        if (rect == null) rect = panelObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = panelPosition;
        rect.sizeDelta = new Vector2(panelWidth, height);

        Image bg = panelObject.GetComponent<Image>();
        if (bg == null) bg = panelObject.AddComponent<Image>();
        bg.color = new Color(0.08f, 0.11f, 0.16f, 0.78f);
        bg.raycastTarget = false;

        Outline outline = panelObject.GetComponent<Outline>();
        if (outline == null) outline = panelObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.55f, 0.67f, 0.82f, 0.28f);
        outline.effectDistance = new Vector2(1f, -1f);

        // Make sure no leftover layout components from the previous version of
        // this script try to fight our absolute positioning.
        VerticalLayoutGroup vlg = panelObject.GetComponent<VerticalLayoutGroup>();
        if (vlg != null)
        {
            if (Application.isPlaying) Destroy(vlg);
            else DestroyImmediate(vlg);
        }
        ContentSizeFitter csf = panelObject.GetComponent<ContentSizeFitter>();
        if (csf != null)
        {
            if (Application.isPlaying) Destroy(csf);
            else DestroyImmediate(csf);
        }

        return rect;
    }

    /// <summary>Places the accent line and returns the height it consumed.</summary>
    private float EnsureAccentBar(RectTransform parent, float topY)
    {
        Transform existing = parent.Find("TopAccent");
        GameObject accent = existing != null ? existing.gameObject : new GameObject("TopAccent");
        if (existing == null) accent.transform.SetParent(parent, false);
        accent.transform.SetSiblingIndex(0);

        const float thickness = 3f;

        RectTransform rect = accent.GetComponent<RectTransform>();
        if (rect == null) rect = accent.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(sidePadding, topY);
        rect.sizeDelta = new Vector2(panelWidth - sidePadding * 2f, thickness);

        Image img = accent.GetComponent<Image>();
        if (img == null) img = accent.AddComponent<Image>();
        img.color = new Color(0.37f, 0.78f, 1f, 0.85f);
        img.raycastTarget = false;

        return thickness;
    }

    /// <summary>Removes any orphaned objects from the previous layout-group
    /// version of this script (HeaderGroup / StatsGroup / spacer / rows that
    /// might still be lingering from a previous Play session).</summary>
    private static void RemoveStaleLegacyChildren(RectTransform panel)
    {
        string[] staleNames = { "HeaderGroup", "StatsGroup", "StatsSpacer", "HungerRow", "WaterRow", "EnergyRow" };
        for (int i = 0; i < staleNames.Length; i++)
        {
            Transform child = panel.Find(staleNames[i]);
            if (child == null) continue;
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }
    }

    // ---------------------------------------------------------------
    //  Texts
    // ---------------------------------------------------------------

    private static void ReparentText(TextMeshProUGUI text, RectTransform panel)
    {
        if (text == null) return;
        if (text.transform.parent != panel)
        {
            text.rectTransform.SetParent(panel, false);
        }
    }

    private void StyleText(TextMeshProUGUI text, float fontSize, Color color, FontStyles style, TextAlignmentOptions alignment)
    {
        if (text == null) return;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.fontStyle = style;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.characterSpacing = 1f;
        text.raycastTarget = false;

        Outline outline = text.GetComponent<Outline>();
        if (outline == null) outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1f, -1f);
    }

    private static void PlaceText(TextMeshProUGUI text, float x, float topY, float width, float height)
    {
        if (text == null) return;
        RectTransform rect = text.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, topY);
        rect.sizeDelta = new Vector2(width, height);
    }

    private TextMeshProUGUI EnsureLabel(RectTransform parent, string name, string text, Color color)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name);
        if (existing == null) obj.transform.SetParent(parent, false);

        TextMeshProUGUI label = obj.GetComponent<TextMeshProUGUI>();
        if (label == null) label = obj.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = statLabelFontSize;
        label.color = color;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        label.enableAutoSizing = false;
        label.raycastTarget = false;

        return label;
    }

    private static void PlaceLabel(RectTransform rect, float x, float topY, float width, float height)
    {
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(x, topY);
        rect.sizeDelta = new Vector2(width, height);
    }

    // ---------------------------------------------------------------
    //  Slider
    // ---------------------------------------------------------------

    private static void ReparentSlider(Slider slider, RectTransform panel)
    {
        if (slider == null) return;
        // Drop any LayoutElement left over from the previous version of this
        // script — it would conflict with our absolute positioning.
        LayoutElement le = slider.GetComponent<LayoutElement>();
        if (le != null)
        {
            if (Application.isPlaying) Destroy(le);
            else DestroyImmediate(le);
        }

        if (slider.transform.parent != panel)
        {
            slider.transform.SetParent(panel, false);
        }
    }

    private void StyleSlider(Slider slider, Color fillColor)
    {
        slider.interactable = false;

        Image bg = slider.targetGraphic as Image;
        if (bg != null)
        {
            bg.color = new Color(1f, 1f, 1f, 0.18f);
            // Stretch the background to fill the slider rect so the track
            // matches the bar thickness exactly.
            RectTransform bgRect = bg.rectTransform;
            bgRect.anchorMin = Vector2.zero;
            bgRect.anchorMax = Vector2.one;
            bgRect.offsetMin = Vector2.zero;
            bgRect.offsetMax = Vector2.zero;
        }

        if (slider.fillRect != null)
        {
            Image fill = slider.fillRect.GetComponent<Image>();
            if (fill != null) fill.color = fillColor;

            // Make the Fill Area cover the full slider so the fill bar matches
            // the bar thickness; a tiny 1px inset gives a clean track-edge look.
            RectTransform fillArea = slider.fillRect.parent as RectTransform;
            if (fillArea != null)
            {
                fillArea.anchorMin = Vector2.zero;
                fillArea.anchorMax = Vector2.one;
                fillArea.offsetMin = new Vector2(1f, 1f);
                fillArea.offsetMax = new Vector2(-1f, -1f);
            }
        }

        Transform handleArea = slider.transform.Find("Handle Slide Area");
        if (handleArea != null) handleArea.gameObject.SetActive(false);
    }
}
