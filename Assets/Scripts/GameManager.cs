using UnityEngine;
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

    [Header("Scout Stat Sliders (optional - drag UI Sliders here)")]
    [Tooltip("Scout to read stats from. Leave empty to auto-find in the scene.")]
    public ScoutAI scout;

    [Tooltip("Slider that shows the scout's hunger (0 - 100).")]
    public Slider hungerSlider;

    [Tooltip("Slider that shows the scout's water (0 - 100).")]
    public Slider waterSlider;

    [Tooltip("Slider that shows the scout's energy (0 - 100).")]
    public Slider energySlider;

    // ---------------------------------------------------------------
    // UNITY LIFECYCLE
    // ---------------------------------------------------------------

    private void Start()
    {
        cycleTimer     = dayDuration; // start with a full day
        isNight        = false;

        rainCheckTimer = rainCheckInterval;

        if (resultText != null) resultText.text = "";

        // Auto-find the scout if it wasn't assigned in the Inspector.
        if (scout == null)
        {
            scout = FindObjectOfType<ScoutAI>();
        }

        // Make sure every slider uses a 0 - 100 range so values map 1:1 with stats.
        SetupSlider(hungerSlider);
        SetupSlider(waterSlider);
        SetupSlider(energySlider);
    }

    private void SetupSlider(Slider s)
    {
        if (s == null) return;
        s.minValue     = 0f;
        s.maxValue     = 100f;
        s.wholeNumbers = false;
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
            return;
        }

        if (isRaining)
        {
            // Countdown to end of current rain event.
            rainEndTimer -= Time.deltaTime;
            if (rainEndTimer <= 0f)
            {
                isRaining = false;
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
                    Debug.Log("It started raining!");
                }
            }
        }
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
                WinGame("A helicopter rescued the scout!");
            }
        }
    }

    // ---------------------------------------------------------------
    // PUBLIC WIN / LOSE API
    // ---------------------------------------------------------------

    public void WinGame(string reason)
    {
        if (win || lose) return; // already ended

        win = true;
        Debug.Log("WIN: " + reason);

        if (resultText != null) resultText.text = "YOU WIN!\n" + reason;
    }

    public void LoseGame(string reason)
    {
        if (win || lose) return; // already ended

        lose = true;
        Debug.Log("LOSE: " + reason);

        if (resultText != null) resultText.text = "GAME OVER\n" + reason;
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

        if (stateText != null)
        {
            string s = isNight ? "Night" : "Day";
            if (isRaining) s += " | Raining";
            if (survivalTimer >= rescueUnlockTime && !win && !lose)
            {
                s += " | Rescue possible";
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
    }
}
