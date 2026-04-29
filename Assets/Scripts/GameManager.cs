using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// GameManager - Controls the overall game for "Lost Boy Scout Adventure".
///
/// Responsibilities:
///   - Day / Night cycle using a simple timer.
///   - Random rain events that can be toggled on/off.
///   - A small chance that a helicopter rescues the scout after a while.
///   - Tracks Win / Lose state.
///   - Updates optional UI Text fields (result, state, day/night).
///
/// Attach this to an empty GameObject named "GameManager" in your scene.
/// ScoutAI reads `isNight`, `win`, and `lose` from this script.
/// </summary>
public class GameManager : MonoBehaviour
{
    // ---------------------------------------------------------------
    // DAY / NIGHT CYCLE
    // ---------------------------------------------------------------

    [Header("Day / Night")]
    [Tooltip("How long the day lasts, in seconds.")]
    public float dayDuration   = 30f;

    [Tooltip("How long the night lasts, in seconds.")]
    public float nightDuration = 15f;

    [Tooltip("TRUE when the scene is currently in night-time. Read by ScoutAI.")]
    public bool  isNight = false;

    private float cycleTimer = 0f;

    // ---------------------------------------------------------------
    // RAIN
    // ---------------------------------------------------------------

    [Header("Rain")]
    [Tooltip("If disabled, no rain events will happen.")]
    public bool  rainEnabled      = true;

    [Tooltip("Chance (0 - 1) per check interval that rain starts when it's not raining.")]
    [Range(0f, 1f)] public float rainStartChance  = 0.2f;

    [Tooltip("How often (seconds) we roll the dice for rain.")]
    public float rainCheckInterval = 10f;

    [Tooltip("How long a rain event lasts (seconds).")]
    public float rainDuration      = 8f;

    [Tooltip("TRUE while rain is currently falling.")]
    public bool  isRaining = false;

    private float rainCheckTimer = 0f;
    private float rainEndTimer   = 0f;

    // ---------------------------------------------------------------
    // HELICOPTER RESCUE
    // ---------------------------------------------------------------

    [Header("Helicopter Rescue")]
    [Tooltip("Seconds the scout must survive before helicopter rescue is possible.")]
    public float rescueUnlockTime = 45f;

    [Tooltip("Chance (0 - 1) per check interval for a rescue after unlock time.")]
    [Range(0f, 1f)] public float rescueChance = 0.1f;

    [Tooltip("How often (seconds) we roll the dice for a rescue.")]
    public float rescueCheckInterval = 15f;

    private float survivalTimer    = 0f;
    private float rescueCheckTimer = 0f;

    // ---------------------------------------------------------------
    // GAME RESULT
    // ---------------------------------------------------------------

    [Header("Game Result")]
    [Tooltip("TRUE if the player has won.")]
    public bool win  = false;

    [Tooltip("TRUE if the player has lost.")]
    public bool lose = false;

    // ---------------------------------------------------------------
    // UI REFERENCES (all optional)
    // ---------------------------------------------------------------

    [Header("UI (optional - drag TextMeshPro objects here)")]
    [Tooltip("Shows 'Day' or 'Night'.")]
    public TextMeshProUGUI dayNightText;

    [Tooltip("Shows current state info (rain, etc.).")]
    public TextMeshProUGUI stateText;

    [Tooltip("Shows the final result message.")]
    public TextMeshProUGUI resultText;

    [Tooltip("Optional large environment announcement overlay (night/day/rain).")]
    [SerializeField] private EnvironmentAnnouncementOverlay environmentAnnouncement;

    [Header("Scout Stat Sliders (optional - drag UI Sliders here)")]
    [Tooltip("Scout to read stats from. Leave empty to auto-find in the scene.")]
    public ScoutAI scout;

    [Tooltip("Slider that shows the scout's hunger (0 - 100).")]
    public Slider hungerSlider;

    [Tooltip("Slider that shows the scout's water (0 - 100).")]
    public Slider waterSlider;

    [Tooltip("Slider that shows the scout's energy (0 - 100).")]
    public Slider energySlider;

    [Header("Game Over Screen (optional)")]
    [Tooltip("Root panel to show when the game ends. Enable this to reveal the result + restart button.")]
    public GameObject gameOverPanel;

    [Tooltip("Restart button inside the game-over panel. Click hooks RestartGame().")]
    public Button restartButton;

    [Header("Helicopter Indicator (optional)")]
    [Tooltip("Optional world/UI marker shown once helicopter rescue becomes possible. This makes rescue state obvious during demos.")]
    [SerializeField] private GameObject helicopterIndicator;

