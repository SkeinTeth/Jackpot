using System;
using UnityEngine;

public class Health : MonoBehaviour, IDamageable
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [SerializeField] private bool destroyOnDeath = false;

    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;
    public bool IsDead { get; private set; }

    /// <summary>(current, max)</summary>
    public event Action<float, float> OnHealthChanged;
    public event Action<HitInfo> OnDamaged;
    public event Action OnDied;

    private LockOnTarget lockOnTarget;
    private PlayerController playerController;
    private PlayerHitReaction playerHitReaction;

    private bool IsInvincible =>
        (playerController != null && playerController.IsInvincible)
        || (playerHitReaction != null && playerHitReaction.IsInvincible);

    private void Awake()
    {
        CurrentHealth = maxHealth;
        lockOnTarget = GetComponent<LockOnTarget>();
        playerController = GetComponent<PlayerController>();
        playerHitReaction = GetComponent<PlayerHitReaction>();
    }

    public void TakeDamage(HitInfo hit)
    {
        if (IsDead || IsInvincible || hit.Damage <= 0f) return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - hit.Damage);
        OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        OnDamaged?.Invoke(hit);

        if (CurrentHealth <= 0f)
            Die();
    }

    private void Die()
    {
        IsDead = true;

        if (lockOnTarget != null)
            lockOnTarget.IsTargetable = false;

        OnDied?.Invoke();

        if (destroyOnDeath)
            Destroy(gameObject);
    }
}