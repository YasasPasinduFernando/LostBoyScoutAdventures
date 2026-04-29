using UnityEngine;

/// <summary>
/// Presentation-only controller that desaturates the main map at night.
/// </summary>
public class NightMapVisualController : MonoBehaviour
{
    [SerializeField] private GameManager gameManager;
    [SerializeField] private SpriteRenderer mapRenderer;
    [SerializeField, Range(0f, 1f)] private float nightSaturation = 0f;
    [SerializeField, Range(0.5f, 1.2f)] private float nightBrightness = 0.78f;
    [SerializeField, Range(0.8f, 1.2f)] private float dayBrightness = 1f;

    private Material runtimeMaterial;
    private static readonly int SaturationId = Shader.PropertyToID("_Saturation");
    private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");

    private void Start()
    {
        if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
        if (mapRenderer == null) mapRenderer = FindMapRenderer();
        if (mapRenderer == null) return;

        Shader shader = Shader.Find("Custom/GrayscaleSprite");
        if (shader == null) return;

        runtimeMaterial = new Material(shader);
        if (mapRenderer.sprite != null)
        {
            runtimeMaterial.mainTexture = mapRenderer.sprite.texture;
        }
        mapRenderer.material = runtimeMaterial;
        ApplyVisual();
    }

    private void Update()
    {
        ApplyVisual();
    }

    private void ApplyVisual()
    {
        if (runtimeMaterial == null || gameManager == null) return;

        bool isNight = gameManager.isNight;
        runtimeMaterial.SetFloat(SaturationId, isNight ? nightSaturation : 1f);
        runtimeMaterial.SetFloat(BrightnessId, isNight ? nightBrightness : dayBrightness);
    }

    private SpriteRenderer FindMapRenderer()
    {
        GameObject map = GameObject.Find("JungleMap");
        if (map != null)
        {
            SpriteRenderer sr = map.GetComponent<SpriteRenderer>();
            if (sr != null) return sr;
        }

        SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        SpriteRenderer best = null;
        float bestArea = 0f;
        for (int i = 0; i < all.Length; i++)
        {
            SpriteRenderer sr = all[i];
            if (sr == null || sr.sprite == null) continue;
            float area = sr.bounds.size.x * sr.bounds.size.y;
            if (area > bestArea)
            {
                bestArea = area;
                best = sr;
            }
        }
        return best;
    }
}
