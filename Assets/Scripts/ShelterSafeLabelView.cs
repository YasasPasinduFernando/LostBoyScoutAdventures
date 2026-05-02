using TMPro;
using UnityEngine;

/// <summary>
/// Small world-space label above a shelter when the scout is standing inside its trigger.
/// Add this to the same GameObject as the Shelter trigger collider (tag <c>Shelter</c>).
/// </summary>
public class ShelterSafeLabelView : MonoBehaviour
{
    [SerializeField] private Vector3 localOffset = new Vector3(0f, 1.15f, 0f);
    [SerializeField] private float fontSize = 1.35f;
    [SerializeField] private int sortingOrder = 95;
    [SerializeField] private string safeMessage = "You're safe here";

    private TextMeshPro label;
    private int playerOverlapCount;

    private void Awake()
    {
        GameObject labelObject = new GameObject("Shelter Safe Label");
        labelObject.transform.SetParent(transform, false);
        labelObject.transform.localPosition = localOffset;

        label = labelObject.AddComponent<TextMeshPro>();
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.sortingOrder = sortingOrder;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = safeMessage;
        label.color = new Color(0.55f, 0.95f, 0.55f, 1f);
        label.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {
        if (label != null)
            label.gameObject.SetActive(playerOverlapCount > 0);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
            playerOverlapCount++;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
            playerOverlapCount = Mathf.Max(0, playerOverlapCount - 1);
    }

    /// <summary>Ensures each Shelter-tagged object gets this view without hand-editing every scene prefab.</summary>
    private static class ShelterSafeLabelInstaller
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            try
            {
                GameObject[] shelters = GameObject.FindGameObjectsWithTag("Shelter");
                for (int i = 0; i < shelters.Length; i++)
                {
                    GameObject go = shelters[i];
                    if (go == null || !go.activeInHierarchy) continue;
                    if (go.GetComponent<ShelterSafeLabelView>() != null) continue;
                    go.AddComponent<ShelterSafeLabelView>();
                }
            }
            catch (UnityException)
            {
                // Tag may be absent in stripped scenes.
            }
        }
    }
}
