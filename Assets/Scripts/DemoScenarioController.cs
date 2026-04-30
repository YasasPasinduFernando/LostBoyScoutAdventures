using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Demo-only scene controls for quickly changing resource and exit conditions.
/// This does not change AI logic; it only manipulates world objects.
/// </summary>
public class DemoScenarioController : MonoBehaviour
{
    [SerializeField] private ScoutMemory scoutMemory;
    [SerializeField] private ScoutAI scoutAI;
    [SerializeField] private SpriteRenderer mapRenderer;
    [SerializeField] private Transform scout;
    [SerializeField] private Transform wolf;
    [SerializeField] private float minSpacingFromActors = 2.5f;
    [SerializeField] private float minSpacingBetweenResources = 1.2f;
    [SerializeField] private float cornerInset = 0.8f;
    [SerializeField] private int randomPositionAttempts = 80;

    [Header("Manual Mode Auto Refill")]
    [SerializeField] private bool autoRefillInManualMode = true;
    [SerializeField] private bool autoRefillInAiMode = true;
    [SerializeField, Min(0)] private int minFoodPickups = 3;
    [SerializeField, Min(0)] private int minWaterPickups = 3;
    [SerializeField, Min(0.1f)] private float refillCheckInterval = 1f;
    [SerializeField, Min(1)] private int maxAddsPerCheck = 6;

    private EnvironmentAnnouncementOverlay announcement;
    private ItemPickup foodTemplate;
    private ItemPickup waterTemplate;
    private readonly List<GameObject> exitObjects = new List<GameObject>();
    private readonly List<GameObject> shelterObjects = new List<GameObject>();
    private Bounds resourceBounds;
    private bool boundsReady;
    private float refillTimer;

    public bool ExitVisibleNow => GetAnyExitActive();

    private void Start()
    {
        if (scoutMemory == null) scoutMemory = FindFirstObjectByType<ScoutMemory>();
        if (scoutAI == null) scoutAI = FindFirstObjectByType<ScoutAI>();
        if (scout == null)
        {
            if (scoutAI != null) scout = scoutAI.transform;
        }
        if (wolf == null)
        {
            WolfAI wolfAi = FindFirstObjectByType<WolfAI>();
            if (wolfAi != null) wolf = wolfAi.transform;
        }

        announcement = FindFirstObjectByType<EnvironmentAnnouncementOverlay>();
        CaptureTemplatesAndBounds();
        CacheExits();
        CacheShelters();
    }

    private void Update()
    {
        if (scoutAI == null) scoutAI = FindFirstObjectByType<ScoutAI>();
        if (scoutAI == null) return;

        bool shouldRefill =
            (scoutAI.IsManualPlayerControl && autoRefillInManualMode) ||
            (!scoutAI.IsManualPlayerControl && autoRefillInAiMode);
        if (!shouldRefill) return;

        refillTimer -= Time.deltaTime;
        if (refillTimer > 0f) return;
        refillTimer = refillCheckInterval;

        MaintainMinimumPickups();
    }

    public void SetAutoRefillInAiMode(bool enabled)
    {
        autoRefillInAiMode = enabled;
    }

    public void SetAutoRefillForAllModes(bool enabled)
    {
        autoRefillInAiMode = enabled;
        autoRefillInManualMode = enabled;
    }

    public void ToggleExit()
    {
        bool next = !GetAnyExitActive();
        for (int i = 0; i < exitObjects.Count; i++)
        {
            if (exitObjects[i] != null) exitObjects[i].SetActive(next);
        }

        if (!next && scoutMemory != null) scoutMemory.ClearExitMemory();
        Show(next ? "Exit restored" : "Exit hidden", next ? new Color(0.75f, 1f, 0.72f, 1f) : new Color(1f, 0.72f, 0.58f, 1f));
    }

    public void AddFood()
    {
        CaptureTemplatesAndBounds();
        if (foodTemplate == null) return;
        SpawnClone(foodTemplate, "Food");
        Show("Food added", new Color(1f, 0.86f, 0.22f, 1f));
    }

