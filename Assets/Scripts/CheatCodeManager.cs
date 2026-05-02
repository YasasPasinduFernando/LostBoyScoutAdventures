using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

/// <summary>
/// CheatCodeManager - listens to plain keyboard typing during gameplay and
/// triggers cheat effects when the typed letters end with a known cheat
/// word. Designed to live alongside the existing GameManager / ScoutAI /
/// DemoScenarioController without duplicating logic.
///
/// Supported cheats (lower-case, no Enter key required):
///   food    -> spawns one Food pickup near the scout
///   water   -> spawns one Water pickup near the scout
///   energy  -> sets ScoutAI.energy to its maximum value (100)
///   eternal -> toggles "Eternal Mode" on/off. While ON, hunger / water /
///              energy stay clamped at 100 every frame so the scout cannot
///              die from starvation, dehydration or exhaustion. Predator
///              danger is intentionally NOT changed - only survival stats
///              are protected, matching the design brief.
///   unkill  -> toggles "Unkill Mode" on/off. While ON, lose reasons that
///              come from a wolf / lion / predator catch are blocked
///              inside <see cref="GameManager.LoseGame"/>, so the scout
///              cannot be killed by enemies. Hunger / water / energy
///              losses are not affected (those are eternal's job).
///   speedup    -> multiplies the scout's runtime move-speed by 1.5 each
///                 time it's typed (clamped to a sensible max).
///   speeddown  -> divides the scout's runtime move-speed by 1.5 each
///                 time it's typed (clamped to a sensible min).
///   day        -> forces daytime immediately.
///   night      -> forces night immediately.
///   rain       -> forces rain on immediately.
///   clear      -> clears rain and returns to day.
///   heli       -> triggers the helicopter rescue flow (same entry point as
///                 the demo rescue button).
///   cocacola   -> sets scout water to 100 (full hydration bar).
///   kfc        -> sets scout hunger to 100 (full hunger bar).
///
/// All cheat state is wiped automatically when the player navigates back
/// to the main menu (from the pause menu, from the win/lose screen, or
/// from a "Play Again" restart) via <see cref="ResetAllCheatsIfAny"/>.
///
/// The buffer keeps the last few typed letters and trims itself
/// automatically, so a cheat fires the moment the typed sequence ends with
/// a valid word. Movement keys (W / A / S / D / arrows) still feed the
/// scout's movement system normally because that system polls
/// <c>isPressed</c>, not key-down events. The buffer simply also captures
/// those letters, which is fine for matching "water".
/// </summary>
public class CheatCodeManager : MonoBehaviour
{
    [Header("Game Links (auto-found at runtime if empty)")]
    [SerializeField] private ScoutAI scout;
    [SerializeField] private GameManager gameManager;
    [SerializeField] private MainMenuPauseController menuController;
    [SerializeField] private DemoScenarioController itemSpawner;

    [Header("Spawn Settings")]
    [Tooltip("Minimum distance from the scout for a spawned cheat pickup.")]
    [SerializeField] private float spawnMinRadius = 1.0f;
    [Tooltip("Maximum distance from the scout for a spawned cheat pickup.")]
    [SerializeField] private float spawnMaxRadius = 2.5f;
    [Tooltip("Pickup is rejected from a candidate point if any non-pickup collider sits within this radius.")]
    [SerializeField] private float spawnAvoidRadius = 0.55f;

    [Header("Notification UI")]
    [Tooltip("Seconds the cheat-activated message stays on screen before fading.")]
    [SerializeField] private float notificationSeconds = 2.5f;
    [Tooltip("Font size for the notification text.")]
    [SerializeField] private int notificationFontSize = 24;
    [Tooltip("Padding (px) around the notification text inside its background card.")]
    [SerializeField] private Vector2 notificationPadding = new Vector2(18f, 12f);
    [Tooltip("Vertical offset from the bottom of the screen for the notification.")]
    [SerializeField] private float notificationBottomMargin = 60f;

