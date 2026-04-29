using UnityEngine;

/// <summary>
/// ScoutVisualController - Visual-only sidecar for the Scout.
///
/// Responsibilities (pure presentation - no AI changes):
///   1. Smoothly rotate the scout GameObject to face its current movement
///      direction (derived from transform.position deltas, so it works
///      regardless of whether movement is done via Rigidbody or transform).
///   2. Swap the SpriteRenderer's sprite based on the weather / time:
///        rain   -> umbrellaSprite
///        night  -> torchSprite
///        else   -> normalSprite
///      Priority is configurable (default: rain beats night).
///
/// This script deliberately knows NOTHING about ScoutAI's FSM / memory /
/// perception - it just watches what the scout is already doing.
/// Attach it to the Scout GameObject alongside ScoutAI.
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
public class ScoutVisualController : MonoBehaviour
{
    // ---------------------------------------------------------------
    // SPRITES
    // ---------------------------------------------------------------

    [Header("Sprites")]
    [Tooltip("Default scout sprite used during clear daylight.")]
    [SerializeField] private Sprite normalSprite;

    [Tooltip("Scout holding a torch - shown at night.")]
    [SerializeField] private Sprite torchSprite;

    [Tooltip("Scout holding an umbrella - shown when raining.")]
    [SerializeField] private Sprite umbrellaSprite;

    [Tooltip("Shown when a predator (wolf/lion) is currently detected by ScoutAI.")]
    [SerializeField] private Sprite dangerDetectedSprite;

    // ---------------------------------------------------------------
    // PRIORITY
    // ---------------------------------------------------------------

    /// <summary>
    /// Which outfit wins if BOTH night and rain are active.
    /// </summary>
    public enum OverlapPriority { RainBeatsNight, NightBeatsRain }

    [Header("Sprite Priority")]
    [Tooltip("Who wins when it is both night AND raining?")]
    [SerializeField] private OverlapPriority overlapPriority = OverlapPriority.RainBeatsNight;

    // ---------------------------------------------------------------
    // ROTATION
    // ---------------------------------------------------------------

    [Header("Rotation")]
    [Tooltip("Degrees per second the sprite rotates toward the movement direction.")]
    [SerializeField] private float rotationSpeed = 540f;

    [Tooltip("Added to the computed angle if your PNG does not face RIGHT by default. " +
             "Examples: sprite faces UP -> -90, sprite faces DOWN -> 90, sprite faces LEFT -> 180.")]
    [SerializeField] private float rotationOffset = -90f;

    [Tooltip("Minimum speed (units/sec) required to update the facing direction. " +
             "Prevents the sprite from jittering when the scout is nearly stationary.")]
    [SerializeField] private float movementDeadzone = 0.05f;

    [Tooltip("If true, the sprite doesn't rotate at all - only swaps based on weather. " +
             "Useful if your PNGs already look correct from any angle.")]
    [SerializeField] private bool rotationEnabled = true;

    // ---------------------------------------------------------------
    // INTERNAL
    // ---------------------------------------------------------------

    private SpriteRenderer spriteRenderer;
    private GameManager    gameManager;
    private ScoutAI        scoutAI;
    private Vector2        lastPosition;
    private Vector2        lastFacing = Vector2.right;

    // ---------------------------------------------------------------
    // UNITY LIFECYCLE
    // ---------------------------------------------------------------

    private void Awake()
    {
        spriteRenderer = GetComponent<SpriteRenderer>();
        scoutAI = GetComponent<ScoutAI>();
    }

    private void Start()
    {
        gameManager  = FindFirstObjectByType<GameManager>();
        lastPosition = transform.position;

        // Apply the correct outfit immediately so we don't start in the wrong one.
        ApplyWeatherSprite();
    }

    private void Update()
    {
        UpdateFacing();
        ApplyWeatherSprite();
    }

    // ---------------------------------------------------------------
    // FACING / ROTATION
    // ---------------------------------------------------------------

    private void UpdateFacing()
    {
        if (!rotationEnabled) return;

        Vector2 now   = transform.position;
        Vector2 delta = now - lastPosition;
        lastPosition  = now;

        // Convert the delta to units/sec to apply a sensible deadzone.
        float speed = delta.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
        if (speed >= movementDeadzone)
        {
            lastFacing = delta.normalized;
        }

        // Build the target rotation: angle of facing vector + offset so the
        // user can correct for sprites that don't face right by default.
        float targetAngle = Mathf.Atan2(lastFacing.y, lastFacing.x) * Mathf.Rad2Deg + rotationOffset;
        Quaternion targetRot = Quaternion.Euler(0f, 0f, targetAngle);

        // Smoothly rotate toward the target. RotateTowards gives a constant
        // degrees-per-second feel, which looks more predictable than Lerp.
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRot,
            rotationSpeed * Time.deltaTime);
    }

    // ---------------------------------------------------------------
    // SPRITE SWAPPING
    // ---------------------------------------------------------------

    private void ApplyWeatherSprite()
    {
        if (spriteRenderer == null) return;

        bool isNight   = gameManager != null && gameManager.isNight;
        bool isRaining = gameManager != null && gameManager.isRaining;

        Sprite chosen = ChooseSprite(isNight, isRaining);

        // Only assign when it actually changes - setting the same sprite
        // every frame is cheap but swapping causes a tiny GC allocation
        // in some Unity versions. Cleaner this way.
        if (chosen != null && spriteRenderer.sprite != chosen)
        {
            spriteRenderer.sprite = chosen;
        }
    }

    private Sprite ChooseSprite(bool isNight, bool isRaining)
    {
        // Predator alert has highest visual priority.
        if (dangerDetectedSprite != null && scoutAI != null)
        {
            bool predatorDetected = scoutAI.currentState == ScoutAI.State.EscapeDanger;
            if (!predatorDetected)
            {
                string reason = scoutAI.CurrentReason ?? string.Empty;
                predatorDetected = reason.IndexOf("fleeing from wolf", System.StringComparison.OrdinalIgnoreCase) >= 0;
            }
            if (predatorDetected) return dangerDetectedSprite;
        }

        // Both active -> configurable priority.
        if (isNight && isRaining)
        {
            return overlapPriority == OverlapPriority.RainBeatsNight
                ? (umbrellaSprite != null ? umbrellaSprite : torchSprite)
                : (torchSprite    != null ? torchSprite    : umbrellaSprite);
        }

        if (isRaining && umbrellaSprite != null) return umbrellaSprite;
        if (isNight   && torchSprite    != null) return torchSprite;
        return normalSprite != null ? normalSprite : spriteRenderer.sprite;
    }
}
