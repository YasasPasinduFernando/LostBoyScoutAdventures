using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Large centered environment announcement for day/night/rain changes.
/// Presentation only.
/// </summary>
public class EnvironmentAnnouncementOverlay : MonoBehaviour
{
    [SerializeField] private float lifetime = 1.8f;
    [SerializeField] private float fadeDuration = 0.45f;
    [SerializeField] private float fontSize = 42f;
    [SerializeField] private Vector2 panelSize = new Vector2(520f, 92f);
    [SerializeField] private float warningFontSize = 22f;
    [SerializeField] private Vector2 warningPanelSize = new Vector2(320f, 42f);

    private CanvasGroup canvasGroup;
    private TextMeshProUGUI label;
    private RectTransform warningRoot;
    private CanvasGroup warningCanvasGroup;
    private TextMeshProUGUI warningLabel;
    private float timer;
    private bool showing;
    private bool warningVisible;

    private void Start()
    {
        BuildUi();
        SetVisible(false, 0f);
    }

    private void Update()
    {
        if (!showing)
        {
            if (warningCanvasGroup != null)
            {
                float target = warningVisible ? 1f : 0f;
                warningCanvasGroup.alpha = Mathf.MoveTowards(warningCanvasGroup.alpha, target, Time.deltaTime / 0.2f);
            }
            return;
        }

        timer -= Time.deltaTime;
        if (timer <= 0f)
        {
            SetVisible(false, Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.deltaTime / fadeDuration));
            if (canvasGroup.alpha <= 0.001f) showing = false;
            return;
        }

        SetVisible(true, Mathf.MoveTowards(canvasGroup.alpha, 1f, Time.deltaTime / fadeDuration));

        if (warningCanvasGroup != null)
        {
            float target = warningVisible ? 1f : 0f;
            warningCanvasGroup.alpha = Mathf.MoveTowards(warningCanvasGroup.alpha, target, Time.deltaTime / 0.2f);
        }
    }

    public void Show(string message, Color color)
    {
        if (label == null || canvasGroup == null) BuildUi();
        label.text = message;
        label.color = color;
        gameObject.SetActive(true);
        canvasGroup.alpha = 0f;
        timer = lifetime;
        showing = true;
    }

    public void SetPersistentWarning(string message, Color color, bool active)
    {
        if (warningLabel == null || warningCanvasGroup == null) BuildUi();

        warningVisible = active && !string.IsNullOrWhiteSpace(message);
        if (!warningVisible) return;

        warningLabel.text = message;
        warningLabel.color = color;
    }

    private void BuildUi()
    {
        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("Environment Announcement Canvas");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();
            canvasObject.AddComponent<GraphicRaycaster>();
            transform.SetParent(canvas.transform, false);
        }

        RectTransform root = gameObject.GetComponent<RectTransform>();
        if (root == null) root = gameObject.AddComponent<RectTransform>();
        root.SetParent(canvas.transform, false);
        root.anchorMin = new Vector2(0.5f, 0.2f);
        root.anchorMax = new Vector2(0.5f, 0.2f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.sizeDelta = panelSize;

        Image bg = GetComponent<Image>();
        if (bg == null) bg = gameObject.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.04f, 0.06f, 0.58f);

        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        Transform existing = transform.Find("Label");
        GameObject textObject = existing != null ? existing.gameObject : new GameObject("Label");
        if (existing == null) textObject.transform.SetParent(transform, false);

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        if (textRect == null) textRect = textObject.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(18f, 12f);
        textRect.offsetMax = new Vector2(-18f, -12f);

        label = textObject.GetComponent<TextMeshProUGUI>();
        if (label == null) label = textObject.AddComponent<TextMeshProUGUI>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        Transform warningExisting = canvas.transform.Find("Environment Warning Panel");
        GameObject warningObject = warningExisting != null ? warningExisting.gameObject : new GameObject("Environment Warning Panel");
        if (warningExisting == null) warningObject.transform.SetParent(canvas.transform, false);

        warningRoot = warningObject.GetComponent<RectTransform>();
        if (warningRoot == null) warningRoot = warningObject.AddComponent<RectTransform>();
        warningRoot.anchorMin = new Vector2(0.5f, 0.2f);
        warningRoot.anchorMax = new Vector2(0.5f, 0.2f);
        warningRoot.pivot = new Vector2(0.5f, 1f);
        warningRoot.anchoredPosition = new Vector2(0f, -14f);
        warningRoot.sizeDelta = warningPanelSize;

        Image warningBg = warningObject.GetComponent<Image>();
        if (warningBg == null) warningBg = warningObject.AddComponent<Image>();
        warningBg.color = new Color(0.1f, 0.08f, 0.08f, 0.7f);

        warningCanvasGroup = warningObject.GetComponent<CanvasGroup>();
        if (warningCanvasGroup == null) warningCanvasGroup = warningObject.AddComponent<CanvasGroup>();
        warningCanvasGroup.interactable = false;
        warningCanvasGroup.blocksRaycasts = false;
        warningCanvasGroup.alpha = 0f;

        Transform warningLabelExisting = warningObject.transform.Find("Label");
        GameObject warningTextObject = warningLabelExisting != null ? warningLabelExisting.gameObject : new GameObject("Label");
        if (warningLabelExisting == null) warningTextObject.transform.SetParent(warningObject.transform, false);

        RectTransform warningTextRect = warningTextObject.GetComponent<RectTransform>();
        if (warningTextRect == null) warningTextRect = warningTextObject.AddComponent<RectTransform>();
        warningTextRect.anchorMin = Vector2.zero;
        warningTextRect.anchorMax = Vector2.one;
        warningTextRect.offsetMin = new Vector2(14f, 8f);
        warningTextRect.offsetMax = new Vector2(-14f, -8f);

        warningLabel = warningTextObject.GetComponent<TextMeshProUGUI>();
        if (warningLabel == null) warningLabel = warningTextObject.AddComponent<TextMeshProUGUI>();
        warningLabel.alignment = TextAlignmentOptions.Center;
        warningLabel.fontSize = warningFontSize;
        warningLabel.textWrappingMode = TextWrappingModes.NoWrap;
    }

    private void SetVisible(bool visible, float alpha)
    {
        if (canvasGroup != null) canvasGroup.alpha = alpha;
    }
}
