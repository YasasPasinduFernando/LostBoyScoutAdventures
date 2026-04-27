using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ScoutPerception - The scout's senses.
///
/// Intelligent-agent trait: PERCEPTION + REAL-WORLD PHYSICS INDICATION.
///
/// The scout does NOT magically know about everything in the scene.
/// Instead, it can only:
///   * SEE objects inside a cone in front of its facing direction
///     (limited range, limited angle).
///   * HEAR objects inside an omni-directional hearing radius
///     (shorter range than vision, but no angle restriction).
///
/// Environment modifies these senses:
///   * NIGHT   reduces vision range
///   * RAIN    reduces both vision and hearing range
///
/// Attach this component to the Scout GameObject. ScoutAI auto-requires it.
/// </summary>
public class ScoutPerception : MonoBehaviour
{
    // ---------------------------------------------------------------
    // VISION
    // ---------------------------------------------------------------

    [Header("Vision (cone in front of scout)")]
    [SerializeField, Tooltip("Base vision range in units during clear daytime.")]
    private float baseVisionRange = 7f;

    [SerializeField, Tooltip("Width of the vision cone in degrees (e.g. 120 = wide view).")]
    [Range(30f, 360f)]
    private float visionAngle = 140f;

    // ---------------------------------------------------------------
    // HEARING
    // ---------------------------------------------------------------

    [Header("Hearing (omni-directional)")]
    [SerializeField, Tooltip("Base hearing range in units. Scout will hear wolves and helicopter inside this.")]
    private float baseHearingRange = 5f;

    [Header("Smell / Short-range resource sense (omni-directional)")]
    [SerializeField, Tooltip("Close-range omni sense for resources (food, water, shelter, exit). Unaffected by night OR rain: cooking smoke, running water, and shelter torches stay noticeable even when visibility is poor. Keeps the scout from starving in night+rain by simply refusing to see nearby food.")]
    private float baseResourceSmellRange = 4f;

    // ---------------------------------------------------------------
    // WEATHER / TIME MODIFIERS
    // ---------------------------------------------------------------

    [Header("Night Modifiers")]
    [SerializeField, Range(0.1f, 1f), Tooltip("Vision range multiplier at night (e.g. 0.45 = 45% of day range).")]
    private float nightVisionMultiplier  = 0.45f;

    [Header("Rain Modifiers")]
    [SerializeField, Range(0.1f, 1f), Tooltip("Vision range multiplier when raining.")]
    private float rainVisionMultiplier   = 0.75f;
    [SerializeField, Range(0.1f, 1f), Tooltip("Hearing range multiplier when raining (rain masks sounds).")]
    private float rainHearingMultiplier  = 0.7f;

    // ---------------------------------------------------------------
    // FACING
    // ---------------------------------------------------------------

    [Header("Facing")]
    [Tooltip("Direction the scout is currently facing. Updated by ScoutAI based on last movement.")]
    public Vector2 facing = Vector2.right;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private GameManager gameManager;

    private void Start()
    {
        gameManager = FindFirstObjectByType<GameManager>();
    }

    // ---------------------------------------------------------------
    // PUBLIC API - effective ranges after environmental modifiers
    // ---------------------------------------------------------------

    public float GetEffectiveVisionRange()
    {
        float r = baseVisionRange;
        if (gameManager != null)
        {
            if (gameManager.isNight)   r *= nightVisionMultiplier;
            if (gameManager.isRaining) r *= rainVisionMultiplier;
        }
        return r;
    }

    public float GetEffectiveHearingRange()
    {
        float r = baseHearingRange;
        if (gameManager != null && gameManager.isRaining)
        {
            r *= rainHearingMultiplier;
        }
        return r;
    }

    /// <summary>
    /// Omni-directional, weather-invariant short-range sense used ONLY
    /// for survival resources (food, water, shelter, exit). Keeps the
    /// scout alive at night + in rain when vision has collapsed.
    /// </summary>
    public float GetEffectiveResourceSmellRange() => baseResourceSmellRange;

    public float VisionAngle => visionAngle;

    // ---------------------------------------------------------------
    // PUBLIC API - can the scout perceive a given point / object?
    // ---------------------------------------------------------------

    public bool CanSee(Vector2 targetPos)
    {
        Vector2 toTarget = targetPos - (Vector2)transform.position;
        float dist = toTarget.magnitude;
        if (dist > GetEffectiveVisionRange()) return false;
        if (dist < 0.01f) return true;

        // Angle check against current facing direction.
        Vector2 f = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        float angleBetween = Vector2.Angle(f, toTarget);
        return angleBetween <= visionAngle * 0.5f;
    }

