using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Drives the main menu, options, help and pause menus for Lost Boy Scout.
/// Builds a responsive UI procedurally on top of an existing Canvas so the
/// menus stay centred and never clip on Full HD or laptop aspect ratios.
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
    [SerializeField] private GameObject helpMenuPanel;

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

    [Header("Help Menu Visual")]
    [SerializeField] private Color helpMenuOverlayColor = new Color(0f, 0f, 0f, 0.55f);
    [SerializeField] private Sprite helpMenuOverlaySprite;

    [Header("Behavior")]
    [SerializeField] private bool pauseWithEscape = true;
    [SerializeField] private bool showQuitButton = true;
    [SerializeField] private KeyCode pauseFallbackKey = KeyCode.P;

    // ---- Layout / theme constants (kept here so designers can tweak in one place) ----
    private const float CardWidth = 620f;
    private const float CardVerticalMargin = 40f;
    private const float HeaderHeight = 132f;
    private const float ButtonHeight = 64f;
    private const float ToggleButtonHeight = 56f;
    private const float SmallToggleHeight = 52f;
    private const float SectionLabelHeight = 26f;
    private const float SectionSpacing = 10f;
    private const int   ButtonFontSize = 26;
    private const int   ToggleFontSize = 22;
    private const int   SectionFontSize = 18;

    private static readonly Color CardBackgroundColor   = new Color(0.05f, 0.07f, 0.12f, 0.94f);
    private static readonly Color CardOutlineColor     = new Color(1f, 0.78f, 0.32f, 0.55f);
    private static readonly Color AccentColor          = new Color(1f, 0.78f, 0.32f, 0.9f);
    private static readonly Color SectionLabelColor    = new Color(0.78f, 0.86f, 0.95f, 0.9f);
    private static readonly Color SubtitleColor        = new Color(1f, 0.86f, 0.45f, 1f);
    private static readonly Color BodyTextColor        = new Color(0.92f, 0.94f, 0.98f, 1f);
    private static readonly Color PrimaryButtonColor   = new Color(0.18f, 0.6f, 0.32f, 0.97f);
    private static readonly Color SecondaryButtonColor = new Color(0.16f, 0.42f, 0.78f, 0.97f);
    private static readonly Color TertiaryButtonColor  = new Color(0.34f, 0.32f, 0.62f, 0.97f);
    private static readonly Color HelpButtonColor      = new Color(0.22f, 0.55f, 0.6f, 0.97f);
    private static readonly Color QuitButtonColor      = new Color(0.55f, 0.18f, 0.2f, 0.97f);
    private static readonly Color ToggleOnColor        = new Color(0.18f, 0.52f, 0.26f, 0.95f);
    private static readonly Color ToggleOffColor       = new Color(0.45f, 0.22f, 0.22f, 0.95f);
    private static readonly Color SelectionActiveColor = new Color(0.95f, 0.55f, 0.12f, 1f);
    private static readonly Color SelectionIdleColor   = new Color(0.18f, 0.32f, 0.55f, 0.9f);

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
    private bool selectedSoundOn = true;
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
    private static bool pendingRestartSoundOn = true;
    private static bool globalDebugModeEnabled = false;

    public static bool IsDebugModeEnabledGlobal() => globalDebugModeEnabled;

    /// <summary>
    /// True while the player is actually playing a round (no menu, no pause,
    /// no win/lose). Used by gameplay systems (e.g. CheatCodeManager) so they
    /// only act while the round is live.
    /// </summary>
    public bool IsActiveGameplay
    {
        get
        {
            if (!gameStarted) return false;
            if (isPaused) return false;
            if (mainMenuPanel != null && mainMenuPanel.activeSelf) return false;
            if (pauseMenuPanel != null && pauseMenuPanel.activeSelf) return false;
            if (helpMenuPanel != null && helpMenuPanel.activeSelf) return false;
            return true;
        }
    }

    private Button easyButton;
    private Button normalButton;
    private Button hardButton;
    private Button autoRescueButton;
    private Button debugModeButton;
    private Button autoFoodWaterAiButton;
    private Button fixedEnergyLevelButton;
    private Button soundButton;
    private Transform mainMenuPrimaryGroup;
    private Transform mainMenuOptionsGroup;
    private Transform mainMenuLevelSelectGroup;
    private PlayControlMode pendingLevelSelectMode = PlayControlMode.AI;
    private Font cachedUiFont;

    private void Start()
    {
        EnsureCanvasAndPanels();
        ApplyPanelVisuals();
        EnsureMainMenuButtons();
        EnsurePauseMenuButtons();
        EnsureHelpMenuContent();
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
            selectedSoundOn = pendingRestartSoundOn;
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
            selectedSoundOn = pendingRestartSoundOn;
            hasPendingShowMainMenu = false;
            RefreshDifficultyToggleVisuals();
            RefreshAutoRescueVisuals();
            RefreshDebugModeVisuals();
            RefreshAutoFoodWaterAiVisuals();
            RefreshFixedEnergyLevelVisuals();
            RefreshSoundVisuals();
        }

        // Apply current sound preference now so the very first frame
        // already respects the previously-chosen mute state.
        ApplySelectedSoundOn();

        ShowMainMenu();
    }

    private void Update()
    {
        if (!pauseWithEscape) return;

        if (IsPauseTogglePressed())
        {
            // While the help panel is open, Esc/P just closes it.
            if (helpMenuPanel != null && helpMenuPanel.activeSelf)
            {
                HideHelpMenu();
                return;
            }

            // On the main menu Esc/P does nothing — the player should use
            // the on-screen buttons to start a game.
            if (!gameStarted) return;

            // Don't open the pause menu after the round has ended (win/lose),
            // otherwise the PAUSED panel stacks on top of the GAME OVER screen.
            if (IsRoundEndedInGameManager()) return;

            if (isPaused) ResumeGame();
            else PauseGame();
        }
    }

    private bool IsPauseTogglePressed()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Escape)) return true;
        if (Input.GetKeyDown(pauseFallbackKey)) return true;