    [Header("Cheat Buffer")]
    [Tooltip("Maximum number of recent letters kept in the typed buffer.")]
    [SerializeField, Min(4)] private int bufferMaxSize = 12;
    [Tooltip("Log cheat activations to the Console for easier QA.")]
    [SerializeField] private bool logCheatActivations = true;

    // Buffer of the last few typed letters (lower-case ASCII a..z).
    private readonly StringBuilder buffer = new StringBuilder(16);

    // Eternal mode flag (toggled by the "eternal" cheat).
    private bool eternalMode;

    // Unkill mode flag (toggled by the "unkill" cheat). Read by
    // GameManager.LoseGame through the static helper below.
    private bool unkillMode;

    // Last time we showed the "Unkill blocked an attack" toast - used so
    // multiple predators converging on the scout don't spam the screen.
    private float nextUnkillBlockToastTime;

    // Current scout speed multiplier (1 = normal). Toggled by the
    // "speedup" / "speeddown" cheats.
    private float speedMultiplier = 1f;

    // Per-step factor applied for one speedup / speeddown invocation,
    // and the [min, max] envelope we clamp the multiplier into so the
    // scout cannot become trivially un-controllable.
    private const float SpeedStepFactor = 1.5f;
    private const float SpeedMinMultiplier = 0.25f;
    private const float SpeedMaxMultiplier = 4.0f;

    // Cached UI for the on-screen notification.
    private Canvas notificationCanvas;
    private RectTransform notificationCard;
    private Text notificationText;
    private CanvasGroup notificationGroup;
    private float notificationTimer;

    // Recognised cheat words, longest first so e.g. "energy" wins over a
    // hypothetical shorter prefix.
    private static readonly string[] CheatWords =
    {
        "speeddown", "speedup", "eternal", "unkill", "energy", "cocacola", "water", "night", "clear", "rain", "food", "slow", "run", "day", "heli", "kfc"
    };

    // Singleton handle so external scripts (GameManager.LoseGame) can ask
    // about cheat state without doing a per-frame FindFirstObjectByType.
    private static CheatCodeManager instance;

    /// <summary>True when Eternal Mode is currently enabled.</summary>
    public bool EternalMode => eternalMode;

    /// <summary>True when Unkill Mode is currently enabled.</summary>
    public bool UnkillMode => unkillMode;

    /// <summary>Current scout speed multiplier (1.0 = unmodified).</summary>
    public float SpeedMultiplier => speedMultiplier;

    /// <summary>
    /// Resets every cheat that has any side-effect (eternal, unkill,
    /// speed) back to its default and clears the typed buffer. Safe to
    /// call when no CheatCodeManager exists yet - it's a no-op then.
    /// Intended to be called whenever the player navigates back to the
    /// main menu so cheat state never leaks between rounds.
    /// </summary>
    public static void ResetAllCheatsIfAny()
    {
        if (instance == null) return;
        instance.ResetAllCheats();
    }

    /// <summary>
    /// Called by <see cref="GameManager.LoseGame"/> to ask whether the
    /// requested lose should be ignored because of the unkill cheat.
    /// Returns true only when (a) a CheatCodeManager exists, (b) unkill is
    /// currently ON, and (c) the lose reason looks like an enemy attack.
    /// Stat-based lose reasons (Starved / Dehydrated / Exhausted) are
    /// intentionally NOT covered here - those belong to eternal mode.
    /// </summary>
    public static bool ShouldBlockEnemyKill(string reason)
    {
        if (instance == null || !instance.unkillMode) return false;
        if (string.IsNullOrEmpty(reason)) return false;

        string r = reason.ToLowerInvariant();
        bool enemyKill =
            r.Contains("wolf") ||
            r.Contains("lion") ||
            r.Contains("predator") ||
            r.Contains("hunter") ||
            r.Contains("enemy") ||
            r.Contains("attack");

        if (!enemyKill) return false;

        instance.OnUnkillBlocked(reason);
        return true;
    }

    // ------------------------------------------------------------------
    // Bootstrap
    // ------------------------------------------------------------------

