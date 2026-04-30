using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Attach this to an empty GameObject.
/// Assign a full-screen panel (with your background image) as Main Menu.
/// Optional: assign another panel for Pause Menu, or it will be auto-created.
/// </summary>
public class MainMenuPauseController : MonoBehaviour
{
    private enum PlayControlMode
    {
        AI,
        Manual
    }

    private enum GameLevel
    {
        Level1,
        Level2
    }

    private enum GameDifficulty
    {
        Easy,
        Normal,
        Hard
    }

    [Header("Panels")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject pauseMenuPanel;

    [Header("Main Menu Visual")]
    [SerializeField] private Color mainMenuOverlayColor = new Color(0f, 0f, 0f, 0.45f);
    [SerializeField] private Sprite mainMenuOverlaySprite;
    [SerializeField] private bool preserveSpriteAspect = true;

    [Header("Main Menu SFX")]
    [Tooltip("Optional AudioSource used for main menu music/sound. If empty, one is auto-created on this object.")]
    [SerializeField] private AudioSource mainMenuAudioSource;
    [Tooltip("Sound/music played while the main menu is visible.")]
    [SerializeField] private AudioClip mainMenuClip;
    [SerializeField] private bool loopMainMenuClip = true;
    [SerializeField, Range(0f, 1f)] private float mainMenuVolume = 0.7f;
    [Tooltip("Keeps menu audio audible even if another script pauses the AudioListener.")]
    [SerializeField] private bool ignoreListenerPauseForMenu = true;

    [Header("Pause Menu Visual")]
    [SerializeField] private Color pauseMenuOverlayColor = new Color(0f, 0f, 0f, 0.6f);
    [SerializeField] private Sprite pauseMenuOverlaySprite;

    [Header("Behavior")]
    [SerializeField] private bool pauseWithEscape = true;
    [SerializeField] private bool showQuitButton = true;
    [SerializeField] private KeyCode pauseFallbackKey = KeyCode.P;

    private bool gameStarted;
    private bool isPaused;
    private bool hasPlayedAtLeastOnce;
    private PlayControlMode selectedMode = PlayControlMode.AI;
    private GameLevel selectedLevel = GameLevel.Level1;
    private GameDifficulty selectedDifficulty = GameDifficulty.Normal;
    private bool selectedAutoRescue = true;
    private bool selectedDebugMode = false;
    private bool selectedAutoFoodWaterAi = true;
    private bool selectedFixedEnergyLevel = false;
    private ScoutAI scoutAI;
    private GameManager gameManager;

    private static bool hasPendingRestartMode;
    private static bool hasPendingShowMainMenu;
    private static PlayControlMode pendingRestartMode = PlayControlMode.AI;
    private static GameLevel pendingRestartLevel = GameLevel.Level1;
    private static GameDifficulty pendingRestartDifficulty = GameDifficulty.Normal;
    private static bool pendingRestartAutoRescue = true;
    private static bool pendingRestartDebugMode = false;
    private static bool pendingRestartAutoFoodWaterAi = true;
    private static bool pendingRestartFixedEnergyLevel = false;
    private static bool globalDebugModeEnabled = false;

    public static bool IsDebugModeEnabledGlobal() => globalDebugModeEnabled;

    private void Start()
    {
        EnsureCanvasAndPanels();
        ApplyPanelVisuals();
        EnsureMainMenuButtons();
        EnsurePauseMenuButtons();
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null) selectedAutoRescue = gameManager.IsAutoHelicopterRescueEnabled;
        selectedDebugMode = globalDebugModeEnabled;

        if (hasPendingRestartMode)
        {
            selectedMode = pendingRestartMode;
            selectedLevel = pendingRestartLevel;
            selectedDifficulty = pendingRestartDifficulty;
            selectedAutoRescue = pendingRestartAutoRescue;
            selectedDebugMode = pendingRestartDebugMode;
            selectedAutoFoodWaterAi = pendingRestartAutoFoodWaterAi;
            selectedFixedEnergyLevel = pendingRestartFixedEnergyLevel;
            hasPendingRestartMode = false;
            StartGameInternal();
            return;
        }

        if (hasPendingShowMainMenu)
        {
            selectedMode = pendingRestartMode;
            selectedLevel = pendingRestartLevel;
            selectedDifficulty = pendingRestartDifficulty;
            selectedAutoRescue = pendingRestartAutoRescue;
            selectedDebugMode = pendingRestartDebugMode;
            selectedAutoFoodWaterAi = pendingRestartAutoFoodWaterAi;
            selectedFixedEnergyLevel = pendingRestartFixedEnergyLevel;
            hasPendingShowMainMenu = false;
            RefreshLevelToggleVisuals();
            RefreshDifficultyToggleVisuals();
            RefreshAutoRescueVisuals();
            RefreshDebugModeVisuals();
            RefreshAutoFoodWaterAiVisuals();
            RefreshFixedEnergyLevelVisuals();
        }

        ShowMainMenu();
    }

