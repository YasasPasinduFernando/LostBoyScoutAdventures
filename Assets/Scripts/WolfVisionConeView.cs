using UnityEngine;

/// <summary>
/// Runtime presentation layer for wolf perception.
/// Draws the wolf vision cone in Game view without changing behaviour.
/// </summary>
[RequireComponent(typeof(WolfAI))]
public class WolfVisionConeView : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private Color patrolColor = new Color(1f, 0.72f, 0.16f, 0.18f);
    [SerializeField] private Color investigateColor = new Color(0.2f, 0.85f, 1f, 0.22f);
    [SerializeField] private Color chaseColor = new Color(1f, 0.12f, 0.08f, 0.28f);
    [SerializeField, Range(8, 96)] private int segments = 36;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 18;
    [SerializeField] private float zOffset = -0.05f;
    [SerializeField] private float blinkSpeed = 4.2f;
    [SerializeField] private float blinkMinAlpha = 0.08f;

    private WolfAI wolf;
    private Mesh coneMesh;
    private Material coneMaterial;
    private Transform coneTransform;

    private void Awake()
    {
        wolf = GetComponent<WolfAI>();

        GameObject coneObject = new GameObject("Wolf Vision Cone");
        coneObject.transform.SetParent(transform, false);
        coneTransform = coneObject.transform;

        MeshFilter meshFilter = coneObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = coneObject.AddComponent<MeshRenderer>();

        coneMesh = new Mesh { name = "Wolf Vision Cone Mesh" };
        meshFilter.sharedMesh = coneMesh;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Standard");

        coneMaterial = new Material(shader != null ? shader : Shader.Find("Standard"));
        coneMaterial.color = patrolColor;
        meshRenderer.sharedMaterial = coneMaterial;
        meshRenderer.sortingLayerName = sortingLayerName;
        meshRenderer.sortingOrder = sortingOrder;
    }

    private void LateUpdate()
    {
        if (wolf == null || coneMesh == null) return;

        Vector2 facing = wolf.CurrentFacing;
        float facingAngle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;

        coneTransform.localPosition = new Vector3(0f, 0f, zOffset);
        coneTransform.localRotation = Quaternion.Euler(0f, 0f, facingAngle);

        RebuildMesh(wolf.CurrentVisionRange, wolf.VisionAngle);
        UpdateConeColor();
    }

    private void UpdateConeColor()
    {
        if (coneMaterial == null) return;

        Color c;
        bool blink = false;

        switch (wolf.currentState)
        {
            case WolfAI.State.Chase:
                c = chaseColor;
                blink = true;
                break;
            case WolfAI.State.Investigate:
                c = investigateColor;
                break;
            default:
                c = patrolColor;
                break;
        }

        if (blink)
        {
            c.a = Mathf.Lerp(blinkMinAlpha, c.a, (Mathf.Sin(Time.time * blinkSpeed) + 1f) * 0.5f);
        }

        coneMaterial.color = c;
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
