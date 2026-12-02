using System;
using System.Collections;
using UnityEngine;

[RequireComponent(typeof(CharacterController), typeof(Health))]
public class EnemyHitReaction : MonoBehaviour
{
    [Header("Physics")]
    [SerializeField] private float gravity = -30f;
    [SerializeField] private float maxFallSpeed = 30f;
    [SerializeField] private float groundedStickForce = -2f;
    [SerializeField] private float groundKnockbackDrag = 28f;
    [SerializeField] private float airKnockbackDrag = 8f;

    [Header("Air Juggle & Slam")]
    [Tooltip("How long (in seconds) an airborne enemy stops falling after each hit.")]
    [SerializeField] private float airHoverDuration = 0.55f;
    [Tooltip("Extra hitstun added when an airborne enemy slams onto the ground.")]
    [SerializeField] private float groundSlamStunTime = 0.45f;

    [Header("Hit Flash (Optional)")]
    [SerializeField] private Renderer[] flashRenderers;
    [SerializeField] private Color flashColor = Color.white;
    [SerializeField] private float flashDuration = 0.08f;

    // Public state for Enemy Animator & Enemy AI
    public bool IsGrounded { get; private set; }
    public bool IsAirborne => !IsGrounded;
    public bool IsStunned => isStunned || !IsGrounded;
    public bool CanAct => !health.IsDead && !IsStunned;
    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;

    // Events for Enemy Animator & VFX
    public event Action<HitInfo> OnHitStunStart;
    public event Action OnHitStunEnd;
    public event Action OnLaunched;
    public event Action OnSlammed;

    private CharacterController controller;
    private Health health;

    private Vector3 horizontalVelocity;
    private Vector3 aiDesiredVelocity;
    private float verticalVelocity;

    private bool isStunned;
    private bool wasAirborne;
    private bool pendingSlamImpact;
    private float hitstunEndTime;
    private float airHoverEndTime;

    private MaterialPropertyBlock propBlock;
    private Coroutine flashRoutine;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        health = GetComponent<Health>();
        propBlock = new MaterialPropertyBlock();

        if (flashRenderers == null || flashRenderers.Length == 0)
            flashRenderers = GetComponentsInChildren<Renderer>();
    }

    private void OnEnable()
    {
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        health.OnDamaged -= HandleDamaged;
        health.OnDied -= HandleDied;
    }

    private void Update()
    {
        if (controller == null || !controller.enabled) return;
        bool previouslyGrounded = IsGrounded;
        IsGrounded = controller.isGrounded;

        // Detect landing after being launched or slammed
        if (IsGrounded && !previouslyGrounded && wasAirborne)
        {
            wasAirborne = false;
            if (pendingSlamImpact)
            {
                pendingSlamImpact = false;
                TriggerHitstun(groundSlamStunTime);
                OnSlammed?.Invoke();
            }
        }

        // End hitstun timer once back on the ground
        if (isStunned && IsGrounded && Time.time >= hitstunEndTime)
        {
            isStunned = false;
            OnHitStunEnd?.Invoke();
        }

        UpdateHorizontalMotion();
        UpdateVerticalMotion();

        controller.Move(Velocity * Time.deltaTime);
    }

    /// <summary>Called by Enemy AI to move when CanAct is true.</summary>
    public void SetAIMoveVelocity(Vector3 desiredHorizontalVelocity)
    {
        aiDesiredVelocity = desiredHorizontalVelocity;
    }

    private void UpdateHorizontalMotion()
    {
        if (CanAct)
        {
            horizontalVelocity = aiDesiredVelocity;
            return;
        }

        float drag = IsGrounded ? groundKnockbackDrag : airKnockbackDrag;
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, drag * Time.deltaTime);
    }

    private void UpdateVerticalMotion()
    {
        if (IsGrounded && verticalVelocity < 0f)
            verticalVelocity = groundedStickForce;

        verticalVelocity = Mathf.Max(verticalVelocity + gravity * Time.deltaTime, -maxFallSpeed);

        // Completely stop falling mid-air during the hover timeframe (matches PlayerController)
        if (!IsGrounded && isStunned && !pendingSlamImpact && Time.time <= airHoverEndTime)
            verticalVelocity = Mathf.Max(verticalVelocity, 0f);
    }

    private void HandleDamaged(HitInfo hit)
    {
        // Face the incoming blow so hit-react animations align with the attacker
        if (hit.HitDirection.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(-hit.HitDirection);

        horizontalVelocity = hit.HitDirection * hit.HorizontalKnockback;

        if (hit.VerticalLaunch > 0f)
        {
            // Launcher (High Time): lift off the ground and freeze at the peak
            verticalVelocity = hit.VerticalLaunch;
            IsGrounded = false;
            wasAirborne = true;
            pendingSlamImpact = false;
            airHoverEndTime = Time.time + airHoverDuration;
            OnLaunched?.Invoke();
        }
        else if (hit.VerticalLaunch < 0f)
        {
            // Downward slam (Helm Breaker): cancel hover and slam down
            verticalVelocity = hit.VerticalLaunch;
            airHoverEndTime = 0f;
            if (!IsGrounded)
            {
                wasAirborne = true;
                pendingSlamImpact = true;
            }
        }
        else if (!IsGrounded)
        {
            // Air combo hit: stop falling completely and refresh the hover timeframe
            airHoverEndTime = Time.time + airHoverDuration;
            if (hit.AirJuggleLift > 0f)
                verticalVelocity = Mathf.Max(verticalVelocity, hit.AirJuggleLift);
            else if (verticalVelocity < 0f)
                verticalVelocity = 0f;
        }

        TriggerHitstun(hit.HitstunDuration);
        TriggerHitFlash();
    }

    private void HandleDied()
    {
        aiDesiredVelocity = Vector3.zero;
        isStunned = true;
        hitstunEndTime = float.PositiveInfinity;
        enabled = false;
    }

    private void TriggerHitstun(float duration)
    {
        if (duration <= 0f) return;

        isStunned = true;
        hitstunEndTime = Mathf.Max(hitstunEndTime, Time.time + duration);
        OnHitStunStart?.Invoke(default);
    }

    private void TriggerHitFlash()
    {
        if (flashRenderers == null || flashRenderers.Length == 0 || flashDuration <= 0f) return;

        if (flashRoutine != null) StopCoroutine(flashRoutine);
        flashRoutine = StartCoroutine(HitFlashRoutine());
    }

    private IEnumerator HitFlashRoutine()
    {
        SetFlashColor(flashColor);
        yield return new WaitForSecondsRealtime(flashDuration);
        ClearFlashColor();
        flashRoutine = null;
    }

    private void SetFlashColor(Color color)
    {
        foreach (var r in flashRenderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorId, color);
            propBlock.SetColor(ColorId, color);
            r.SetPropertyBlock(propBlock);
        }
    }

    private void ClearFlashColor()
    {
        foreach (var r in flashRenderers)
        {
            if (r == null) continue;
            r.SetPropertyBlock(null);
        }
    }
}