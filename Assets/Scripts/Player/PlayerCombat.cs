using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerController))]
public class PlayerCombat : MonoBehaviour
{
    private enum BufferedCommand { None, Normal, HighTime, HelmBreaker, MillionStab }

    [Header("Input")]
    [SerializeField] private InputActionReference attackAction;
    [SerializeField] private InputActionReference moveAction;
    [Tooltip("Optional dedicated button for High Time (ground) and Helm Breaker (air).")]
    [SerializeField] private InputActionReference specialAction;
    [Tooltip("Ctrl + Right Click modifier action for Million Stab.")]
    [SerializeField] private InputActionReference millionStabAction;
    [SerializeField, Range(0.2f, 0.9f)] private float backInputThreshold = 0.5f;
    [SerializeField] private float inputBufferTime = 0.2f;

    

    [Header("Combo Assets")]
    [Tooltip("Chains into Attack2 -> Attack3.")]
    [SerializeField] private AttackData combo1Attack;
    [Tooltip("Chains into Attack1 when airborne.")]
    [SerializeField] private AttackData highTimeAttack;
    [SerializeField] private AttackData helmBreakerAttack;
    [SerializeField] private AttackData millionStabAttack;

    [Header("References")]
    [SerializeField] private LockOnSystem lockOn;
    [SerializeField] private Hitbox meleeHitbox;
    [SerializeField] private PlayerAnimator playerAnimator;

    [Header("Targeting & Physics")]
    [SerializeField] private float attackAssistRange = 6f;
    [SerializeField] private float attackAssistAngle = 60f;
    [SerializeField] private float impulseDeceleration = 35f;
    [SerializeField] private float airHoverMaxFallSpeed = 1.2f;
    [SerializeField] private float helmBreakerLandingDuration = 0.35f;
    [SerializeField] private float helmBreakerHitboxDuration = 0.15f;
    // Under [Header("Targeting & Physics")] in PlayerCombat.cs:
    [Tooltip("How long (in seconds) each air attack suspends falling before gravity resumes.")]
    [SerializeField] private float airHoverDuration = 0.55f;

    // Minimum stick deflection (squared) that counts as directional input
    private const float StickDeadzoneSqr = 0.04f;
    // Grace period before Helm Breaker can detect ground contact (it may start touching the ground)
    private const float HelmBreakerLandingDelay = 0.05f;
    private const float DefaultDiveSpeed = 28f;

    public bool IsAttacking => currentAttack != null;
    public Vector3 CurrentHorizontalVelocity => attackHorizontalVelocity;
    public bool ShouldAirHover => IsAttacking
        && !player.IsGrounded
        && currentAttack.airHoverWhenAirborne
        && !isHelmBreakerDiving
        && Time.time - attackStartTime <= airHoverDuration;
    public float AirHoverMaxFallSpeed => airHoverMaxFallSpeed;
    public bool IsHelmBreakerDiving => isHelmBreakerDiving;
    public float HelmBreakerDiveSpeed => currentAttack != null ? currentAttack.diveSpeed : DefaultDiveSpeed;
    private bool manualBranchWindowOpen;
    private float nextMultiHitTime;
    

    private PlayerController player;
    private Transform cam;

    private AttackData currentAttack;
    private bool comboWindowOpen;
    private bool specialCancelOpen;
    private bool isHelmBreakerDiving;
    private bool helmBreakerLanded;
    private float attackStartTime;
    private float helmBreakerLandTime;
    private HitboxDealer meleeHitboxDealer;

    private BufferedCommand bufferedCommand = BufferedCommand.None;
    private float bufferedCommandTime = float.NegativeInfinity;

    private Vector3 attackHorizontalVelocity;
    private float pendingVerticalLaunch;
    private bool finisherTriggered;
    private float finisherTriggeredTime;

    // ---------------- Unity ----------------

    private void Awake()
    {
        player = GetComponent<PlayerController>();
        cam = DirectionUtil.FindMainCamera(this);
        if (meleeHitbox != null) meleeHitboxDealer = meleeHitbox.GetComponent<HitboxDealer>();
    }

    private void OnEnable()
    {
        attackAction.SafeEnable();
        moveAction.SafeEnable();
        specialAction.SafeEnable();
        millionStabAction.SafeEnable();
    }

    private void OnDisable()
    {
        attackAction.SafeDisable();
        moveAction.SafeDisable();
        specialAction.SafeDisable();
        millionStabAction.SafeDisable();
    }

