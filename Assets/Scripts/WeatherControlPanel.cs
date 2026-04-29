using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Optional demo panel for forcing night/rain during play mode.
/// Does not change AI logic; it only calls GameManager weather controls.
/// </summary>
public class WeatherControlPanel : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;
    [SerializeField] private DemoScenarioController scenarioController;
    [SerializeField] private Vector2 anchoredPosition = new Vector2(-14f, -14f);
    [SerializeField] private Vector2 buttonSize = new Vector2(130f, 42f);
    [SerializeField] private float buttonGap = 10f;
    [SerializeField] private float panelPadding = 8f;
    [SerializeField] private float rowGap = 8f;
    [SerializeField] private float textFontSize = 16f;
    [SerializeField] private bool respectMainMenuDebugMode = true;

    private Button exitButton;
    private Button nightButton;
    private Button rainButton;
    private Button helicopterButton;
    private TextMeshProUGUI exitText;
    private TextMeshProUGUI nightText;
    private TextMeshProUGUI rainText;
    private TextMeshProUGUI helicopterText;
    private GameObject panelRoot;

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (!respectMainMenuDebugMode || MainMenuPauseController.IsDebugModeEnabledGlobal())
        {
            EnsureScenarioController();
            BuildPanel();
        }
    }

    private void Update()
    {
        if (respectMainMenuDebugMode)
        {
            bool debugEnabled = MainMenuPauseController.IsDebugModeEnabledGlobal();
            if (!debugEnabled)
            {
                if (panelRoot != null) panelRoot.SetActive(false);
                return;
            }
        }

        if (panelRoot == null)
        {
            EnsureScenarioController();
            BuildPanel();
        }
        if (panelRoot != null && !panelRoot.activeSelf) panelRoot.SetActive(true);

        if (gameManager == null) return;
        if (nightText != null) nightText.text = gameManager.isNight ? "Day" : "Night";
        if (rainText != null) rainText.text = gameManager.isRaining ? "Stop Rain" : "Rain";
        if (helicopterText != null) helicopterText.text = gameManager.win || gameManager.lose ? "Heli Done" : "Helicopter";
        if (helicopterButton != null)
            helicopterButton.interactable = !gameManager.win && !gameManager.lose;
        if (scenarioController != null && exitText != null) exitText.text = scenarioController.ExitVisibleNow ? "Hide Exit" : "Show Exit";
    }

    private void BuildPanel()
    {
        if (panelRoot != null) return;

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObject = new GameObject("Weather Control Canvas");
            canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvasObject.AddComponent<CanvasScaler>();
            canvasObject.AddComponent<GraphicRaycaster>();
        }

        GameObject panel = new GameObject("Weather Control Panel");
        panel.transform.SetParent(canvas.transform, false);
        panelRoot = panel;

        RectTransform rect = panel.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(1f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = anchoredPosition;
        rect.sizeDelta = new Vector2(panelPadding * 2f + buttonSize.x * 4f + buttonGap * 3f,
                                     panelPadding * 2f + buttonSize.y * 2f + rowGap);

        Image bg = panel.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.55f);

        float x0 = panelPadding;
        float x1 = x0 + buttonSize.x + buttonGap;
        float x2 = x1 + buttonSize.x + buttonGap;
        float x3 = x2 + buttonSize.x + buttonGap;
        float y0 = -panelPadding;
        float y1 = y0 - buttonSize.y - rowGap;

        nightButton = CreateButton(panel.transform, "Night Button", new Vector2(x0, y0), "Night", new Color(0.16f, 0.24f, 0.48f, 0.95f), out nightText);
        rainButton = CreateButton(panel.transform, "Rain Button", new Vector2(x1, y0), "Rain", new Color(0.1f, 0.42f, 0.62f, 0.95f), out rainText);
        Button clearButton = CreateButton(panel.transform, "Clear Button", new Vector2(x2, y0), "Clear", new Color(0.28f, 0.42f, 0.2f, 0.95f), out _);
        helicopterButton = CreateButton(panel.transform, "Helicopter Button", new Vector2(x3, y0), "Helicopter", new Color(0.48f, 0.38f, 0.16f, 0.95f), out helicopterText);
        exitButton = CreateButton(panel.transform, "Exit Button", new Vector2(x0, y1), "Hide Exit", new Color(0.48f, 0.26f, 0.18f, 0.95f), out exitText);
        Button addFoodButton = CreateButton(panel.transform, "Add Food Button", new Vector2(x1, y1), "+ Food", new Color(0.62f, 0.48f, 0.16f, 0.95f), out _);
        Button addWaterButton = CreateButton(panel.transform, "Add Water Button", new Vector2(x2, y1), "+ Water", new Color(0.14f, 0.48f, 0.62f, 0.95f), out _);
        Button shuffleButton = CreateButton(panel.transform, "Shuffle Button", new Vector2(x3, y1), "Shuffle", new Color(0.32f, 0.32f, 0.42f, 0.95f), out _);

        if (gameManager != null)
        {
            nightButton.onClick.AddListener(gameManager.ToggleNight);
            rainButton.onClick.AddListener(gameManager.ToggleRain);
            clearButton.onClick.AddListener(gameManager.ClearWeather);
            helicopterButton.onClick.AddListener(gameManager.TriggerHelicopterRescueNow);
        }

        if (scenarioController != null)
        {
            exitButton.onClick.AddListener(scenarioController.ToggleExit);
            addFoodButton.onClick.AddListener(scenarioController.AddFood);
            addWaterButton.onClick.AddListener(scenarioController.AddWater);
            shuffleButton.onClick.AddListener(scenarioController.ShuffleResources);
        }
    }

    private void EnsureScenarioController()
    {
        if (scenarioController == null) scenarioController = FindFirstObjectByType<DemoScenarioController>();
        if (scenarioController == null)
        {
            GameObject controllerObject = new GameObject("DemoScenarioController");
            scenarioController = controllerObject.AddComponent<DemoScenarioController>();
        }
    }

    private Button CreateButton(Transform parent, string name, Vector2 position, string label, Color color, out TextMeshProUGUI text)
    {
        GameObject buttonObject = new GameObject(name);
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = buttonSize;

        Image image = buttonObject.AddComponent<Image>();
        image.color = color;

        Button button = buttonObject.AddComponent<Button>();

        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(buttonObject.transform, false);

        RectTransform textRect = textObject.AddComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        text = textObject.AddComponent<TextMeshProUGUI>();
        text.text = label;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = textFontSize;
        text.color = Color.white;

        return button;
    }
}