#endif

#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) return true;
        if (PauseFallbackKeyPressedNewInput(kb)) return true;
#endif

        return false;
    }

#if ENABLE_INPUT_SYSTEM
    /// <summary>
    /// Honors <see cref="pauseFallbackKey"/> when only the new Input System is active (no legacy manager).
    /// </summary>
    private bool PauseFallbackKeyPressedNewInput(Keyboard kb)
    {
        if (kb == null) return false;
        switch (pauseFallbackKey)
        {
            case KeyCode.P: return kb.pKey.wasPressedThisFrame;
            case KeyCode.Escape: return kb.escapeKey.wasPressedThisFrame;
            case KeyCode.Space: return kb.spaceKey.wasPressedThisFrame;
            case KeyCode.Return:
            case KeyCode.KeypadEnter: return kb.enterKey.wasPressedThisFrame;
            default: return false;
        }
    }
#endif

    public void StartGame()
    {
        StartGameAI();
    }

    public void StartGameAI()
    {
        // Selecting a play mode now opens the level picker first; the actual
        // round only starts once the player picks LEVEL 1 or LEVEL 2.
        pendingLevelSelectMode = PlayControlMode.AI;
        ShowLevelSelectMenu();
    }

    public void StartGameManual()
    {
        pendingLevelSelectMode = PlayControlMode.Manual;
        ShowLevelSelectMenu();
    }

    private void OnLevelChosen(GameLevel level)
    {
        selectedLevel = level;
        selectedMode = pendingLevelSelectMode;
        StartGameForSelectedMode();
    }

    private void StartGameForSelectedMode()
    {
        if (hasPlayedAtLeastOnce || IsRoundEndedInGameManager())
        {
            pendingRestartMode = selectedMode;
            pendingRestartLevel = selectedLevel;
            pendingRestartDifficulty = selectedDifficulty;
            pendingRestartAutoRescue = selectedAutoRescue;
            pendingRestartDebugMode = selectedDebugMode;
            pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
            pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
            pendingRestartSoundOn = selectedSoundOn;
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
        ApplySelectedSoundOn();
        ApplySelectedControlMode();

        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (helpMenuPanel != null) helpMenuPanel.SetActive(false);
    }

    public void PrepareRestartInCurrentMode()
    {
        if (!gameStarted) return;
        // A "Play Again" restart counts as a fresh round - wipe cheat
        // state so the new run starts vanilla.
        CheatCodeManager.ResetAllCheatsIfAny();

        pendingRestartMode = selectedMode;
        pendingRestartLevel = selectedLevel;
        pendingRestartDifficulty = selectedDifficulty;
        pendingRestartAutoRescue = selectedAutoRescue;
        pendingRestartDebugMode = selectedDebugMode;
        pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
        pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
        pendingRestartSoundOn = selectedSoundOn;
        hasPendingRestartMode = true;
    }

    public void PauseGame()
    {
        if (!gameStarted) return;
        // Never open the pause menu while the round has already ended
        // (win or lose) — the GAME OVER screen owns the input at that point.
        if (IsRoundEndedInGameManager()) return;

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
        // Wipe any active cheat side-effects (eternal / unkill / speed)
        // so cheats never leak from a finished round into the menu or
        // into the next round the player starts.
        CheatCodeManager.ResetAllCheatsIfAny();
        if (pauseMenuPanel != null) pauseMenuPanel.SetActive(false);
        if (helpMenuPanel != null) helpMenuPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        ShowPrimaryMenu();
        PlayMainMenuSound();
    }

    /// <summary>
    /// Returns to the main menu from a finished round (win/lose). Reloads the
    /// scene so all per-round state is reset, then restores the player's last
    /// mode/level selections.
    /// </summary>
    public void GoToMainMenuFromGameOver()
    {
        // Wipe cheat side-effects before reloading the scene so the next
        // round never inherits a boost / mute / unkill from a previous one.
        CheatCodeManager.ResetAllCheatsIfAny();

        pendingRestartMode = selectedMode;
        pendingRestartLevel = selectedLevel;
        pendingRestartDifficulty = selectedDifficulty;
        pendingRestartAutoRescue = selectedAutoRescue;
        pendingRestartDebugMode = selectedDebugMode;
        pendingRestartAutoFoodWaterAi = selectedAutoFoodWaterAi;
        pendingRestartFixedEnergyLevel = selectedFixedEnergyLevel;
        pendingRestartSoundOn = selectedSoundOn;
        hasPendingRestartMode = false;
        hasPendingShowMainMenu = true;
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void QuitGame()
    {
        Time.timeScale = 1f;
#if UNITY_EDITOR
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
        if (helpMenuPanel != null) helpMenuPanel.SetActive(false);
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

    // ------------------------------------------------------------------
    //  Canvas / panel scaffolding
    // ------------------------------------------------------------------

    private void EnsureCanvasAndPanels()
    {
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null)
        {
            GameObject canvasObj = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = canvasObj.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        }

        // Always (re)apply the responsive scaler so the menu fits on Full HD,
        // 1366x768, and other common laptop aspect ratios.
        ConfigureCanvasScaler(canvas);

        if (mainMenuPanel == null)
        {
            mainMenuPanel = CreatePanel("MainMenuPanel", canvas.transform, mainMenuOverlayColor);
        }

        if (pauseMenuPanel == null)
        {
            pauseMenuPanel = CreatePanel("PauseMenuPanel", canvas.transform, pauseMenuOverlayColor);
        }

        if (helpMenuPanel == null)
        {
            helpMenuPanel = CreatePanel("HelpMenuPanel", canvas.transform, helpMenuOverlayColor);
        }
    }

    private static void ConfigureCanvasScaler(Canvas canvas)
    {
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler == null) scaler = canvas.gameObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        // 0.5 = balanced; gracefully handles 16:9, 16:10 and 4:3 laptop displays
        // without ever clipping the menu card.
        scaler.matchWidthOrHeight = 0.5f;
    }

    private void ApplyPanelVisuals()
    {
        ApplyPanelVisual(mainMenuPanel, mainMenuOverlayColor, mainMenuOverlaySprite, preserveSpriteAspect);
        ApplyPanelVisual(pauseMenuPanel, pauseMenuOverlayColor, pauseMenuOverlaySprite, false);
        ApplyPanelVisual(helpMenuPanel, helpMenuOverlayColor, helpMenuOverlaySprite, false);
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

    // ------------------------------------------------------------------
    //  Main menu / options card
    // ------------------------------------------------------------------

    private void EnsureMainMenuButtons()
    {
        RectTransform card = EnsureResponsiveCard(mainMenuPanel.transform, "MainMenuCard", CardWidth);
        ConfigureCardLayout(card, paddingTop: 24, paddingBottom: 24, spacing: 8f);

        EnsureCardHeader(card, "MainHeader", "LOST BOY SCOUT", "Adventure Survival");

        Transform contentRoot = EnsureCardScrollViewContent(card, "MainMenuScroll");

        mainMenuPrimaryGroup = EnsureContentGroup(contentRoot, "PrimaryGroup");
        BuildPrimaryGroup(mainMenuPrimaryGroup);

        mainMenuOptionsGroup = EnsureContentGroup(contentRoot, "OptionsGroup");
        BuildOptionsGroup(mainMenuOptionsGroup);

        mainMenuLevelSelectGroup = EnsureContentGroup(contentRoot, "LevelSelectGroup");
        BuildLevelSelectGroup(mainMenuLevelSelectGroup);

        ShowPrimaryMenu();
        RefreshDifficultyToggleVisuals();
        RefreshAutoRescueVisuals();
        RefreshAutoFoodWaterAiVisuals();
        RefreshFixedEnergyLevelVisuals();
        RefreshDebugModeVisuals();
        RefreshSoundVisuals();
    }

    private void BuildPrimaryGroup(Transform parent)
    {
        // Remove spacer from older builds / bad merges (no longer part of primary menu).
        DestroyChildIfExists(parent, "PlayAiManualGap");
        EnsureSectionLabel(parent, "PlayModeLabel", "PLAY MODE");
        EnsureMenuButton(parent, "PlayButton", "PLAY (AI)", StartGameAI, PrimaryButtonColor, ButtonHeight);
        EnsureMenuButton(parent, "ManualPlayButton", "MANUAL PLAY", StartGameManual, SecondaryButtonColor, ButtonHeight);
        EnsureSectionSpacer(parent, "MoreSpacer", 6f);
        EnsureMenuButton(parent, "OptionsButton", "OPTIONS", ShowOptionsMenu, TertiaryButtonColor, ButtonHeight);
        EnsureMenuButton(parent, "HelpButton", "HELP", ShowHelpMenu, HelpButtonColor, ButtonHeight);
        if (showQuitButton)
        {
            EnsureMenuButton(parent, "QuitButton", "QUIT", QuitGame, QuitButtonColor, ButtonHeight);
        }
        else
        {
            // Make sure a stale Quit button from a previous build is removed
            // when designer disables it.
            Transform stale = parent.Find("QuitButton");
            if (stale != null) Destroy(stale.gameObject);
        }
    }

    private void BuildOptionsGroup(Transform parent)
    {
        EnsureSectionLabel(parent, "OptionsTitleLabel", "OPTIONS", fontSize: 22, color: BodyTextColor);
        EnsureSectionLabel(parent, "DifficultyLabel", "DIFFICULTY");
        EnsureDifficultyRow(parent);
        // Level selection has been moved out of the options menu — clean up
        // any leftover children from a previous build so the panel stays tidy.
        DestroyChildIfExists(parent, "LevelLabel");
        DestroyChildIfExists(parent, "LevelRow");
        EnsureSectionLabel(parent, "AutoRescueLabel", "AUTO RESCUE");
        autoRescueButton = EnsureToggleButton(parent, "AutoRescueButton", "AUTO RESCUE: ON",
            () => { selectedAutoRescue = !selectedAutoRescue; RefreshAutoRescueVisuals(); });
        EnsureSectionLabel(parent, "AutoFoodWaterAiLabel", "AUTO FOOD + WATER");
        autoFoodWaterAiButton = EnsureToggleButton(parent, "AutoFoodWaterAiButton", "AUTO FOOD+WATER: ON",
            () => { selectedAutoFoodWaterAi = !selectedAutoFoodWaterAi; RefreshAutoFoodWaterAiVisuals(); });
        EnsureSectionLabel(parent, "FixedEnergyLevelLabel", "FIX ENERGY");
        fixedEnergyLevelButton = EnsureToggleButton(parent, "FixedEnergyLevelButton", "FIX ENERGY: OFF",
            () => { selectedFixedEnergyLevel = !selectedFixedEnergyLevel; RefreshFixedEnergyLevelVisuals(); });
        EnsureSectionLabel(parent, "DebugModeLabel", "DEBUG MODE");
        debugModeButton = EnsureToggleButton(parent, "DebugModeButton", "DEBUG MODE: OFF",
            () => { selectedDebugMode = !selectedDebugMode; RefreshDebugModeVisuals(); });
        EnsureSectionLabel(parent, "SoundLabel", "SOUND");
        soundButton = EnsureToggleButton(parent, "SoundButton", "SOUND: ON",
            () => { selectedSoundOn = !selectedSoundOn; ApplySelectedSoundOn(); RefreshSoundVisuals(); });
        EnsureSectionSpacer(parent, "BackSpacer", 8f);
        EnsureMenuButton(parent, "BackButton", "BACK", ShowPrimaryMenu, SecondaryButtonColor, ButtonHeight);
    }

    private void BuildLevelSelectGroup(Transform parent)
    {
        EnsureSectionLabel(parent, "LevelSelectTitleLabel", "SELECT LEVEL", fontSize: 22, color: BodyTextColor);
        EnsureSectionSpacer(parent, "LevelSelectTopSpacer", 4f);
        EnsureMenuButton(parent, "LevelSelect_Level1Button", "LEVEL 1",
            () => OnLevelChosen(GameLevel.Level1), PrimaryButtonColor, ButtonHeight);
        EnsureMenuButton(parent, "LevelSelect_Level2Button", "LEVEL 2",
            () => OnLevelChosen(GameLevel.Level2), TertiaryButtonColor, ButtonHeight);
        EnsureSectionSpacer(parent, "LevelSelectBackSpacer", 8f);
        EnsureMenuButton(parent, "LevelSelectBackButton", "BACK", ShowPrimaryMenu, SecondaryButtonColor, ButtonHeight);
    }

    private void EnsureDifficultyRow(Transform parent)
    {
        Transform row = EnsureHorizontalRow(parent, "DifficultyRow", SmallToggleHeight, spacing: 10f);
        easyButton = EnsureSegmentButton(row, "EasyButton", "EASY", () =>
        {
            selectedDifficulty = GameDifficulty.Easy;
            RefreshDifficultyToggleVisuals();
        });
        normalButton = EnsureSegmentButton(row, "NormalButton", "NORMAL", () =>
        {
            selectedDifficulty = GameDifficulty.Normal;
            RefreshDifficultyToggleVisuals();
        });
        hardButton = EnsureSegmentButton(row, "HardButton", "HARD", () =>
        {
            selectedDifficulty = GameDifficulty.Hard;
            RefreshDifficultyToggleVisuals();
        });
    }

    // ------------------------------------------------------------------
    //  Pause menu
    // ------------------------------------------------------------------

    private void EnsurePauseMenuButtons()
    {
        RectTransform card = EnsureFixedCard(pauseMenuPanel.transform, "PauseMenuCard", new Vector2(460f, 460f));
        ConfigureCardLayout(card, paddingTop: 24, paddingBottom: 24, spacing: 10f);

        EnsureCardHeader(card, "PauseHeader", "PAUSED", "Take a breath, scout", titleSize: 44, subtitleSize: 18);

        Transform contentRoot = EnsureCardScrollViewContent(card, "PauseMenuScroll");

        // Pause menu is small enough to live directly in content; no group switching.
        EnsureMenuButton(contentRoot, "ResumeButton", "RESUME", ResumeGame, PrimaryButtonColor, ButtonHeight);
        EnsureMenuButton(contentRoot, "BackToMenuButton", "MAIN MENU", ReturnToMainMenu, SecondaryButtonColor, ButtonHeight);
        EnsureMenuButton(contentRoot, "PauseQuitButton", "QUIT", QuitGame, QuitButtonColor, ButtonHeight);
    }

    // ------------------------------------------------------------------
    //  Help menu
    // ------------------------------------------------------------------

    private void EnsureHelpMenuContent()
    {
        if (helpMenuPanel == null) return;

        RectTransform card = EnsureResponsiveCard(helpMenuPanel.transform, "HelpMenuCard", 760f);
        ConfigureCardLayout(card, paddingTop: 24, paddingBottom: 24, spacing: 10f);

        EnsureCardHeader(card, "HelpHeader", "HOW TO PLAY", "Lost Boy Scout - Quick Guide", titleSize: 46, subtitleSize: 20);

        Transform contentRoot = EnsureCardScrollViewContent(card, "HelpScroll");
        // Clear and rebuild content so we always show the latest copy.
        for (int i = contentRoot.childCount - 1; i >= 0; i--)
        {
            Transform child = contentRoot.GetChild(i);
            if (child.name == "HelpBackButton") continue;
            if (Application.isPlaying) Destroy(child.gameObject);
            else DestroyImmediate(child.gameObject);
        }

        EnsureHelpSection(contentRoot, "GameModesSection", "1. GAME MODES",
            "- Manual Mode - you control the scout with the keyboard.\n" +
            "- AI / Auto Mode - the scout decides what to do based on hunger, water, energy, danger, and exit conditions.\n" +
            "- Auto Rescue ON - the scout can call for and reach the helicopter / exit automatically.\n" +
            "- Auto Food + Water ON - the AI scout searches for food and water on its own.\n" +
            "- Fix Energy ON - energy stays fixed, useful while testing.\n" +
            "- Debug Mode ON - shows AI state and decision info on screen.");

        EnsureHelpSection(contentRoot, "ControlsSection", "2. CONTROLS",
            "- Move with the Arrow Keys or W A S D in Manual Mode.\n" +
            "- Walk around the jungle to find food, water, shelter, and the exit.\n" +
            "- Avoid the wolf and other enemies.\n" +
            "- Survive by keeping hunger, water, and energy at safe levels.\n" +
            "- Press Esc or P to pause the game.");

        EnsureHelpSection(contentRoot, "SurvivalSection", "3. SURVIVAL RULES",
            "- Food restores hunger.\n" +
            "- Water restores thirst.\n" +
            "- Energy decreases while moving - rest or eat to recover.\n" +
            "- You lose if hunger, water, or energy drops too low.\n" +
            "- You also lose if the wolf catches the scout.\n" +
            "- You win by reaching the exit safely.");

        EnsureHelpSection(contentRoot, "EnemySection", "4. ENEMY / DANGER",
            "- Wolves (and lions on Level 2) are dangerous.\n" +
            "- Always keep distance from enemies.\n" +
            "- In AI Mode the scout senses danger and tries to escape.\n" +
            "- In Manual Mode you must spot and avoid threats yourself.");

        EnsureHelpSection(contentRoot, "ObjectiveSection", "5. OBJECTIVE",
            "- Survive in the jungle.\n" +
            "- Collect food and water when you need them.\n" +
            "- Avoid the wolf.\n" +
            "- Reach the exit (or get rescued by the helicopter) to win.");

        EnsureHelpSection(contentRoot, "CheatCodesSection", "6. CHEAT CODES",
            "Type these words during gameplay (A-Z only) - no Enter key needed:\n" +
            "- food      -> spawn one food pickup near the scout.\n" +
            "- water     -> spawn one water pickup near the scout.\n" +
            "- energy    -> instantly set scout energy to 100.\n" +
            "- eternal   -> toggle ON/OFF: hunger, water, and energy stay at max.\n" +
            "- unkill    -> toggle ON/OFF: enemy kill attempts are blocked.\n" +
            "- run       -> increase scout speed step-by-step (x1.5 each use, max cap).\n" +
            "- slow      -> decrease scout speed step-by-step (/1.5 each use, min floor).\n" +
            "- day       -> force daytime immediately.\n" +
            "- night     -> force night immediately.\n" +
            "- rain      -> force rain immediately.\n" +
            "- clear     -> clear rain and return to day.\n" +
            "- heli      -> call the helicopter (starts rescue flow like the rescue button).\n" +
            "- coacola   -> set water bar to 100.\n" +
            "- kfc       -> set hunger bar to 100.\n" +
            "Notes:\n" +
            "- Codes work in both Manual and AI modes.\n" +
            "- Codes only work during an active round (not in menu/pause/help).\n" +
            "- Esc / P still pauses normally while cheats are active.\n" +
            "- Going back to Main Menu resets all cheat effects.");

        EnsureSectionSpacer(contentRoot, "HelpEndSpacer", 12f);
        EnsureMenuButton(contentRoot, "HelpBackButton", "BACK", HideHelpMenu, SecondaryButtonColor, ButtonHeight);
        helpMenuPanel.SetActive(false);
    }

    private void ShowHelpMenu()
    {
        if (helpMenuPanel == null) return;
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        helpMenuPanel.SetActive(true);
    }

    private void HideHelpMenu()
    {
        if (helpMenuPanel != null) helpMenuPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        ShowPrimaryMenu();
    }

    // ------------------------------------------------------------------
    //  Layout helpers
    // ------------------------------------------------------------------

    /// <summary>
    /// Creates a card that is centred on screen and stretches vertically with
    /// fixed margins. This guarantees the card fits on every aspect ratio
    /// (16:9, 16:10, 4:3, ultrawide) without clipping.
    /// </summary>
    private static RectTransform EnsureResponsiveCard(Transform parent, string name, float width)
    {
        Transform existing = parent.Find(name);
        GameObject card = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
        if (existing == null) card.transform.SetParent(parent, false);

        RectTransform rect = card.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, 0f);
        rect.offsetMin = new Vector2(-width * 0.5f, CardVerticalMargin);
        rect.offsetMax = new Vector2(width * 0.5f, -CardVerticalMargin);

        DecorateCard(card);
        return rect;
    }

    /// <summary>
    /// Creates a centred fixed-size card (used for the small pause menu).
    /// </summary>
    private static RectTransform EnsureFixedCard(Transform parent, string name, Vector2 size)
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

        DecorateCard(card);
        return rect;
    }

    private static void DecorateCard(GameObject card)
    {
        Image img = card.GetComponent<Image>();
        if (img == null) img = card.AddComponent<Image>();
        img.color = CardBackgroundColor;
        img.raycastTarget = true;

        Outline outline = card.GetComponent<Outline>();
        if (outline == null) outline = card.AddComponent<Outline>();
        outline.effectColor = CardOutlineColor;
        outline.effectDistance = new Vector2(2f, -2f);
    }

    private static void ConfigureCardLayout(RectTransform card, int paddingTop, int paddingBottom, float spacing)
    {
        VerticalLayoutGroup layout = card.GetComponent<VerticalLayoutGroup>();
        if (layout == null) layout = card.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(20, 20, paddingTop, paddingBottom);
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        // Must be true so LayoutElement.preferredHeight on the header / scroll
        // is actually applied — otherwise children keep their default 100px
        // height and content overlaps.
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
    }

    private void EnsureCardHeader(RectTransform card, string name, string titleText, string subtitleText, int titleSize = 50, int subtitleSize = 22)
    {
        Transform existing = card.Find(name);
        GameObject header = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) header.transform.SetParent(card, false);

        RectTransform rect = header.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);

        VerticalLayoutGroup layout = header.GetComponent<VerticalLayoutGroup>();
        if (layout == null) layout = header.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 4, 8);
        layout.spacing = 4f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        LayoutElement le = header.GetComponent<LayoutElement>();
        if (le == null) le = header.AddComponent<LayoutElement>();
        le.minHeight = HeaderHeight;
        le.preferredHeight = HeaderHeight;
        le.flexibleHeight = 0f;

        EnsureLayoutText(header.transform, "Title", titleText, titleSize, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter, 64f);
        EnsureLayoutText(header.transform, "Subtitle", subtitleText, subtitleSize, FontStyle.Italic, SubtitleColor, TextAnchor.MiddleCenter, 30f);
        EnsureAccentBarLayout(header.transform, "HeaderAccent", AccentColor, 4f);
    }

    /// <summary>
    /// Builds (or reuses) a ScrollRect inside the card and returns the inner
    /// Content transform that callers should populate with their UI.
    /// </summary>
    private Transform EnsureCardScrollViewContent(RectTransform card, string name)
    {
        Transform existing = card.Find(name);
        GameObject scroll = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) scroll.transform.SetParent(card, false);

        RectTransform scrollRect = scroll.GetComponent<RectTransform>();
        scrollRect.anchorMin = new Vector2(0f, 0f);
        scrollRect.anchorMax = new Vector2(1f, 1f);
        scrollRect.pivot = new Vector2(0.5f, 0.5f);

        // Let the scroll area take all remaining space inside the card.
        LayoutElement le = scroll.GetComponent<LayoutElement>();
        if (le == null) le = scroll.AddComponent<LayoutElement>();
        le.minHeight = 200f;
        le.preferredHeight = 200f;
        le.flexibleHeight = 1f;

        ScrollRect sr = scroll.GetComponent<ScrollRect>();
        if (sr == null) sr = scroll.AddComponent<ScrollRect>();
        sr.horizontal = false;
        sr.vertical = true;
        sr.movementType = ScrollRect.MovementType.Clamped;
        sr.scrollSensitivity = 24f;

        // Mask + transparent image (required for ScrollRect masking).
        Image bg = scroll.GetComponent<Image>();
        if (bg == null) bg = scroll.AddComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.001f);
        bg.raycastTarget = true;

        RectMask2D mask = scroll.GetComponent<RectMask2D>();
        if (mask == null) mask = scroll.AddComponent<RectMask2D>();

        Transform viewportTr = scroll.transform.Find("Viewport");
        GameObject viewport = viewportTr != null ? viewportTr.gameObject : new GameObject("Viewport", typeof(RectTransform));
        if (viewportTr == null) viewport.transform.SetParent(scroll.transform, false);

        RectTransform vpRect = viewport.GetComponent<RectTransform>();
        vpRect.anchorMin = Vector2.zero;
        vpRect.anchorMax = Vector2.one;
        vpRect.offsetMin = Vector2.zero;
        vpRect.offsetMax = Vector2.zero;
        vpRect.pivot = new Vector2(0.5f, 0.5f);

        Transform contentTr = viewport.transform.Find("Content");
        GameObject content = contentTr != null ? contentTr.gameObject : new GameObject("Content", typeof(RectTransform));
        if (contentTr == null) content.transform.SetParent(viewport.transform, false);

        RectTransform cRect = content.GetComponent<RectTransform>();
        cRect.anchorMin = new Vector2(0f, 1f);
        cRect.anchorMax = new Vector2(1f, 1f);
        cRect.pivot = new Vector2(0.5f, 1f);
        cRect.anchoredPosition = Vector2.zero;
        cRect.offsetMin = new Vector2(0f, cRect.offsetMin.y);
        cRect.offsetMax = new Vector2(0f, cRect.offsetMax.y);

        VerticalLayoutGroup vlg = content.GetComponent<VerticalLayoutGroup>();
        if (vlg == null) vlg = content.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(8, 8, 4, 12);
        vlg.spacing = SectionSpacing;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = content.GetComponent<ContentSizeFitter>();
        if (csf == null) csf = content.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        sr.viewport = vpRect;
        sr.content = cRect;

        return content.transform;
    }

    private static Transform EnsureContentGroup(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        GameObject group = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) group.transform.SetParent(parent, false);

        VerticalLayoutGroup vlg = group.GetComponent<VerticalLayoutGroup>();
        if (vlg == null) vlg = group.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(0, 0, 0, 0);
        vlg.spacing = SectionSpacing;
        vlg.childAlignment = TextAnchor.UpperCenter;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = group.GetComponent<ContentSizeFitter>();
        if (csf == null) csf = group.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        return group.transform;
    }

    private static Transform EnsureHorizontalRow(Transform parent, string name, float height, float spacing)
    {
        Transform existing = parent.Find(name);
        GameObject row = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) row.transform.SetParent(parent, false);

        HorizontalLayoutGroup hlg = row.GetComponent<HorizontalLayoutGroup>();
        if (hlg == null) hlg = row.AddComponent<HorizontalLayoutGroup>();
        hlg.padding = new RectOffset(0, 0, 0, 0);
        hlg.spacing = spacing;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        LayoutElement le = row.GetComponent<LayoutElement>();
        if (le == null) le = row.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        return row.transform;
    }

    private static void EnsureSectionSpacer(Transform parent, string name, float height)
    {
        Transform existing = parent.Find(name);
        GameObject spacer = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) spacer.transform.SetParent(parent, false);

        LayoutElement le = spacer.GetComponent<LayoutElement>();
        if (le == null) le = spacer.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;
    }

    // Removes a stale child by name (used to clean up UI elements that were
    // produced by older versions of this builder, e.g. the SELECT LEVEL row
    // that used to live in the options menu).
    private static void DestroyChildIfExists(Transform parent, string childName)
    {
        if (parent == null) return;
        Transform existing = parent.Find(childName);
        if (existing == null) return;
        if (Application.isPlaying) Destroy(existing.gameObject);
        else DestroyImmediate(existing.gameObject);
    }

    private void EnsureSectionLabel(Transform parent, string name, string textValue, int fontSize = SectionFontSize, Color color = default)
    {
        Color resolvedColor = color == default ? SectionLabelColor : color;
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) obj.transform.SetParent(parent, false);

        LayoutElement le = obj.GetComponent<LayoutElement>();
        if (le == null) le = obj.AddComponent<LayoutElement>();
        le.minHeight = SectionLabelHeight;
        le.preferredHeight = SectionLabelHeight;
        le.flexibleHeight = 0f;

        Text text = obj.GetComponent<Text>();
        text.text = textValue;
        text.font = GetUiFont();
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = resolvedColor;
        text.fontStyle = FontStyle.Bold;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Truncate;
    }

    private void EnsureLayoutText(Transform parent, string name, string textValue, int fontSize, FontStyle style, Color color, TextAnchor anchor, float height)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) obj.transform.SetParent(parent, false);

        LayoutElement le = obj.GetComponent<LayoutElement>();
        if (le == null) le = obj.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        Text text = obj.GetComponent<Text>();
        text.text = textValue;
        text.font = GetUiFont();
        text.fontSize = fontSize;
        text.alignment = anchor;
        text.color = color;
        text.fontStyle = style;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Truncate;
    }

    private void EnsureHelpSection(Transform parent, string name, string heading, string body)
    {
        Transform existing = parent.Find(name);
        GameObject section = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform));
        if (existing == null) section.transform.SetParent(parent, false);

        VerticalLayoutGroup vlg = section.GetComponent<VerticalLayoutGroup>();
        if (vlg == null) vlg = section.AddComponent<VerticalLayoutGroup>();
        vlg.padding = new RectOffset(12, 12, 10, 12);
        vlg.spacing = 6f;
        vlg.childAlignment = TextAnchor.UpperLeft;
        vlg.childControlWidth = true;
        vlg.childControlHeight = true;
        vlg.childForceExpandWidth = true;
        vlg.childForceExpandHeight = false;

        ContentSizeFitter csf = section.GetComponent<ContentSizeFitter>();
        if (csf == null) csf = section.AddComponent<ContentSizeFitter>();
        csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Image bg = section.GetComponent<Image>();
        if (bg == null) bg = section.AddComponent<Image>();
        bg.color = new Color(0.12f, 0.16f, 0.22f, 0.55f);

        Outline outline = section.GetComponent<Outline>();
        if (outline == null) outline = section.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 0.78f, 0.32f, 0.18f);
        outline.effectDistance = new Vector2(1f, -1f);

        EnsureWrappedText(section.transform, "Heading", heading, 22, FontStyle.Bold, AccentColor, TextAnchor.UpperLeft);
        EnsureWrappedText(section.transform, "Body", body, 18, FontStyle.Normal, BodyTextColor, TextAnchor.UpperLeft);
    }

    private void EnsureWrappedText(Transform parent, string name, string textValue, int fontSize, FontStyle style, Color color, TextAnchor anchor)
    {
        Transform existing = parent.Find(name);
        GameObject obj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) obj.transform.SetParent(parent, false);

        Text text = obj.GetComponent<Text>();
        text.text = textValue;
        text.font = GetUiFont();
        text.fontSize = fontSize;
        text.alignment = anchor;
        text.color = color;
        text.fontStyle = style;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = true;

        // Text already implements ILayoutElement so the parent VerticalLayoutGroup
        // (with childControlHeight = true) will size this rect to the wrapped
        // text height; no ContentSizeFitter is needed and adding one would
        // conflict with the parent layout group.
    }

    private static void EnsureAccentBarLayout(Transform parent, string name, Color color, float thickness)
    {
        Transform existing = parent.Find(name);
        GameObject bar = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image));
        if (existing == null) bar.transform.SetParent(parent, false);

        Image img = bar.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;

        LayoutElement le = bar.GetComponent<LayoutElement>();
        if (le == null) le = bar.AddComponent<LayoutElement>();
        le.minHeight = thickness;
        le.preferredHeight = thickness;
        le.flexibleHeight = 0f;
    }

    // ------------------------------------------------------------------
    //  Buttons
    // ------------------------------------------------------------------

    private Button EnsureMenuButton(Transform parent, string name, string textValue, UnityEngine.Events.UnityAction action, Color color, float height)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        LayoutElement le = btnObj.GetComponent<LayoutElement>();
        if (le == null) le = btnObj.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;

        Image bg = btnObj.GetComponent<Image>();
        bg.color = color;
        bg.raycastTarget = true;

        Outline outline = btnObj.GetComponent<Outline>();
        if (outline == null) outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        colors.fadeDuration = 0.08f;
        btn.colors = colors;

        EnsureButtonLabel(btnObj.transform, "Text", textValue, ButtonFontSize, FontStyle.Bold);
        return btn;
    }

    private Button EnsureSegmentButton(Transform parent, string name, string textValue, UnityEngine.Events.UnityAction action)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        LayoutElement le = btnObj.GetComponent<LayoutElement>();
        if (le == null) le = btnObj.AddComponent<LayoutElement>();
        le.minHeight = SmallToggleHeight;
        le.preferredHeight = SmallToggleHeight;
        le.flexibleWidth = 1f;
        le.flexibleHeight = 0f;

        Image bg = btnObj.GetComponent<Image>();
        bg.raycastTarget = true;

        Outline outline = btnObj.GetComponent<Outline>();
        if (outline == null) outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
        colors.selectedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.fadeDuration = 0.08f;
        btn.colors = colors;

        EnsureButtonLabel(btnObj.transform, "Text", textValue, ToggleFontSize, FontStyle.Bold);
        return btn;
    }

    private Button EnsureToggleButton(Transform parent, string name, string textValue, UnityEngine.Events.UnityAction action)
    {
        Transform existing = parent.Find(name);
        GameObject btnObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        if (existing == null) btnObj.transform.SetParent(parent, false);

        LayoutElement le = btnObj.GetComponent<LayoutElement>();
        if (le == null) le = btnObj.AddComponent<LayoutElement>();
        le.minHeight = ToggleButtonHeight;
        le.preferredHeight = ToggleButtonHeight;
        le.flexibleHeight = 0f;

        Image bg = btnObj.GetComponent<Image>();
        bg.raycastTarget = true;

        Outline outline = btnObj.GetComponent<Outline>();
        if (outline == null) outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.5f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(action);
        btn.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = new Color(1.0f, 0.96f, 0.78f, 1f);
        colors.fadeDuration = 0.08f;
        btn.colors = colors;

        EnsureButtonLabel(btnObj.transform, "Text", textValue, ToggleFontSize, FontStyle.Bold);
        return btn;
    }

    private void EnsureButtonLabel(Transform parent, string name, string textValue, int fontSize, FontStyle style)
    {
        Transform existing = parent.Find(name);
        GameObject textObj = existing != null ? existing.gameObject : new GameObject(name, typeof(RectTransform), typeof(Text));
        if (existing == null) textObj.transform.SetParent(parent, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(8f, 4f);
        textRect.offsetMax = new Vector2(-8f, -4f);

        Text label = textObj.GetComponent<Text>();
        label.text = textValue;
        label.font = GetUiFont();
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.fontStyle = style;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Truncate;
        label.raycastTarget = false;
    }

    private Font GetUiFont()
    {
        if (cachedUiFont == null)
        {
            cachedUiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }
        return cachedUiFont;
    }

    // ------------------------------------------------------------------
    //  Selection visuals
    // ------------------------------------------------------------------

    private void RefreshDifficultyToggleVisuals()
    {
        if (easyButton != null)
        {
            Image img = easyButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Easy ? SelectionActiveColor : SelectionIdleColor;
        }
        if (normalButton != null)
        {
            Image img = normalButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Normal ? SelectionActiveColor : SelectionIdleColor;
        }
        if (hardButton != null)
        {
            Image img = hardButton.GetComponent<Image>();
            if (img != null) img.color = selectedDifficulty == GameDifficulty.Hard ? SelectionActiveColor : SelectionIdleColor;
        }
    }

    private void RefreshAutoRescueVisuals()
    {
        if (autoRescueButton == null) return;
        Image img = autoRescueButton.GetComponent<Image>();
        if (img != null) img.color = selectedAutoRescue ? ToggleOnColor : ToggleOffColor;

        Transform textTr = autoRescueButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedAutoRescue ? "AUTO RESCUE: ON" : "AUTO RESCUE: OFF";
    }

    private void RefreshDebugModeVisuals()
    {
        if (debugModeButton == null) return;
        Image img = debugModeButton.GetComponent<Image>();
        if (img != null) img.color = selectedDebugMode ? ToggleOnColor : ToggleOffColor;

        Transform textTr = debugModeButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedDebugMode ? "DEBUG MODE: ON" : "DEBUG MODE: OFF";
    }

    private void RefreshAutoFoodWaterAiVisuals()
    {
        if (autoFoodWaterAiButton == null) return;
        Image img = autoFoodWaterAiButton.GetComponent<Image>();
        if (img != null) img.color = selectedAutoFoodWaterAi ? ToggleOnColor : ToggleOffColor;

        Transform textTr = autoFoodWaterAiButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedAutoFoodWaterAi ? "AUTO FOOD+WATER: ON" : "AUTO FOOD+WATER: OFF";
    }

    private void RefreshFixedEnergyLevelVisuals()
    {
        if (fixedEnergyLevelButton == null) return;
        Image img = fixedEnergyLevelButton.GetComponent<Image>();
        if (img != null) img.color = selectedFixedEnergyLevel ? ToggleOnColor : ToggleOffColor;

        Transform textTr = fixedEnergyLevelButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedFixedEnergyLevel ? "FIX ENERGY: ON" : "FIX ENERGY: OFF";
    }

    private void RefreshSoundVisuals()
    {
        if (soundButton == null) return;
        Image img = soundButton.GetComponent<Image>();
        if (img != null) img.color = selectedSoundOn ? ToggleOnColor : ToggleOffColor;

        Transform textTr = soundButton.transform.Find("Text");
        if (textTr == null) return;
        Text label = textTr.GetComponent<Text>();
        if (label != null) label.text = selectedSoundOn ? "SOUND: ON" : "SOUND: OFF";
    }

    // ------------------------------------------------------------------
    //  Group switching + setting application
    // ------------------------------------------------------------------

    private void ShowOptionsMenu()
    {
        if (mainMenuPrimaryGroup != null) mainMenuPrimaryGroup.gameObject.SetActive(false);
        if (mainMenuOptionsGroup != null) mainMenuOptionsGroup.gameObject.SetActive(true);
        if (mainMenuLevelSelectGroup != null) mainMenuLevelSelectGroup.gameObject.SetActive(false);
    }

    private void ShowPrimaryMenu()
    {
        if (mainMenuPrimaryGroup != null) mainMenuPrimaryGroup.gameObject.SetActive(true);
        if (mainMenuOptionsGroup != null) mainMenuOptionsGroup.gameObject.SetActive(false);
        if (mainMenuLevelSelectGroup != null) mainMenuLevelSelectGroup.gameObject.SetActive(false);
    }

    private void ShowLevelSelectMenu()
    {
        if (mainMenuPrimaryGroup != null) mainMenuPrimaryGroup.gameObject.SetActive(false);
        if (mainMenuOptionsGroup != null) mainMenuOptionsGroup.gameObject.SetActive(false);
        if (mainMenuLevelSelectGroup != null) mainMenuLevelSelectGroup.gameObject.SetActive(true);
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

    /// <summary>
    /// Applies the current SOUND ON/OFF preference globally by driving
    /// AudioListener.volume + AudioListener.pause. This affects every
    /// AudioSource in the scene without needing per-source plumbing.
    /// </summary>
    private void ApplySelectedSoundOn()
    {
        AudioListener.volume = selectedSoundOn ? 1f : 0f;
        AudioListener.pause  = !selectedSoundOn;
    }

    private bool IsRoundEndedInGameManager()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        return gameManager != null && (gameManager.win || gameManager.lose);
    }
}