    public bool CanHear(Vector2 targetPos)
    {
        float dist = Vector2.Distance(transform.position, targetPos);
        return dist <= GetEffectiveHearingRange();
    }

    /// <summary>Short-range, weather-invariant sense for resources only.</summary>
    public bool CanSmellResource(Vector2 targetPos)
    {
        float dist = Vector2.Distance(transform.position, targetPos);
        return dist <= GetEffectiveResourceSmellRange();
    }

    public bool CanSense(Vector2 targetPos)
    {
        return CanSee(targetPos) || CanHear(targetPos);
    }

    /// <summary>
    /// Vision OR short-range smell. Use this when looking for food,
    /// water, shelter or the exit so the agent stays useful in night
    /// and rain, where CanSee alone becomes almost useless.
    /// </summary>
    public bool CanDetectResource(Vector2 targetPos)
    {
        return CanSee(targetPos) || CanSmellResource(targetPos);
    }

    // ---------------------------------------------------------------
    // PUBLIC API - search the scene by tag, respecting perception
    // ---------------------------------------------------------------

    /// <summary>
    /// Returns the nearest object with the given tag that the scout can SEE.
    /// </summary>
    public Transform FindNearestVisibleWithTag(string tag)
    {
        return FindNearestMatching(tag, (p) => CanSee(p));
    }

    /// <summary>
    /// Returns the nearest object with the given tag that the scout can
    /// either SEE or HEAR. Use this for threats like wolves.
    /// </summary>
    public Transform FindNearestSensedWithTag(string tag)
    {
        return FindNearestMatching(tag, (p) => CanSense(p));
    }

    /// <summary>
    /// Returns the nearest resource (food/water/shelter/exit) the scout
    /// can either SEE or SMELL. Use this from the scout's BT resource
    /// branches - it keeps the agent useful at night + rain when the
    /// vision cone alone would miss food at even 3u away.
    /// </summary>
    public Transform FindNearestDetectableResourceWithTag(string tag)
    {
        return FindNearestMatching(tag, (p) => CanDetectResource(p));
    }

    public Transform FindNearestDetectableFood()
    {
        Transform tagged = FindNearestDetectableResourceWithTag("Food");
        Transform pickup = FindNearestDetectablePickup(ItemPickup.PickupType.Food);
        return ChooseNearestTransform(transform.position, tagged, pickup);
    }

    public Transform FindNearestDetectableWater()
    {
        Transform tagged = FindNearestDetectableResourceWithTag("Water");
        Transform pickup = FindNearestDetectablePickup(ItemPickup.PickupType.Water);
        return ChooseNearestTransform(transform.position, tagged, pickup);
    }

    private Transform FindNearestMatching(string tag, System.Func<Vector2, bool> filter)
    {
        GameObject[] objects = FindByTagSafe(tag);
        if (objects == null || objects.Length == 0) return null;

        Transform best = null;
        float bestD = float.MaxValue;
        Vector2 myPos = transform.position;

        for (int i = 0; i < objects.Length; i++)
        {
            Vector2 p = objects[i].transform.position;
            if (!filter(p)) continue;
            float d = Vector2.Distance(myPos, p);
            if (d < bestD) { bestD = d; best = objects[i].transform; }
        }

        return best;
    }

    /// <summary>
    /// Returns ALL visible objects with the given tag. Useful for memory
    /// recording - whenever the scout sees a resource, it remembers it.
    /// </summary>
    public List<Transform> GetAllVisibleWithTag(string tag)
    {
        List<Transform> result = new List<Transform>();
        GameObject[] objects = FindByTagSafe(tag);
        if (objects == null) return result;

        for (int i = 0; i < objects.Length; i++)
        {
            Vector2 p = objects[i].transform.position;
            if (CanSee(p)) result.Add(objects[i].transform);
        }
        return result;
    }

    /// <summary>
    /// Returns ALL objects with the given tag that are detectable (vision
    /// OR smell). Use this for resource memory so the scout remembers
    /// the food he stumbled past in the dark, not only the food he saw
    /// in broad daylight.
    /// </summary>
    public List<Transform> GetAllDetectableResourcesWithTag(string tag)
    {
        List<Transform> result = new List<Transform>();
        GameObject[] objects = FindByTagSafe(tag);
        if (objects == null) return result;

        for (int i = 0; i < objects.Length; i++)
        {
            Vector2 p = objects[i].transform.position;
            if (CanDetectResource(p)) result.Add(objects[i].transform);
        }
        return result;
    }

    public List<Transform> GetAllDetectableFoodSources()
    {
        List<Transform> result = GetAllDetectableResourcesWithTag("Food");
        MergeUnique(result, GetAllDetectablePickups(ItemPickup.PickupType.Food));
        return result;
    }

