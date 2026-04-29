using UnityEngine;

/// <summary>
/// CameraFollow - Smooth bounded camera follow for a 2D top-down game.
///
/// Attach this to the Main Camera and drag the Scout into the Target slot.
/// The camera will smoothly chase the target while:
///   * preserving a fixed Z offset (so 2D sorting stays correct)
///   * staying inside the configured world rectangle (no black borders)
///   * moving in LateUpdate() so it samples the target's FINAL position
///     of the frame after all AI / movement scripts have run.
///
/// This script is view-only. It reads the target's transform and writes
/// its own transform - it does not touch any gameplay scripts.
/// </summary>
public class CameraFollow : MonoBehaviour
{
    // ---------------------------------------------------------------
    // TARGET
    // ---------------------------------------------------------------

    [Header("Target")]
    [Tooltip("The object the camera will follow (usually the Scout). Leave empty to auto-find by tag 'Player'.")]
    [SerializeField] private Transform target;

    // ---------------------------------------------------------------
    // MOVEMENT
    // ---------------------------------------------------------------

    [Header("Movement")]
    [Tooltip("Higher = camera catches up faster. 5 is a good default.")]
    [SerializeField] private float   smoothSpeed = 5f;

    [Tooltip("Offset from the target. Z MUST stay at -10 for a 2D camera.")]
    [SerializeField] private Vector3 offset = new Vector3(0f, 0f, -10f);

    // ---------------------------------------------------------------
    // BOUNDS
    // ---------------------------------------------------------------

    [Header("World Bounds")]
    [Tooltip("If true, the camera center is clamped so it cannot show space outside [minX..maxX, minY..maxY].")]
    [SerializeField] private bool useBounds = true;

    [SerializeField, Tooltip("If true, bounds are auto-read from a map SpriteRenderer at runtime so camera/scout/wolf all share the same world rectangle.")]
    private bool autoBoundsFromMap = true;
    [SerializeField, Tooltip("Optional explicit map SpriteRenderer. If empty, the largest SpriteRenderer in scene is used.")]
    private SpriteRenderer mapRenderer;

    [SerializeField] private float minX = -20f;
    [SerializeField] private float maxX =  20f;
    [SerializeField] private float minY = -12f;
    [SerializeField] private float maxY =  12f;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private Camera  cam;
    private Vector3 velocity; // used by SmoothDamp

