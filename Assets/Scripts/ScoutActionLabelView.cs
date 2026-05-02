using TMPro;
using UnityEngine;

/// <summary>
/// Presentation-only action label above the scout's head.
/// Shows what the AI is currently doing without changing behaviour.
/// </summary>
[RequireComponent(typeof(ScoutAI))]
public class ScoutActionLabelView : MonoBehaviour
{
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 0.95f, 0f);
    [SerializeField] private float fontSize = 2.0f;
    [SerializeField] private int sortingOrder = 100;

    private ScoutAI scout;
    private TextMeshPro label;
    private GameManager gameManager;

    private void Awake()
    {
        scout = GetComponent<ScoutAI>();
        gameManager = FindFirstObjectByType<GameManager>();

        GameObject labelObject = new GameObject("Scout Action Label");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localPosition = worldOffset;

        label = labelObject.AddComponent<TextMeshPro>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.sortingOrder = sortingOrder;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = "Exploring";
    }

    private void LateUpdate()
    {
        if (scout == null || label == null) return;

        label.transform.localPosition = worldOffset;
        label.text = BuildActionText();
        label.color = BuildActionColor();
    }

    private string BuildActionText()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();

        if (scout.currentState == ScoutAI.State.Win || (gameManager != null && gameManager.win))
        {
            return "Escaped!!!";
        }

        if (scout.currentState == ScoutAI.State.Lose || (gameManager != null && gameManager.lose))
        {
            return "Defeated";
        }

        if (scout.DangerDetected || scout.currentState == ScoutAI.State.EscapeDanger)
        {
            string r = scout.CurrentReason ?? string.Empty;
            if (r.IndexOf("predators", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Fleeing predators";
            if (r.IndexOf("lion", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Fleeing lion";
            return "Fleeing predator";
        }

        if (scout.currentState == ScoutAI.State.HelicopterRescue)
        {
            string r = scout.CurrentReason ?? string.Empty;
            if (r.IndexOf("holding", System.StringComparison.OrdinalIgnoreCase) >= 0
                || r.IndexOf("safe window", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Waiting for rescue";
            if (r.IndexOf("possible", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return "Helicopter standby";
            return "Helicopter pickup";
        }

        if (scout.IsScoutInsideShelter)
            return "You're safe in the shelter";

        if (scout.currentState == ScoutAI.State.RecoverEnergy)
        {
            return "Recovering energy";
        }

        string reason = scout.CurrentReason == null ? string.Empty : scout.CurrentReason.ToLowerInvariant();
        if (reason.Contains("remembered food")) return "Using food memory";
        if (reason.Contains("remembered water")) return "Using water memory";
        if (scout.currentState == ScoutAI.State.SearchFood || reason.Contains("food")) return "Searching food";
        if (scout.currentState == ScoutAI.State.SearchWater || reason.Contains("water")) return "Searching water";
        if (scout.currentState == ScoutAI.State.GoToShelter || reason.Contains("shelter")) return "Going shelter";
        if (reason.Contains("rest")) return "Resting";
        if (reason.Contains("exit")) return "Going exit";

        return "Exploring";
    }

    private Color BuildActionColor()
    {
        if (scout.currentState == ScoutAI.State.Win || (gameManager != null && gameManager.win))
        {
            return new Color(0.35f, 1f, 0.45f, 1f);
        }

        if (scout.currentState == ScoutAI.State.Lose || (gameManager != null && gameManager.lose))
        {
            return new Color(1f, 0.35f, 0.35f, 1f);
        }

        if (scout.DangerDetected || scout.currentState == ScoutAI.State.EscapeDanger)
        {
            return new Color(1f, 0.2f, 0.12f, 1f);
        }

        if (scout.currentState == ScoutAI.State.HelicopterRescue)
        {
            return new Color(0.55f, 0.92f, 1f, 1f);
        }

        if (scout.IsScoutInsideShelter)
            return new Color(0.45f, 0.95f, 0.55f, 1f);

        if (scout.currentState == ScoutAI.State.RecoverEnergy)
        {
            return new Color(1f, 0.86f, 0.28f, 1f);
        }

        string text = label.text;
        if (text.Contains("Escaped")) return new Color(0.35f, 1f, 0.45f, 1f);
        if (text.Contains("food")) return new Color(0.35f, 1f, 0.35f, 1f);
        if (text.Contains("water")) return new Color(0.35f, 0.85f, 1f, 1f);
        if (text.Contains("shelter") || text.Contains("Resting")) return new Color(1f, 0.86f, 0.28f, 1f);
        if (text.Contains("exit")) return new Color(1f, 0.55f, 0.2f, 1f);

        return Color.white;
    }
}
