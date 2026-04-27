using TMPro;
using UnityEngine;

/// <summary>
/// ScoutDebugPanel - On-screen AI reasoning panel.
///
/// Intelligent-agent trait: EXPLAINABILITY.
///
/// Shows the examiner a live view of what the scout is "thinking":
///   * Current FSM state
///   * Current target
///   * Reason for the current decision
///   * Survival stats
///   * Danger / Rain / Night flags
///   * Memory counters (danger zones, known resources)
///
/// Attach to a UI GameObject that has a TextMeshProUGUI child, and drag
/// the TMP text + ScoutAI into the Inspector fields.
/// </summary>
public class ScoutDebugPanel : MonoBehaviour
{
    [Header("References")]
    [SerializeField, Tooltip("Scout to report on. Leave empty to auto-find.")]
    private ScoutAI scout;

    [SerializeField, Tooltip("TextMeshPro text field that will display the reasoning.")]
    private TextMeshProUGUI reasoningText;

    [Header("Options")]
    [SerializeField, Tooltip("How often (seconds) to refresh the text. Lower = more CPU, higher = laggy display.")]
    private float refreshInterval = 0.2f;

    [SerializeField, Tooltip("Prefix title.")]
    private string panelTitle = "AI REASONING PANEL";

    // ---------------------------------------------------------------

    private float  timer;
    private GameManager     gameManager;
    private ScoutMemory     memory;
    private ScoutPerception perception;

    private void Start()
    {
        if (scout == null) scout = FindFirstObjectByType<ScoutAI>();
        if (scout != null)
        {
            memory      = scout.GetComponent<ScoutMemory>();
            perception  = scout.GetComponent<ScoutPerception>();
        }
        gameManager = FindFirstObjectByType<GameManager>();
    }

    private void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = refreshInterval;

        if (reasoningText == null) return;
        if (scout == null) { reasoningText.text = "(no scout found)"; return; }

