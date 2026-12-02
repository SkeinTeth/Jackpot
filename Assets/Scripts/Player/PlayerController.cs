using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class PlayerController : MonoBehaviour
{
    public enum StingerPhase { None, Windup, Lunge, Recovery }

    [Header("Input")]
    [SerializeField] private InputActionReference moveAction;
    [SerializeField] private InputActionReference jumpAction;
    [SerializeField] private InputActionReference dashAction;
    [SerializeField] private InputActionReference stingerAction;

    [Header("References")]
    [SerializeField] private LockOnSystem lockOn;
    [SerializeField] private Hitbox stingerHitbox;
    [SerializeField] private PlayerCombat combat;

    [Header("Movement")]
    [SerializeField] private float maxSpeed = 8f;
    [SerializeField] private float acceleration = 60f;
    [SerializeField] private float deceleration = 90f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.6f;
    [SerializeField] private float turnSpeed = 900f; // degrees per second

    [Header("Gravity")]
    [SerializeField] private float gravity = -30f;
    [SerializeField] private float maxFallSpeed = 30f;
    [SerializeField] private float groundedStickForce = -2f;

    [Header("Jump")]
    [SerializeField] private float jumpHeight = 2.2f;
    [SerializeField] private int maxAirJumps = 1;
    [SerializeField] private float coyoteTime = 0.1f;
    [SerializeField] private float jumpBufferTime = 0.12f;
    [SerializeField, Range(0f, 1f)] private float jumpCutMultiplier = 0.5f;

    [Header("Dash")]
    [SerializeField] private float dashDistance = 6f;
    [SerializeField] private float airDashDistance = 5f;
    [SerializeField, Min(0.01f)] private float dashDuration = 0.18f;
    [SerializeField] private float dashCooldown = 0.2f;
    [SerializeField] private float dashInvincibleTime = 0.15f;
    [SerializeField] private int maxAirDashes = 1;

    [Header("Stinger")]
    [SerializeField] private float stingerWindup = 0.12f;
    [SerializeField] private float stingerDistance = 10f;
    [SerializeField, Min(0.01f)] private float stingerLungeDuration = 0.2f;
    [SerializeField] private float stingerRecovery = 0.3f;
    [Tooltip("Ends the lunge this close to a locked target.")]
    [SerializeField] private float stingerStopDistance = 1.4f;
    [SerializeField] private float stingerCooldown = 0.4f;
    [SerializeField] private bool dashCancelsRecovery = true;
    [SerializeField] private bool jumpCancelsRecovery = true;
    [Tooltip("Stinger breaks out of ground and air combos.")]
    [SerializeField] private bool stingerCancelsAttacks = true;
    [Tooltip("If false, an air stinger is only possible as a combo breaker out of an air attack.")]
    [SerializeField] private bool allowAirStingerFromNeutral = false;
    [Tooltip("Air stingers per airtime (resets on landing). Stops infinite air-combo -> stinger loops.")]
    [SerializeField] private int maxAirStingers = 1;
    [Tooltip("Aim-assist range when not locked on.")]
    [SerializeField] private float stingerAssistRange = 12f;
    [Tooltip("Aim-assist cone half-angle around the input direction.")]
    [SerializeField] private float stingerAssistAngle = 50f;
    [Tooltip("Timeframe (in seconds) at the end of Stinger where pressing Attack triggers Million Stab.")]
    [SerializeField] private float stingerMillionStabWindow = 0.35f;

    [Header("Invincibility (I-Frames)")]
    [SerializeField] private bool invincibleDuringDash = true;
    [SerializeField] private bool invincibleDuringAttacks = true;
    [SerializeField] private bool invincibleDuringStinger = true;

    // Grace period before a side collision can end the lunge (avoids ending on the first frame)
    private const float LungeWallStopDelay = 0.05f;

    // Public state (read by Health, PlayerCombat and PlayerAnimator)
    public bool IsGrounded { get; private set; }
    public bool IsDashing { get; private set; }
    public StingerPhase CurrentStingerPhase => stingerPhase;
    public bool IsStingering => stingerPhase != StingerPhase.None;
    public bool CanFollowUpStinger =>
        (stingerPhase == StingerPhase.Recovery && Time.time <= stingerRecoveryStartTime + stingerMillionStabWindow)
        || (stingerPhase == StingerPhase.Lunge && Time.time >= stingerPhaseEndTime - 0.06f);
    public bool IsInvincible =>
        Time.time < invincibleUntil
        || (invincibleDuringDash && IsDashing)
        || (invincibleDuringAttacks && IsAttacking)
        || (invincibleDuringStinger && IsStingering);    public Vector3 Velocity => horizontalVelocity + Vector3.up * verticalVelocity;

    private bool IsAttacking => combat != null && combat.IsAttacking;

    private CharacterController controller;
    private Transform cam;

    private Vector3 horizontalVelocity;
    private float verticalVelocity;

    // Jump
    private float lastGroundedTime = float.NegativeInfinity;
    private float lastJumpPressedTime = float.NegativeInfinity;
    private int airJumpsUsed;

    // Dash
    private Vector3 dashDirection;
    private float dashSpeed;
    private float dashEndTime;
    private float nextDashTime;
    private bool dashIsAerial;
    private int airDashesUsed;
    private float invincibleUntil;

    // Stinger
    private StingerPhase stingerPhase = StingerPhase.None;
    private bool stingerIsAerial;
    private int airStingersUsed;
    private LockOnTarget stingerTarget;
    private Vector3 stingerAimDir;
    private Vector3 stingerDir;
    private float stingerSpeed;
    private float stingerPhaseEndTime;
    private float stingerLungeStartTime;
    private float nextStingerTime;
    private float stingerRecoveryStartTime;

    // ---------------- Unity ----------------

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (combat == null) combat = GetComponent<PlayerCombat>();
        cam = DirectionUtil.FindMainCamera(this);
    }

    private void OnEnable()
    {
        moveAction.SafeEnable();
        jumpAction.SafeEnable();
        dashAction.SafeEnable();
        stingerAction.SafeEnable();
    }

    private void OnDisable()
    {
        moveAction.SafeDisable();
        jumpAction.SafeDisable();
        dashAction.SafeDisable();
        stingerAction.SafeDisable();
    }

    private void Update()
    {
        UpdateGroundState();

        Vector3 moveDir = DirectionUtil.CameraRelative(cam, moveAction.ReadVector2());
        if (jumpAction.PressedThisFrame())
            lastJumpPressedTime = Time.time;

        // Phase timers
        UpdateStingerPhase();
        if (IsDashing && Time.time >= dashEndTime)
            EndDash();

        // Actions
        TryStartDash(moveDir);
        TryStartStinger(moveDir);
        HandleJump();

        // Movement
        UpdateHorizontalVelocity(moveDir);
        UpdateVerticalVelocity();
        Move();
        UpdateRotation(moveDir);
    }

    // ---------------- Update steps ----------------

    private void UpdateGroundState()
    {
        IsGrounded = controller.isGrounded;
        if (!IsGrounded) return;

        lastGroundedTime = Time.time;
        airJumpsUsed = 0;
        airDashesUsed = 0;
        airStingersUsed = 0;
    }

    private void UpdateHorizontalVelocity(Vector3 moveDir)
    {
        if (IsDashing)
        {
            horizontalVelocity = dashDirection * dashSpeed;
        }
        else if (stingerPhase == StingerPhase.Lunge)
        {
            horizontalVelocity = stingerDir * stingerSpeed;
        }
        else if (stingerPhase == StingerPhase.Windup || stingerPhase == StingerPhase.Recovery)
        {
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, Vector3.zero, deceleration * Time.deltaTime);
        }
        else if (IsAttacking)
        {
            horizontalVelocity = combat.CurrentHorizontalVelocity;
        }
        else
        {
            Vector3 targetVelocity = moveDir * maxSpeed;
            float rate = moveDir.sqrMagnitude > DirectionUtil.MinSqrMagnitude ? acceleration : deceleration;
            if (!IsGrounded) rate *= airControl;
            horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, rate * Time.deltaTime);
        }
    }

    private void UpdateVerticalVelocity()
    {
        // Air dash and air stinger (wind-up + lunge) hover
        bool airStingerHover = stingerIsAerial
            && (stingerPhase == StingerPhase.Windup || stingerPhase == StingerPhase.Lunge);

        if ((IsDashing && dashIsAerial) || airStingerHover)
        {
            verticalVelocity = 0f;
            return;
        }

        if (!IsAttacking)
        {
            ApplyGravity();
            return;
        }

        float launch = combat.ConsumeVerticalLaunch();
        if (launch > 0f)
        {
            verticalVelocity = launch;
        }
        else if (combat.IsHelmBreakerDiving)
        {
            verticalVelocity = -combat.HelmBreakerDiveSpeed;
        }
        else
        {
            ApplyGravity();
            if (combat.ShouldAirHover)
                verticalVelocity = Mathf.Max(verticalVelocity, 0f);
        }
    }

    private void ApplyGravity()
    {
        if (IsGrounded && verticalVelocity < 0f)
            verticalVelocity = groundedStickForce;
        verticalVelocity = Mathf.Max(verticalVelocity + gravity * Time.deltaTime, -maxFallSpeed);
    }

    private void Move()
    {
        // One Move call per frame
        CollisionFlags flags = controller.Move(Velocity * Time.deltaTime);

        // Stinger stops when it runs into a wall or an enemy
        if (stingerPhase == StingerPhase.Lunge
            && (flags & CollisionFlags.Sides) != 0
            && Time.time > stingerLungeStartTime + LungeWallStopDelay)
        {
            EndLunge();
        }
    }

    private void UpdateRotation(Vector3 moveDir)
    {
        if (stingerPhase == StingerPhase.Windup)
            RotateToward(GetStingerAimDirection());
        else if (stingerPhase == StingerPhase.Lunge || stingerPhase == StingerPhase.Recovery || IsAttacking)
            return; // direction is committed, no turning
        else if (IsDashing)
            RotateToward(dashDirection);
        else
            RotateToward(moveDir);
    }

    // ---------------- Stinger ----------------

    private void TryStartStinger(Vector3 moveDir)
    {
        if (stingerPhase != StingerPhase.None || IsDashing) return;
        if (Time.time < nextStingerTime || !stingerAction.PressedThisFrame()) return;

        // Combo breaker: stinger cancels any ground or air attack
        bool breaksCombo = IsAttacking;
        if (breaksCombo && !stingerCancelsAttacks) return;

        bool aerial = !IsGrounded;
        if (aerial)
        {
            if (!breaksCombo && !allowAirStingerFromNeutral) return;
            if (airStingersUsed >= maxAirStingers) return;
            airStingersUsed++;
        }

        // Skip the locomotion cross-fade; the Animator goes straight to Stinger via Any State
        if (breaksCombo) combat.CancelAttack(returnToLocomotion: false);

        StartStinger(moveDir, aerial);
    }

    private void StartStinger(Vector3 moveDir, bool aerial)
    {
        stingerIsAerial = aerial;
        if (aerial) verticalVelocity = 0f; // kill any launch / fall so the lunge is flat

        bool hasMoveInput = moveDir.sqrMagnitude > DirectionUtil.MinSqrMagnitude;
        stingerAimDir = hasMoveInput ? moveDir.normalized : DirectionUtil.Flat(transform.forward).normalized;
        stingerTarget = ChooseStingerTarget(hasMoveInput);

        stingerPhase = StingerPhase.Windup;
        stingerPhaseEndTime = Time.time + stingerWindup;
    }

    private LockOnTarget ChooseStingerTarget(bool hasMoveInput)
    {
        if (lockOn == null) return null;

        // Neutral input while locked on: sting straight at the locked target.
        // Holding a direction while locked on: lunge strictly along that direction.
        if (lockOn.HasTarget)
            return hasMoveInput ? null : lockOn.Target;

        // Not locked on: cone aim-assist along input (or facing) direction
        return lockOn.FindInCone(transform.position, stingerAimDir, stingerAssistRange, stingerAssistAngle);
    }

    private void UpdateStingerPhase()
    {
        switch (stingerPhase)
        {
            case StingerPhase.Windup:
                if (Time.time >= stingerPhaseEndTime) BeginLunge();
                break;

            case StingerPhase.Lunge:
                if (Time.time >= stingerPhaseEndTime || ReachedStingerTarget())
                    EndLunge();
                break;

            case StingerPhase.Recovery:
                if (Time.time >= stingerPhaseEndTime)
                {
                    stingerPhase = StingerPhase.None;
                    nextStingerTime = Time.time + stingerCooldown;
                }
                break;
        }
    }

    private void BeginLunge()
    {
        stingerDir = GetStingerAimDirection();
        if (stingerDir.sqrMagnitude > DirectionUtil.MinSqrMagnitude)
            transform.rotation = Quaternion.LookRotation(stingerDir); // snap to the thrust direction

        stingerSpeed = stingerDistance / stingerLungeDuration;
        stingerLungeStartTime = Time.time;
        stingerPhaseEndTime = Time.time + stingerLungeDuration;
        stingerPhase = StingerPhase.Lunge;

        if (stingerHitbox != null) stingerHitbox.Activate();
    }

    private void EndLunge()
    {
        StopStingerMotion();
        stingerPhase = StingerPhase.Recovery;
        stingerRecoveryStartTime = Time.time;
        stingerPhaseEndTime = Time.time + stingerRecovery;
    }

    private void CancelStinger()
    {
        StopStingerMotion();
        stingerPhase = StingerPhase.None;
        nextStingerTime = Time.time + stingerCooldown;
    }
    public void CancelStingerForFollowUp()
    {
        if (stingerPhase == StingerPhase.None) return;
        StopStingerMotion();
        stingerPhase = StingerPhase.None;
        nextStingerTime = Time.time + stingerCooldown;
    }

    private void StopStingerMotion()
    {
        if (stingerHitbox != null) stingerHitbox.Deactivate();
        horizontalVelocity = Vector3.ClampMagnitude(horizontalVelocity, maxSpeed);
    }

    private bool HasValidStingerTarget => stingerTarget != null && stingerTarget.IsTargetable;

    private bool ReachedStingerTarget()
    {
        if (!HasValidStingerTarget) return false;
        Vector3 toTarget = DirectionUtil.Flat(stingerTarget.AimPoint.position - transform.position);
        return toTarget.magnitude <= stingerStopDistance;
    }

    private Vector3 GetStingerAimDirection()
    {
        if (HasValidStingerTarget)
        {
            Vector3 d = DirectionUtil.FlatDirection(transform.position, stingerTarget.AimPoint.position);
            if (d != Vector3.zero) return d;
        }
        return stingerAimDir;
    }

    // ---------------- Jump ----------------

    private void HandleJump()
    {
        // Can't jump out of the wind-up or the lunge itself
        if (stingerPhase == StingerPhase.Windup || stingerPhase == StingerPhase.Lunge) return;
        if (stingerPhase == StingerPhase.Recovery && !jumpCancelsRecovery) return;

        bool buffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
        if (buffered)
        {
            bool canGroundJump = Time.time - lastGroundedTime <= coyoteTime;
            if (canGroundJump)
            {
                Jump();
                lastGroundedTime = float.NegativeInfinity; // consume coyote time
            }
            else if (airJumpsUsed < maxAirJumps)
            {
                Jump();
                airJumpsUsed++;
            }
        }

        // Variable jump height: release early to cut the jump short
        if (jumpAction.ReleasedThisFrame() && verticalVelocity > 0f)
            verticalVelocity *= jumpCutMultiplier;
    }

    private void Jump()
    {
        verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        lastJumpPressedTime = float.NegativeInfinity; // consume buffer

        // Jump cancels dash, stinger and attacks
        if (IsDashing) EndDash();
        if (stingerPhase != StingerPhase.None) CancelStinger();
        if (IsAttacking) combat.CancelAttack();
    }

    // ---------------- Dash ----------------

    private void TryStartDash(Vector3 moveDir)
    {
        // Dash can cancel stinger recovery and attacks
        bool stingerAllowsDash = stingerPhase == StingerPhase.None
            || (stingerPhase == StingerPhase.Recovery && dashCancelsRecovery);

        if (IsDashing || !stingerAllowsDash || Time.time < nextDashTime) return;
        if (!dashAction.PressedThisFrame()) return;

        if (stingerPhase != StingerPhase.None) CancelStinger();
        if (IsAttacking) combat.CancelAttack();
        StartDash(moveDir);
    }

    private void StartDash(Vector3 moveDir)
    {
        bool aerial = !IsGrounded;
        if (aerial && airDashesUsed >= maxAirDashes) return;

        Vector3 dir;
        if (moveDir.sqrMagnitude > DirectionUtil.MinSqrMagnitude)
            dir = moveDir;
        else if (lockOn != null && lockOn.HasTarget)
            dir = -transform.forward; // backstep away from the target
        else
            dir = transform.forward;

        dashDirection = DirectionUtil.Flat(dir).normalized;
        dashSpeed = (aerial ? airDashDistance : dashDistance) / dashDuration;
        dashEndTime = Time.time + dashDuration;
        dashIsAerial = aerial;
        IsDashing = true;
        invincibleUntil = Time.time + dashInvincibleTime;

        if (aerial)
        {
            airDashesUsed++;
            verticalVelocity = 0f;
        }
    }

    private void EndDash()
    {
        IsDashing = false;
        nextDashTime = Time.time + dashCooldown;
        horizontalVelocity = Vector3.ClampMagnitude(horizontalVelocity, maxSpeed);
    }

    // ---------------- Helpers ----------------

    private void RotateToward(Vector3 dir)
    {
        if (dir.sqrMagnitude < DirectionUtil.MinSqrMagnitude) return;
        Quaternion target = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
    }
}
