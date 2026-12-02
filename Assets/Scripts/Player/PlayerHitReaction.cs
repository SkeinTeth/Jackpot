using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Health), typeof(PlayerController), typeof(PlayerCombat))]
public class PlayerHitReaction : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAnimator playerAnimator;

    [Header("Stagger & Death States")]
    [SerializeField] private string hitStateName = "Hit";
    [SerializeField] private string deathStateName = "Die";
    [SerializeField] private float stateCrossFade = 0.06f;
    [SerializeField] private float defaultStaggerDuration = 0.35f;
    [SerializeField] private bool allowRKeyRestartOnDeath = true;

    public bool IsStaggered => Time.time < staggerEndTime;

    private Health health;
    private PlayerController playerController;
    private PlayerCombat playerCombat;
    private float staggerEndTime;

    private void Awake()
    {
        health = GetComponent<Health>();
        playerController = GetComponent<PlayerController>();
        playerCombat = GetComponent<PlayerCombat>();

        if (playerAnimator == null)
            playerAnimator = GetComponentInChildren<PlayerAnimator>();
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
        if (health.IsDead)
        {
            if (allowRKeyRestartOnDeath && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        if (IsStaggered) return;

        // Re-enable control once stagger finishes
        if (!playerController.enabled)
        {
            playerController.enabled = true;
            playerCombat.enabled = true;
        }
    }

    private void HandleDamaged(HitInfo hit)
    {
        if (health.IsDead) return;

        float duration = hit.HitstunDuration > 0f ? hit.HitstunDuration : defaultStaggerDuration;
        staggerEndTime = Mathf.Max(staggerEndTime, Time.time + duration);

        playerCombat.CancelAttack(returnToLocomotion: false);
        playerController.enabled = false;
        playerCombat.enabled = false;

        if (playerAnimator != null)
            playerAnimator.PlayState(hitStateName, stateCrossFade);
    }

    private void HandleDied()
    {
        playerCombat.CancelAttack(returnToLocomotion: false);
        playerController.enabled = false;
        playerCombat.enabled = false;

        if (playerAnimator != null)
            playerAnimator.PlayState(deathStateName, stateCrossFade);
    }
}