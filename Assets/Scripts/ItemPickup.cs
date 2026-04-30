using UnityEngine;

/// <summary>
/// ItemPickup - A simple pickup script for Food and Water items.
///
/// When the scout (tagged "Player") walks over a trigger with this script,
/// the matching stat on ScoutAI (hunger or water) is restored and the
/// item is destroyed.
///
/// Attach this script to any Food or Water GameObject.
/// See the setup notes at the bottom of this file.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class ItemPickup : MonoBehaviour
{
    // Two kinds of pickups this script can represent.
    public enum PickupType { Food, Water }

    [Header("Pickup Settings")]
    [Tooltip("What kind of pickup is this? Food restores hunger, Water restores water.")]
    public PickupType pickupType = PickupType.Food;

    [Tooltip("How much of the stat to restore (0 - 100).")]
    [Range(0f, 100f)]
    public float restoreAmount = 40f;

    [SerializeField, Tooltip("Fallback pickup radius from the item center. Covers visual overlap when the collider is smaller than the sprite.")]
    private float touchPickupRadius = 0.75f;

    private Collider2D pickupCollider;
    private bool consumed;

    private void Awake()
    {
        pickupCollider = GetComponent<Collider2D>();
        if (pickupCollider != null) pickupCollider.isTrigger = true;
    }

    private void Update()
    {
        if (consumed) return;

        GameObject scoutObject = GameObject.FindGameObjectWithTag("Player");
        if (scoutObject == null) return;

        if (IsScoutTouchingPickup(scoutObject))
        {
            Consume(scoutObject.GetComponent<ScoutAI>());
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryConsumeFromCollider(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryConsumeFromCollider(other);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (collision.collider != null) TryConsumeFromCollider(collision.collider);
    }

    private void TryConsumeFromCollider(Collider2D other)
    {
        if (consumed || other == null || !other.CompareTag("Player")) return;
        Consume(other.GetComponent<ScoutAI>());
    }

    private bool IsScoutTouchingPickup(GameObject scoutObject)
    {
        Collider2D scoutCollider = scoutObject.GetComponent<Collider2D>();
        if (pickupCollider != null && scoutCollider != null)
        {
            ColliderDistance2D distance = pickupCollider.Distance(scoutCollider);
            if (distance.isOverlapped || distance.distance <= 0.03f) return true;
        }

        float radius = Mathf.Max(0.05f, touchPickupRadius);
        return Vector2.Distance(transform.position, scoutObject.transform.position) <= radius;
    }

    private void Consume(ScoutAI scout)
    {
        if (consumed || scout == null) return;
        consumed = true;

        // BUGFIX: Remove this spot from the scout's memory. Previously we
        // called RememberFood/RememberWater here, which meant that after
        // eating an item the memory still claimed there was food at that
        // exact spot. The scout would then walk back to a "ghost" food
        // position, find nothing, stand there and starve.
        //
        // Real learning happens in ScoutAI.RecordVisibleResourcesToMemory
        // whenever the scout SEES an item - that is the right place to add
        // memories, not here (where the item is about to be destroyed).
        ScoutMemory memory = scout.GetComponent<ScoutMemory>();
        if (memory != null)
        {
            if (pickupType == PickupType.Food)  memory.ForgetFoodNear(transform.position);
            else                                memory.ForgetWaterNear(transform.position);
        }

        if (pickupType == PickupType.Food)
        {
            float before = scout.hunger;
            scout.hunger = Mathf.Clamp(scout.hunger + restoreAmount, 0f, 100f);
            string msg = "Food consumed at " + transform.position.ToString("F2") +
                         " hunger " + before.ToString("F1") + " -> " + scout.hunger.ToString("F1");
            Debug.Log("[ItemPickup] " + msg, this);
            scout.DebugAIDecision("PICKUP", msg, force: true);
        }
        else
        {
            float before = scout.water;
            scout.water  = Mathf.Clamp(scout.water  + restoreAmount, 0f, 100f);
            string msg = "Water consumed at " + transform.position.ToString("F2") +
                         " water " + before.ToString("F1") + " -> " + scout.water.ToString("F1");
            Debug.Log("[ItemPickup] " + msg, this);
            scout.DebugAIDecision("PICKUP", msg, force: true);
        }

        GameManager gm = scout.gameManager != null ? scout.gameManager : FindFirstObjectByType<GameManager>();
        if (gm != null)
        {
            gm.PlayPickupSfx(pickupType == PickupType.Water);
        }

        Destroy(gameObject);
    }
}