    private void Update()
    {
        ReadCombatInputs();

        if (!IsAttacking)
        {
            TryStartFromNeutral();
            return;
        }

        float elapsed = Time.time - attackStartTime;

        // Decay horizontal step impulse
        attackHorizontalVelocity = Vector3.MoveTowards(
            attackHorizontalVelocity, Vector3.zero, impulseDeceleration * Time.deltaTime);

        // Multi-hit flurry handling (e.g., Million Stab)
        if (currentAttack.multiHitInterval > 0f && !finisherTriggered)
        {
            // Activate flurry hitbox once flurryStartTime is reached
            if (meleeHitbox != null && !meleeHitbox.IsActive
                && elapsed >= currentAttack.flurryStartTime && elapsed < currentAttack.flurryEndTime)
            {
                meleeHitbox.Activate();
                nextMultiHitTime = Time.time + currentAttack.multiHitInterval;
            }

            // Pulse Deactivate -> Activate every multiHitInterval so each stab re-hits cleanly
            if (meleeHitbox != null && meleeHitbox.IsActive && elapsed < currentAttack.flurryEndTime
                && Time.time >= nextMultiHitTime)
            {
                meleeHitbox.Deactivate();
                meleeHitbox.Activate();
                nextMultiHitTime = Time.time + currentAttack.multiHitInterval;
            }

            // Pause hitbox briefly between flurry end and the final thrust
            if (meleeHitbox != null && meleeHitbox.IsActive && elapsed >= currentAttack.flurryEndTime)
            {
                meleeHitbox.Deactivate();
            }
        }

        // Trigger the final blow that blasts the enemy away
        if (currentAttack.hasFinisherHit && !finisherTriggered && elapsed >= currentAttack.finisherTriggerTime)
        {
            TriggerFinisherHit();
        }

        // Cleanly close the finisher hitbox 0.15s after the final thrust lands
        if (finisherTriggered && meleeHitbox != null && meleeHitbox.IsActive
            && Time.time >= finisherTriggeredTime + 0.15f)
        {
            meleeHitbox.Deactivate();
        }

        // Helm Breaker ground impact detection
        if (isHelmBreakerDiving && player.IsGrounded && Time.time > attackStartTime + HelmBreakerLandingDelay)
            HandleHelmBreakerLanded();

        // Fallback combo window if OnComboWindowOpen animation event is not placed yet
        if (!isHelmBreakerDiving && !comboWindowOpen && elapsed >= currentAttack.fallbackDuration * 0.45f)
        {
            comboWindowOpen = true;
            specialCancelOpen = true;
        }

        TryContinueCombo();

        // Safety fallback if OnAttackEnd is missing (skip while diving toward the ground)
        if (IsAttacking && !isHelmBreakerDiving && elapsed >= currentAttack.fallbackDuration)
            FinishAttack();
    }
    private void TriggerFinisherHit()
    {
        if (!IsAttacking || finisherTriggered) return;

        finisherTriggered = true;
        finisherTriggeredTime = Time.time;
        specialCancelOpen = true;
        attackHorizontalVelocity = transform.forward * 3.5f;

        if (meleeHitbox != null)
        {
            meleeHitbox.Deactivate();
            meleeHitbox.Damage = currentAttack.finisherDamage;
            if (meleeHitboxDealer != null)
            {
                meleeHitboxDealer.SetCustomHitReaction(
                    currentAttack.finisherHorizontalKnockback,
                    currentAttack.finisherVerticalLaunch,
                    0f,
                    currentAttack.finisherHitstunDuration,
                    currentAttack.finisherHitstopDuration);
            }

            meleeHitbox.Activate();
        }
    }
    public void AnimEvent_FinisherHit()
    {
        TriggerFinisherHit();
    }

    // ---------------- Input buffering ----------------

    private void ReadCombatInputs()
    {
        bool ctrlHeld = Keyboard.current != null && Keyboard.current.ctrlKey.isPressed;

        bool millionStabPressed = millionStabAction.PressedThisFrame();
        bool attackPressed = !ctrlHeld && attackAction.PressedThisFrame();
        bool specialPressed = !ctrlHeld && specialAction.PressedThisFrame();

        if (!millionStabPressed && !attackPressed && !specialPressed) return;

        if (millionStabPressed)
        {
            BufferCommand(BufferedCommand.MillionStab);
            return;
        }

        if (specialPressed || IsHoldingBackFromLockedTarget())
        {
            if (player.IsGrounded && highTimeAttack != null)
            {
                BufferCommand(BufferedCommand.HighTime);
                return;
            }
            if (!player.IsGrounded && helmBreakerAttack != null)
            {
                BufferCommand(BufferedCommand.HelmBreaker);
                return;
            }
        }

        if (attackPressed)
            BufferCommand(BufferedCommand.Normal);
    }

    private void BufferCommand(BufferedCommand cmd)
    {
        bufferedCommand = cmd;
        bufferedCommandTime = Time.time;
    }