    [Header("Weather Visuals (optional)")]
    [Tooltip("Optional ParticleSystem/GameObject shown while isRaining is true.")]
    [SerializeField] private GameObject rainEffect;
    [Tooltip("Optional dark UI image/sprite shown while isNight is true.")]
    [SerializeField] private GameObject nightOverlay;
    [Tooltip("Optional rain UI image/sprite overlay shown while isRaining is true.")]
    [SerializeField] private GameObject rainOverlay;
    [Tooltip("Optional red UI overlay shown when the player loses.")]
    [SerializeField] private GameObject gameOverRedOverlay;

    [Header("Rain Overlay Styling")]
    [Tooltip("Turns the rain overlay image into a subdued glass-rain look at runtime.")]
    [SerializeField] private bool useGlassRainOverlay = true;
    [SerializeField] private Color rainGlassTint = new Color(0.88f, 0.92f, 0.97f, 1f);
    [SerializeField, Range(0.05f, 0.6f)] private float rainGlassAlpha = 0.22f;
    [SerializeField, Range(0.5f, 3f)] private float rainGlassContrast = 1.55f;
    [SerializeField, Range(0f, 1f)] private float rainGlassThreshold = 0.48f;

    [Header("Win / Lose Colors")]
    [Tooltip("Soft green used for the WIN message.")]
    [SerializeField] private Color winColor  = new Color(0.3f, 1f, 0.3f);
    [Tooltip("Soft red used for the LOSE message.")]
    [SerializeField] private Color loseColor = new Color(1f, 0.3f, 0.3f);

    [Header("Lose SFX (optional)")]
    [Tooltip("AudioSource used to play lose/win one-shot sounds. If empty, one is auto-created on GameManager.")]
    [SerializeField] private AudioSource loseSfxSource;
    [Tooltip("Plays when lose reason contains 'Killed by Wolf'.")]
    [SerializeField] private AudioClip wolfLoseClip;
    [Tooltip("Plays when lose reason contains 'Killed by Lion'.")]
    [SerializeField] private AudioClip lionLoseClip;
    [Tooltip("Fallback lose sound when reason doesn't match Wolf/Lion.")]
    [SerializeField] private AudioClip genericLoseClip;

    [Header("Win SFX (optional)")]
    [Tooltip("Generic win sound (e.g. fanfare). Plays on any win unless a more specific clip below matches.")]
    [SerializeField] private AudioClip winClip;
    [Tooltip("Optional: plays only when win reason contains 'helicopter' / 'rescue'.")]
    [SerializeField] private AudioClip rescueWinClip;
    [Tooltip("Optional: plays only when win reason contains 'exit'.")]
    [SerializeField] private AudioClip exitWinClip;
    [SerializeField, Range(0f, 1f)] private float winVolume = 1f;

    [Header("Ambient SFX (optional)")]
    [Tooltip("Looping ambient sound played while it is raining (e.g. rainfall.wav).")]
    [SerializeField] private AudioClip rainAmbientClip;
    [SerializeField, Range(0f, 1f)] private float rainAmbientVolume = 0.6f;
    [Tooltip("Looping ambient sound played while it is night (e.g. crickets.wav).")]
    [SerializeField] private AudioClip nightAmbientClip;
    [SerializeField, Range(0f, 1f)] private float nightAmbientVolume = 0.5f;
    [Tooltip("Seconds for ambient tracks to fade in / out instead of cutting hard.")]
    [SerializeField, Range(0f, 5f)] private float ambientFadeDuration = 1f;

    [Header("Pickup SFX (optional)")]
    [Tooltip("One-shot SFX played when the scout picks up a food item.")]
    [SerializeField] private AudioClip foodPickupClip;
    [Tooltip("One-shot SFX played when the scout picks up a water item.")]
    [SerializeField] private AudioClip waterPickupClip;
    [SerializeField, Range(0f, 1f)] private float pickupVolume = 0.9f;

    private AudioSource rainAmbientSource;
    private AudioSource nightAmbientSource;
    private AudioSource pickupSfxSource;

    private Material rainOverlayRuntimeMaterial;
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int ContrastId = Shader.PropertyToID("_Contrast");
    private static readonly int ThresholdId = Shader.PropertyToID("_Threshold");

    // ---------------------------------------------------------------
    // UNPREDICTABILITY SEEDING
    // ---------------------------------------------------------------

    [Header("Unpredictability")]
    [SerializeField, Tooltip("If true, day/night/rain timings are randomised each scene load for variety.")]
    private bool randomiseTimings = true;

    [SerializeField, Range(0f, 0.8f), Tooltip("Max +/- % applied to day, night, rain, and rescue timings.")]
    private float timingJitter = 0.3f;

    // ---------------------------------------------------------------
    // UNITY LIFECYCLE
    // ---------------------------------------------------------------

