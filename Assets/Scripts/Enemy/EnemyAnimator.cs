using UnityEngine;

/// <summary>
/// Drives enemy Animator parameters from EnemyHitReaction, EnemyAI, and Health,
/// and forwards Animation Events from attack clips to EnemyAI.
/// </summary>
[RequireComponent(typeof(Animator))]
public class EnemyAnimator : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private EnemyHitReaction hitReaction;
    [SerializeField] private EnemyAI enemyAI;
    [SerializeField] private Health health;

    [Header("States & Smoothing")]
    [SerializeField] private string locomotionStateName = "Idle";
    [SerializeField] private float locomotionCrossFade = 0.12f;
    [SerializeField] private float speedDampTime = 0.08f;

    private const int BaseLayer = 0;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsStunnedHash = Animator.StringToHash("IsStunned");
    private static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");
    private static readonly int IsDeadHash = Animator.StringToHash("IsDead");

    private static readonly int HitTriggerHash = Animator.StringToHash("Hit");
    private static readonly int LaunchTriggerHash = Animator.StringToHash("Launch");
    private static readonly int SlamTriggerHash = Animator.StringToHash("Slam");
    private static readonly int DieTriggerHash = Animator.StringToHash("Die");

    private Animator animator;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (hitReaction == null) hitReaction = GetComponentInParent<EnemyHitReaction>();
        if (enemyAI == null) enemyAI = GetComponentInParent<EnemyAI>();
        if (health == null) health = GetComponentInParent<Health>();
    }

    private void OnEnable()
    {
        if (hitReaction != null)
        {
            hitReaction.OnHitStunStart += HandleHitStunStart;
            hitReaction.OnLaunched += HandleLaunched;
            hitReaction.OnSlammed += HandleSlammed;
        }

        if (health != null)
            health.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        if (hitReaction != null)
        {
            hitReaction.OnHitStunStart -= HandleHitStunStart;
            hitReaction.OnLaunched -= HandleLaunched;
            hitReaction.OnSlammed -= HandleSlammed;
        }

        if (health != null)
            health.OnDied -= HandleDied;
    }

    private void Update()
    {
        if (hitReaction != null)
        {
            Vector3 velocity = hitReaction.Velocity;
            float horizontalSpeed = new Vector2(velocity.x, velocity.z).magnitude;

            animator.SetFloat(SpeedHash, horizontalSpeed, speedDampTime, Time.deltaTime);
            animator.SetBool(IsGroundedHash, hitReaction.IsGrounded);
            animator.SetBool(IsStunnedHash, hitReaction.IsStunned);
        }

        if (enemyAI != null)
            animator.SetBool(IsAttackingHash, enemyAI.IsAttacking);

        if (health != null)
            animator.SetBool(IsDeadHash, health.IsDead);
    }

    public void PlayAttack(string stateName, float crossFadeDuration)
    {
        if (string.IsNullOrEmpty(stateName)) return;

        int stateHash = Animator.StringToHash(stateName);
        if (!animator.HasState(BaseLayer, stateHash))
        {
            Debug.LogWarning($"EnemyAnimator: State '{stateName}' not found on layer {BaseLayer} of '{animator.runtimeAnimatorController?.name}'.", this);
            return;
        }

        animator.SetBool(IsAttackingHash, true);
        animator.CrossFadeInFixedTime(stateHash, crossFadeDuration, BaseLayer, 0f);
    }

    public void ReturnToLocomotion()
    {
        animator.SetBool(IsAttackingHash, false);

        if (string.IsNullOrEmpty(locomotionStateName)) return;
        animator.CrossFadeInFixedTime(locomotionStateName, locomotionCrossFade, BaseLayer);
    }

    // ---------------- Event Handlers ----------------

    private void HandleHitStunStart(HitInfo _)
    {
        if (health != null && health.IsDead) return;
        animator.SetBool(IsAttackingHash, false);
        animator.SetTrigger(HitTriggerHash);
    }

    private void HandleLaunched()
    {
        if (health != null && health.IsDead) return;
        animator.SetBool(IsAttackingHash, false);
        animator.SetTrigger(LaunchTriggerHash);
    }

    private void HandleSlammed()
    {
        if (health != null && health.IsDead) return;
        animator.SetTrigger(SlamTriggerHash);
    }

    private void HandleDied()
    {
        animator.SetBool(IsAttackingHash, false);
        animator.SetBool(IsDeadHash, true);
        animator.SetTrigger(DieTriggerHash);
    }

    // ---------------- Animation Events (place on enemy attack clips) ----------------

    public void OnHitboxStart() { if (enemyAI != null) enemyAI.AnimEvent_HitboxStart(); }
    public void OnHitboxEnd() { if (enemyAI != null) enemyAI.AnimEvent_HitboxEnd(); }
    public void OnAttackEnd() { if (enemyAI != null) enemyAI.AnimEvent_AttackEnd(); }
}