using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ScoutMemory - The scout's long-term memory / learning system.
///
/// Intelligent-agent trait: LEARNING.
/// The scout remembers:
///   * Danger zones  - where it has been threatened by a wolf
///   * Food spots    - where it has found food
///   * Water spots   - where it has found water
///   * Shelters      - where it has found shelter
///   * Exits         - where it has seen the forest exit
///
/// These memories:
///   * Influence future path selection (flee targets avoid known danger).
///   * Let the scout return to a known shelter/water even when it is not
///     currently within perception range.
///   * Fade over time (old memories are forgotten).
///
/// Attach this component to the Scout GameObject. ScoutAI will auto-require it.
/// </summary>
public class ScoutMemory : MonoBehaviour
{
    // ---------------------------------------------------------------
    // DATA
    // ---------------------------------------------------------------

    [System.Serializable]
    public class MemoryPoint
    {
        public Vector2 position;
        public float   timestamp;
        public MemoryPoint(Vector2 p, float t) { position = p; timestamp = t; }
    }

    // ---------------------------------------------------------------
    // TUNING (exposed for Inspector)
    // ---------------------------------------------------------------

    [Header("Forgetting")]
    [SerializeField, Tooltip("Seconds before a danger zone is forgotten.")]
    private float dangerForgetTime   = 45f;
    [SerializeField, Tooltip("Seconds before a known resource is forgotten.")]
    private float resourceForgetTime = 120f;

    [Header("Merging")]
    [SerializeField, Tooltip("Memories within this radius are merged into one point.")]
    private float mergeRadius = 1.5f;

    [Header("Avoidance")]
    [SerializeField, Tooltip("When picking flee targets, stay this far from a remembered danger zone.")]
    private float dangerAvoidanceRadius = 3f;

    public float DangerAvoidanceRadius => dangerAvoidanceRadius;

    // ---------------------------------------------------------------
    // MEMORY LISTS (visible in Inspector for debugging)
    // ---------------------------------------------------------------

    [Header("Memory (runtime, read-only)")]
    public List<MemoryPoint> dangerZones   = new List<MemoryPoint>();
    public List<MemoryPoint> knownFood     = new List<MemoryPoint>();
    public List<MemoryPoint> knownWater    = new List<MemoryPoint>();
    public List<MemoryPoint> knownShelters = new List<MemoryPoint>();
    public List<MemoryPoint> knownExits    = new List<MemoryPoint>();

    // Convenience counters (used by ScoutDebugPanel).
    public int DangerCount  => dangerZones.Count;
    public int FoodCount    => knownFood.Count;
    public int WaterCount   => knownWater.Count;
    public int ShelterCount => knownShelters.Count;
    public int ExitCount    => knownExits.Count;

    // ---------------------------------------------------------------
    // UNITY LOOP
    // ---------------------------------------------------------------

    private void Update()
    {
        // Forget old memories. Danger fades faster than resources because
        // the wolf moves around, but a shelter is unlikely to move.
        DecayList(dangerZones,    dangerForgetTime);
        DecayList(knownFood,      resourceForgetTime);
        DecayList(knownWater,     resourceForgetTime);
        DecayList(knownShelters,  resourceForgetTime);
        DecayList(knownExits,     resourceForgetTime);
    }

