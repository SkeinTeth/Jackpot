using UnityEngine;

/// <summary>
/// Drives Animator parameters from PlayerController and forwards animation events to PlayerCombat.
/// </summary>
[RequireComponent(typeof(Animator))]
public class PlayerAnimator : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerController player;
    [SerializeField] private PlayerCombat combat;

    [Header("States & Smoothing")]
    [Tooltip("State to return to after an attack. Must exist in the Animator Controller.")]
    [SerializeField] private string locomotionStateName = "Idle";
    [SerializeField] private float locomotionCrossFade = 0.1f;
    [SerializeField] private float speedDampTime = 0.08f;

    private const int BaseLayer = 0;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int IsGroundedHash = Animator.StringToHash("IsGrounded");
    private static readonly int IsStingeringHash = Animator.StringToHash("IsStingering");
    private static readonly int StingerPhaseHash = Animator.StringToHash("StingerPhase");
    private static readonly int IsAttackingHash = Animator.StringToHash("IsAttacking");

    private Animator animator;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (player == null) player = GetComponentInParent<PlayerController>();
        if (combat == null) combat = GetComponentInParent<PlayerCombat>();
    }

    private void Update()
    {
        if (player == null) return;

        Vector3 velocity = player.Velocity;
        float horizontalSpeed = new Vector2(velocity.x, velocity.z).magnitude;

        animator.SetFloat(SpeedHash, horizontalSpeed, speedDampTime, Time.deltaTime);
        animator.SetBool(IsGroundedHash, player.IsGrounded);
        animator.SetBool(IsStingeringHash, player.IsStingering);
        animator.SetInteger(StingerPhaseHash, (int)player.CurrentStingerPhase);
        animator.SetBool(IsAttackingHash, combat != null && combat.IsAttacking);
    }

    public void PlayState(string stateName, float crossFadeDuration, bool isAttack = true)
    {
        if (string.IsNullOrEmpty(stateName)) return;

        int stateHash = Animator.StringToHash(stateName);
        if (!animator.HasState(BaseLayer, stateHash))
        {
            Debug.LogWarning($"PlayerAnimator: State '{stateName}' not found on layer {BaseLayer} of '{animator.runtimeAnimatorController?.name}'.", this);
            return;
        }

        animator.SetBool(IsAttackingHash, isAttack);
        animator.CrossFadeInFixedTime(stateHash, crossFadeDuration, BaseLayer, 0f);
    }

    public void ReturnToLocomotion()
    {
        animator.SetBool(IsAttackingHash, false);

        if (string.IsNullOrEmpty(locomotionStateName)) return;
        animator.CrossFadeInFixedTime(locomotionStateName, locomotionCrossFade, BaseLayer);
    }

    // ---------------- Animation Events (add these on your attack clips) ----------------
    // Explicit null checks instead of ?. so Unity's destroyed-object check is respected.

    public void OnHitboxStart() { if (combat != null) combat.AnimEvent_HitboxStart(); }
    public void OnHitboxEnd() { if (combat != null) combat.AnimEvent_HitboxEnd(); }
    public void OnComboWindowOpen() { if (combat != null) combat.AnimEvent_ComboWindowOpen(); }
    public void OnBranchWindowOpen() { if (combat != null) combat.AnimEvent_BranchWindowOpen(); }
    public void OnBranchWindowClose() { if (combat != null) combat.AnimEvent_BranchWindowClose(); }
    public void OnLaunchStart() { if (combat != null) combat.AnimEvent_LaunchStart(); }
    public void OnAttackEnd() { if (combat != null) combat.AnimEvent_AttackEnd(); }
    public void OnFinisherHit() { if (combat != null) combat.AnimEvent_FinisherHit(); }
}
