using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class GameFlowUI : MonoBehaviour
{
    public const string BestWavePrefKey = "BestWave";

    [Header("References")]
    [SerializeField] private Health playerHealth;
    [SerializeField] private WaveSpawner waveSpawner;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private PlayerCombat playerCombat;

    [Header("Panels")]
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private GameObject pausePanel;

    [Header("Game Over Stats (Optional)")]
    [SerializeField] private TMP_Text waveReachedText;
    [SerializeField] private TMP_Text bestWaveText;

    [Header("Scene & Input")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private InputActionReference pauseAction;
    [SerializeField] private bool lockCursorDuringGameplay = true;

    public bool IsPaused { get; private set; }
    public bool IsGameOver { get; private set; }

    private void Awake()
    {
        if (playerController == null)
            playerController = FindFirstObjectByType<PlayerController>();

        if (playerController != null)
        {
            if (playerHealth == null) playerHealth = playerController.GetComponent<Health>();
            if (playerCombat == null) playerCombat = playerController.GetComponent<PlayerCombat>();
        }

        if (waveSpawner == null)
            waveSpawner = FindFirstObjectByType<WaveSpawner>();
    }

    private void OnEnable()
    {
        pauseAction.SafeEnable();
        if (playerHealth != null)
            playerHealth.OnDied += HandlePlayerDied;
    }

    private void OnDisable()
    {
        pauseAction.SafeDisable();
        if (playerHealth != null)
            playerHealth.OnDied -= HandlePlayerDied;
    }

    private void Start()
    {
        Time.timeScale = 1f;
        IsPaused = false;
        IsGameOver = false;

        if (gameOverPanel != null) gameOverPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);

        SetGameplayCursorState(locked: lockCursorDuringGameplay);
    }

    private void Update()
    {
        if (IsGameOver) return;

        // Keep time frozen while paused even if an active Hitstop timer finishes
        if (IsPaused && Time.timeScale != 0f)
            Time.timeScale = 0f;

        bool pausePressed = (pauseAction != null && pauseAction.PressedThisFrame())
            || (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame);

        if (pausePressed)
        {
            if (IsPaused)
                ResumeGame();
            else
                PauseGame();
        }
    }

    // ---------------- Pause Menu ----------------

    public void PauseGame()
    {
        if (IsGameOver || IsPaused) return;

        IsPaused = true;
        Time.timeScale = 0f;

        SetPlayerInputEnabled(false);
        SetGameplayCursorState(locked: false);

        if (pausePanel != null)
            pausePanel.SetActive(true);
    }

    public void ResumeGame()
    {
        if (!IsPaused) return;

        IsPaused = false;
        Time.timeScale = 1f;

        if (pausePanel != null)
            pausePanel.SetActive(false);

        // Only re-enable player scripts if not currently mid-stagger
        PlayerHitReaction hitReaction = playerController != null
            ? playerController.GetComponent<PlayerHitReaction>()
            : null;
        if (hitReaction == null || !hitReaction.IsStaggered)
            SetPlayerInputEnabled(true);

        SetGameplayCursorState(locked: lockCursorDuringGameplay);
    }

    // ---------------- Game Over ----------------

    private void HandlePlayerDied()
    {
        if (IsGameOver) return;

        IsGameOver = true;
        IsPaused = false;
        Time.timeScale = 1f; // Keep time running so the player's death animation plays

        if (pausePanel != null) pausePanel.SetActive(false);
        if (gameOverPanel != null) gameOverPanel.SetActive(true);

        SetGameplayCursorState(locked: false);
        UpdateGameOverStats();
    }

    private void UpdateGameOverStats()
    {
        int reached = waveSpawner != null ? Mathf.Max(1, waveSpawner.CurrentWave) : 1;
        int best = Mathf.Max(reached, PlayerPrefs.GetInt(BestWavePrefKey, 1));

        PlayerPrefs.SetInt(BestWavePrefKey, best);
        PlayerPrefs.Save();

        if (waveReachedText != null)
            waveReachedText.text = $"Wave Reached: {reached}";

        if (bestWaveText != null)
            bestWaveText.text = $"Best Wave: {best}";
    }

    // ---------------- Scene Buttons ----------------

    public void RestartGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void LoadMainMenu()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(mainMenuSceneName);
    }

    // ---------------- Helpers ----------------

    private void SetPlayerInputEnabled(bool active)
    {
        if (playerController != null) playerController.enabled = active;
        if (playerCombat != null) playerCombat.enabled = active;
    }

    private static void SetGameplayCursorState(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}