    public List<Transform> GetAllDetectableWaterSources()
    {
        List<Transform> result = GetAllDetectableResourcesWithTag("Water");
        MergeUnique(result, GetAllDetectablePickups(ItemPickup.PickupType.Water));
        return result;
    }

    public List<Transform> GetAllVisibleFoodSources()
    {
        List<Transform> result = GetAllVisibleWithTag("Food");
        MergeUnique(result, GetAllVisiblePickups(ItemPickup.PickupType.Food));
        return result;
    }

    public List<Transform> GetAllVisibleWaterSources()
    {
        List<Transform> result = GetAllVisibleWithTag("Water");
        MergeUnique(result, GetAllVisiblePickups(ItemPickup.PickupType.Water));
        return result;
    }

    private Transform FindNearestDetectablePickup(ItemPickup.PickupType type)
    {
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        Transform best = null;
        float bestD = float.MaxValue;
        Vector2 myPos = transform.position;

        for (int i = 0; i < pickups.Length; i++)
        {
            ItemPickup p = pickups[i];
            if (p == null || p.pickupType != type) continue;
            Transform t = p.transform;
            if (!CanDetectResource(t.position)) continue;
            float d = Vector2.Distance(myPos, t.position);
            if (d < bestD) { bestD = d; best = t; }
        }

        return best;
    }

    private List<Transform> GetAllDetectablePickups(ItemPickup.PickupType type)
    {
        List<Transform> result = new List<Transform>();
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        for (int i = 0; i < pickups.Length; i++)
        {
            ItemPickup p = pickups[i];
            if (p == null || p.pickupType != type) continue;
            if (CanDetectResource(p.transform.position)) result.Add(p.transform);
        }
        return result;
    }

    private List<Transform> GetAllVisiblePickups(ItemPickup.PickupType type)
    {
        List<Transform> result = new List<Transform>();
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        for (int i = 0; i < pickups.Length; i++)
        {
            ItemPickup p = pickups[i];
            if (p == null || p.pickupType != type) continue;
            if (CanSee(p.transform.position)) result.Add(p.transform);
        }
        return result;
    }

    private static void MergeUnique(List<Transform> dst, List<Transform> src)
    {
        for (int i = 0; i < src.Count; i++)
        {
            if (!dst.Contains(src[i])) dst.Add(src[i]);
        }
    }

    private static Transform ChooseNearestTransform(Vector2 origin, Transform a, Transform b)
    {
        if (a == null) return b;
        if (b == null) return a;
        float da = Vector2.Distance(origin, a.position);
        float db = Vector2.Distance(origin, b.position);
        return da <= db ? a : b;
    }

    private static GameObject[] FindByTagSafe(string tag)
    {
        try
        {
            return GameObject.FindGameObjectsWithTag(tag);
        }
        catch (UnityException)
        {
            return System.Array.Empty<GameObject>();
        }
    }

    // ---------------------------------------------------------------
    // GIZMOS - draw the cone and hearing circle
    // ---------------------------------------------------------------

    private void OnDrawGizmos()
    {
        // Use Play-time values if running, design-time values otherwise.
        float visR = Application.isPlaying ? GetEffectiveVisionRange()  : baseVisionRange;
        float hearR = Application.isPlaying ? GetEffectiveHearingRange() : baseHearingRange;

        Vector3 origin = transform.position;
        Vector2 f = facing.sqrMagnitude > 0.0001f ? facing.normalized : Vector2.right;
        float half = visionAngle * 0.5f;

        // Vision cone - yellow wire arc
        Gizmos.color = new Color(1f, 1f, 0f, 0.35f);
        int segments = 30;
        Vector3 prev = origin + (Vector3)Rotate(f, -half) * visR;
        Gizmos.DrawLine(origin, prev);
        for (int i = 1; i <= segments; i++)
        {
            float t = -half + (visionAngle * (i / (float)segments));
            Vector3 p = origin + (Vector3)Rotate(f, t) * visR;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }
        Gizmos.DrawLine(origin, prev);

        // Hearing ring - cyan
        Gizmos.color = new Color(0f, 1f, 1f, 0.25f);
        Gizmos.DrawWireSphere(origin, hearR);

        // Resource-smell ring - soft green, short range, weatherproof.
        Gizmos.color = new Color(0.5f, 1f, 0.5f, 0.3f);
        Gizmos.DrawWireSphere(origin, baseResourceSmellRange);
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float rad = degrees * Mathf.Deg2Rad;
        float c = Mathf.Cos(rad);
        float s = Mathf.Sin(rad);
        return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
    }
}
