using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Presentation-only feedback for resource discovery through ScoutPerception.
/// It does not add memories or reveal resources to the AI.
/// </summary>
[RequireComponent(typeof(ScoutPerception))]
public class ScoutDiscoveryPresenter : MonoBehaviour
{
    [Header("Feedback")]
    [SerializeField] private float textLifetime = 0.95f;
    [SerializeField] private float textFontSize = 2.2f;
    [SerializeField] private float discoveryMessageCooldown = 0.45f;
    [SerializeField] private Vector3 textOffset = new Vector3(0f, 0.75f, 0f);
    [SerializeField] private Color foodColor = new Color(1f, 0.86f, 0.22f, 1f);
    [SerializeField] private Color waterColor = new Color(0.35f, 0.85f, 1f, 1f);

    private readonly HashSet<int> discovered = new HashSet<int>();
    private readonly Queue<PendingDiscovery> pending = new Queue<PendingDiscovery>();
    private ScoutPerception perception;
    private float nextMessageTime;

    private void Awake()
    {
        perception = GetComponent<ScoutPerception>();
    }

    private void Update()
    {
        if (perception == null) return;

        ReportVisible(perception.GetAllVisibleFoodSources(), "Food discovered", foodColor);
        ReportVisible(perception.GetAllVisibleWaterSources(), "Water discovered", waterColor);
        FlushPendingMessages();
    }

    private void ReportVisible(List<Transform> visibleResources, string message, Color color)
    {
        for (int i = 0; i < visibleResources.Count; i++)
        {
            Transform resource = visibleResources[i];
            if (resource == null) continue;

            int id = resource.gameObject.GetInstanceID();
            if (!discovered.Add(id)) continue;

            pending.Enqueue(new PendingDiscovery(resource.position + textOffset, message, color));
            DiscoveredResourceMarker.Apply(resource.gameObject, color);
        }
    }

    private void FlushPendingMessages()
    {
        if (pending.Count == 0 || Time.time < nextMessageTime) return;

        PendingDiscovery item = pending.Dequeue();
        ShowFloatingText(item.Position, item.Message, item.Color);
        nextMessageTime = Time.time + discoveryMessageCooldown;
    }

    private void ShowFloatingText(Vector3 position, string message, Color color)
    {
        GameObject go = new GameObject("AI Discovery Text");
        go.transform.position = position;

        TextMeshPro text = go.AddComponent<TextMeshPro>();
        text.text = message;
        text.fontSize = textFontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.sortingOrder = 90;

        FloatingDiscoveryText floating = go.AddComponent<FloatingDiscoveryText>();
        floating.Initialize(text, textLifetime);
    }

    private readonly struct PendingDiscovery
    {
        public readonly Vector3 Position;
        public readonly string Message;
        public readonly Color Color;

        public PendingDiscovery(Vector3 position, string message, Color color)
        {
            Position = position;
            Message = message;
            Color = color;
        }
    }
}

public class FloatingDiscoveryText : MonoBehaviour
{
    private TextMeshPro text;
    private float lifetime = 1.4f;
    private float age;
    private Color startColor;

    public void Initialize(TextMeshPro tmp, float seconds)
    {
        text = tmp;
        lifetime = Mathf.Max(0.1f, seconds);
        startColor = tmp.color;
    }

    private void Update()
    {
        age += Time.deltaTime;
        transform.position += Vector3.up * (0.45f * Time.deltaTime);

        if (text != null)
        {
            float t = Mathf.Clamp01(age / lifetime);
            Color c = startColor;
            c.a = 1f - t;
            text.color = c;
        }

        if (age >= lifetime) Destroy(gameObject);
    }
}

public class DiscoveredResourceMarker : MonoBehaviour
{
    private const int SegmentCount = 36;

    public static void Apply(GameObject target, Color color)
    {
        if (target == null || target.GetComponent<DiscoveredResourceMarker>() != null) return;

        DiscoveredResourceMarker marker = target.AddComponent<DiscoveredResourceMarker>();
        marker.CreateHalo(color);
    }

    private void CreateHalo(Color color)
    {
        SpriteRenderer sprite = GetComponentInChildren<SpriteRenderer>();
        if (sprite != null)
        {
            sprite.color = Color.Lerp(sprite.color, Color.white, 0.25f);
        }

        GameObject halo = new GameObject("Discovered Halo");
        halo.transform.SetParent(transform, false);
        halo.transform.localPosition = new Vector3(0f, 0f, -0.03f);

        LineRenderer line = halo.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.loop = true;
        line.positionCount = SegmentCount;
        line.startWidth = 0.045f;
        line.endWidth = 0.045f;
        line.startColor = color;
        line.endColor = color;
        line.sortingOrder = 30;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) shader = Shader.Find("Standard");
        if (shader != null) line.material = new Material(shader);

        float radius = 0.42f;
        if (sprite != null)
        {
            radius = Mathf.Max(sprite.bounds.extents.x, sprite.bounds.extents.y) + 0.15f;
        }

        for (int i = 0; i < SegmentCount; i++)
        {
            float a = (i / (float)SegmentCount) * Mathf.PI * 2f;
            line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a) * radius, 0f));
        }
    }
}