        reasoningText.text = BuildText();
    }

    private string BuildText()
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();

        sb.AppendLine("<b>" + panelTitle + "</b>");
        sb.AppendLine("<color=#cccccc>-------------------------</color>");

        // Current state
        sb.AppendLine("<b>State:</b> <color=#ffd86b>" + scout.currentState + "</color>");

        // Active Behaviour-Tree path (e.g. Root/Danger/FleeSticky). Makes the
        // tree visible to the examiner without needing a separate tool.
        if (!string.IsNullOrEmpty(scout.ActiveBTPath))
        {
            sb.AppendLine("<b>Active Node:</b> <color=#9cdcfe>" + scout.ActiveBTPath + "</color>");
        }

        // Target
        if (scout.CurrentTargetName != null)
        {
            sb.AppendLine("<b>Target:</b> " + scout.CurrentTargetName);
        }

        sb.AppendLine("<color=#cccccc>-------------------------</color>");

        // Stats
        sb.AppendLine("<b>Hunger:</b> " + Bar(scout.hunger));
        sb.AppendLine("<b>Water :</b> " + Bar(scout.water));
        sb.AppendLine("<b>Energy:</b> " + Bar(scout.energy));

        sb.AppendLine("<color=#cccccc>-------------------------</color>");

        // Environment
        string envNight = (gameManager != null && gameManager.isNight)    ? "Yes" : "No";
        string envRain  = (gameManager != null && gameManager.isRaining)  ? "Yes" : "No";
        sb.AppendLine("<b>Night:</b> " + envNight);
        sb.AppendLine("<b>Rain :</b> " + envRain);

        // Perception
        int visibleFood = 0;
        int visibleWater = 0;
        if (perception != null)
        {
            visibleFood = perception.GetAllVisibleFoodSources().Count;
            visibleWater = perception.GetAllVisibleWaterSources().Count;
            sb.AppendLine("<b>Vision Range:</b> "  + perception.GetEffectiveVisionRange().ToString("F1"));
            sb.AppendLine("<b>Hearing Range:</b> " + perception.GetEffectiveHearingRange().ToString("F1"));
            sb.AppendLine("<b>Visible Food count:</b> " + visibleFood);
            sb.AppendLine("<b>Visible Water count:</b> " + visibleWater);
        }

        // Danger flag
        sb.AppendLine("<b>Danger Detected:</b> " + (scout.DangerDetected ? "<color=#ff6666>YES</color>" : "No"));

        sb.AppendLine("<color=#cccccc>-------------------------</color>");

        // Exit status - lets the examiner see at a glance whether the
        // scout knows about an exit, can see it, how far it is, and why
        // the BT has/hasn't selected it this frame.
        string exitHeader;
        if (!scout.ExitKnown)                exitHeader = "<color=#888888>unknown</color>";
        else if (scout.ExitVisible)          exitHeader = "<color=#ffd86b>VISIBLE</color> (" + scout.ExitDistance.ToString("F1") + "u)";
        else                                  exitHeader = "<color=#bbbbbb>remembered</color> (" + scout.ExitDistance.ToString("F1") + "u)";
        sb.AppendLine("<b>Exit:</b> " + exitHeader);
        if (!string.IsNullOrEmpty(scout.ExitDecision))
        {
            string decColor = scout.ExitDecision.StartsWith("LIFELINE") ? "#ff9c4f"
                            : scout.ExitDecision.StartsWith("Stats safe") ? "#7cff7c"
                            : "#cccccc";
            sb.AppendLine("<b>Exit Decision:</b> <color=" + decColor + ">" + scout.ExitDecision + "</color>");
        }

        sb.AppendLine("<color=#cccccc>-------------------------</color>");

        // Memory
        int knownFood = 0;
        int knownWater = 0;
        if (memory != null)
        {
            knownFood = memory.FoodCount;
            knownWater = memory.WaterCount;
            sb.AppendLine("<b>Known Danger Zones:</b> " + memory.DangerCount);
            sb.AppendLine("<b>Known Food count:</b> "   + knownFood);
            sb.AppendLine("<b>Known Water count:</b> "  + knownWater);
            sb.AppendLine("<b>Known Shelter:</b> "      + memory.ShelterCount);
            sb.AppendLine("<b>Known Exit:</b> "         + memory.ExitCount);
        }

        sb.AppendLine("<b>Current reason:</b> " + BuildKnowledgeReason(knownFood, knownWater, visibleFood, visibleWater));

        return sb.ToString();
    }

    private string BuildKnowledgeReason(int knownFood, int knownWater, int visibleFood, int visibleWater)
    {
        if (visibleFood > 0) return "<color=#ffd86b>Food detected in vision cone</color>";
        if (visibleWater > 0) return "<color=#7ccfff>Water detected in vision cone</color>";

        string reason = string.IsNullOrEmpty(scout.CurrentReason) ? string.Empty : scout.CurrentReason;
        string lower = reason.ToLowerInvariant();

        if (lower.Contains("remembered food")) return "Using remembered food";
        if (lower.Contains("remembered water")) return "Using remembered water";
        if (lower.Contains("food") && knownFood <= 0) return "No known food - exploring";
        if (lower.Contains("water") && knownWater <= 0) return "No known water - exploring";

        return string.IsNullOrEmpty(reason) ? "-" : reason;
    }

    /// <summary>
    /// A quick 10-character bar like "[######    ] 67" for a stat value.
    /// </summary>
    private static string Bar(float value)
    {
        int filled = Mathf.Clamp(Mathf.RoundToInt(value / 10f), 0, 10);
        string bar = new string('#', filled).PadRight(10, ' ');
        string color = value > 50f ? "#7cff7c" : (value > 25f ? "#ffd86b" : "#ff6666");
        return "<color=" + color + ">[" + bar + "]</color> " + Mathf.RoundToInt(value);
    }
}