    /// <summary>True if a buffered command exists, hasn't expired, and the player is free to act.</summary>
    private bool HasUsableBufferedCommand()
    {
        if (bufferedCommand == BufferedCommand.None) return false;

        if (Time.time - bufferedCommandTime > inputBufferTime)
        {
            bufferedCommand = BufferedCommand.None;
            return false;
        }

        return !player.IsDashing && (!player.IsStingering || player.CanFollowUpStinger);
    }

    // Starting from idle / run / fall
    private void TryStartFromNeutral()
    {
        if (!HasUsableBufferedCommand()) return;

        // End of Stinger timeframe (Ctrl + Right Click) -> Million Stab
        if (bufferedCommand == BufferedCommand.MillionStab)
        {
            if (player.CanFollowUpStinger && millionStabAttack != null)
            {
                player.CancelStingerForFollowUp();
                TryConsumeAndStart(millionStabAttack);
            }
            return;
        }

        switch (bufferedCommand)
        {
            case BufferedCommand.HighTime when player.IsGrounded:
                TryConsumeAndStart(highTimeAttack);
                break;
            case BufferedCommand.HelmBreaker when !player.IsGrounded:
                TryConsumeAndStart(helmBreakerAttack);
                break;
            case BufferedCommand.Normal:
                TryConsumeAndStart(combo1Attack);
                break;
        }
    }

    // Mid-attack: special cancels, then the standard combo chain
    private void TryContinueCombo()
    {
        if (!HasUsableBufferedCommand()) return;

        if (specialCancelOpen)
        {
            if (bufferedCommand == BufferedCommand.HighTime && player.IsGrounded
                && currentAttack != highTimeAttack && TryConsumeAndStart(highTimeAttack))
                return;

            if (bufferedCommand == BufferedCommand.HelmBreaker && !player.IsGrounded
                && !currentAttack.isHelmBreaker && TryConsumeAndStart(helmBreakerAttack))
                return;
        }

        // Mid-Combo 2 timeframe (Ctrl + Right Click) -> Million Stab
        if (bufferedCommand == BufferedCommand.MillionStab && IsInBranchTimeframe())
        {
            AttackData branch = currentAttack.branchAttack != null ? currentAttack.branchAttack : millionStabAttack;
            if (TryConsumeAndStart(branch))
                return;
        }

        // Standard combo chain (Attack 1 -> Attack 2 -> Attack 3)
        if (comboWindowOpen && bufferedCommand == BufferedCommand.Normal)
            TryConsumeAndStart(currentAttack.nextComboAttack);
    }

    private bool TryConsumeAndStart(AttackData attack)
    {
        if (attack == null) return false;
        bufferedCommand = BufferedCommand.None;
        StartAttack(attack);
        return true;
    }

    // ---------------- Attack lifecycle ----------------

    private void StartAttack(AttackData attack)
    {
        ConfigureHitbox(attack);

        currentAttack = attack;
        comboWindowOpen = false;
        specialCancelOpen = false;
        helmBreakerLanded = false;
        manualBranchWindowOpen = false;
        finisherTriggered = false;
        finisherTriggeredTime = 0f;
        isHelmBreakerDiving = attack.isHelmBreaker;
        attackStartTime = Time.time;

        // Snap facing toward locked target, cone assist, or movement direction
        Vector3 aimDir = ResolveAttackDirection();
        if (aimDir.sqrMagnitude > DirectionUtil.MinSqrMagnitude)
            transform.rotation = Quaternion.LookRotation(aimDir);

        attackHorizontalVelocity = isHelmBreakerDiving ? Vector3.zero : transform.forward * attack.forwardImpulse;

        if (attack.verticalImpulse > 0f && attack.launchOnStart)
            pendingVerticalLaunch = attack.verticalImpulse;

        if (playerAnimator != null)
            playerAnimator.PlayState(attack.animationStateName, attack.crossFadeDuration);
    }

    private void ConfigureHitbox(AttackData attack)
    {
        if (meleeHitbox == null) return;

        meleeHitbox.Deactivate();
        meleeHitbox.Damage = attack.damage;
        if (meleeHitboxDealer != null) meleeHitboxDealer.SetHitReaction(attack);

        if (attack.overrideHitbox)
            meleeHitbox.SetBounds(attack.hitboxCenter, attack.hitboxSize);
        else
            meleeHitbox.ResetBounds();
    }

    private void HandleHelmBreakerLanded()
    {
        isHelmBreakerDiving = false;
        helmBreakerLanded = true;
        helmBreakerLandTime = Time.time;
        attackHorizontalVelocity = Vector3.zero;

        // Ground slam hitbox triggers on landing
        if (meleeHitbox != null) meleeHitbox.Activate();
    }

    public float ConsumeVerticalLaunch()
    {
        float v = pendingVerticalLaunch;
        pendingVerticalLaunch = 0f;
        return v;
    }