    /// <summary>
    /// Auto-spawns a CheatCodeManager in every loaded scene so the user
    /// does not need to wire up a GameObject in the Inspector. Safe to call
    /// twice - the second call is a no-op because of the singleton check.
    /// </summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoBootstrap()
    {
        if (FindFirstObjectByType<CheatCodeManager>() != null) return;

        GameObject go = new GameObject("CheatCodeManager");
        go.AddComponent<CheatCodeManager>();
        // Survives scene reloads triggered by GameManager.RestartGame.
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        // Keep a single, well-known instance so external scripts can ask
        // about cheat state without searching the scene each frame. We
        // tolerate duplicates only by destroying ourselves rather than
        // killing the existing one (e.g. if a user dropped a manual copy
        // into the scene before the auto-bootstrap fired).
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;

        ResolveLinks();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Start()
    {
        ResolveLinks();
        EnsureNotificationUI();
    }

    private void ResolveLinks()
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (menuController == null) menuController = FindFirstObjectByType<MainMenuPauseController>();
        if (itemSpawner == null) itemSpawner = FindFirstObjectByType<DemoScenarioController>();
    }

    // ------------------------------------------------------------------
    // Update loop
    // ------------------------------------------------------------------

    private void Update()
    {
        // Re-resolve links after a scene reload.
        if (scout == null || gameManager == null || menuController == null || itemSpawner == null)
        {
            ResolveLinks();
        }

        UpdateNotificationFade();

        if (!IsCheatInputAllowed())
        {
            // Keep the buffer clean while menus are visible so a cheat
            // typed in the menu doesn't fire the moment the player resumes.
            if (buffer.Length > 0) buffer.Clear();
            return;
        }

        // Eternal mode keeps survival stats clamped to max every frame.
        // Predator danger is intentionally untouched - the brief calls out
        // that Eternal Mode protects survival stats only.
        if (eternalMode && scout != null)
        {
            scout.hunger = 100f;
            scout.water  = 100f;
            scout.energy = 100f;
        }

        ReadTypedLetters();
    }

    // ------------------------------------------------------------------
    // Input gating
    // ------------------------------------------------------------------

    /// <summary>
    /// Cheats only listen during live gameplay. Returns false during the
    /// main menu, options menu, help page, pause menu, or once the round
    /// has been won/lost. Also blocks while a UI input field is focused so
    /// typed words in a future input field do not double-fire as cheats.
    /// </summary>
    private bool IsCheatInputAllowed()
    {
        if (gameManager != null && (gameManager.win || gameManager.lose)) return false;
        if (menuController != null && !menuController.IsActiveGameplay) return false;

        // If an InputField (legacy or TMP) currently has focus, suppress
        // cheats so the player's typing only goes into that field.
        if (EventSystem.current != null)
        {
            GameObject selected = EventSystem.current.currentSelectedGameObject;
            if (selected != null && selected.GetComponent<InputField>() != null)
            {
                return false;
            }
        }

        return true;
    }

    // ------------------------------------------------------------------
    // Reading typed letters
    // ------------------------------------------------------------------

