using UnityEngine;

[RequireComponent(typeof(EnemyHitReaction), typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Hitbox meleeHitbox;
    [SerializeField] private EnemyAnimator enemyAnimator;

    [Header("Movement & Crowd Separation")]
    [SerializeField] private float moveSpeed = 4.2f;
    [SerializeField] private float turnSpeed = 540f;
    [SerializeField] private float stopDistance = 1.7f;
    [Tooltip("Enemy layer used to keep wave crowds spread out.")]
    [SerializeField] private LayerMask enemyLayer;
    [SerializeField] private float separationRadius = 2.8f;
    [SerializeField] private float separationStrength = 4.5f;
    [Tooltip("Max flank angle (degrees) so enemies curve around the player instead of forming a single line.")]
    [SerializeField] private float maxFlankAngle = 65f;

    [Header("Attack")]
    [SerializeField] private string attackStateName = "Attack";
    [SerializeField] private float attackCrossFade = 0.08f;
    [SerializeField] private float attackRange = 2.1f;
    [SerializeField] private float attackCooldown = 1.4f;
    [SerializeField] private float attackDamage = 10f;
    [Tooltip("How long into the attack windup the enemy keeps rotating toward the player.")]
    [SerializeField] private float trackingDuration = 0.25f;

    [Header("Attack Timing Fallbacks (used if Animation Events are not placed yet)")]
    [SerializeField] private float fallbackHitboxStart = 0.35f;
    [SerializeField] private float fallbackHitboxEnd = 0.55f;
    [SerializeField] private float fallbackAttackDuration = 0.95f;

    

    private const int MaxNeighbors = 16;

    public bool IsAttacking => isAttacking;

    private EnemyHitReaction hitReaction;
    private Health health;
    private HitboxDealer hitboxDealer;
    private Transform playerTarget;
    private Health playerHealth;

    private bool isAttacking;
    private bool hitboxTriggeredThisAttack;
    private float attackStartTime;
    private float nextAttackTime;
    private float personalMoveSpeed;
    private float personalStopDistance;
    private float flankAngleOffset;

    private readonly Collider[] neighborBuffer = new Collider[MaxNeighbors];

    // ---------------- Unity ----------------

    private void Awake()
    {
        hitReaction = GetComponent<EnemyHitReaction>();
        health = GetComponent<Health>();

        if (enemyAnimator == null) enemyAnimator = GetComponentInChildren<EnemyAnimator>();
        if (meleeHitbox != null) hitboxDealer = meleeHitbox.GetComponent<HitboxDealer>();
    }

    private void Start()
    {
        FindPlayer();
        nextAttackTime = Time.time + Random.Range(0.2f, 0.9f);

        // Give each spawned enemy slight behavioral variance so groups fan out naturally
        personalMoveSpeed = moveSpeed * Random.Range(0.88f, 1.12f);
        personalStopDistance = stopDistance + Random.Range(-0.25f, 0.45f);
        flankAngleOffset = Random.Range(-maxFlankAngle, maxFlankAngle);
    }

    private void Update()
    {
        if (health.IsDead)
        {
            CancelAttack();
            hitReaction.SetAIMoveVelocity(Vector3.zero);
            return;
        }

        // Interrupt any active swing if staggered, launched, or mid-air
        if (!hitReaction.CanAct)
        {
            if (isAttacking) CancelAttack();
            hitReaction.SetAIMoveVelocity(Vector3.zero);
            return;
        }

        if (playerTarget == null)
        {
            FindPlayer();
            if (playerTarget == null)
            {
                hitReaction.SetAIMoveVelocity(Vector3.zero);
                return;
            }
        }

        if (playerHealth != null && playerHealth.IsDead)
        {
            if (isAttacking) CancelAttack();
            hitReaction.SetAIMoveVelocity(Vector3.zero);
            return;
        }

        if (isAttacking)
            UpdateAttack();
        else
            UpdateChase();
    }

    // ---------------- States ----------------

    private void UpdateChase()
    {
        Vector3 toPlayer = DirectionUtil.Flat(playerTarget.position - transform.position);
        float distance = toPlayer.magnitude;
        Vector3 directDir = distance > 0.001f ? toPlayer / distance : transform.forward;

        RotateToward(directDir);

        if (distance <= attackRange && Time.time >= nextAttackTime)
        {
            StartAttack();
            return;
        }

        // Curve toward a flank angle while approaching, then straighten out inside attackRange
        float flankWeight = Mathf.Clamp01((distance - attackRange) / 5f);
        Vector3 approachDir = Quaternion.Euler(0f, flankAngleOffset * flankWeight, 0f) * directDir;

        Vector3 separation = ComputeSeparation();

        if (distance > personalStopDistance)
        {
            Vector3 desiredVel = (approachDir + separation) * personalMoveSpeed;
            desiredVel = Vector3.ClampMagnitude(desiredVel, personalMoveSpeed);
            hitReaction.SetAIMoveVelocity(desiredVel);
        }
        else
        {
            // Keep spacing from neighbors and avoid clipping into the player's capsule
            Vector3 backOff = distance < personalStopDistance * 0.75f ? -directDir * 0.6f : Vector3.zero;
            Vector3 holdVel = Vector3.ClampMagnitude((separation + backOff) * personalMoveSpeed, personalMoveSpeed * 0.75f);
            hitReaction.SetAIMoveVelocity(holdVel);
        }
    }

    private void StartAttack()
    {
        isAttacking = true;
        hitboxTriggeredThisAttack = false;
        attackStartTime = Time.time;
        hitReaction.SetAIMoveVelocity(Vector3.zero);

        if (meleeHitbox != null)
        {
            meleeHitbox.Deactivate();
            meleeHitbox.Damage = attackDamage;
        }

        if (enemyAnimator != null)
            enemyAnimator.PlayAttack(attackStateName, attackCrossFade);
    }

    private void UpdateAttack()
    {
        hitReaction.SetAIMoveVelocity(Vector3.zero);
        float elapsed = Time.time - attackStartTime;

        // Track player during early windup, then commit to the swing direction
        if (elapsed <= trackingDuration)
        {
            Vector3 dir = DirectionUtil.FlatDirection(transform.position, playerTarget.position);
            if (dir != Vector3.zero) RotateToward(dir);
        }

        // Fallback hitbox window if Animation Events are not placed yet
        if (!hitboxTriggeredThisAttack && elapsed >= fallbackHitboxStart)
            AnimEvent_HitboxStart();

        if (hitboxTriggeredThisAttack && meleeHitbox != null && meleeHitbox.IsActive && elapsed >= fallbackHitboxEnd)
            AnimEvent_HitboxEnd();

        // Fallback end of attack
        if (elapsed >= fallbackAttackDuration)
            AnimEvent_AttackEnd();
    }

    private void CancelAttack()
    {
        if (!isAttacking) return;

        isAttacking = false;
        hitboxTriggeredThisAttack = false;
        if (meleeHitbox != null) meleeHitbox.Deactivate();
        if (enemyAnimator != null) enemyAnimator.ReturnToLocomotion();
    }

    // ---------------- Animation Event Receivers ----------------

    public void AnimEvent_HitboxStart()
    {
        if (!isAttacking || !hitReaction.CanAct) return;
        hitboxTriggeredThisAttack = true;
        if (meleeHitbox != null) meleeHitbox.Activate();
    }

    public void AnimEvent_HitboxEnd()
    {
        if (meleeHitbox != null) meleeHitbox.Deactivate();
    }

    public void AnimEvent_AttackEnd()
    {
        if (!isAttacking) return;

        isAttacking = false;
        hitboxTriggeredThisAttack = false;
        nextAttackTime = Time.time + attackCooldown;

        if (meleeHitbox != null) meleeHitbox.Deactivate();
        if (enemyAnimator != null) enemyAnimator.ReturnToLocomotion();
    }

    // ---------------- Helpers ----------------

    private void FindPlayer()
    {
        PlayerController pc = FindFirstObjectByType<PlayerController>();
        if (pc != null)
        {
            playerTarget = pc.transform;
            playerHealth = pc.GetComponent<Health>();
        }
    }

    private Vector3 ComputeSeparation()
    {
        if (separationRadius <= 0f) return Vector3.zero;

        // Fall back to all layers if enemyLayer wasn't assigned in the Inspector yet
        int mask = enemyLayer.value != 0 ? enemyLayer.value : ~0;
        int count = Physics.OverlapSphereNonAlloc(
            transform.position, separationRadius, neighborBuffer, mask, QueryTriggerInteraction.Ignore);

        Vector3 push = Vector3.zero;
        for (int i = 0; i < count; i++)
        {
            Transform other = neighborBuffer[i].transform.root;
            if (other == transform) continue;
            if (enemyLayer.value == 0 && other.GetComponentInParent<EnemyAI>() == null) continue;

            Vector3 away = DirectionUtil.Flat(transform.position - other.position);
            float dist = away.magnitude;
            if (dist > 0.001f && dist < separationRadius)
            {
                // Quadratic falloff pushes strongly when two enemies get close
                float factor = 1f - (dist / separationRadius);
                push += (away / dist) * (factor * factor);
            }
        }

        return push * separationStrength;
    }

    private void RotateToward(Vector3 dir)
    {
        if (dir.sqrMagnitude < DirectionUtil.MinSqrMagnitude) return;
        Quaternion target = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
    }
}