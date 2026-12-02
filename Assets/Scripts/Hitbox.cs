using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

public class Hitbox : MonoBehaviour
{
    [Header("Shape (local to this object)")]
    [SerializeField] private Vector3 center = new Vector3(0f, 1f, 1.2f);
    [SerializeField] private Vector3 size = new Vector3(1.2f, 1.4f, 2.2f);

    [Header("Hit settings")]
    [SerializeField] private LayerMask hitLayers;
    [SerializeField] private float damage = 10f;

    [Header("Debug visual")]
    [Tooltip("Show this hitbox in the Game view. Also toggled globally with F1.")]
    [SerializeField] private bool showVisual = true;
    [SerializeField] private bool onlyShowWhenActive = true;
    [SerializeField] private Color idleColor = new Color(1f, 0.9f, 0.2f, 0.15f);
    [SerializeField] private Color activeColor = new Color(1f, 0.1f, 0.1f, 0.45f);
    [Tooltip("Optional. Leave empty to use the built-in transparent unlit shader.")]
    [SerializeField] private Material visualMaterial;

    private const int MaxOverlapResults = 32;
    private const int IgnoreRaycastLayer = 2;
    private const string FallbackShaderName = "Sprites/Default"; // unlit, transparent, tintable; works in URP and Built-in
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    // Global toggle for every hitbox visual in the scene (F1)
    public static bool GlobalShowVisuals = false;
    private static int lastToggleFrame = -1;

    public float Damage { get => damage; set => damage = value; }
    public bool IsActive { get; private set; }

    /// <summary>Fired once per target per activation.</summary>
    public event Action<Hitbox, Collider> OnHit;

    private readonly HashSet<Transform> alreadyHit = new HashSet<Transform>();
    private readonly Collider[] buffer = new Collider[MaxOverlapResults];

    private Vector3 defaultCenter;
    private Vector3 defaultSize;

    private Transform visual;
    private Renderer visualRenderer;
    private Material generatedMaterial;
    private MaterialPropertyBlock propBlock;

    private Vector3 WorldCenter => transform.position + transform.rotation * center;

    // ---------------- Unity ----------------

    private void Awake()
    {
        defaultCenter = center;
        defaultSize = size;
        BuildVisual();
        Deactivate();
    }

    private void OnDestroy()
    {
        if (generatedMaterial != null) Destroy(generatedMaterial);
    }

    private void Update()
    {
        HandleGlobalToggle();
        UpdateVisual();
    }

    private void LateUpdate()
    {
        if (IsActive) CheckOverlap();
    }

    // ---------------- Public API ----------------

    public void Activate()
    {
        alreadyHit.Clear();
        IsActive = true;
        CheckOverlap();
    }

    public void Deactivate()
    {
        if (!IsActive) return;
        CheckOverlap(); // final check so the last frame isn't missed
        IsActive = false;
    }
    public void ResetHitTargets()
    {
        alreadyHit.Clear();
        if (IsActive) CheckOverlap();
    }

    public void SetBounds(Vector3 newCenter, Vector3 newSize)
    {
        center = newCenter;
        size = newSize;
    }

    public void ResetBounds()
    {
        center = defaultCenter;
        size = defaultSize;
    }

    // ---------------- Hit detection ----------------

    private void CheckOverlap()
    {
        int count = Physics.OverlapBoxNonAlloc(
            WorldCenter, size * 0.5f, buffer, transform.rotation,
            hitLayers, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            Collider col = buffer[i];
            if (alreadyHit.Add(GetHitOwner(col)))
                OnHit?.Invoke(this, col);
        }
    }

    /// <summary>
    /// The object a collider belongs to, so a target with several colliders is only hit once.
    /// Prefers the rigidbody, then the damageable component, then the hierarchy root.
    /// </summary>
    private static Transform GetHitOwner(Collider col)
    {
        if (col.attachedRigidbody != null) return col.attachedRigidbody.transform;
        if (col.GetComponentInParent<IDamageable>() is Component damageable) return damageable.transform;
        return col.transform.root;
    }

    // ---------------- Debug visual ----------------

    private static void HandleGlobalToggle()
    {
        // The frame guard stops multiple hitboxes toggling the flag back and forth in one frame
        if (lastToggleFrame == Time.frameCount) return;
        if (Keyboard.current == null || !Keyboard.current.f1Key.wasPressedThisFrame) return;

        lastToggleFrame = Time.frameCount;
        GlobalShowVisuals = !GlobalShowVisuals;
    }

    private void BuildVisual()
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = "HitboxVisual";
        go.layer = IgnoreRaycastLayer;
        Destroy(go.GetComponent<Collider>()); // visual only

        visual = go.transform;
        visual.SetParent(transform, false);

        visualRenderer = go.GetComponent<Renderer>();
        visualRenderer.shadowCastingMode = ShadowCastingMode.Off;
        visualRenderer.receiveShadows = false;
        visualRenderer.sharedMaterial = visualMaterial != null ? visualMaterial : CreateFallbackMaterial();

        propBlock = new MaterialPropertyBlock();
        go.SetActive(false);
    }

    private Material CreateFallbackMaterial()
    {
        Shader shader = Shader.Find(FallbackShaderName);
        if (shader == null)
        {
            Debug.LogWarning($"Hitbox: shader '{FallbackShaderName}' not found; assign a Visual Material.", this);
            return null;
        }

        generatedMaterial = new Material(shader) { renderQueue = (int)RenderQueue.Transparent };
        return generatedMaterial;
    }

    private void UpdateVisual()
    {
        if (visual == null) return;

        bool visible = showVisual && GlobalShowVisuals && (!onlyShowWhenActive || IsActive);
        if (visual.gameObject.activeSelf != visible)
            visual.gameObject.SetActive(visible);
        if (!visible) return;

        // Match the hitbox shape every frame so inspector tweaks show up live
        visual.SetLocalPositionAndRotation(center, Quaternion.identity);
        visual.localScale = size;

        visualRenderer.GetPropertyBlock(propBlock);
        propBlock.SetColor(ColorId, IsActive ? activeColor : idleColor);
        visualRenderer.SetPropertyBlock(propBlock);
    }

    // Scene view gizmo (always available, even without the runtime visual)
    private void OnDrawGizmos()
    {
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.color = IsActive ? new Color(1f, 0.1f, 0.1f, 0.9f) : new Color(1f, 0.9f, 0.2f, 0.35f);
        Gizmos.DrawWireCube(center, size);
    }
}