    // ---------------------------------------------------------------
    // LIFECYCLE
    // ---------------------------------------------------------------

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
    }

    private void Start()
    {
        TryAutoAssignBoundsFromMap();

        // Auto-find the scout if the target slot was left empty.
        if (target == null)
        {
            GameObject found = GameObject.FindGameObjectWithTag("Player");
            if (found != null) target = found.transform;
        }

        // Snap to the target instantly on the first frame so the camera
        // doesn't ease in from wherever it was placed in the scene.
        if (target != null)
        {
            transform.position = ClampIfNeeded(target.position + offset);
        }
    }

    /// <summary>
    /// LateUpdate runs AFTER every other script's Update, so the target
    /// has already finished moving for this frame. This avoids the classic
    /// "camera lags by one frame" jitter you get when following in Update.
    /// </summary>
    private void LateUpdate()
    {
        if (target == null) return; // safety: do nothing without a target

        Vector3 desired = target.position + offset;
        desired = ClampIfNeeded(desired);

        // SmoothDamp gives a critically-damped spring feel - no overshoot,
        // no snap. smoothSpeed is inverted into a smoothTime (seconds).
        float smoothTime = 1f / Mathf.Max(smoothSpeed, 0.0001f);
        Vector3 smoothed = Vector3.SmoothDamp(transform.position, desired, ref velocity, smoothTime);

        // Keep Z locked so sprite sorting never changes.
        smoothed.z = offset.z;

        transform.position = smoothed;
    }

    // ---------------------------------------------------------------
    // BOUNDS MATH
    // ---------------------------------------------------------------

    private void TryAutoAssignBoundsFromMap()
    {
        if (!autoBoundsFromMap) return;

        SpriteRenderer chosen = mapRenderer;
        if (chosen == null)
        {
            SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            float bestArea = -1f;
            for (int i = 0; i < all.Length; i++)
            {
                SpriteRenderer sr = all[i];
                if (sr == null || sr.sprite == null) continue;
                if (sr.GetComponentInParent<Canvas>() != null) continue; // ignore UI sprites
                if (!LooksLikeWorldMap(sr)) continue;                    // ignore random props

                Bounds b = sr.bounds;
                float area = b.size.x * b.size.y;
                if (area > bestArea)
                {
                    bestArea = area;
                    chosen = sr;
                }
            }
        }

        if (chosen == null) return;

        Bounds mapBounds = chosen.bounds;
        minX = mapBounds.min.x;
        maxX = mapBounds.max.x;
        minY = mapBounds.min.y;
        maxY = mapBounds.max.y;
    }

    private static bool LooksLikeWorldMap(SpriteRenderer sr)
    {
        // Allow explicit tag first.
        if (HasMapBoundsTag(sr)) return true;

        string n = sr.gameObject.name.ToLowerInvariant();
        bool nameLooksLikeMap =
            n.Contains("map") ||
            n.Contains("jungle") ||
            n.Contains("background") ||
            n.Contains("terrain") ||
            n.Contains("ground") ||
            n.Contains("floor");
        if (!nameLooksLikeMap) return false;

        // Must be reasonably large to be a world rectangle.
        Bounds b = sr.bounds;
        return b.size.x >= 10f && b.size.y >= 10f;
    }

    private static bool HasMapBoundsTag(SpriteRenderer sr)
    {
        if (sr == null || sr.gameObject == null) return false;
        string n = sr.gameObject.name.ToLowerInvariant();
        return n.Contains("mapbounds") || n.Contains("map_bounds") || n.Contains("worldbounds");
    }

    /// <summary>
    /// Clamps the camera centre so that the visible rectangle (determined
    /// by orthographicSize + aspect ratio) never leaves the world bounds.
    /// If useBounds is disabled, the position is returned unchanged.
    /// </summary>
    private Vector3 ClampIfNeeded(Vector3 pos)
    {
        if (!useBounds || cam == null) return pos;

        // Half the VISIBLE height and width in world units.
        float halfH = cam.orthographicSize;
        float halfW = halfH * cam.aspect;

        // If the map is smaller than the camera view on an axis, lock the
        // camera to the map centre on that axis so we don't fight the clamp.
        float worldW = maxX - minX;
        float worldH = maxY - minY;

        if (worldW <= halfW * 2f) pos.x = (minX + maxX) * 0.5f;
        else                      pos.x = Mathf.Clamp(pos.x, minX + halfW, maxX - halfW);

        if (worldH <= halfH * 2f) pos.y = (minY + maxY) * 0.5f;
        else                      pos.y = Mathf.Clamp(pos.y, minY + halfH, maxY - halfH);

        return pos;
    }

    // ---------------------------------------------------------------
    // GIZMOS - visualise world bounds in the Scene view
    // ---------------------------------------------------------------

    private void OnDrawGizmosSelected()
    {
        if (!useBounds) return;

        Gizmos.color = new Color(0f, 1f, 1f, 0.8f);
        Vector3 topLeft     = new Vector3(minX, maxY, 0f);
        Vector3 topRight    = new Vector3(maxX, maxY, 0f);
        Vector3 bottomRight = new Vector3(maxX, minY, 0f);
        Vector3 bottomLeft  = new Vector3(minX, minY, 0f);
        Gizmos.DrawLine(topLeft,     topRight);
        Gizmos.DrawLine(topRight,    bottomRight);
        Gizmos.DrawLine(bottomRight, bottomLeft);
        Gizmos.DrawLine(bottomLeft,  topLeft);
    }
}
