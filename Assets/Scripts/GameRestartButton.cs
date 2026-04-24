using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// GameRestartButton - Minimal helper to wire a UI Button to GameManager.RestartGame().
///
/// Usage in the Unity Editor:
///   1. Create a UI Button (right-click Canvas > UI > Button - TextMeshPro).
///   2. Attach this script to the Button GameObject.
///   3. Leave fields blank to auto-find Button and GameManager, or drag them.
///
/// This component removes the need to manually wire the OnClick event in
/// the Inspector - it does it at runtime.
/// </summary>
[RequireComponent(typeof(Button))]
public class GameRestartButton : MonoBehaviour
{
    [SerializeField, Tooltip("Leave empty to auto-find in the scene.")]
    private GameManager gameManager;

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();

        Button btn = GetComponent<Button>();
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(() =>
        {
            if (gameManager != null) gameManager.RestartGame();
            else Debug.LogWarning("GameRestartButton: no GameManager found.");
        });
    }
}
