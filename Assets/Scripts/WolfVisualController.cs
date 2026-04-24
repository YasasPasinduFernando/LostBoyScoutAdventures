using UnityEngine;

/// <summary>
/// WolfVisualController - Visual-only sidecar for the Wolf.
///
/// Smoothly rotates the wolf GameObject toward its current movement
/// direction so the sprite physically turns as it patrols, chases, and
/// investigates. Completely independent of WolfAI - it just watches
/// transform.position deltas.
///
/// Attach this script to the Wolf GameObject alongside WolfAI. It does
/// NOT require a SpriteRenderer because the wolf's sprite never changes;
/// only the transform rotation does.
/// </summary>
public class WolfVisualController : MonoBehaviour
{
    [Header("Rotation")]
    [Tooltip("Degrees per second the wolf rotates toward its movement direction.")]
    [SerializeField] private float rotationSpeed = 360f;

    [Tooltip("Added to the computed angle if the PNG does not face RIGHT by default. " +
             "Examples: sprite faces UP -> -90, DOWN -> 90, LEFT -> 180.")]
    [SerializeField] private float rotationOffset = -90f;

    [Tooltip("Minimum speed (units/sec) required to update facing. Stops jitter when still.")]
    [SerializeField] private float movementDeadzone = 0.05f;

    [Tooltip("Disable rotation entirely (e.g. if your wolf PNG is symmetric).")]
    [SerializeField] private bool rotationEnabled = true;

    // ---------------------------------------------------------------

    private Vector2 lastPosition;
    private Vector2 lastFacing = Vector2.right;

    private void Start()
    {
        lastPosition = transform.position;
    }

    private void Update()
    {
        if (!rotationEnabled) return;

        Vector2 now   = transform.position;
        Vector2 delta = now - lastPosition;
        lastPosition  = now;

        float speed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
        if (speed >= movementDeadzone)
        {
            lastFacing = delta.normalized;
        }

        float targetAngle = Mathf.Atan2(lastFacing.y, lastFacing.x) * Mathf.Rad2Deg + rotationOffset;
        Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);

        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRot,
            rotationSpeed * Time.deltaTime);
    }
}