    public void AddWater()
    {
        CaptureTemplatesAndBounds();
        if (waterTemplate == null) return;
        SpawnClone(waterTemplate, "Water");
        Show("Water added", new Color(0.42f, 0.86f, 1f, 1f));
    }

    private void MaintainMinimumPickups()
    {
        int foodCount = CountPickups(ItemPickup.PickupType.Food);
        int waterCount = CountPickups(ItemPickup.PickupType.Water);
        int added = 0;

        while (foodCount < minFoodPickups && added < maxAddsPerCheck)
        {
            AddFood();
            foodCount++;
            added++;
        }

        while (waterCount < minWaterPickups && added < maxAddsPerCheck)
        {
            AddWater();
            waterCount++;
            added++;
        }
    }

    private static int CountPickups(ItemPickup.PickupType type)
    {
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        int count = 0;
        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i] != null && pickups[i].pickupType == type) count++;
        }
        return count;
    }

    public void ShuffleResources()
    {
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        if (pickups.Length == 0 && shelterObjects.Count == 0 && exitObjects.Count == 0) return;

        CaptureTemplatesAndBounds();
        List<Vector2> used = new List<Vector2>();
        PlaceCornerObjects(exitObjects, used, preferTopCorners: true);
        PlaceCornerObjects(shelterObjects, used, preferTopCorners: false);

        for (int i = 0; i < pickups.Length; i++)
        {
            Vector2 pos = GetRandomResourcePosition(used);
            pickups[i].transform.position = new Vector3(pos.x, pos.y, pickups[i].transform.position.z);
            used.Add(pos);
        }

        if (scoutMemory != null)
        {
            scoutMemory.ClearFoodMemory();
            scoutMemory.ClearWaterMemory();
            scoutMemory.ClearShelterMemory();
            scoutMemory.ClearExitMemory();
        }

        CaptureTemplatesAndBounds();
        Show("World objects shuffled", new Color(0.88f, 0.95f, 1f, 1f));
    }

    private void SpawnClone(ItemPickup template, string prefix)
    {
        Vector2 pos = GetRandomResourcePosition(GetExistingPickupPositions());
        ItemPickup clone = Instantiate(template, new Vector3(pos.x, pos.y, template.transform.position.z), template.transform.rotation);
        clone.name = prefix + "_" + Random.Range(100, 999);
        clone.gameObject.SetActive(true);
    }

    private void CaptureTemplatesAndBounds()
    {
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        boundsReady = false;

        // Prefer full map bounds so corner placement is truly map-wide.
        if (TrySetBoundsFromMap())
        {
            boundsReady = true;
        }

        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i] == null) continue;
            if (pickups[i].pickupType == ItemPickup.PickupType.Food && foodTemplate == null) foodTemplate = pickups[i];
            if (pickups[i].pickupType == ItemPickup.PickupType.Water && waterTemplate == null) waterTemplate = pickups[i];

            if (!boundsReady)
            {
                resourceBounds = new Bounds(pickups[i].transform.position, new Vector3(2f, 2f, 0f));
                boundsReady = true;
            }
            else
            {
                resourceBounds.Encapsulate(pickups[i].transform.position);
            }
        }

        for (int i = 0; i < exitObjects.Count; i++)
        {
            if (exitObjects[i] == null) continue;
            if (!boundsReady)
            {
                resourceBounds = new Bounds(exitObjects[i].transform.position, new Vector3(2f, 2f, 0f));
                boundsReady = true;
            }
            else
            {
                resourceBounds.Encapsulate(exitObjects[i].transform.position);
            }
        }

        for (int i = 0; i < shelterObjects.Count; i++)
        {
            if (shelterObjects[i] == null) continue;
            if (!boundsReady)
            {
                resourceBounds = new Bounds(shelterObjects[i].transform.position, new Vector3(2f, 2f, 0f));
                boundsReady = true;
            }
            else
            {
                resourceBounds.Encapsulate(shelterObjects[i].transform.position);
            }
        }
    }

    private bool TrySetBoundsFromMap()
    {
        SpriteRenderer chosen = mapRenderer;
        if (chosen == null)
        {
            SpriteRenderer[] all = FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
            float bestArea = -1f;
            for (int i = 0; i < all.Length; i++)
            {
                SpriteRenderer sr = all[i];
                if (sr == null || sr.sprite == null) continue;
                if (sr.GetComponentInParent<Canvas>() != null) continue;

                string n = sr.gameObject.name.ToLowerInvariant();
                bool looksLikeMap =
                    IsLikelyMapBoundsObject(sr.gameObject) ||
                    n.Contains("map") ||
                    n.Contains("jungle") ||
                    n.Contains("background") ||
                    n.Contains("terrain") ||
                    n.Contains("ground") ||
                    n.Contains("floor");

                if (!looksLikeMap) continue;

                Bounds b = sr.bounds;
                float area = b.size.x * b.size.y;
                if (area > bestArea)
                {
                    bestArea = area;
                    chosen = sr;
                }
            }
        }

        if (chosen == null) return false;
        mapRenderer = chosen;
        resourceBounds = chosen.bounds;
        return true;
    }

    private void CacheExits()
    {
        exitObjects.Clear();
        GameObject[] exits = GameObject.FindGameObjectsWithTag("Exit");
        for (int i = 0; i < exits.Length; i++)
        {
            exitObjects.Add(exits[i]);
        }
    }

    private void CacheShelters()
    {
        shelterObjects.Clear();
        GameObject[] shelters = GameObject.FindGameObjectsWithTag("Shelter");
        for (int i = 0; i < shelters.Length; i++)
        {
            shelterObjects.Add(shelters[i]);
        }
    }

    private Vector2 GetRandomResourcePosition(List<Vector2> used)
    {
        if (!boundsReady)
        {
            resourceBounds = new Bounds(Vector3.zero, new Vector3(16f, 10f, 0f));
            boundsReady = true;
        }

        Vector2 min = resourceBounds.min;
        Vector2 max = resourceBounds.max;

        for (int attempt = 0; attempt < Mathf.Max(12, randomPositionAttempts); attempt++)
        {
            Vector2 p = new Vector2(Random.Range(min.x, max.x), Random.Range(min.y, max.y));
            if (!IsFarEnoughFromActors(p)) continue;
            if (!IsFarEnoughFromUsed(p, used)) continue;
            return p;
        }

        // Fallback: pick the safest spread-out point if strict constraints
        // cannot be satisfied in random sampling.
        return GetBestSpreadFallbackPoint(used);
    }

    private Vector2 GetBestSpreadFallbackPoint(List<Vector2> used)
    {
        Vector2 min = resourceBounds.min;
        Vector2 max = resourceBounds.max;

        const int grid = 8;
        float bestScore = float.MinValue;
        Vector2 best = resourceBounds.center;

        for (int gx = 0; gx <= grid; gx++)
        {
            for (int gy = 0; gy <= grid; gy++)
            {
                float tx = gx / (float)grid;
                float ty = gy / (float)grid;
                Vector2 p = new Vector2(
                    Mathf.Lerp(min.x, max.x, tx),
                    Mathf.Lerp(min.y, max.y, ty));

                float score = ScoreSpawnPoint(p, used);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = p;
                }
            }
        }

        return best;
    }

    private float ScoreSpawnPoint(Vector2 p, List<Vector2> used)
    {
        float actorDist = Mathf.Min(
            scout != null ? Vector2.Distance(p, scout.position) : 999f,
            wolf  != null ? Vector2.Distance(p, wolf.position)  : 999f);

        float nearestUsed = 999f;
        for (int i = 0; i < used.Count; i++)
        {
            float d = Vector2.Distance(p, used[i]);
            if (d < nearestUsed) nearestUsed = d;
        }

        // Prefer points away from actors and other resources.
        float score = actorDist * 1.25f + nearestUsed;

        // Penalize points that violate our desired spacing.
        if (actorDist < minSpacingFromActors) score -= 50f;
        if (nearestUsed < minSpacingBetweenResources) score -= 35f;

        return score;
    }

    private void PlaceCornerObjects(List<GameObject> objects, List<Vector2> used, bool preferTopCorners)
    {
        if (!boundsReady || objects.Count == 0) return;

        List<Vector2> corners = GetCornerPositions(preferTopCorners);
        int cornerIndex = 0;
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i] == null) continue;
            if (!objects[i].activeSelf) continue;

            // Strict corner placement for Exit/Shelter during shuffle.
            // No random fallback: these objects stay on corner anchors only.
            Vector2 pos = corners[cornerIndex % corners.Count];

            objects[i].transform.position = new Vector3(pos.x, pos.y, objects[i].transform.position.z);
            used.Add(pos);
            cornerIndex++;
        }
    }

    private List<Vector2> GetCornerPositions(bool preferTopCorners)
    {
        Vector2 min = resourceBounds.min;
        Vector2 max = resourceBounds.max;

        Vector2 topLeft = new Vector2(min.x + cornerInset, max.y - cornerInset);
        Vector2 topRight = new Vector2(max.x - cornerInset, max.y - cornerInset);
        Vector2 bottomLeft = new Vector2(min.x + cornerInset, min.y + cornerInset);
        Vector2 bottomRight = new Vector2(max.x - cornerInset, min.y + cornerInset);

        if (preferTopCorners)
        {
            return new List<Vector2> { topRight, topLeft, bottomRight, bottomLeft };
        }

        return new List<Vector2> { bottomLeft, bottomRight, topLeft, topRight };
    }

    private bool IsFarEnoughFromActors(Vector2 pos)
    {
        if (scout != null && Vector2.Distance(pos, scout.position) < minSpacingFromActors) return false;
        if (wolf != null && Vector2.Distance(pos, wolf.position) < minSpacingFromActors) return false;
        return true;
    }

    private static bool IsLikelyMapBoundsObject(GameObject obj)
    {
        if (obj == null) return false;
        string n = obj.name.ToLowerInvariant();
        return n.Contains("mapbounds") || n.Contains("map_bounds") || n.Contains("worldbounds");
    }

    private bool IsFarEnoughFromUsed(Vector2 pos, List<Vector2> used)
    {
        for (int i = 0; i < used.Count; i++)
        {
            if (Vector2.Distance(pos, used[i]) < minSpacingBetweenResources) return false;
        }
        return true;
    }

    private List<Vector2> GetExistingPickupPositions()
    {
        ItemPickup[] pickups = FindObjectsByType<ItemPickup>(FindObjectsSortMode.None);
        List<Vector2> positions = new List<Vector2>(pickups.Length + shelterObjects.Count + exitObjects.Count);
        for (int i = 0; i < pickups.Length; i++)
        {
            if (pickups[i] != null) positions.Add(pickups[i].transform.position);
        }
        for (int i = 0; i < shelterObjects.Count; i++)
        {
            if (shelterObjects[i] != null && shelterObjects[i].activeSelf) positions.Add(shelterObjects[i].transform.position);
        }
        for (int i = 0; i < exitObjects.Count; i++)
        {
            if (exitObjects[i] != null && exitObjects[i].activeSelf) positions.Add(exitObjects[i].transform.position);
        }
        return positions;
    }

    private bool GetAnyExitActive()
    {
        for (int i = 0; i < exitObjects.Count; i++)
        {
            if (exitObjects[i] != null && exitObjects[i].activeSelf) return true;
        }
        return false;
    }

    private void Show(string message, Color color)
    {
        if (announcement != null) announcement.Show(message, color);
    }
}