    private void Start()
    {
        // Apply unpredictability to the schedule so no two runs feel identical.
        if (randomiseTimings)
        {
            dayDuration        = Jitter(dayDuration);
            nightDuration      = Jitter(nightDuration);
            rainCheckInterval  = Jitter(rainCheckInterval);
            rainDuration       = Jitter(rainDuration);
            rescueUnlockTime   = Jitter(rescueUnlockTime);
        }

        cycleTimer     = dayDuration;
        isNight        = false;
        rainCheckTimer = rainCheckInterval;

        if (resultText != null)
        {
            resultText.text  = "";
            resultText.color = Color.white;
        }
        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (helicopterIndicator != null) helicopterIndicator.SetActive(false);
        EnsureGameOverRedOverlayExists();
        SetRainVisualActive(false);
        SetNightVisualActive(false);
        SetGameOverRedOverlayActive(false);
        ConfigureOverlayAsNonBlocking(nightOverlay);
        ConfigureOverlayAsNonBlocking(rainOverlay);
        ConfigureOverlayAsNonBlocking(gameOverRedOverlay);
        ConfigureRainOverlayAppearance();
        if (restartButton != null)
        {
            restartButton.onClick.RemoveAllListeners();
            restartButton.onClick.AddListener(RestartGame);
            restartButton.interactable = true;
        }

        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (environmentAnnouncement == null) environmentAnnouncement = FindFirstObjectByType<EnvironmentAnnouncementOverlay>();
        RefreshEnvironmentWarning();

        SetupSlider(hungerSlider);
        SetupSlider(waterSlider);
        SetupSlider(energySlider);
        EnsureLoseSfxSource();
        EnsureAmbientSources();
        EnsurePickupSfxSource();
        ApplyAmbientStateImmediate();
    }

    private float Jitter(float value)
    {
        return value * (1f + Random.Range(-timingJitter, timingJitter));
    }

    private void SetupSlider(Slider s)
    {
        if (s == null) return;
        s.minValue     = 0f;
        s.maxValue     = 100f;
        s.wholeNumbers = false;
    }

    private void ConfigureRainOverlayAppearance()
    {
        if (!useGlassRainOverlay || rainOverlay == null) return;

        Image overlayImage = rainOverlay.GetComponent<Image>();
        if (overlayImage == null || overlayImage.sprite == null) return;

        Shader shader = Shader.Find("UI/GlassRainOverlay");
        if (shader == null) return;

        rainOverlayRuntimeMaterial = new Material(shader);
        rainOverlayRuntimeMaterial.SetTexture("_MainTex", overlayImage.sprite.texture);
        rainOverlayRuntimeMaterial.SetColor(TintId, rainGlassTint);
        rainOverlayRuntimeMaterial.SetFloat(AlphaId, rainGlassAlpha);
        rainOverlayRuntimeMaterial.SetFloat(ContrastId, rainGlassContrast);
        rainOverlayRuntimeMaterial.SetFloat(ThresholdId, rainGlassThreshold);
        overlayImage.material = rainOverlayRuntimeMaterial;
        overlayImage.color = Color.white;
        overlayImage.raycastTarget = false;
    }

    private void Update()
    {
        // Stop all systems once the game is over.
        if (win || lose)
        {
            UpdateUI();
            return;
        }

        survivalTimer += Time.deltaTime;

        UpdateDayNight();
        UpdateRain();
        UpdateRescue();
        UpdateUI();
        RefreshEnvironmentWarning();
    }

    // ---------------------------------------------------------------
    // DAY / NIGHT
    // ---------------------------------------------------------------

    private void UpdateDayNight()
    {
        cycleTimer -= Time.deltaTime;

        if (cycleTimer <= 0f)
        {
            // Flip day <-> night and reset the timer.
            isNight    = !isNight;
            cycleTimer = isNight ? nightDuration : dayDuration;
            SetNightVisualActive(isNight);
            ShowEnvironmentAnnouncement(isNight ? "Night has fallen" : "Daylight", isNight
                ? new Color(0.72f, 0.84f, 1f, 1f)
                : new Color(1f, 0.93f, 0.62f, 1f));
            RefreshEnvironmentWarning();

            Debug.Log(isNight ? "Night has fallen..." : "The sun rises!");
        }
    }

    // ---------------------------------------------------------------
    // RAIN
    // ---------------------------------------------------------------

    private void UpdateRain()
    {
        if (!rainEnabled)
        {
            isRaining = false;
            SetRainVisualActive(false);
            SetRainOverlayActive(false);
            return;
        }

        if (isRaining)
        {
            // Countdown to end of current rain event.
            rainEndTimer -= Time.deltaTime;
            if (rainEndTimer <= 0f)
            {
                isRaining = false;
                SetRainVisualActive(false);
                SetRainOverlayActive(false);
                ShowEnvironmentAnnouncement("Rain stopped", new Color(0.86f, 0.95f, 1f, 1f));
                RefreshEnvironmentWarning();
                Debug.Log("The rain has stopped.");
            }
        }
        else
        {
            // Periodically roll the dice to start new rain.
            rainCheckTimer -= Time.deltaTime;
            if (rainCheckTimer <= 0f)
            {
                rainCheckTimer = rainCheckInterval;

                if (Random.value < rainStartChance)
                {
                    isRaining    = true;
                    rainEndTimer = rainDuration;
                    SetRainVisualActive(true);
                    SetRainOverlayActive(true);
                    ShowEnvironmentAnnouncement("Rain started", new Color(0.66f, 0.9f, 1f, 1f));
                    RefreshEnvironmentWarning();
                    Debug.Log("It started raining!");
                }
            }
        }
    }

