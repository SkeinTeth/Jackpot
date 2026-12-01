using UnityEngine;

[CreateAssetMenu(fileName = "NewAttackData", menuName = "Combat/Attack Data")]
public class AttackData : ScriptableObject
{
    [Header("Animation")]
    public string animationStateName = "Attack1";
    public float crossFadeDuration = 0.06f;
    [Tooltip("Safety timeout if OnAttackEnd animation event is not placed yet.")]
    public float fallbackDuration = 0.85f;

    [Header("Combat")]
    public float damage = 15f;
    public AttackData nextComboAttack;

    [Header("Movement & Air Physics")]
    public float forwardImpulse = 3f;
    [Tooltip("Upward velocity for launchers like High Time.")]
    public float verticalImpulse = 0f;
    [Tooltip("If true, launches immediately on attack start instead of waiting for OnLaunchStart event.")]
    public bool launchOnStart = true;
    [Tooltip("Suspends gravity during airborne 1-2-3 swings so you stay in the air.")]
    public bool airHoverWhenAirborne = true;

    [Header("Multi-Hit Flurry & Finisher (e.g., Million Stab)")]
    [Tooltip("If > 0, pulses multi-hits every X seconds during the flurry.")]
    public float multiHitInterval = 0f;
    [Tooltip("Automatic hitbox start time if OnHitboxStart event is not placed on the clip.")]
    public float flurryStartTime = 0.08f;
    [Tooltip("Automatic hitbox end time before the final thrust.")]
    public float flurryEndTime = 0.6f;

    [Space(6)]
    [Tooltip("Triggers a heavy knockback hit at the end of a multi-hit flurry.")]
    public bool hasFinisherHit = false;
    [Tooltip("Seconds after attack start when the final thrust lands (if OnFinisherHit event isn't used).")]
    public float finisherTriggerTime = 0.65f;
    public float finisherDamage = 30f;
    public float finisherHorizontalKnockback = 16f;
    public float finisherVerticalLaunch = 4.5f;
    public float finisherHitstunDuration = 0.75f;
    public float finisherHitstopDuration = 0.065f;

    [Header("Helm Breaker")]
    public bool isHelmBreaker = false;
    public float diveSpeed = 28f;

    [Header("Hitbox Override")]
    public bool overrideHitbox = false;
    public Vector3 hitboxCenter = new Vector3(0f, 1f, 1.2f);
    public Vector3 hitboxSize = new Vector3(1.2f, 1.4f, 2.2f);

    [Header("Hit Reaction")]
    [Tooltip("Horizontal pushback speed applied to the target.")]
    public float horizontalKnockback = 4f;
    [Tooltip("Vertical velocity applied to the target (> 0 launches up, < 0 slams down).")]
    public float verticalLaunch = 0f;
    [Tooltip("Upward velocity applied when hitting an enemy that is already airborne.")]
    public float airJuggleLift = 4.5f;
    [Tooltip("How long (in seconds) the enemy is staggered and cannot act.")]
    public float hitstunDuration = 0.45f;
    [Tooltip("Freeze-frame pause duration on contact.")]
    public float hitstopDuration = 0.045f;

    [Header("Timeframe Branch (e.g., Combo 2 -> Million Stab)")]
    [Tooltip("Optional attack triggered if Attack is pressed inside the branch timeframe.")]
    public AttackData branchAttack;
    [Tooltip("Seconds after this attack starts when the branch timeframe opens.")]
    public float branchWindowStart = 0.42f;
    [Tooltip("Seconds after this attack starts when the branch timeframe closes.")]
    public float branchWindowEnd = 0.78f;
    public bool branchGroundOnly = true;
}