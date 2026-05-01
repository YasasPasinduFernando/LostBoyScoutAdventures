using TMPro;
using UnityEngine;

/// <summary>
/// Presentation-only action label above the wolf.
/// Mirrors the scout label style so both agents read consistently.
/// </summary>
[RequireComponent(typeof(WolfAI))]
public class WolfActionLabelView : MonoBehaviour
{
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.35f, 0f);
    [SerializeField] private float fontSize = 2.0f;
    [SerializeField] private int sortingOrder = 140;

    private WolfAI wolf;
    private TextMeshPro label;
    private GameManager gameManager;

    private void Awake()
    {
        wolf = GetComponent<WolfAI>();

        gameManager = FindFirstObjectByType<GameManager>();

        GameObject labelObject = new GameObject("Wolf Action Label");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localPosition = worldOffset;

        label = labelObject.AddComponent<TextMeshPro>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.sortingOrder = sortingOrder;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color(0f, 0f, 0f, 0.9f);
        label.text = "Patrolling";
    }

    private void LateUpdate()
    {
        if (wolf == null || label == null) return;

        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (gameManager != null && (gameManager.win || gameManager.lose))
        {
            label.text = string.Empty;
            return;
        }

        label.transform.localPosition = worldOffset;

        string actionText = BuildActionText();
        Color actionColor = BuildActionColor();

        label.text = actionText;
        label.color = actionColor;
    }

    private string BuildActionText()
    {
        if (wolf.IsAvoidingShelter)
        {
            return "Avoiding shelter";
        }

        switch (wolf.currentState)
        {
            case WolfAI.State.Chase:
                return "Chasing scout";
            case WolfAI.State.Investigate:
                return "Investigating";
            default:
                return "Patrolling";
        }
    }

    private Color BuildActionColor()
    {
        if (wolf.IsAvoidingShelter)
        {
            return new Color(0.72f, 0.95f, 1f, 1f);
        }

        switch (wolf.currentState)
        {
            case WolfAI.State.Chase:
                return new Color(1f, 0.22f, 0.18f, 1f);
            case WolfAI.State.Investigate:
                return new Color(0.45f, 0.88f, 1f, 1f);
            default:
                return new Color(1f, 0.78f, 0.28f, 1f);
        }
    }
}