    public void ToggleNight()
    {
        SetNight(!isNight);
    }

    public void SetNight(bool active)
    {
        if (isNight == active) return;
        isNight = active;
        cycleTimer = isNight ? nightDuration : dayDuration;
        SetNightVisualActive(isNight);
        ShowEnvironmentAnnouncement(isNight ? "Night has fallen" : "Daylight", isNight
            ? new Color(0.72f, 0.84f, 1f, 1f)
            : new Color(1f, 0.93f, 0.62f, 1f));
        RefreshEnvironmentWarning();
        Debug.Log(isNight ? "Night forced on." : "Day forced on.");
    }

    public void ToggleRain()
    {
        SetRain(!isRaining);
    }

    public void SetRain(bool active)
    {
        if (!rainEnabled && active) rainEnabled = true;
        if (isRaining == active) return;

        isRaining = active;
        if (isRaining)
        {
            rainEndTimer = rainDuration;
            rainCheckTimer = rainCheckInterval;
        }
        else
        {
            rainCheckTimer = rainCheckInterval;
        }

        SetRainVisualActive(isRaining);
        SetRainOverlayActive(isRaining);
        ShowEnvironmentAnnouncement(isRaining ? "Rain started" : "Rain stopped",
            isRaining ? new Color(0.66f, 0.9f, 1f, 1f) : new Color(0.86f, 0.95f, 1f, 1f));
        RefreshEnvironmentWarning();
        Debug.Log(isRaining ? "Rain forced on." : "Rain forced off.");
    }

    public void ClearWeather()
    {
        SetNight(false);
        SetRain(false);
    }

    private void SetRainVisualActive(bool active)
    {
        if (rainEffect != null && rainEffect.activeSelf != active)
        {
            rainEffect.SetActive(active);
        }
    }

    private void SetNightVisualActive(bool active)
    {
        if (nightOverlay != null && nightOverlay.activeSelf != active)
        {
            nightOverlay.SetActive(active);
        }
    }

    private void SetRainOverlayActive(bool active)
    {
        if (rainOverlay != null && rainOverlay.activeSelf != active)
        {
            rainOverlay.SetActive(active);
        }
    }

    private void SetGameOverRedOverlayActive(bool active)
    {
        if (gameOverRedOverlay != null && gameOverRedOverlay.activeSelf != active)
        {
            gameOverRedOverlay.SetActive(active);
        }
    }

