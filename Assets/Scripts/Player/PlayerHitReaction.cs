using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(Health), typeof(PlayerController), typeof(PlayerCombat))]
public class PlayerHitReaction : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private PlayerAnimator playerAnimator;
    [SerializeField] private InputActionReference dashAction;

    [Header("Stagger & Mercy I-Frames")]
    [SerializeField] private float defaultStaggerDuration = 0.25f;
    [Tooltip("Invincibility window after taking a hit so enemy crowds cannot stunlock you.")]
    [SerializeField] private float postHitInvincibleDuration = 1.1f;
    [SerializeField] private bool allowDashCancelStagger = true;

    [Header("Stagger Knockback & Gravity")]
    [SerializeField] private float defaultKnockbackSpeed = 5f;
    [SerializeField] private float knockbackDrag = 24f;
    [SerializeField] private float staggerGravity = -30f;

    [Header("States & Restart")]
    [SerializeField] private string hitStateName = "Hit";
    [SerializeField] private string deathStateName = "Die";
    [SerializeField] private float stateCrossFade = 0.06f;
    [SerializeField] private bool allowRKeyRestartOnDeath = true;

    [Header("I-Frame Blink (Optional)")]
    [SerializeField] private Renderer[] blinkRenderers;
    [SerializeField] private float blinkInterval = 0.08f;

    public bool IsStaggered => Time.time < staggerEndTime;
    public bool IsInvincible => Time.time < invincibleUntil;

    private Health health;
    private PlayerController playerController;
    private PlayerCombat playerCombat;
    private CharacterController controller;

    private float staggerEndTime;
    private float invincibleUntil;
    private bool wasStaggered;

    private Vector3 staggerHorizontalVel;
    private float staggerVerticalVel;
    private Coroutine blinkRoutine;

    private void Awake()
    {
        health = GetComponent<Health>();
        playerController = GetComponent<PlayerController>();
        playerCombat = GetComponent<PlayerCombat>();
        controller = GetComponent<CharacterController>();

        if (playerAnimator == null)
            playerAnimator = GetComponentInChildren<PlayerAnimator>();

        if (blinkRenderers == null || blinkRenderers.Length == 0)
            blinkRenderers = GetComponentsInChildren<Renderer>();
    }

    private void OnEnable()
    {
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
        dashAction.SafeEnable();
    }

    private void OnDisable()
    {
        health.OnDamaged -= HandleDamaged;
        health.OnDied -= HandleDied;
        dashAction.SafeDisable();
        SetRenderersVisible(true);
    }

    private void Update()
    {
        if (health.IsDead)
        {
            if (allowRKeyRestartOnDeath && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            return;
        }

        if (IsStaggered)
        {
            // Allow dashing out of hitstun (mercy I-frames remain active)
            if (allowDashCancelStagger && dashAction.PressedThisFrame())
            {
                EndStagger();
                return;
            }

            UpdateStaggerPhysics();
            return;
        }

        if (wasStaggered)
            EndStagger();
    }

    private void UpdateStaggerPhysics()
    {
        if (controller == null || !controller.enabled) return;

        staggerHorizontalVel = Vector3.MoveTowards(staggerHorizontalVel, Vector3.zero, knockbackDrag * Time.deltaTime);

        if (controller.isGrounded && staggerVerticalVel < 0f)
            staggerVerticalVel = -2f;
        else
            staggerVerticalVel += staggerGravity * Time.deltaTime;

        controller.Move((staggerHorizontalVel + Vector3.up * staggerVerticalVel) * Time.deltaTime);
    }

    private void EndStagger()
    {
        wasStaggered = false;
        staggerEndTime = 0f;
        staggerHorizontalVel = Vector3.zero;
        staggerVerticalVel = 0f;

        playerController.enabled = true;
        playerCombat.enabled = true;

        if (playerAnimator != null)
            playerAnimator.ReturnToLocomotion();
    }

    private void HandleDamaged(HitInfo hit)
    {
        if (health.IsDead) return;

        // Grant post-hit mercy invincibility immediately so crowds cannot chain-hit you
        invincibleUntil = Time.time + postHitInvincibleDuration;

        float duration = hit.HitstunDuration > 0f ? hit.HitstunDuration : defaultStaggerDuration;
        staggerEndTime = Time.time + duration;
        wasStaggered = true;

        float kb = hit.HorizontalKnockback > 0f ? hit.HorizontalKnockback : defaultKnockbackSpeed;
        Vector3 pushDir = hit.HitDirection.sqrMagnitude > 0.001f ? hit.HitDirection.normalized : -transform.forward;
        staggerHorizontalVel = pushDir * kb;
        staggerVerticalVel = controller != null && controller.isGrounded ? -2f : 0f;

        playerCombat.CancelAttack(returnToLocomotion: false);
        playerController.enabled = false;
        playerCombat.enabled = false;

        if (playerAnimator != null)
            playerAnimator.PlayState(hitStateName, stateCrossFade, isAttack: false);

        if (blinkRoutine != null) StopCoroutine(blinkRoutine);
        blinkRoutine = StartCoroutine(InvincibilityBlinkRoutine());
    }

    private void HandleDied()
    {
        wasStaggered = false;
        staggerEndTime = 0f;
        invincibleUntil = 0f;

        playerCombat.CancelAttack(returnToLocomotion: false);
        playerController.enabled = false;
        playerCombat.enabled = false;

        if (playerAnimator != null)
            playerAnimator.PlayState(deathStateName, stateCrossFade, isAttack: false);
    }

    private IEnumerator InvincibilityBlinkRoutine()
    {
        bool visible = true;
        while (IsInvincible && !health.IsDead)
        {
            visible = !visible;
            SetRenderersVisible(visible);
            yield return new WaitForSeconds(blinkInterval);
        }

        SetRenderersVisible(true);
        blinkRoutine = null;
    }

    private void SetRenderersVisible(bool visible)
    {
        if (blinkRenderers == null) return;
        for (int i = 0; i < blinkRenderers.Length; i++)
        {
            if (blinkRenderers[i] != null)
                blinkRenderers[i].enabled = visible;
        }
    }
}