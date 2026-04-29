using UnityEngine;

/// <summary>
/// Presentation-only rain setup for a ParticleSystem.
/// Keeps rain looking like thin falling streaks instead of large square blocks.
/// </summary>
[RequireComponent(typeof(ParticleSystem))]
public class RainEffectView : MonoBehaviour
{
    [Header("Rain Look")]
    [SerializeField] private Color rainColor = new Color(0.55f, 0.85f, 1f, 0.55f);
    [SerializeField] private float dropSize = 0.035f;
    [SerializeField] private float dropSpeed = 12f;
    [SerializeField] private float dropLifetime = 1.2f;
    [SerializeField] private float dropsPerSecond = 360f;
    [SerializeField] private float slantDegrees = -12f;

    [Header("Camera Coverage")]
    [SerializeField] private bool followCamera = true;
    [SerializeField] private float topOffset = 1.5f;
    [SerializeField] private float coveragePadding = 4f;

    private ParticleSystem particles;
    private ParticleSystem.ShapeModule shape;
    private Camera mainCamera;

    private void Awake()
    {
        particles = GetComponent<ParticleSystem>();
        mainCamera = Camera.main;
        ConfigureParticles();
    }

    private void LateUpdate()
    {
        if (!followCamera) return;
        if (mainCamera == null) mainCamera = Camera.main;
        if (mainCamera == null || !mainCamera.orthographic) return;

        float height = mainCamera.orthographicSize * 2f;
        float width = height * mainCamera.aspect;
        Vector3 camPos = mainCamera.transform.position;

        transform.position = new Vector3(camPos.x, camPos.y + height * 0.5f + topOffset, 0f);
        shape.scale = new Vector3(width + coveragePadding, 1f, 1f);
    }

    private void ConfigureParticles()
    {
        ParticleSystem.MainModule main = particles.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = dropLifetime;
        main.startSpeed = dropSpeed;
        main.startSize = dropSize;
        main.startColor = rainColor;
        main.gravityModifier = 0f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 2000;

        ParticleSystem.EmissionModule emission = particles.emission;
        emission.enabled = true;
        emission.rateOverTime = dropsPerSecond;

        shape = particles.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(18f, 1f, 1f);
        shape.rotation = new Vector3(0f, 0f, slantDegrees);

        ParticleSystem.VelocityOverLifetimeModule velocity = particles.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(Mathf.Sin(slantDegrees * Mathf.Deg2Rad) * dropSpeed);
        velocity.y = new ParticleSystem.MinMaxCurve(-dropSpeed);

        ParticleSystemRenderer renderer = particles.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 3.8f;
        renderer.velocityScale = 0.25f;
        renderer.sortingOrder = 80;

        Shader shader = Shader.Find("Particles/Standard Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader != null)
        {
            Material material = new Material(shader);
            material.color = rainColor;
            renderer.sharedMaterial = material;
        }
    }
}