    private void EnsureGameOverRedOverlayExists()
    {
        if (gameOverRedOverlay != null) return;

        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        Transform existing = canvas.transform.Find("GameOverRedOverlay");
        if (existing != null)
        {
            gameOverRedOverlay = existing.gameObject;
            return;
        }

        GameObject overlay = new GameObject("GameOverRedOverlay", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(canvas.transform, false);

        RectTransform rect = overlay.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image img = overlay.GetComponent<Image>();
        img.color = new Color(1f, 0.08f, 0.08f, 0.22f);
        img.raycastTarget = false;

        gameOverRedOverlay = overlay;
        gameOverRedOverlay.SetActive(false);
    }

    private void ShowEnvironmentAnnouncement(string message, Color color)
    {
        if (environmentAnnouncement != null)
        {
            environmentAnnouncement.Show(message, color);
        }
    }

    private void RefreshEnvironmentWarning()
    {
        if (environmentAnnouncement == null) return;

        string message = string.Empty;
        Color color = new Color(1f, 0.84f, 0.3f, 1f);

        if (isNight && isRaining)
        {
            message = "Danger: night + rain reduce vision";
            color = new Color(1f, 0.62f, 0.28f, 1f);
        }
        else if (isNight)
        {
            message = "Danger: night reduces vision";
            color = new Color(0.95f, 0.86f, 0.36f, 1f);
        }
        else if (isRaining)
        {
            message = "Warning: rain reduces vision";
            color = new Color(0.7f, 0.9f, 1f, 1f);
        }

        environmentAnnouncement.SetPersistentWarning(message, color, !string.IsNullOrEmpty(message));
    }

    // ---------------------------------------------------------------
    // HELICOPTER RESCUE
    // ---------------------------------------------------------------

    private void UpdateRescue()
    {
        if (survivalTimer < rescueUnlockTime) return; // not enough time yet

        rescueCheckTimer -= Time.deltaTime;
        if (rescueCheckTimer <= 0f)
        {
            rescueCheckTimer = rescueCheckInterval;

            if (Random.value < rescueChance)
            {
                WinGame("Rescued by Helicopter!");
            }
        }
    }

    // ---------------------------------------------------------------
    // PUBLIC WIN / LOSE API
    // ---------------------------------------------------------------

    /// <summary>
    /// Marks the game as won and routes to the UI via ShowWin().
    /// Kept for backwards-compatibility so existing callers (ScoutAI, rescue,
    /// TriggerWin) don't need to change.
    /// </summary>
    public void WinGame(string reason)
    {
        if (win || lose) return;
        win = true;
        Debug.Log("WIN: " + reason);
        PlayWinSoundForReason(reason);
        ShowWin(reason);
    }

    /// <summary>
    /// Marks the game as lost and routes to the UI via ShowLose(reason).
    /// </summary>
    public void LoseGame(string reason)
    {
        if (win || lose) return;
        lose = true;
        Debug.Log("LOSE: " + reason);
        PlayLoseSoundForReason(reason);
        ShowLose(reason);
    }

    // ---------------------------------------------------------------
    // WIN / LOSE UI METHODS
    // ---------------------------------------------------------------
    //
    // These are the clean, single-responsibility UI entry points asked
    // for by the coursework spec. They only touch the UI - they do not
    // change game state. WinGame()/LoseGame() handle the state and then
    // delegate the display here.

    /// <summary>
    /// Displays the WIN screen. Optional reason is appended on a new line.
    /// Examples:
    ///   ShowWin();                        -> "YOU WIN!"
    ///   ShowWin("Reached the exit");      -> "YOU WIN!\nReached the exit"
    /// </summary>
    public void ShowWin(string reason = "")
    {
        SetGameOverRedOverlayActive(false);
        StyleGameOverPanel(isWin: true, headline: "YOU WIN!", reason: reason);
        ShowGameOverPanel();
    }

    /// <summary>
    /// Displays the LOSE screen with the reason appended after a dash.
    /// Example: ShowLose("Killed by Wolf") -> "GAME OVER - Killed by Wolf"
    /// </summary>
    public void ShowLose(string reason)
    {
        SetGameOverRedOverlayActive(true);
        StyleGameOverPanel(isWin: false, headline: "GAME OVER", reason: reason);
        ShowGameOverPanel();
    }

    private void ShowGameOverPanel()
    {
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(true);
            // Force the game-over card to render above every other UI
            // element including the red game-over overlay so the reason
            // text and restart button stay legible.
            gameOverPanel.transform.SetAsLastSibling();

            Canvas overrideCanvas = gameOverPanel.GetComponent<Canvas>();
            if (overrideCanvas == null)
            {
                overrideCanvas = gameOverPanel.AddComponent<Canvas>();
                gameOverPanel.AddComponent<GraphicRaycaster>();
            }
            overrideCanvas.overrideSorting = true;
            overrideCanvas.sortingOrder = 5000;
        }
        if (restartButton != null)
        {
            restartButton.gameObject.SetActive(true);
            restartButton.interactable = true;
            restartButton.transform.SetAsLastSibling();
        }
    }

    private void StyleGameOverPanel(bool isWin, string headline, string reason)
    {
        EnsureGameOverPanelExists();
        if (gameOverPanel == null) return;

        Color titleColor = isWin ? winColor : loseColor;

        Image cardImage = gameOverPanel.GetComponent<Image>();
        if (cardImage != null)
        {
            cardImage.color = isWin
                ? new Color(0.05f, 0.12f, 0.07f, 0.95f)
                : new Color(0.14f, 0.05f, 0.05f, 0.95f);
        }

        Outline cardOutline = gameOverPanel.GetComponent<Outline>();
        if (cardOutline != null)
        {
            cardOutline.effectColor = isWin
                ? new Color(0.55f, 1f, 0.6f, 0.65f)
                : new Color(1f, 0.45f, 0.45f, 0.65f);
        }

        Transform titleTr = gameOverPanel.transform.Find("GameOverTitle");
        if (titleTr != null)
        {
            Text title = titleTr.GetComponent<Text>();
            if (title != null)
            {
                title.text = headline;
                title.color = titleColor;
            }
        }

        Transform reasonTr = gameOverPanel.transform.Find("GameOverReason");
        if (reasonTr != null)
        {
            Text reasonText = reasonTr.GetComponent<Text>();
            if (reasonText != null)
            {
                reasonText.text = string.IsNullOrEmpty(reason) ? "" : reason;
                reasonText.color = isWin
                    ? new Color(0.85f, 1f, 0.85f, 1f)
                    : new Color(1f, 0.78f, 0.78f, 1f);
            }
        }

        if (resultText != null)
        {
            resultText.text = string.IsNullOrEmpty(reason)
                ? headline
                : (isWin ? headline + "\n" + reason : headline + " - " + reason);
            resultText.color = titleColor;
            resultText.gameObject.SetActive(false);
        }
    }

