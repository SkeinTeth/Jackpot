using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class MainMenuUI : MonoBehaviour
{
    [Header("Scene Settings")]
    [SerializeField] private string gameplaySceneName = "SampleScene";

    [Header("Menu Panels")]
    [Tooltip("Optional: Assign your main title/buttons container if you want it hidden while Controls is open.")]
    [SerializeField] private GameObject mainMenuPanel;
    [SerializeField] private GameObject controlsPanel;

    [Header("Showcase Character (Optional)")]
    [Tooltip("Leave empty to auto-find the Player in this scene and disable controls.")]
    [SerializeField] private GameObject showcasePlayer;

    [Header("Optional UI")]
    [SerializeField] private TMP_Text bestWaveText;

    private void Awake()
    {
        SetupShowcasePlayer();
    }

    private void Start()
    {
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
        if (controlsPanel != null) controlsPanel.SetActive(false);

        if (bestWaveText != null)
        {
            int best = PlayerPrefs.GetInt(GameFlowUI.BestWavePrefKey, 0);
            bestWaveText.text = best > 0 ? $"Best Wave: {best}" : "Best Wave: -";
        }
    }

    private void Update()
    {
        // Allow pressing Escape to close the Controls panel
        if (controlsPanel != null && controlsPanel.activeSelf
            && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            CloseControls();
        }
    }

    // ---------------- Button Actions ----------------

    public void PlayGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameplaySceneName);
    }

    public void OpenControls()
    {
        if (mainMenuPanel != null) mainMenuPanel.SetActive(false);
        if (controlsPanel != null) controlsPanel.SetActive(true);
    }

    public void CloseControls()
    {
        if (controlsPanel != null) controlsPanel.SetActive(false);
        if (mainMenuPanel != null) mainMenuPanel.SetActive(true);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------- Showcase Setup ----------------

    private void SetupShowcasePlayer()
    {
        if (showcasePlayer == null)
        {
            PlayerController pc = FindFirstObjectByType<PlayerController>();
            if (pc != null) showcasePlayer = pc.gameObject;
        }

        if (showcasePlayer == null) return;

        if (showcasePlayer.TryGetComponent<PlayerController>(out var controller))
            controller.enabled = false;

        if (showcasePlayer.TryGetComponent<PlayerCombat>(out var combat))
            combat.enabled = false;

        if (showcasePlayer.TryGetComponent<PlayerHitReaction>(out var hitReaction))
            hitReaction.enabled = false;

        if (showcasePlayer.TryGetComponent<LockOnSystem>(out var lockOn))
            lockOn.enabled = false;

        if (showcasePlayer.TryGetComponent<CharacterController>(out var cc))
            cc.enabled = false;

        foreach (Hitbox hb in showcasePlayer.GetComponentsInChildren<Hitbox>(true))
        {
            hb.Deactivate();
            hb.enabled = false;
        }

        PlayerAnimator playerAnim = showcasePlayer.GetComponentInChildren<PlayerAnimator>();
        if (playerAnim != null)
            playerAnim.enabled = false;

        Animator anim = showcasePlayer.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.SetFloat("Speed", 0f);
            anim.SetBool("IsGrounded", true);
            anim.SetBool("IsAttacking", false);
        }
    }
}