using UnityEngine;

/// <summary>
/// Runtime presentation layer for lion perception.
/// Draws the lion vision cone in Game view without changing behaviour.
/// </summary>
[RequireComponent(typeof(LionAI))]
public class LionVisionConeView : MonoBehaviour
{
    [Header("Visual")]
    [SerializeField] private Color patrolColor = new Color(1f, 0.86f, 0.12f, 0.18f);
    [SerializeField] private Color investigateColor = new Color(1f, 0.48f, 0.12f, 0.24f);
    [SerializeField] private Color chaseColor = new Color(1f, 0.05f, 0.02f, 0.32f);
    [SerializeField, Range(8, 96)] private int segments = 36;
    [SerializeField] private string sortingLayerName = "Default";
    [SerializeField] private int sortingOrder = 19;
    [SerializeField] private float zOffset = -0.05f;
    [SerializeField] private float blinkSpeed = 4.8f;
    [SerializeField] private float blinkMinAlpha = 0.08f;

    private LionAI lion;
    private Mesh coneMesh;
    private Material coneMaterial;
    private Transform coneTransform;

    private void Awake()
    {
        lion = GetComponent<LionAI>();

        GameObject coneObject = new GameObject("Lion Vision Cone");
        coneObject.transform.SetParent(transform, false);
        coneTransform = coneObject.transform;

        MeshFilter meshFilter = coneObject.AddComponent<MeshFilter>();
        MeshRenderer meshRenderer = coneObject.AddComponent<MeshRenderer>();

        coneMesh = new Mesh { name = "Lion Vision Cone Mesh" };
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
        if (lion == null || coneMesh == null) return;

        Vector2 facing = lion.CurrentFacing;
        float facingAngle = Mathf.Atan2(facing.y, facing.x) * Mathf.Rad2Deg;

        coneTransform.localPosition = new Vector3(0f, 0f, zOffset);
        coneTransform.localRotation = Quaternion.Euler(0f, 0f, facingAngle);

        RebuildMesh(lion.CurrentVisionRange, lion.VisionAngle);
        UpdateConeColor();
    }

    private void UpdateConeColor()
    {
        if (coneMaterial == null) return;

        Color c;
        bool blink = false;

        switch (lion.currentState)
        {
            case LionAI.State.Chase:
                c = chaseColor;
                blink = true;
                break;
            case LionAI.State.Investigate:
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
