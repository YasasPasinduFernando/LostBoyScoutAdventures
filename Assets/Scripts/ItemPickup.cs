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

    // Called automatically when another collider enters our trigger.
    private void OnTriggerEnter2D(Collider2D other)
    {
        // Only react to the scout (tagged "Player").
        if (!other.CompareTag("Player")) return;

        // Find the ScoutAI script on the scout.
        ScoutAI scout = other.GetComponent<ScoutAI>();
        if (scout == null) return; // safety check

        // Restore the correct stat.
        if (pickupType == PickupType.Food)
        {
            scout.hunger = Mathf.Clamp(scout.hunger + restoreAmount, 0f, 100f);
        }
        else // PickupType.Water
        {
            scout.water  = Mathf.Clamp(scout.water  + restoreAmount, 0f, 100f);
        }

        // Remove the item from the scene.
        Destroy(gameObject);
    }
}
