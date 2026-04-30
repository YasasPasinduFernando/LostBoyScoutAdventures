using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Optional visual/audio presenter for helicopter rescue.
/// Add this to the Helicopter Indicator object and assign it
/// in GameManager.helicopterIndicator.
/// </summary>
public class HelicopterRescueView : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private Transform scoutTarget;
    [SerializeField] private float approachDistance = 2.2f;
    [SerializeField] private float flySpeed = 9f;
    [SerializeField] private float hoverDuration = 1.0f;
    [SerializeField] private float bobAmplitude = 0.2f;
    [SerializeField] private float bobFrequency = 5f;
    [SerializeField] private float holdFollowDistance = 2.6f;
    [SerializeField] private float holdFollowSpeed = 5f;
    [Tooltip("If the helicopter is already this close to its approach slot near the scout (after pickup-circle follow), win sequence will not snap back to spawn — avoids a second heli flying in.")]
    [SerializeField] private float skipFlyInIfWithinDistance = 5.5f;
    [Header("Rescue Circle")]
    [Tooltip("Radius of the pickup zone (world units). Larger = easier to stand inside.")]
    [SerializeField] private float rescueCircleRadius = 2.2f;
    [Tooltip("Shifts the circle center along the helicopter's facing (green ring sits \"in front\" of the sprite).")]
    [SerializeField] private float rescueCircleFrontOffset = 1.3f;
    [Tooltip("Extra shift of circle center: X along facing (after front offset), Y sideways (90° left of facing).")]
    [SerializeField] private Vector2 rescueCircleCenterFineOffset = Vector2.zero;
    [SerializeField] private bool showRescueCircle = true;
    [SerializeField] private Color rescueCircleColor = new Color(0.25f, 1f, 0.45f, 0.9f);
    [SerializeField] private Color rescueCircleInsideColor = new Color(1f, 0.95f, 0.2f, 0.95f);
    [SerializeField] private float rescueCircleWidth = 0.09f;

    [Header("Prompt Label")]
    [SerializeField] private bool showPromptLabel = true;
    [SerializeField] private Vector3 promptOffset = new Vector3(0f, -1.2f, 0f);
    [SerializeField] private float promptFontSize = 3.6f;
    [SerializeField] private Color promptColor = new Color(0.75f, 1f, 0.78f, 1f);
    [SerializeField] private string moveIntoCircleText = "Move into green rescue circle";
    [SerializeField] private string holdForPickupText = "Hold position for pickup...";

    [Header("SFX (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip approachClip;
    [SerializeField] private AudioClip hoverLoopClip;
    [SerializeField, Range(0f, 1f)] private float sfxVolume = 0.8f;

    private Vector3 initialPosition;
    private bool hasInitialPosition;
    private Coroutine activeRoutine;
    private bool holdFollowActive;
    private Vector2 currentFacing = Vector2.right;
    private LineRenderer rescueCircleRenderer;
    private Transform rescueCircleTransform;
    private TextMeshPro promptLabel;
    private string promptOverride = string.Empty;

    private void EnsureAudioSource()
    {
        if (audioSource != null) return;
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
    }

    private void Awake()
    {
        initialPosition = transform.position;
        hasInitialPosition = true;
        EnsureAudioSource();

        EnsureRescueCircleRenderer();
        SetRescueCircleActive(false);
        EnsurePromptLabel();
        SetPromptActive(false);
    }

    public void ConfigureTarget(Transform target)
    {
        scoutTarget = target;
    }

    public void BeginRescueSequence()
    {
        EnsureAudioSource();
        holdFollowActive = false;
        if (activeRoutine != null) StopCoroutine(activeRoutine);
        activeRoutine = StartCoroutine(RescueSequenceRoutine());
    }

    public bool IsSequenceRunning => activeRoutine != null;

    /// <summary>
    /// True while hold-follow and rescue ring/prompt are active — GameManager uses this
    /// so the scout only steers toward a pickup point the player can see.
    /// </summary>
    public bool IsPickupGuidanceActive => holdFollowActive;

    public void SetHoldFollowActive(bool active)
    {
        EnsureAudioSource();
        bool wasActive = holdFollowActive;
        holdFollowActive = active;
        SetRescueCircleActive(holdFollowActive);
        SetPromptActive(holdFollowActive && showPromptLabel);
        if (holdFollowActive)
        {
            if (!wasActive && approachClip != null)
                audioSource.PlayOneShot(approachClip, sfxVolume);

            if (hoverLoopClip != null && audioSource.clip != hoverLoopClip)
            {
                audioSource.clip = hoverLoopClip;
                audioSource.volume = sfxVolume;
                audioSource.loop = true;
                audioSource.Play();
            }
            else if (hoverLoopClip != null && !audioSource.isPlaying)
            {
                audioSource.volume = sfxVolume;
                audioSource.loop = true;
                audioSource.Play();
            }
        }
        else if (audioSource != null)
        {
            audioSource.Stop();
            audioSource.loop = false;
        }
    }

    public void SetPromptOverride(string message)
    {
        promptOverride = message ?? string.Empty;
        if (holdFollowActive && showPromptLabel)
        {
            SetPromptActive(true);
            UpdatePromptLabel();
        }
    }

    private void Update()
    {
        if (!holdFollowActive) return;
        if (activeRoutine != null) return;
        if (scoutTarget == null) return;

        Vector3 toScout = transform.position - scoutTarget.position;
        toScout.z = 0f;
        if (toScout.sqrMagnitude < 0.001f) toScout = Vector3.right;
        currentFacing = (-toScout).normalized;
        Vector3 desired = scoutTarget.position + toScout.normalized * holdFollowDistance;
        desired.z = transform.position.z;
        transform.position = Vector3.MoveTowards(transform.position, desired, holdFollowSpeed * Time.deltaTime);
        UpdateRescueCircleGeometry();
        UpdatePromptLabel();
    }

    /// <summary>
    /// True when scout is inside the helicopter rescue circle.
    /// GameManager uses this as the final rescue gate.
    /// </summary>
    public bool IsScoutInsidePickupCone()
    {
        if (scoutTarget == null) return false;
        Vector2 center = GetRescueCircleCenterWorld();
        Vector2 toScout = (Vector2)scoutTarget.position - center;
        return toScout.sqrMagnitude <= (rescueCircleRadius * rescueCircleRadius);
    }

    /// <summary>Pickup ring center in world space (matches LineRenderer placement).</summary>
    public Vector2 GetRescueCircleCenterWorld()
    {
        Vector2 f = currentFacing.sqrMagnitude > 0.0001f ? currentFacing.normalized : Vector2.right;
        Vector2 perp = new Vector2(-f.y, f.x);
        float along = rescueCircleFrontOffset + rescueCircleCenterFineOffset.x;
        return (Vector2)transform.position + f * along + perp * rescueCircleCenterFineOffset.y;
    }

    private void EnsureRescueCircleRenderer()
    {
        if (rescueCircleRenderer != null) return;
        GameObject circleObj = new GameObject("RescueCircle");
        circleObj.transform.SetParent(transform, false);
        circleObj.transform.localPosition = Vector3.zero;
        circleObj.transform.localRotation = Quaternion.identity;
        rescueCircleTransform = circleObj.transform;
        rescueCircleRenderer = circleObj.AddComponent<LineRenderer>();
        rescueCircleRenderer.useWorldSpace = false;
        rescueCircleRenderer.loop = true;
        rescueCircleRenderer.positionCount = 48;
        rescueCircleRenderer.widthMultiplier = Mathf.Max(0.01f, rescueCircleWidth);
        rescueCircleRenderer.startColor = rescueCircleColor;
        rescueCircleRenderer.endColor = rescueCircleColor;
        rescueCircleRenderer.material = new Material(Shader.Find("Sprites/Default"));
        rescueCircleRenderer.sortingOrder = 200;
        UpdateRescueCircleGeometry();
    }

    private void SetRescueCircleActive(bool active)
    {
        if (rescueCircleRenderer == null) EnsureRescueCircleRenderer();
        if (rescueCircleRenderer != null)
        {
            rescueCircleRenderer.enabled = active && showRescueCircle;
        }
    }

    private void EnsurePromptLabel()
    {
        if (promptLabel != null) return;
        GameObject textObj = new GameObject("RescuePrompt");
        textObj.transform.SetParent(transform, false);
        textObj.transform.localPosition = promptOffset;
        promptLabel = textObj.AddComponent<TextMeshPro>();
        promptLabel.alignment = TextAlignmentOptions.Center;
        promptLabel.fontSize = promptFontSize;
        promptLabel.color = promptColor;
        promptLabel.text = moveIntoCircleText;
        promptLabel.sortingOrder = 220;
    }

    private void SetPromptActive(bool active)
    {
        if (promptLabel == null) EnsurePromptLabel();
        if (promptLabel != null) promptLabel.gameObject.SetActive(active);
    }

    private void UpdatePromptLabel()
    {
        if (promptLabel == null || !promptLabel.gameObject.activeSelf) return;
        promptLabel.transform.localPosition = promptOffset;
        if (!string.IsNullOrEmpty(promptOverride))
        {
            promptLabel.text = promptOverride;
            promptLabel.color = new Color(1f, 0.86f, 0.45f, 1f);
            return;
        }

        bool inCircle = IsScoutInsidePickupCone();
        promptLabel.text = inCircle ? holdForPickupText : moveIntoCircleText;
        promptLabel.color = inCircle ? new Color(0.86f, 1f, 0.86f, 1f) : promptColor;
    }

    private void UpdateRescueCircleGeometry()
    {
        if (rescueCircleRenderer == null) return;
        if (rescueCircleTransform != null)
        {
            Vector2 f = currentFacing.sqrMagnitude > 0.0001f ? currentFacing.normalized : Vector2.right;
            Vector2 perp = new Vector2(-f.y, f.x);
            float along = rescueCircleFrontOffset + rescueCircleCenterFineOffset.x;
            rescueCircleTransform.localPosition = (Vector3)(f * along + perp * rescueCircleCenterFineOffset.y);
        }
        int count = Mathf.Max(12, rescueCircleRenderer.positionCount);
        float radius = Mathf.Max(0.2f, rescueCircleRadius);
        for (int i = 0; i < count; i++)
        {
            float a = (i / (float)count) * Mathf.PI * 2f;
            float x = Mathf.Cos(a) * radius;
            float y = Mathf.Sin(a) * radius;
            rescueCircleRenderer.SetPosition(i, new Vector3(x, y, 0f));
        }
        bool inCircle = IsScoutInsidePickupCone();
        Color c = inCircle ? rescueCircleInsideColor : rescueCircleColor;
        rescueCircleRenderer.startColor = c;
        rescueCircleRenderer.endColor = c;
        rescueCircleRenderer.widthMultiplier = Mathf.Max(0.01f, rescueCircleWidth);
    }

    private Vector3 GetApproachSlotNearScout()
    {
        if (scoutTarget == null) return transform.position;
        Vector3 toScout = transform.position - scoutTarget.position;
        if (toScout.sqrMagnitude < 0.001f) toScout = Vector3.right;
        toScout.z = 0f;
        Vector3 targetPos = scoutTarget.position + toScout.normalized * approachDistance;
        targetPos.z = transform.position.z;
        return targetPos;
    }

    private IEnumerator RescueSequenceRoutine()
    {
        EnsureAudioSource();
        if (scoutTarget == null)
        {
            ScoutAI scout = FindFirstObjectByType<ScoutAI>();
            if (scout != null) scoutTarget = scout.transform;
        }

        Vector3 targetPos = GetApproachSlotNearScout();
        float distToApproachSlot = scoutTarget != null
            ? Vector2.Distance(transform.position, targetPos)
            : float.PositiveInfinity;
        bool alreadyNearPickup = scoutTarget != null
            && distToApproachSlot <= Mathf.Max(1.5f, skipFlyInIfWithinDistance);

        if (!alreadyNearPickup && hasInitialPosition)
        {
            transform.position = initialPosition;
            targetPos = GetApproachSlotNearScout();
        }

        if (approachClip != null && !alreadyNearPickup)
            audioSource.PlayOneShot(approachClip, sfxVolume);

        while ((transform.position - targetPos).sqrMagnitude > 0.01f)
        {
            transform.position = Vector3.MoveTowards(transform.position, targetPos, flySpeed * Time.deltaTime);
            yield return null;
        }

        if (hoverLoopClip != null)
        {
            audioSource.clip = hoverLoopClip;
            audioSource.volume = sfxVolume;
            audioSource.loop = true;
            audioSource.Play();
        }

        float t = 0f;
        Vector3 basePos = transform.position;
        while (t < hoverDuration)
        {
            t += Time.deltaTime;
            float y = Mathf.Sin(t * bobFrequency) * bobAmplitude;
            transform.position = new Vector3(basePos.x, basePos.y + y, basePos.z);
            yield return null;
        }

        audioSource.Stop();
        audioSource.loop = false;
        activeRoutine = null;
    }
}