    private void ReadTypedLetters()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            for (int code = (int)Key.A; code <= (int)Key.Z; code++)
            {
                Key key = (Key)code;
                KeyControl ctrl = kb[key] as KeyControl;
                if (ctrl != null && ctrl.wasPressedThisFrame)
                {
                    AppendChar((char)('a' + (code - (int)Key.A)));
                }
            }
            return;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        for (KeyCode kc = KeyCode.A; kc <= KeyCode.Z; kc++)
        {
            if (Input.GetKeyDown(kc))
            {
                AppendChar((char)('a' + (int)(kc - KeyCode.A)));
            }
        }
#endif
    }

    private void AppendChar(char c)
    {
        buffer.Append(c);

        // Cap the buffer so it cannot grow forever between cheat hits.
        if (buffer.Length > bufferMaxSize)
        {
            buffer.Remove(0, buffer.Length - bufferMaxSize);
        }

        TryMatchCheat();
    }

    // The buffer is matched suffix-first against the cheat list. This is
    // the "intelligent reset" requested in the brief: a wrong sequence
    // never blocks a future correct sequence because the only thing that
    // matters is whether the LAST few letters spell a cheat word.
    private void TryMatchCheat()
    {
        if (buffer.Length == 0) return;
        string s = buffer.ToString();

        for (int i = 0; i < CheatWords.Length; i++)
        {
            string cheat = CheatWords[i];
            if (cheat.Length > s.Length) continue;
            if (s.EndsWith(cheat))
            {
                ActivateCheat(cheat);
                buffer.Clear();
                return;
            }
        }
    }

    // ------------------------------------------------------------------
    // Cheat effects (also exposed publicly so other scripts / dev tools
    // can trigger them without going through the typing buffer)
    // ------------------------------------------------------------------

    private void ActivateCheat(string cheat)
    {
        switch (cheat)
        {
            case "food":      SpawnFoodNearPlayer();   break;
            case "water":     SpawnWaterNearPlayer();  break;
            case "energy":    MaxEnergy();             break;
            case "eternal":   SetEternalMode(!eternalMode); break;
            case "unkill":    SetUnkillMode(!unkillMode);   break;
            case "speedup":
            case "run":
                StepSpeedMultiplier(SpeedStepFactor);
                break;
            case "speeddown":
            case "slow":
                StepSpeedMultiplier(1f / SpeedStepFactor);
                break;
            case "day":
                ForceDay();
                break;
            case "night":
                ForceNight();
                break;
            case "rain":
                ForceRain();
                break;
            case "clear":
                ForceClearWeather();
                break;
            case "heli":
                TriggerHelicopterRescueFromCheat();
                break;
            case "cocacola":
                MaxWater();
                break;
            case "kfc":
                MaxHunger();
                break;
        }
    }

    /// <summary>
    /// Calls <see cref="GameManager.TriggerHelicopterRescueNow"/> so the
    /// helicopter rescue pipeline starts (indicator, pickup guidance, win)
    /// the same way as the UI rescue button.
    /// </summary>
    public void TriggerHelicopterRescueFromCheat()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null)
        {
            ShowNotification("Cheat: no GameManager in scene");
            return;
        }

        gameManager.TriggerHelicopterRescueNow();
        if (logCheatActivations) Debug.Log("[CheatCodeManager] heli -> TriggerHelicopterRescueNow()");
        ShowNotification("Cheat: helicopter rescue triggered");
    }

    /// <summary>Spawns one food item near the scout.</summary>
    public void SpawnFoodNearPlayer()
    {
        if (!TrySpawnNearPlayer(isFood: true))
        {
            ShowNotification("Cheat: no food template in scene");
            return;
        }
        if (logCheatActivations) Debug.Log("[CheatCodeManager] food spawned near player.");
        ShowNotification("Cheat activated: Food spawned");
    }

    /// <summary>Spawns one water item near the scout.</summary>
    public void SpawnWaterNearPlayer()
    {
        if (!TrySpawnNearPlayer(isFood: false))
        {
            ShowNotification("Cheat: no water template in scene");
            return;
        }
        if (logCheatActivations) Debug.Log("[CheatCodeManager] water spawned near player.");
        ShowNotification("Cheat activated: Water spawned");
    }

    /// <summary>Sets the scout's energy to maximum without touching hunger/water.</summary>
    public void MaxEnergy()
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout == null) return;
        scout.energy = 100f;
        if (logCheatActivations) Debug.Log("[CheatCodeManager] energy maxed.");
        ShowNotification("Cheat activated: Energy maxed");
    }

    /// <summary>Sets the scout's water bar to 100 (cheat: cocacola).</summary>
    public void MaxWater()
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout == null) return;
        scout.water = 100f;
        if (logCheatActivations) Debug.Log("[CheatCodeManager] water maxed.");
        ShowNotification("Cheat activated: Water maxed");
    }

    /// <summary>Sets the scout's hunger bar to 100 (cheat: kfc).</summary>
    public void MaxHunger()
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout == null) return;
        scout.hunger = 100f;
        if (logCheatActivations) Debug.Log("[CheatCodeManager] hunger maxed.");
        ShowNotification("Cheat activated: Hunger maxed");
    }

    /// <summary>
    /// Toggles Eternal Mode on or off. While on, the scout's survival
    /// stats are continually refilled to 100 inside <see cref="Update"/>.
    /// </summary>
    public void SetEternalMode(bool enabled)
    {
        eternalMode = enabled;

        if (enabled && scout != null)
        {
            scout.hunger = 100f;
            scout.water  = 100f;
            scout.energy = 100f;
        }

        if (logCheatActivations) Debug.Log("[CheatCodeManager] Eternal Mode " + (enabled ? "ON" : "OFF") + ".");
        ShowNotification(enabled ? "Eternal Mode: ON" : "Eternal Mode: OFF");
    }

    /// <summary>
    /// Toggles Unkill Mode on or off. While on, GameManager.LoseGame will
    /// short-circuit any lose request whose reason looks like an enemy
    /// attack (wolf / lion / predator / hunter / enemy / attack), so the
    /// scout cannot die from being caught.
    /// </summary>
    public void SetUnkillMode(bool enabled)
    {
        unkillMode = enabled;
        nextUnkillBlockToastTime = 0f;

        if (logCheatActivations) Debug.Log("[CheatCodeManager] Unkill Mode " + (enabled ? "ON" : "OFF") + ".");
        ShowNotification(enabled ? "Unkill Mode: ON" : "Unkill Mode: OFF");
    }

    // Internal callback used by the static ShouldBlockEnemyKill hook to
    // surface a brief "blocked" toast. Rate-limited so a chase with
    // multiple predators doesn't spam the message every frame.
    private void OnUnkillBlocked(string reason)
    {
        if (Time.unscaledTime < nextUnkillBlockToastTime) return;
        nextUnkillBlockToastTime = Time.unscaledTime + 1.5f;

        if (logCheatActivations) Debug.Log("[CheatCodeManager] Unkill blocked lose: " + reason);
        ShowNotification("Unkill: blocked " + reason);
    }

    /// <summary>
    /// Multiplies the current speed multiplier by <paramref name="factor"/>,
    /// clamps it to a safe envelope, and pushes the new value to the scout
    /// (so manual + AI movement both react). A toast surfaces the new
    /// percentage so the player can see the cheat actually fired.
    /// </summary>
    public void StepSpeedMultiplier(float factor)
    {
        if (factor <= 0f) factor = 1f;

        float newMultiplier = Mathf.Clamp(speedMultiplier * factor,
                                          SpeedMinMultiplier, SpeedMaxMultiplier);

        bool changed = !Mathf.Approximately(newMultiplier, speedMultiplier);
        speedMultiplier = newMultiplier;

        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout != null) scout.ApplyRuntimeSpeedMultiplier(speedMultiplier);

        int pct = Mathf.RoundToInt(speedMultiplier * 100f);
        string label = factor > 1f ? "Speed Up" : "Speed Down";
        string toast = changed
            ? label + ": " + pct + "%"
            : label + " (clamped at " + pct + "%)";

        if (logCheatActivations) Debug.Log("[CheatCodeManager] " + toast);
        ShowNotification(toast);
    }

    /// <summary>Forces daytime via GameManager.SetNight(false).</summary>
    public void ForceDay()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null) return;
        gameManager.SetNight(false);
        if (logCheatActivations) Debug.Log("[CheatCodeManager] Day forced.");
        ShowNotification("Cheat activated: Day");
    }

    /// <summary>Forces nighttime via GameManager.SetNight(true).</summary>
    public void ForceNight()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null) return;
        gameManager.SetNight(true);
        if (logCheatActivations) Debug.Log("[CheatCodeManager] Night forced.");
        ShowNotification("Cheat activated: Night");
    }

    /// <summary>Forces rain on via GameManager.SetRain(true).</summary>
    public void ForceRain()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null) return;
        gameManager.SetRain(true);
        if (logCheatActivations) Debug.Log("[CheatCodeManager] Rain forced on.");
        ShowNotification("Cheat activated: Rain");
    }

    /// <summary>Clears weather (day + no rain) via GameManager.ClearWeather().</summary>
    public void ForceClearWeather()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager == null) return;
        gameManager.ClearWeather();
        if (logCheatActivations) Debug.Log("[CheatCodeManager] Weather cleared.");
        ShowNotification("Cheat activated: Clear weather");
    }

    /// <summary>
    /// Wipes every cheat-driven side-effect: turns off eternal + unkill,
    /// resets the speed multiplier to 1, restores the scout's base move
    /// speed, and clears the typed buffer. Called when the player goes
    /// back to the main menu so the next round always starts vanilla.
    /// </summary>
    public void ResetAllCheats()
    {
        bool anything = eternalMode || unkillMode || !Mathf.Approximately(speedMultiplier, 1f);

        eternalMode = false;
        unkillMode = false;
        nextUnkillBlockToastTime = 0f;
        speedMultiplier = 1f;
        buffer.Clear();

        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout != null) scout.ApplyRuntimeSpeedMultiplier(1f);

        if (logCheatActivations && anything)
        {
            Debug.Log("[CheatCodeManager] Cheats reset by main-menu transition.");
        }
    }

    // ------------------------------------------------------------------
    // Spawning
    // ------------------------------------------------------------------

    private bool TrySpawnNearPlayer(bool isFood)
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout == null) return false;
        if (itemSpawner == null) itemSpawner = FindFirstObjectByType<DemoScenarioController>();

        Vector2 anchor = scout.transform.position;
        float minR = Mathf.Max(0.1f, spawnMinRadius);
        float maxR = Mathf.Max(minR + 0.1f, spawnMaxRadius);

        // Preferred path: reuse the existing DemoScenarioController spawner
        // so we share its template-discovery and map-bounds logic.
        if (itemSpawner != null)
        {
            ItemPickup spawned = isFood
                ? itemSpawner.SpawnFoodNearAnchor(anchor, minR, maxR, spawnAvoidRadius)
                : itemSpawner.SpawnWaterNearAnchor(anchor, minR, maxR, spawnAvoidRadius);
            return spawned != null;
        }

        // Fallback: clone the first ItemPickup of the matching type already
        // in the scene. This keeps cheats useful in lightweight scenes that
        // don't include the DemoScenarioController.
        ItemPickup template = FindPickupTemplate(isFood);
        if (template == null) return false;

        Vector2 chosen = PickFallbackSpawnPoint(anchor, minR, maxR);
        ItemPickup clone = Instantiate(template,
            new Vector3(chosen.x, chosen.y, template.transform.position.z),
            template.transform.rotation);
        clone.name = (isFood ? "Food" : "Water") + "_cheat_" + Random.Range(100, 999);
        clone.gameObject.SetActive(true);
        return true;
    }

    private static ItemPickup FindPickupTemplate(bool food)
    {
        ItemPickup[] all = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            if (food && all[i].pickupType == ItemPickup.PickupType.Food) return all[i];
            if (!food && all[i].pickupType == ItemPickup.PickupType.Water) return all[i];
        }
        return null;
    }

    // Lightweight ring-spawn used only by the fallback path. Performs the
    // same Physics2D overlap check as the main spawner so cheat pickups do
    // not appear inside walls or predators in trimmed-down scenes.
    private Vector2 PickFallbackSpawnPoint(Vector2 anchor, float minR, float maxR)
    {
        for (int i = 0; i < 16; i++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = Random.Range(minR, maxR);
            Vector2 candidate = anchor + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);

            Collider2D[] hits = Physics2D.OverlapCircleAll(candidate, Mathf.Max(0.05f, spawnAvoidRadius));
            bool blocked = false;
            for (int h = 0; h < hits.Length; h++)
            {
                Collider2D hit = hits[h];
                if (hit == null) continue;
                if (hit.GetComponent<ItemPickup>() != null) continue;
                if (hit.CompareTag("Player") || hit.CompareTag("Wolf") || hit.CompareTag("Lion") || hit.CompareTag("Exit"))
                { blocked = true; break; }
                if (!hit.isTrigger) { blocked = true; break; }
            }

            if (!blocked) return candidate;
        }

        // Last resort: small fixed offset so the cheat still produces
        // something even when surrounded by colliders.
        return anchor + new Vector2(minR, 0f);
    }

    // ------------------------------------------------------------------
    // Notification UI (built procedurally so no scene wiring is required)
    // ------------------------------------------------------------------

    private void EnsureNotificationUI()
    {
        if (notificationText != null && notificationText.gameObject != null) return;

        // Use the existing scene canvas when possible so the notification
        // matches the rest of the survival HUD style. If none exists,
        // build a dedicated overlay canvas.
        Canvas hostCanvas = FindFirstObjectByType<Canvas>();
        if (hostCanvas == null)
        {
            GameObject canvasObj = new GameObject("CheatCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObj.transform.SetParent(transform, false);

            hostCanvas = canvasObj.GetComponent<Canvas>();
            hostCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hostCanvas.sortingOrder = 6000;

            CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
        }

        notificationCanvas = hostCanvas;

        GameObject card = new GameObject("CheatNotification",
            typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
        card.transform.SetParent(hostCanvas.transform, false);

        notificationCard = card.GetComponent<RectTransform>();
        notificationCard.anchorMin = new Vector2(0.5f, 0f);
        notificationCard.anchorMax = new Vector2(0.5f, 0f);
        notificationCard.pivot = new Vector2(0.5f, 0f);
        notificationCard.anchoredPosition = new Vector2(0f, notificationBottomMargin);
        notificationCard.sizeDelta = new Vector2(560f, 56f);

        Image bg = card.GetComponent<Image>();
        bg.color = new Color(0.05f, 0.07f, 0.12f, 0.85f);
        bg.raycastTarget = false;

        Outline outline = card.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);

        notificationGroup = card.GetComponent<CanvasGroup>();
        notificationGroup.alpha = 0f;
        notificationGroup.interactable = false;
        notificationGroup.blocksRaycasts = false;

        GameObject textObj = new GameObject("Label",
            typeof(RectTransform), typeof(Text));
        textObj.transform.SetParent(card.transform, false);

        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(notificationPadding.x, notificationPadding.y);
        textRect.offsetMax = new Vector2(-notificationPadding.x, -notificationPadding.y);

        notificationText = textObj.GetComponent<Text>();
        notificationText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        notificationText.alignment = TextAnchor.MiddleCenter;
        notificationText.fontSize = notificationFontSize;
        notificationText.fontStyle = FontStyle.Bold;
        notificationText.color = new Color(1f, 0.94f, 0.66f, 1f);
        notificationText.raycastTarget = false;
        notificationText.text = "";
    }

    private void ShowNotification(string message)
    {
        EnsureNotificationUI();
        if (notificationText == null || notificationGroup == null) return;

        notificationText.text = message;
        notificationGroup.alpha = 1f;
        notificationTimer = Mathf.Max(0.5f, notificationSeconds);
    }

    private void UpdateNotificationFade()
    {
        if (notificationGroup == null) return;
        if (notificationTimer <= 0f && notificationGroup.alpha <= 0f) return;

        // Use unscaled time so the message still ticks down while the
        // game is paused mid-cheat (it shouldn't be, but this is safer).
        float dt = Time.unscaledDeltaTime;

        if (notificationTimer > 0f)
        {
            notificationTimer -= dt;
            if (notificationTimer < 0f) notificationTimer = 0f;
        }

        // Hold full opacity for most of the lifetime, then fade in the
        // last 0.5 s for a soft tail.
        float fadeWindow = 0.5f;
        if (notificationTimer > fadeWindow)
        {
            notificationGroup.alpha = 1f;
        }
        else
        {
            notificationGroup.alpha = Mathf.Clamp01(notificationTimer / fadeWindow);
        }
    }
}