    private void EnsureGameOverPanelExists()
    {
        Canvas canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        if (gameOverPanel == null)
        {
            Transform existing = canvas.transform.Find("GameOverPanel");
            gameOverPanel = existing != null ? existing.gameObject
                                             : CreateGameOverPanelObject(canvas.transform);
        }

        // Normalize panel size and pivot so the styled children have
        // enough room to display correctly even if the original panel was
        // a tiny pre-existing inspector layout.
        RectTransform panelRect = gameOverPanel.GetComponent<RectTransform>();
        if (panelRect != null)
        {
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;
            if (panelRect.sizeDelta.x < 480f || panelRect.sizeDelta.y < 280f)
            {
                panelRect.sizeDelta = new Vector2(520f, 320f);
            }
        }

        if (gameOverPanel.GetComponent<Outline>() == null)
        {
            Outline outline = gameOverPanel.AddComponent<Outline>();
            outline.effectColor = new Color(1f, 0.5f, 0.5f, 0.6f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        // Use a slightly taller card to fit the second action button.
        if (panelRect != null && panelRect.sizeDelta.y < 380f)
        {
            panelRect.sizeDelta = new Vector2(Mathf.Max(panelRect.sizeDelta.x, 520f), 380f);
        }

        if (gameOverPanel.transform.Find("GameOverTitle") == null)
        {
            CreateText(gameOverPanel.transform, "GameOverTitle", "GAME OVER", new Vector2(0f, 140f),
                       new Vector2(440f, 80f), 56, FontStyle.Bold, TextAnchor.MiddleCenter, Color.white);
        }
        if (gameOverPanel.transform.Find("GameOverReason") == null)
        {
            CreateText(gameOverPanel.transform, "GameOverReason", "", new Vector2(0f, 80f),
                       new Vector2(440f, 60f), 22, FontStyle.Italic, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.85f, 1f));
        }
        Transform restartTr = gameOverPanel.transform.Find("GameOverRestart");
        if (restartTr == null)
        {
            // Hide any pre-existing legacy restart button so the new styled
            // one is the only visible action on the panel.
            if (restartButton != null && restartButton.gameObject.name != "GameOverRestart")
            {
                restartButton.gameObject.SetActive(false);
            }
            restartButton = CreateRestartButton(gameOverPanel.transform);
        }
        else
        {
            RectTransform rrect = restartTr.GetComponent<RectTransform>();
            if (rrect != null) rrect.anchoredPosition = new Vector2(0f, -20f);
            restartButton = restartTr.GetComponent<Button>();
            if (restartButton != null)
            {
                restartButton.onClick.RemoveAllListeners();
                restartButton.onClick.AddListener(RestartGame);
            }
        }

        Transform mainMenuTr = gameOverPanel.transform.Find("GameOverMainMenu");
        if (mainMenuTr == null)
        {
            CreateMainMenuButton(gameOverPanel.transform);
        }
        else
        {
            Button mmBtn = mainMenuTr.GetComponent<Button>();
            if (mmBtn != null)
            {
                mmBtn.onClick.RemoveAllListeners();
                mmBtn.onClick.AddListener(GoToMainMenu);
            }
        }
    }

    private GameObject CreateGameOverPanelObject(Transform canvas)
    {
        GameObject panel = new GameObject("GameOverPanel", typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(canvas, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(520f, 320f);

        Image bg = panel.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.12f, 0.95f);

        Outline outline = panel.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 0.5f, 0.5f, 0.6f);
        outline.effectDistance = new Vector2(2f, -2f);

        return panel;
    }

    private Button CreateRestartButton(Transform parent)
    {
        GameObject btnObj = new GameObject("GameOverRestart", typeof(RectTransform), typeof(Image), typeof(Button));
        btnObj.transform.SetParent(parent, false);

        RectTransform rect = btnObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, -20f);
        rect.sizeDelta = new Vector2(280f, 64f);

        Image bg = btnObj.GetComponent<Image>();
        bg.color = new Color(0.16f, 0.45f, 0.8f, 0.97f);

        Outline outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(RestartGame);

        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        btn.colors = colors;

        CreateText(btnObj.transform, "Text", "RESTART", Vector2.zero, Vector2.zero, 28,
                   FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, fillParent: true);

        return btn;
    }

    private Button CreateMainMenuButton(Transform parent)
    {
        GameObject btnObj = new GameObject("GameOverMainMenu", typeof(RectTransform), typeof(Image), typeof(Button));
        btnObj.transform.SetParent(parent, false);

        RectTransform rect = btnObj.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, -100f);
        rect.sizeDelta = new Vector2(280f, 56f);