    private void DecayList(List<MemoryPoint> list, float forgetTime)
    {
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (Time.time - list[i].timestamp > forgetTime)
            {
                list.RemoveAt(i);
            }
        }
    }

    // ---------------------------------------------------------------
    // RECORD (public API - ScoutAI calls these when something happens)
    // ---------------------------------------------------------------

    public void RecordDanger(Vector2 pos)      { AddOrMerge(dangerZones,   pos); }
    public void RememberFood(Vector2 pos)      { AddOrMerge(knownFood,     pos); }
    public void RememberWater(Vector2 pos)     { AddOrMerge(knownWater,    pos); }
    public void RememberShelter(Vector2 pos)   { AddOrMerge(knownShelters, pos); }
    public void RememberExit(Vector2 pos)      { AddOrMerge(knownExits,    pos); }

    private void AddOrMerge(List<MemoryPoint> list, Vector2 pos)
    {
        // If a nearby memory already exists, just refresh its timestamp.
        // This keeps the memory list short and avoids duplicates.
        for (int i = 0; i < list.Count; i++)
        {
            if (Vector2.Distance(list[i].position, pos) < mergeRadius)
            {
                list[i].timestamp = Time.time;
                list[i].position  = Vector2.Lerp(list[i].position, pos, 0.5f);
                return;
            }
        }
        list.Add(new MemoryPoint(pos, Time.time));
    }

    // ---------------------------------------------------------------
    // QUERY (public API - ScoutAI / decision maker calls these)
    // ---------------------------------------------------------------

    /// <summary>
    /// Returns true if the given position is close enough to a remembered
    /// danger zone to be considered unsafe.
    /// </summary>
    public bool IsNearKnownDanger(Vector2 pos)
    {
        for (int i = 0; i < dangerZones.Count; i++)
        {
            if (Vector2.Distance(dangerZones[i].position, pos) < dangerAvoidanceRadius)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Tries to find the nearest point in a given memory list. Returns
    /// false if the list is empty.
    /// </summary>
    public bool TryGetNearest(List<MemoryPoint> list, Vector2 from, out Vector2 pos)
    {
        pos = Vector2.zero;
        if (list == null || list.Count == 0) return false;

        float bestD = float.MaxValue;
        for (int i = 0; i < list.Count; i++)
        {
            float d = Vector2.Distance(list[i].position, from);
            if (d < bestD) { bestD = d; pos = list[i].position; }
        }
        return true;
    }

    public void ClearAll()
    {
        dangerZones.Clear();
        knownFood.Clear();
        knownWater.Clear();
        knownShelters.Clear();
        knownExits.Clear();
    }

    public void ClearFoodMemory()   { knownFood.Clear(); }
    public void ClearWaterMemory()  { knownWater.Clear(); }
    public void ClearShelterMemory(){ knownShelters.Clear(); }
    public void ClearExitMemory()   { knownExits.Clear(); }

    // ---------------------------------------------------------------
    // FORGET (public API - call when a remembered resource is consumed
    // or has otherwise disappeared from the world)
    // ---------------------------------------------------------------

    /// <summary>
    /// Removes every memory point in <paramref name="list"/> that is within
    /// <paramref name="radius"/> of <paramref name="pos"/>.
    ///
    /// BUGFIX: Without this, when the scout eats a food item the
    /// GameObject is destroyed but the memory entry stays forever (until
    /// the slow decay timer kicks in). The scout then walks back to a
    /// "ghost" food position, finds nothing, stands there and starves.
    /// Call this from ItemPickup.OnTriggerEnter2D so memory stays in sync
    /// with the actual world state.
    /// </summary>
    public int ForgetNear(List<MemoryPoint> list, Vector2 pos, float radius)
    {
        if (list == null) return 0;
        int removed = 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            if (Vector2.Distance(list[i].position, pos) <= radius)
            {
                list.RemoveAt(i);
                removed++;
            }
        }
        return removed;
    }

    public void ForgetFoodNear(Vector2 pos)  { ForgetNear(knownFood,     pos, mergeRadius); }
    public void ForgetWaterNear(Vector2 pos) { ForgetNear(knownWater,    pos, mergeRadius); }

    // ---------------------------------------------------------------
    // GIZMOS - visualise what the scout has learned
    // ---------------------------------------------------------------

    private void OnDrawGizmos()
    {
        // Danger zones - red circles
        Gizmos.color = Color.red;
        for (int i = 0; i < dangerZones.Count; i++)
        {
            Gizmos.DrawWireSphere(dangerZones[i].position, dangerAvoidanceRadius);
        }

        // Known food - orange cubes
        Gizmos.color = new Color(1f, 0.55f, 0f);
        for (int i = 0; i < knownFood.Count; i++)
        {
            Gizmos.DrawWireCube(knownFood[i].position, Vector3.one * 0.4f);
        }

        // Known water - blue cubes
        Gizmos.color = Color.blue;
        for (int i = 0; i < knownWater.Count; i++)
        {
            Gizmos.DrawWireCube(knownWater[i].position, Vector3.one * 0.4f);
        }

        // Known shelter - gray cubes
        Gizmos.color = Color.gray;
        for (int i = 0; i < knownShelters.Count; i++)
        {
            Gizmos.DrawWireCube(knownShelters[i].position, Vector3.one * 0.5f);
        }

        // Known exit - green cubes
        Gizmos.color = Color.green;
        for (int i = 0; i < knownExits.Count; i++)
        {
            Gizmos.DrawWireCube(knownExits[i].position, Vector3.one * 0.6f);
        }
    }
}
