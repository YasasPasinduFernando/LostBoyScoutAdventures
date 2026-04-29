using UnityEngine;

/// <summary>
/// Runtime presentation layer for ScoutPerception.
/// Draws the scout's current vision cone in Game view without changing AI logic.
/// </summary>
[RequireComponent(typeof(ScoutPerception))]
public class ScoutVisionConeView : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private Color coneColor = new Color(1f, 0.9f, 0.05f, 0.22f);
    [SerializeField] private Color dangerColor = new Color(1f, 0.08f, 0.04f, 0.34f);
    [SerializeField] private Color resourceSearchColor = new Color(0.15f, 1f, 0.25f, 0.28f);
    [SerializeField, Range(8, 96)] private int segments = 36;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 20;
    [SerializeField] private float zOffset = -0.05f;
    [SerializeField] private float blinkSpeed = 4f;
    [SerializeField] private float blinkMinAlpha = 0.08f;

    private ScoutPerception perception;
    private ScoutAI scout;
    private Mesh coneMesh;
    private Material coneMaterial;
    private Transform coneTransform;

    private void Awake()
    {
        perception = GetComponent<ScoutPerception>();
        scout = GetComponent<ScoutAI>();

        GameObject coneObject = new GameObject("Runtime Vision Cone");
        coneObject.transform.SetParent(transform, false);
        coneTransform = coneObject.transform;

        MeshFilter meshFilter = coneObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = coneObject.AddComponent<MeshRenderer>();

        coneMesh = new Mesh { name = "Scout Runtime Vision Cone" };
        meshFilter.sharedMesh = coneMesh;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Standard");
        coneMaterial = shader != null ? new Material(shader) { color = coneColor } : new Material(Shader.Find("Standard"));
        coneMaterial.color = coneColor;
        meshRenderer.sharedMaterial = coneMaterial;
        meshRenderer.sortingLayerName = sortingLayerName;
        meshRenderer.sortingOrder = sortingOrder;
    }

    private void LateUpdate()
    {
        if (perception == null || coneMesh == null) return;

        Vector2 facing = perception.facing.sqrMagnitude > 0.0001f ? perception.facing.normalized : Vector2.right;
        float facingAngle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;
        coneTransform.localPosition = new Vector3(0f, 0f, zOffset);
        coneTransform.localRotation = Quaternion.Euler(0f, 0f, facingAngle);

        RebuildMesh(perception.GetEffectiveVisionRange(), perception.VisionAngle);
        UpdateConeColor();
    }

    private void UpdateConeColor()
    {
        if (coneMaterial == null) return;

        Color c = coneColor;
        bool shouldBlink = false;

        if (scout != null && scout.DangerDetected)
        {
            c = dangerColor;
            shouldBlink = true;
        }
        else if (scout != null && IsSearchingForResource())
        {
            c = resourceSearchColor;
            shouldBlink = true;
        }

        if (shouldBlink)
        {
            float pulse = Mathf.Lerp(blinkMinAlpha, c.a, (Mathf.Sin(Time.time * blinkSpeed) + 1f) * 0.5f);
            c.a = pulse;
        }

        coneMaterial.color = c;
    }

    private bool IsSearchingForResource()
    {
        string reason = scout.CurrentReason == null ? string.Empty : scout.CurrentReason.ToLowerInvariant();
        return scout.currentState == ScoutAI.State.SearchFood ||
               scout.currentState == ScoutAI.State.SearchWater ||
               reason.Contains("food") ||
               reason.Contains("water");
    }

    private void RebuildMesh(float range, float angle)
    {
        int vertexCount = segments + 2;
        Vector3[] vertices = new Vector3[vertexCount];
        int[] triangles = new int[segments * 3];

        vertices[0] = Vector3.zero;
        float half = angle * 0.5f;
        for (int i = 0; i <= segments; i++)
        {
            float a = (-half + angle * (i / (float)segments)) * Mathf.Deg2Rad;
            vertices[i + 1] = new Vector3(Mathf.Cos(a) * range, Mathf.Sin(a) * range, 0f);
        }

        for (int i = 0; i < segments; i++)
        {
            int tri = i * 3;
            triangles[tri] = 0;
            triangles[tri + 1] = i + 1;
            triangles[tri + 2] = i + 2;
        }

        coneMesh.Clear();
        coneMesh.vertices = vertices;
        coneMesh.triangles = triangles;
        coneMesh.RecalculateBounds();
    }
}