    private void Update()
    {
        if (!pauseWithEscape) return;

        if (IsPauseTogglePressed())
        {
            if (!gameStarted)
            {
                StartGame();
                return;
            }

            if (isPaused) ResumeGame();
            else PauseGame();
        }
    }

    private bool IsPauseTogglePressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        // Legacy input manager support (only when enabled in Player Settings).
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
        if (Input.GetKeyDown(pauseFallbackKey)) return true;
#endif

#if ENABLE_INPUT_SYSTEM
        // New input system support.
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        if (kb != null && kb.pKey.wasPressedThisFrame) return true;
#endif

        return false;
    }

    public void StartGame()
    {
        StartGameAI();
    }

    public void StartGameAI()
    {
        selectedMode = PlayControlMode.AI;
        StartGameForSelectedMode();
    }

    public void StartGameManual()
    {
        selectedMode = PlayControlMode.Manual;
        StartGameForSelectedMode();
    }

    private void StartGameForSelectedMode()
    {
        // If the player already completed/played a round and went back to menu,
        // start from a fresh scene so no stale win/lose/game-over state remains.
        if (hasPlayedAtLeastOnce || IsRoundEndedInGameManager())
        {
            pendingRestartMode = selectedMode;
            pendingRestartLevel = selectedLevel;
            pendingRestartDifficulty = selectedDifficulty;
            pendingRestartAutoRescue = selectedAutoRescue;
            pendingRestartDebugMode = selectedDebugMode;
            pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
            pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
            hasPendingRestartMode = true;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        StartGameInternal();
    }

    private void StartGameInternal()
    {
        gameStarted = true;
        isPaused = false;
        hasPlayedAtLeastOnce = true;
        Time.timeScale = 1f;
        StopMainMenuSound();
        ApplySelectedLevel();
        ApplySelectedDifficulty();
        ApplySelectedAutoRescue();
        ApplySelectedDebugMode();
        ApplySelectedAutoFoodWaterAi();
        ApplySelectedFixedEnergyLevel();
        ApplySelectedControlMode();

        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
    }

    public void PrepareRestartInCurrentMode()
    {
        if (!gameStarted) return;
        pendingRestartMode = selectedMode;
        pendingRestartLevel = selectedLevel;
        pendingRestartDifficulty = selectedDifficulty;
        pendingRestartAutoRescue = selectedAutoRescue;
        pendingRestartDebugMode = selectedDebugMode;
        pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
        pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
        hasPendingRestartMode = true;
    }

    public void PauseGame()
    {
        if (!gameStarted) return;

        isPaused = true;
        Time.timeScale = 0f;
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(true);
    }

    public void ResumeGame()
    {
        if (!gameStarted) return;

        isPaused = false;
        Time.timeScale = 1f;
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
    }

    public void ReturnToMainMenu()
    {
        gameStarted = false;
        isPaused = false;
        Time.timeScale = 0f;
        if (scoutAI == null) scoutAI = FindFirstObjectByType<ScoutAI>();
        if (scoutAI != null) scoutAI.SetManualPlayerControl(false);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        ShowPrimaryMenu();
        PlayMainMenuSound();
    }

    /// <summary>
    /// Returns to the main menu from a finished round (win/lose). Reloads
    /// the current scene so all per-round state (red overlay, AI stops,
    /// resources, win/lose flags) is reset, then shows the main menu while
    /// remembering the player's last mode/level selections.
    /// </summary>
    public void GoToMainMenuFromGameOver()
    {
        pendingRestartMode = selectedMode;
        pendingRestartLevel = selectedLevel;
        pendingRestartDifficulty = selectedDifficulty;
        pendingRestartAutoRescue = selectedAutoRescue;
        pendingRestartDebugMode = selectedDebugMode;
        pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
        pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
        hasPendingRestartMode = false;
        hasPendingShowMainMenu = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void QuitGame()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
        // Force stop play mode in Editor.
        UnityEditor.EditorApplication.isPaused = false;
        UnityEditor.EditorApplication.isPlaying = false;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (UnityEditor.EditorApplication.isPlaying)
            {
                UnityEditor.EditorApplication.isPlaying = false;
            }
        };
#else
        Application.Quit();
#endif
    }

    private void ShowMainMenu()
    {
        gameStarted = false;
        isPaused = false;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        ShowPrimaryMenu();
        PlayMainMenuSound();
        Time.timeScale = 0f;
    }

    private void EnsureMainMenuAudioSource()
    {
        if (mainMenuAudioSource != null) return;
        mainMenuAudioSource = GetComponent<AudioSource>();
        if (mainMenuAudioSource == null) mainMenuAudioSource = gameObject.AddComponent<AudioSource>();
        mainMenuAudioSource.playOnAwake = false;
        mainMenuAudioSource.spatialBlend = 0f;
        mainMenuAudioSource.ignoreListenerPause = ignoreListenerPauseForMenu;
    }

    private void PlayMainMenuSound()
    {
        if (mainMenuClip == null)
        {
            Debug.LogWarning("MainMenuPauseController: Main Menu Clip is not assigned. Assign it on MenuManager and save the scene before building.");
            return;
        }

        EnsureMainMenuAudioSource();
        mainMenuAudioSource.clip = mainMenuClip;
        mainMenuAudioSource.volume = mainMenuVolume;
        mainMenuAudioSource.loop = loopMainMenuClip;
        mainMenuAudioSource.mute = false;
        mainMenuAudioSource.spatialBlend = 0f;
        mainMenuAudioSource.ignoreListenerPause = ignoreListenerPauseForMenu;
        if (!mainMenuAudioSource.isPlaying) mainMenuAudioSource.Play();
    }

    private void StopMainMenuSound()
    {
        if (mainMenuAudioSource == null) return;
        mainMenuAudioSource.Stop();
        mainMenuAudioSource.loop = false;
    }

    private void EnsureCanvasAndPanels()
    {
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObj = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
        }

        if (mainMenuPanel == null)
        {
            mainMenuPanel = CreatePanel("MainMenuPanel", canvas.transform, mainMenuOverlayColor);
        }

        if (pauseMenuPanel == null)
        {
            pauseMenuPanel = CreatePanel("PauseMenuPanel", canvas.transform, pauseMenuOverlayColor);
        }
    }

    private void ApplyPanelVisuals()
    {
        ApplyPanelVisual(mainMenuPanel, mainMenuOverlayColor, mainMenuOverlaySprite, preserveSpriteAspect);
        ApplyPanelVisual(pauseMenuPanel, pauseMenuOverlayColor, pauseMenuOverlaySprite, false);
    }

    private Button level1Button;
    private Button level2Button;
    private Button easyButton;
    private Button normalButton;
    private Button hardButton;
    private Button autoRescueButton;
    private Button debugModeButton;
    private Button autoFoodWaterAiButton;
    private Button fixedEnergyLevelButton;
    private Transform mainMenuPrimaryGroup;
    private Transform mainMenuOptionsGroup;

    private void EnsureMainMenuButtons()
    {
        Transform card = EnsureMenuCard(mainMenuPanel.transform, "MainMenuCard", new Vector2(540f, 1000f));
        EnsureTitle(card, "MainTitle", "LOST BOY SCOUT", new Vector2(0f, 230f), 52);
        EnsureSubtitle(card, "MainSubtitle", "Adventure Survival", new Vector2(0f, 184f), 22, new Color(1f, 0.86f, 0.45f, 1f));
        mainMenuPrimaryGroup = EnsureMenuGroup(card, "MainMenuPrimaryGroup");
        mainMenuOptionsGroup = EnsureMenuGroup(card, "MainMenuOptionsGroup");

        EnsureSectionLabel(mainMenuPrimaryGroup, "LevelLabel", "SELECT LEVEL", new Vector2(0f, 148f));
        EnsureLevelToggleButtons(mainMenuPrimaryGroup, new Vector2(0f, 102f));
        EnsureSectionLabel(mainMenuPrimaryGroup, "ModeLabel", "PLAY MODE", new Vector2(0f, 12f));
        EnsureMainMenuButton(mainMenuPrimaryGroup, "PlayButton", "PLAY (AI)", new Vector2(0f, -42f), StartGameAI, new Color(0.18f, 0.6f, 0.32f, 0.97f));
        EnsureMainMenuButton(mainMenuPrimaryGroup, "ManualPlayButton", "MANUAL PLAY", new Vector2(0f, -116f), StartGameManual, new Color(0.16f, 0.42f, 0.78f, 0.97f));
        EnsureMainMenuButton(mainMenuPrimaryGroup, "OptionsButton", "OPTIONS", new Vector2(0f, -190f), ShowOptionsMenu, new Color(0.34f, 0.32f, 0.62f, 0.97f));
        EnsureSectionLabel(mainMenuOptionsGroup, "OptionsTitleLabel", "OPTIONS", new Vector2(0f, 140f));
        EnsureSectionLabel(mainMenuOptionsGroup, "DifficultyLabel", "DIFFICULTY", new Vector2(0f, 72f));
        EnsureDifficultyToggleButtons(mainMenuOptionsGroup, new Vector2(0f, 26f));
        EnsureSectionLabel(mainMenuOptionsGroup, "AutoRescueLabel", "AUTO RESCUE", new Vector2(0f, -36f));
        EnsureAutoRescueToggleButton(mainMenuOptionsGroup, new Vector2(0f, -82f));
        EnsureSectionLabel(mainMenuOptionsGroup, "AutoFoodWaterAiLabel", "AUTO FOOD+WATER", new Vector2(0f, -138f));
        EnsureAutoFoodWaterAiToggleButton(mainMenuOptionsGroup, new Vector2(0f, -184f));
        EnsureSectionLabel(mainMenuOptionsGroup, "FixedEnergyLevelLabel", "FIX ENERGY LEVEL", new Vector2(0f, -238f));
        EnsureFixedEnergyLevelToggleButton(mainMenuOptionsGroup, new Vector2(0f, -284f));
        EnsureSectionLabel(mainMenuOptionsGroup, "DebugModeLabel", "DEBUG PANEL", new Vector2(0f, -338f));
        EnsureDebugModeToggleButton(mainMenuOptionsGroup, new Vector2(0f, -384f));
        EnsureMainMenuButton(mainMenuOptionsGroup, "BackButton", "BACK", new Vector2(0f, -458f), ShowPrimaryMenu, new Color(0.16f, 0.42f, 0.78f, 0.97f));
        if (showQuitButton)
        {
            EnsureMainMenuButton(mainMenuPrimaryGroup, "QuitButton", "QUIT", new Vector2(0f, -264f), QuitGame, new Color(0.55f, 0.18f, 0.2f, 0.97f));
        }
        ShowPrimaryMenu();
        RefreshLevelToggleVisuals();
        RefreshDifficultyToggleVisuals();
        RefreshAutoRescueVisuals();
        RefreshAutoFoodWaterAiVisuals();
        RefreshFixedEnergyLevelVisuals();
        RefreshDebugModeVisuals();
    }

    private static Transform EnsureMenuGroup(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(540f, 940f);
        return obj.transform;
    }

    private static Transform EnsureMenuCard(Transform parent, string name, Vector2 size)
    {
        Transform existing = parent.Find(name);
        GameObject card = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
        if (existing == null) card.transform.SetParent(parent, false);

        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;

        Image img = card.GetComponent<Image>();
        img.color = new Color(0.05f, 0.07f, 0.12f, 0.92f);

        Outline outline = card.GetComponent<Outline>();
        if (outline == null) outline = card.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 0.78f, 0.32f, 0.55f);
        outline.effectDistance = new Vector2(2f, -2f);

        EnsureAccentBar(card.transform, "TopAccent", new Vector2(0f, size.y * 0.5f - 4f), new Vector2(size.x - 36f, 4f), new Color(1f, 0.78f, 0.32f, 0.85f));

        return card.transform;
    }

    private static void EnsureAccentBar(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
        if (existing == null) obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = size;

        obj.GetComponent<Image>().color = color;
    }

    private static void EnsureSubtitle(Transform parent, string name, string textValue, Vector2 pos, int fontSize, Color color)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(900f, 40f);

        Text text = obj.GetComponent<Text>();
        text.text = textValue;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = color;
        text.fontStyle = FontStyle.Italic;
    }

    private static void EnsureSectionLabel(Transform parent, string name, string textValue, Vector2 pos)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(420f, 28f);

        Text text = obj.GetComponent<Text>();
        text.text = textValue;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 18;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = new Color(0.78f, 0.86f, 0.95f, 0.85f);
    }

    private Button EnsureMainMenuButton(Transform parent, string name, string textValue, Vector2 pos, UnityEngine.Events.UnityAction action, Color color)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        RectTransform rect = btnObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(360f, 70f);

        Image bg = btnObj.GetComponent<Image>();
        bg.color = color;

        Outline outline = btnObj.GetComponent<Outline>();
        if (outline == null) outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);

        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        btn.colors = colors;

        Transform textTr = btnObj.transform.Find("Text");
        GameObject textObj = textTr != null ? textTr.gameObject : new GameObject("Text", typeof(RectTransform), typeof(Text));
        if (textTr == null) textObj.transform.SetParent(btnObj.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text label = textObj.GetComponent<Text>();
        label.text = textValue;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 28;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.fontStyle = FontStyle.Bold;

        return btn;
    }

    private void EnsureLevelToggleButtons(Transform parent, Vector2 center)
    {
        Vector2 leftPos = new Vector2(center.x - 100f, center.y);
        Vector2 rightPos = new Vector2(center.x + 100f, center.y);

        level1Button = EnsureLevelButton(parent, "Level1Button", "LEVEL 1", leftPos, () =>
        {
            selectedLevel = GameLevel.Level1;
            RefreshLevelToggleVisuals();
        });

        level2Button = EnsureLevelButton(parent, "Level2Button", "LEVEL 2", rightPos, () =>
        {
            selectedLevel = GameLevel.Level2;
            RefreshLevelToggleVisuals();
        });
    }

    private void EnsureDifficultyToggleButtons(Transform parent, Vector2 center)
    {
        easyButton = EnsureLevelButton(parent, "EasyButton", "EASY", new Vector2(center.x - 130f, center.y), () =>
        {
            selectedDifficulty = GameDifficulty.Easy;
            RefreshDifficultyToggleVisuals();
        });

        normalButton = EnsureLevelButton(parent, "NormalButton", "NORMAL", new Vector2(center.x, center.y), () =>
        {
            selectedDifficulty = GameDifficulty.Normal;
            RefreshDifficultyToggleVisuals();
        });

        hardButton = EnsureLevelButton(parent, "HardButton", "HARD", new Vector2(center.x + 130f, center.y), () =>
        {
            selectedDifficulty = GameDifficulty.Hard;
            RefreshDifficultyToggleVisuals();
        });
    }

    private Button EnsureLevelButton(Transform parent, string name, string textValue, Vector2 pos, UnityEngine.Events.UnityAction action)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        RectTransform rect = btnObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(170f, 56f);

        Outline outline = btnObj.GetComponent<Outline>();
        if (outline == null) outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);

        Transform textTr = btnObj.transform.Find("Text");
        GameObject textObj = textTr != null ? textTr.gameObject : new GameObject("Text", typeof(RectTransform), typeof(Text));
        if (textTr == null) textObj.transform.SetParent(btnObj.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text label = textObj.GetComponent<Text>();
        label.text = textValue;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 24;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.fontStyle = FontStyle.Bold;

        return btn;
    }

    private void EnsureAutoRescueToggleButton(Transform parent, Vector2 pos)
    {
        autoRescueButton = EnsureLevelButton(parent, "AutoRescueButton", "AUTO RESCUE: ON", pos, () =>
        {
            selectedAutoRescue = !selectedAutoRescue;
            RefreshAutoRescueVisuals();
        });
        RectTransform rect = autoRescueButton.GetComponent<RectTransform>();
        if (rect != null) rect.sizeDelta = new Vector2(360f, 56f);
    }

    private void EnsureDebugModeToggleButton(Transform parent, Vector2 pos)
    {
        debugModeButton = EnsureLevelButton(parent, "DebugModeButton", "DEBUG MODE: OFF", pos, () =>
        {
            selectedDebugMode = !selectedDebugMode;
            RefreshDebugModeVisuals();
        });
        RectTransform rect = debugModeButton.GetComponent<RectTransform>();
        if (rect != null) rect.sizeDelta = new Vector2(360f, 56f);
    }

    private void EnsureAutoFoodWaterAiToggleButton(Transform parent, Vector2 pos)
    {
        autoFoodWaterAiButton = EnsureLevelButton(parent, "AutoFoodWaterAiButton", "AUTO FOOD+WATER: ON", pos, () =>
        {
            selectedAutoFoodWaterAi = !selectedAutoFoodWaterAi;
            RefreshAutoFoodWaterAiVisuals();
        });
        RectTransform rect = autoFoodWaterAiButton.GetComponent<RectTransform>();
        if (rect != null) rect.sizeDelta = new Vector2(360f, 56f);
    }

    private void EnsureFixedEnergyLevelToggleButton(Transform parent, Vector2 pos)
    {
        fixedEnergyLevelButton = EnsureLevelButton(parent, "FixedEnergyLevelButton", "FIX ENERGY: OFF", pos, () =>
        {
            selectedFixedEnergyLevel = !selectedFixedEnergyLevel;
            RefreshFixedEnergyLevelVisuals();
        });
        RectTransform rect = fixedEnergyLevelButton.GetComponent<RectTransform>();
        if (rect != null) rect.sizeDelta = new Vector2(360f, 56f);
    }

    private void RefreshLevelToggleVisuals()
    {
        Color active = new Color(0.95f, 0.55f, 0.12f, 1f);
        Color inactive = new Color(0.18f, 0.32f, 0.55f, 0.9f);

        if (level1Button != null)
        {
            Image img = level1Button.GetComponent<Image>();
            if (img != null) img.color = selectedLevel == GameLevel.Level1 ? active : inactive;
        }
        if (level2Button != null)
        {
            Image img = level2Button.GetComponent<Image>();
            if (img != null) img.color = selectedLevel == GameLevel.Level2 ? active : inactive;
        }
    }

    private void RefreshDifficultyToggleVisuals()
    {
        Color active = new Color(0.95f, 0.55f, 0.12f, 1f);
        Color inactive = new Color(0.18f, 0.32f, 0.55f, 0.9f);

        if (easyButton != null)
        {
            Image img = easyButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Easy ? active : inactive;
        }
        if (normalButton != null)
        {
            Image img = normalButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Normal ? active : inactive;
        }
        if (hardButton != null)
        {
            Image img = hardButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Hard ? active : inactive;
        }
    }

    private void RefreshAutoRescueVisuals()
    {
        if (autoRescueButton == null) return;
        Image img = autoRescueButton.GetComponent<Image>();
        if (img != null)
        {
            img.color = selectedAutoRescue
                ? new Color(0.18f, 0.52f, 0.26f, 0.95f)
                : new Color(0.45f, 0.22f, 0.22f, 0.95f);
        }

        Transform textTr = autoRescueButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedAutoRescue ? "AUTO RESCUE: ON" : "AUTO RESCUE: OFF";
    }

    private void RefreshDebugModeVisuals()
    {
        if (debugModeButton == null) return;
        Image img = debugModeButton.GetComponent<Image>();
        if (img != null)
        {
            img.color = selectedDebugMode
                ? new Color(0.18f, 0.52f, 0.26f, 0.95f)
                : new Color(0.45f, 0.22f, 0.22f, 0.95f);
        }

        Transform textTr = debugModeButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedDebugMode ? "DEBUG MODE: ON" : "DEBUG MODE: OFF";
    }

    private void RefreshAutoFoodWaterAiVisuals()
    {
        if (autoFoodWaterAiButton == null) return;
        Image img = autoFoodWaterAiButton.GetComponent<Image>();
        if (img != null)
        {
            img.color = selectedAutoFoodWaterAi
                ? new Color(0.18f, 0.52f, 0.26f, 0.95f)
                : new Color(0.45f, 0.22f, 0.22f, 0.95f);
        }

        Transform textTr = autoFoodWaterAiButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedAutoFoodWaterAi
            ? "AUTO FOOD+WATER: ON"
            : "AUTO FOOD+WATER: OFF";
    }

    private void RefreshFixedEnergyLevelVisuals()
    {
        if (fixedEnergyLevelButton == null) return;
        Image img = fixedEnergyLevelButton.GetComponent<Image>();
        if (img != null)
        {
            img.color = selectedFixedEnergyLevel
                ? new Color(0.18f, 0.52f, 0.26f, 0.95f)
                : new Color(0.45f, 0.22f, 0.22f, 0.95f);
        }

        Transform textTr = fixedEnergyLevelButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedFixedEnergyLevel
            ? "FIX ENERGY: ON"
            : "FIX ENERGY: OFF";
    }

    private void EnsurePauseMenuButtons()
    {
        Transform card = EnsureMenuCard(pauseMenuPanel.transform, "PauseMenuCard", new Vector2(460f, 480f));
        EnsureTitle(card, "PauseTitle", "PAUSED", new Vector2(0f, 165f), 48);
        EnsureSubtitle(card, "PauseSubtitle", "Take a breath, scout", new Vector2(0f, 124f), 18, new Color(1f, 0.86f, 0.45f, 1f));
        EnsureMainMenuButton(card, "ResumeButton", "RESUME", new Vector2(0f, 50f), ResumeGame, new Color(0.18f, 0.6f, 0.32f, 0.97f));
        EnsureMainMenuButton(card, "BackToMenuButton", "MAIN MENU", new Vector2(0f, -30f), ReturnToMainMenu, new Color(0.16f, 0.42f, 0.78f, 0.97f));
        EnsureMainMenuButton(card, "PauseQuitButton", "QUIT", new Vector2(0f, -110f), QuitGame, new Color(0.55f, 0.18f, 0.2f, 0.97f));
    }

    private static GameObject CreatePanel(string name, Transform parent, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image = panel.GetComponent<Image>();
        image.color = color;

        return panel;
    }

    private static void ApplyPanelVisual(GameObject panel, Color color, Sprite sprite, bool preserveAspect)
    {
        if (panel == null) return;

        Image image = panel.GetComponent<Image>();
        if (image == null) image = panel.AddComponent<Image>();

        image.color = color;
        image.sprite = sprite;
        image.type = Image.Type.Simple;
        image.preserveAspect = preserveAspect;
    }

    private static void EnsureTitle(Transform parent, string name, string textValue, Vector2 pos, int fontSize)
    {
        Transform existing = parent.Find(name);
        GameObject titleObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) titleObj.transform.SetParent(parent, false);

        RectTransform rect = titleObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(900f, 120f);

        Text title = titleObj.GetComponent<Text>();
        title.text = textValue;
        title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        title.fontSize = fontSize;
        title.alignment = TextAnchor.MiddleCenter;
        title.color = Color.white;
    }

    private static void EnsureButton(Transform parent, string name, string textValue, Vector2 pos, UnityEngine.Events.UnityAction action)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        RectTransform rect = btnObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = pos;
        rect.sizeDelta = new Vector2(300f, 84f);

        Image bg = btnObj.GetComponent<Image>();
        bg.color = new Color(0.15f, 0.42f, 0.78f, 0.95f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);

        Transform textTr = btnObj.transform.Find("Text");
        GameObject textObj = textTr != null ? textTr.gameObject : new GameObject("Text", typeof(RectTransform), typeof(Text));
        if (textTr == null) textObj.transform.SetParent(btnObj.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text label = textObj.GetComponent<Text>();
        label.text = textValue;
        label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 34;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
    }

    private void ShowOptionsMenu()
    {
        if (mainMenuPrimaryGroup != null) mainMenuPrimaryGroup.gameObject.SetActive(false);
        if (mainMenuOptionsGroup != null) mainMenuOptionsGroup.gameObject.SetActive(true);
    }

    private void ShowPrimaryMenu()
    {
        if (mainMenuPrimaryGroup != null) mainMenuPrimaryGroup.gameObject.SetActive(true);
        if (mainMenuOptionsGroup != null) mainMenuOptionsGroup.gameObject.SetActive(false);
    }

    private void ApplySelectedControlMode()
    {
        if (scoutAI == null) scoutAI = FindFirstObjectByType<ScoutAI>();
        if (scoutAI == null) return;

        bool useManual = selectedMode == PlayControlMode.Manual;
        scoutAI.SetManualPlayerControl(useManual);
    }

    private void ApplySelectedLevel()
    {
        bool enableLions = selectedLevel == GameLevel.Level2;

        LionAI[] lions = FindObjectsByType<LionAI>(FindObjectsSortMode.None);
        for (int i = 0; i < lions.Length; i++)
        {
            if (lions[i] != null) lions[i].gameObject.SetActive(enableLions);
        }

        try
        {
            GameObject[] taggedLions = GameObject.FindGameObjectsWithTag("Lion");
            for (int i = 0; i < taggedLions.Length; i++)
            {
                if (taggedLions[i] != null) taggedLions[i].SetActive(enableLions);
            }
        }
        catch (UnityException)
        {
            // Lion tag is optional until the user creates a lion object.
        }
    }

    private void ApplySelectedDifficulty()
    {
        float speedMultiplier = 1f;
        switch (selectedDifficulty)
        {
            case GameDifficulty.Easy: speedMultiplier = 0.8f; break;
            case GameDifficulty.Hard: speedMultiplier = 1.25f; break;
            default: speedMultiplier = 1f; break;
        }

        WolfAI[] wolves = FindObjectsByType<WolfAI>(FindObjectsSortMode.None);
        for (int i = 0; i < wolves.Length; i++)
        {
            if (wolves[i] != null) wolves[i].SetDifficultySpeedMultiplier(speedMultiplier);
        }

        LionAI[] lions = FindObjectsByType<LionAI>(FindObjectsSortMode.None);
        for (int i = 0; i < lions.Length; i++)
        {
            if (lions[i] != null) lions[i].SetDifficultySpeedMultiplier(speedMultiplier);
        }
    }

    private void ApplySelectedAutoRescue()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null) gameManager.SetAutoHelicopterRescueEnabled(selectedAutoRescue);
    }

    private void ApplySelectedDebugMode()
    {
        globalDebugModeEnabled = selectedDebugMode;
    }

    private void ApplySelectedAutoFoodWaterAi()
    {
        DemoScenarioController scenarioController = FindFirstObjectByType<DemoScenarioController>();
        if (scenarioController != null) scenarioController.SetAutoRefillForAllModes(selectedAutoFoodWaterAi);
    }

    private void ApplySelectedFixedEnergyLevel()
    {
        if (scoutAI == null) scoutAI = FindFirstObjectByType<ScoutAI>();
        if (scoutAI != null) scoutAI.SetFixedEnergyLevelEnabled(selectedFixedEnergyLevel);
    }

    private bool IsRoundEndedInGameManager()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        return gameManager != null && (gameManager.win || gameManager.lose);
    }
}