    /// <param name="returnToLocomotion">
    /// False when cancelling into another move that drives the Animator itself (e.g. Stinger).
    /// </param>
    public void CancelAttack(bool returnToLocomotion = true)
    {
        if (IsAttacking) FinishAttack(returnToLocomotion);
    }

    private void FinishAttack(bool returnToLocomotion = true)
    {
        if (meleeHitbox != null)
        {
            meleeHitbox.Deactivate();
            meleeHitbox.ResetBounds();
            if (meleeHitboxDealer != null) meleeHitboxDealer.ResetHitReaction();
        }

        currentAttack = null;
        comboWindowOpen = false;
        specialCancelOpen = false;
        isHelmBreakerDiving = false;
        helmBreakerLanded = false;
        manualBranchWindowOpen = false;
        finisherTriggered = false;
        finisherTriggeredTime = 0f;
        attackHorizontalVelocity = Vector3.zero;
        pendingVerticalLaunch = 0f; // don't let an unconsumed launch fire on the next attack

        if (returnToLocomotion && playerAnimator != null)
            playerAnimator.ReturnToLocomotion();
    }
    private bool IsInBranchTimeframe()
    {
        if (currentAttack == null) return false;
        if (currentAttack.branchAttack == null && millionStabAttack == null) return false;
        if (currentAttack.branchGroundOnly && !player.IsGrounded) return false;
        if (manualBranchWindowOpen) return true;

        float elapsed = Time.time - attackStartTime;
        return elapsed >= currentAttack.branchWindowStart && elapsed <= currentAttack.branchWindowEnd;
    }

    // ---------------- Animation Event Receivers ----------------

    public void AnimEvent_HitboxStart()
    {
        if (!IsAttacking) return;

        nextMultiHitTime = Time.time + currentAttack.multiHitInterval;
        specialCancelOpen = true;

        // Helm Breaker activates its hitbox on ground impact instead of mid-air startup
        if (currentAttack.isHelmBreaker && !helmBreakerLanded) return;

        if (meleeHitbox != null) meleeHitbox.Activate();
    }

    public void AnimEvent_HitboxEnd()
    {
        // Prevent single-hit clip events from shutting down an active multi-hit flurry early
        if (IsAttacking && currentAttack.multiHitInterval > 0f && !finisherTriggered) return;

        if (meleeHitbox != null) meleeHitbox.Deactivate();
    }

    public void AnimEvent_ComboWindowOpen()
    {
        if (!IsAttacking) return;
        comboWindowOpen = true;
        specialCancelOpen = true;
    }

    public void AnimEvent_LaunchStart()
    {
        if (!IsAttacking || currentAttack.verticalImpulse <= 0f) return;
        pendingVerticalLaunch = currentAttack.verticalImpulse;
        specialCancelOpen = true;
    }

    public void AnimEvent_AttackEnd()
    {
        FinishAttack();
    }
    public void AnimEvent_BranchWindowOpen() { if (IsAttacking) manualBranchWindowOpen = true; }
    public void AnimEvent_BranchWindowClose() { manualBranchWindowOpen = false; }

    // ---------------- Helpers ----------------

    /// <summary>Camera-relative move direction, or zero if the stick is inside the deadzone.</summary>
    private Vector3 GetMoveDirection()
    {
        Vector2 input = moveAction.ReadVector2();
        if (input.sqrMagnitude <= StickDeadzoneSqr) return Vector3.zero;
        return DirectionUtil.CameraRelative(cam, input).normalized;
    }

    private bool IsHoldingBackFromLockedTarget()
    {
        if (lockOn == null || !lockOn.HasTarget) return false;

        Vector3 moveDir = GetMoveDirection();
        if (moveDir == Vector3.zero) return false;

        Vector3 toTarget = DirectionUtil.FlatDirection(transform.position, lockOn.TargetPosition);
        if (toTarget == Vector3.zero) return false;

        return Vector3.Dot(moveDir, toTarget) <= -backInputThreshold;
    }

    private Vector3 ResolveAttackDirection()
    {
        // 1. Locked target
        if (lockOn != null && lockOn.HasTarget)
        {
            Vector3 toTarget = DirectionUtil.FlatDirection(transform.position, lockOn.TargetPosition);
            if (toTarget != Vector3.zero) return toTarget;
        }

        // 2. Input direction (or current facing)
        Vector3 dir = GetMoveDirection();
        if (dir == Vector3.zero) dir = transform.forward;

        // 3. Cone aim-assist along that direction
        if (lockOn != null)
        {
            LockOnTarget assisted = lockOn.FindInCone(transform.position, dir, attackAssistRange, attackAssistAngle);
            if (assisted != null)
            {
                Vector3 toAssisted = DirectionUtil.FlatDirection(transform.position, assisted.AimPoint.position);
                if (toAssisted != Vector3.zero) return toAssisted;
            }
        }

        return DirectionUtil.Flat(dir).normalized;
    }
}
