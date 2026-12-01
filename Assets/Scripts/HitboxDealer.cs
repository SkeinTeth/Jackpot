using UnityEngine;

/// <summary>Turns Hitbox hits into damage, knockback, and hitstop on any IDamageable target.</summary>
[RequireComponent(typeof(Hitbox))]
public class HitboxDealer : MonoBehaviour
{
    [Header("Default Hit Reaction (used by Stinger or non-AttackData hitboxes)")]
    [SerializeField] private float defaultHorizontalKnockback = 12f;
    [SerializeField] private float defaultVerticalLaunch = 0f;
    [SerializeField] private float defaultAirJuggleLift = 3f;
    [SerializeField] private float defaultHitstunDuration = 0.55f;
    [SerializeField] private float defaultHitstopDuration = 0.05f;

    private Hitbox hitbox;

    private float horizontalKnockback;
    private float verticalLaunch;
    private float airJuggleLift;
    private float hitstunDuration;
    private float hitstopDuration;

    private void Awake()
    {
        hitbox = GetComponent<Hitbox>();
        ResetHitReaction();
    }

    private void OnEnable()
    {
        hitbox.OnHit += HandleHit;
    }

    private void OnDisable()
    {
        hitbox.OnHit -= HandleHit;
    }

    public void SetHitReaction(AttackData attack)
    {
        if (attack == null)
        {
            ResetHitReaction();
            return;
        }

        horizontalKnockback = attack.horizontalKnockback;
        verticalLaunch = attack.verticalLaunch;
        airJuggleLift = attack.airJuggleLift;
        hitstunDuration = attack.hitstunDuration;
        hitstopDuration = attack.hitstopDuration;
    }
    public void SetCustomHitReaction(float knockback, float launch, float juggleLift, float hitstun, float hitstop)
    {
        horizontalKnockback = knockback;
        verticalLaunch = launch;
        airJuggleLift = juggleLift;
        hitstunDuration = hitstun;
        hitstopDuration = hitstop;
    }

    public void ResetHitReaction()
    {
        horizontalKnockback = defaultHorizontalKnockback;
        verticalLaunch = defaultVerticalLaunch;
        airJuggleLift = defaultAirJuggleLift;
        hitstunDuration = defaultHitstunDuration;
        hitstopDuration = defaultHitstopDuration;
    }

    private void HandleHit(Hitbox source, Collider targetCollider)
    {
        Transform attackerRoot = transform.root;
        if (targetCollider.transform.root == attackerRoot) return;

        IDamageable damageable = targetCollider.GetComponentInParent<IDamageable>();
        if (damageable == null) return;

        Vector3 hitPoint = targetCollider.ClosestPoint(transform.position);
        Vector3 hitDir = DirectionUtil.Flat(targetCollider.transform.position - attackerRoot.position).normalized;
        if (hitDir.sqrMagnitude < 0.001f)
            hitDir = DirectionUtil.Flat(attackerRoot.forward).normalized;

        var hit = new HitInfo
        {
            Damage = source.Damage,
            HitPoint = hitPoint,
            HitDirection = hitDir,
            HorizontalKnockback = horizontalKnockback,
            VerticalLaunch = verticalLaunch,
            AirJuggleLift = airJuggleLift,
            HitstunDuration = hitstunDuration,
            HitstopDuration = hitstopDuration
        };

        damageable.TakeDamage(hit);
        Hitstop.Freeze(hitstopDuration);
    }
}