        Image bg = btnObj.GetComponent<Image>();
        bg.color = new Color(0.32f, 0.36f, 0.46f, 0.97f);

        Outline outline = btnObj.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);

        Button btn = btnObj.GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(GoToMainMenu);

        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 1f, 1f, 0.85f);
        colors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.selectedColor = Color.white;
        btn.colors = colors;

        CreateText(btnObj.transform, "Text", "MAIN MENU", Vector2.zero, Vector2.zero, 24,
                   FontStyle.Bold, TextAnchor.MiddleCenter, Color.white, fillParent: true);

        return btn;
    }

    private static Text CreateText(Transform parent, string name, string value, Vector2 pos, Vector2 size,
                                   int fontSize, FontStyle style, TextAnchor alignment, Color color,
                                   bool fillParent = false)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.GetComponent<RectTransform>();
        if (fillParent)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        else
        {
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = pos;
            rect.sizeDelta = size;
        }

        Text text = obj.GetComponent<Text>();
        text.text = value;
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        return text;
    }

    /// <summary>
    /// Public restart entry point - hook this up to a UI Button. Reloads
    /// the current scene, which resets every component to Inspector
    /// defaults. Start() then re-applies fresh timing jitter.
    /// </summary>
    public void RestartGame()
    {
        Debug.Log("Restart button clicked");
        MainMenuPauseController menuController = FindFirstObjectByType<MainMenuPauseController>();
        if (menuController != null)
        {
            menuController.PrepareRestartInCurrentMode();
        }
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex
        );
    }

    /// <summary>
    /// Returns to the main menu from the game-over screen. Reloads the
    /// scene to clear all per-round state (red overlay, AI, pickups,
    /// win/lose flags) and shows the main menu after the reload.
    /// </summary>
    public void GoToMainMenu()
    {
        Debug.Log("Game-over Main Menu button clicked");
        MainMenuPauseController menuController = FindFirstObjectByType<MainMenuPauseController>();
        if (menuController != null)
        {
            menuController.GoToMainMenuFromGameOver();
            return;
        }

        // Fallback if no menu controller is present in the scene.
        Time.timeScale = 1f;
        UnityEngine.SceneManagement.SceneManager.LoadScene(
            UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex
        );
    }

    // ---------------------------------------------------------------
    // BACKWARD COMPATIBILITY (ScoutAI calls these)
    // ---------------------------------------------------------------

    public void TriggerWin()
    {
        WinGame("Scout reached the exit!");
    }

    public void TriggerLose()
    {
        LoseGame("The scout could not survive.");
    }

    // ---------------------------------------------------------------
    // UI UPDATE
    // ---------------------------------------------------------------

    private void UpdateUI()
    {
        if (dayNightText != null)
        {
            dayNightText.text = isNight ? "Night" : "Day";
        }

        SetNightVisualActive(isNight);
        SetRainOverlayActive(isRaining);

        if (stateText != null)
        {
            // Keep day/night in dayNightText only, so UI doesn't show
            // duplicated strings like "Night Night".
            string s = isRaining ? "Raining" : "Clear";
            if (!win && !lose)
            {
                float timeToRescue = Mathf.Max(0f, rescueUnlockTime - survivalTimer);
                if (timeToRescue <= 0f)
                {
                    s += " | Rescue possible";
                }
                else
                {
                    s += " | Rescue in " + Mathf.CeilToInt(timeToRescue) + "s";
                }
            }
            stateText.text = s;
        }

        // Push the scout's stats to the UI sliders every frame.
        if (scout != null)
        {
            if (hungerSlider != null) hungerSlider.value = scout.hunger;
            if (waterSlider  != null) waterSlider.value  = scout.water;
            if (energySlider != null) energySlider.value = scout.energy;
        }

        if (helicopterIndicator != null)
        {
            bool rescueReady = survivalTimer >= rescueUnlockTime && !win && !lose;
            helicopterIndicator.SetActive(rescueReady);
        }

        UpdateAmbientFade();
    }

    private void EnsurePickupSfxSource()
    {
        if (pickupSfxSource != null) return;
        pickupSfxSource = gameObject.AddComponent<AudioSource>();
        pickupSfxSource.playOnAwake = false;
        pickupSfxSource.loop = false;
        pickupSfxSource.spatialBlend = 0f;
    }

    /// <summary>
    /// Plays a one-shot pickup SFX. Called by ItemPickup when the scout
    /// collects food or water. Safe to call before/after the pickup is
    /// destroyed because the AudioSource lives on the GameManager.
    /// </summary>
    public void PlayPickupSfx(bool isWater)
    {
        EnsurePickupSfxSource();
        if (pickupSfxSource == null) return;

        AudioClip clip = isWater ? waterPickupClip : foodPickupClip;
        if (clip == null) return;

        pickupSfxSource.PlayOneShot(clip, pickupVolume);
    }

    private void EnsureAmbientSources()
    {
        if (rainAmbientSource == null)
        {
            rainAmbientSource = gameObject.AddComponent<AudioSource>();
            rainAmbientSource.playOnAwake = false;
            rainAmbientSource.loop = true;
            rainAmbientSource.spatialBlend = 0f;
            rainAmbientSource.volume = 0f;
        }

        if (nightAmbientSource == null)
        {
            nightAmbientSource = gameObject.AddComponent<AudioSource>();
            nightAmbientSource.playOnAwake = false;
            nightAmbientSource.loop = true;
            nightAmbientSource.spatialBlend = 0f;
            nightAmbientSource.volume = 0f;
        }
    }

    private void ApplyAmbientStateImmediate()
    {
        EnsureAmbientSources();
        if (rainAmbientSource != null && rainAmbientClip != null)
        {
            rainAmbientSource.clip = rainAmbientClip;
            if (isRaining)
            {
                rainAmbientSource.volume = rainAmbientVolume;
                if (!rainAmbientSource.isPlaying) rainAmbientSource.Play();
            }
        }
        if (nightAmbientSource != null && nightAmbientClip != null)
        {
            nightAmbientSource.clip = nightAmbientClip;
            if (isNight)
            {
                nightAmbientSource.volume = nightAmbientVolume;
                if (!nightAmbientSource.isPlaying) nightAmbientSource.Play();
            }
        }
    }

    private void UpdateAmbientFade()
    {
        if (rainAmbientSource != null)
        {
            ApplyAmbientFade(rainAmbientSource, rainAmbientClip, isRaining && !lose, rainAmbientVolume);
        }
        if (nightAmbientSource != null)
        {
            ApplyAmbientFade(nightAmbientSource, nightAmbientClip, isNight && !lose, nightAmbientVolume);
        }
    }

    private void ApplyAmbientFade(AudioSource source, AudioClip clip, bool shouldPlay, float targetVolume)
    {
        if (source == null || clip == null) return;
        if (source.clip != clip) source.clip = clip;

        float desired = shouldPlay ? targetVolume : 0f;
        float fadeRate = ambientFadeDuration <= 0.001f
            ? Mathf.Infinity
            : (1f / ambientFadeDuration);

        source.volume = Mathf.MoveTowards(source.volume, desired, fadeRate * Time.unscaledDeltaTime);

        if (shouldPlay && !source.isPlaying)
        {
            source.Play();
        }
        else if (!shouldPlay && source.isPlaying && source.volume <= 0.0001f)
        {
            source.Stop();
        }
    }

    private void ConfigureOverlayAsNonBlocking(GameObject overlay)
    {
        if (overlay == null) return;

        Graphic[] graphics = overlay.GetComponentsInChildren<Graphic>(true);
        for (int i = 0; i < graphics.Length; i++)
        {
            graphics[i].raycastTarget = false;
        }

        CanvasGroup[] canvasGroups = overlay.GetComponentsInChildren<CanvasGroup>(true);
        for (int i = 0; i < canvasGroups.Length; i++)
        {
            canvasGroups[i].blocksRaycasts = false;
            canvasGroups[i].interactable = false;
        }
    }

    private void EnsureLoseSfxSource()
    {
        if (loseSfxSource != null) return;
        loseSfxSource = GetComponent<AudioSource>();
        if (loseSfxSource == null)
        {
            loseSfxSource = gameObject.AddComponent<AudioSource>();
        }

        loseSfxSource.playOnAwake = false;
        loseSfxSource.loop = false;
    }

    private void PlayLoseSoundForReason(string reason)
    {
        EnsureLoseSfxSource();
        if (loseSfxSource == null) return;

        AudioClip chosen = genericLoseClip;
        string r = string.IsNullOrEmpty(reason) ? string.Empty : reason.ToLowerInvariant();
        if (r.Contains("wolf") && wolfLoseClip != null)
        {
            chosen = wolfLoseClip;
        }
        else if (r.Contains("lion") && lionLoseClip != null)
        {
            chosen = lionLoseClip;
        }

        if (chosen != null)
        {
            loseSfxSource.PlayOneShot(chosen);
        }
    }

    private void PlayWinSoundForReason(string reason)
    {
        EnsureLoseSfxSource();
        if (loseSfxSource == null) return;

        AudioClip chosen = winClip;
        string r = string.IsNullOrEmpty(reason) ? string.Empty : reason.ToLowerInvariant();
        if ((r.Contains("helicopter") || r.Contains("rescue")) && rescueWinClip != null)
        {
            chosen = rescueWinClip;
        }
        else if (r.Contains("exit") && exitWinClip != null)
        {
            chosen = exitWinClip;
        }

        if (chosen != null)
        {
            loseSfxSource.PlayOneShot(chosen, winVolume);
        }
    }
}
