using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small optional overlay explaining that resources start unknown and are learned by perception.
/// </summary>
public class AIKnowledgeLegendPanel : MonoBehaviour
{
    [SerializeField] private Vector2 anchoredPosition = new Vector2(14f, -14f);
    [SerializeField] private Vector2 size = new Vector2(285f, 102f);

    private void Start()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("AI Knowledge Canvas");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();
            canvasObject.AddComponent<GraphicRaycaster>();
        }

        GameObject panel = new GameObject("AI Knowledge Legend");
        panel.transform.SetParent(canvas.transform, false);

        RectTransform panelRect = panel.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = anchoredPosition;
        panelRect.sizeDelta = size;

        Image bg = panel.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.58f);

        GameObject textObject = new GameObject("Legend Text");
        textObject.transform.SetParent(panel.transform, false);

        RectTransform textRect = textObject.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(10f, 8f);
        textRect.offsetMax = new Vector2(-10f, -8f);

        TextMeshProUGUI text = textObject.AddComponent<TextMeshProUGUI>();
        text.fontSize = 13f;
        text.color = Color.white;
        text.text =
            "<b>AI Knowledge</b>\n" +
            "Resources unknown at start\n" +
            "Scout discovers by vision\n" +
            "Discovered locations are stored in memory";
    }
}
