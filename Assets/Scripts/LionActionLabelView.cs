using TMPro;
using UnityEngine;

/// <summary>
/// Presentation-only action label above the lion.
/// </summary>
[RequireComponent(typeof(LionAI))]
public class LionActionLabelView : MonoBehaviour
{
    [SerializeField] private Vector3 worldOffset = new Vector3(0f, 1.35f, 0f);
    [SerializeField] private float fontSize = 2.0f;
    [SerializeField] private int sortingOrder = 145;

    private LionAI lion;
    private TextMeshPro label;

    private void Awake()
    {
        lion = GetComponent<LionAI>();

        GameObject labelObject = new GameObject("Lion Action Label");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localPosition = worldOffset;

        label = labelObject.AddComponent<TextMeshPro>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.sortingOrder = sortingOrder;
        label.enableWordWrapping = false;
        label.outlineWidth = 0.2f;
        label.outlineColor = new Color(0f, 0f, 0f, 0.9f);
        label.text = "Stalking";
    }

    private void LateUpdate()
    {
        if (lion == null || label == null) return;

        label.transform.localPosition = worldOffset;
        label.text = BuildActionText();
        label.color = BuildActionColor();
    }

    private string BuildActionText()
    {
        switch (lion.currentState)
        {
            case LionAI.State.Chase:
                return "Hunting scout";
            case LionAI.State.Investigate:
                return "Stalking";
            default:
                return "Roaming";
        }
    }

    private Color BuildActionColor()
    {
        switch (lion.currentState)
        {
            case LionAI.State.Chase:
                return new Color(1f, 0.16f, 0.06f, 1f);
            case LionAI.State.Investigate:
                return new Color(1f, 0.58f, 0.18f, 1f);
            default:
                return new Color(1f, 0.9f, 0.32f, 1f);
        }
    }
}
