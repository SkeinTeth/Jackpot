using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CombatHUD : MonoBehaviour
{
    [Header("Systems")]
    [SerializeField] private Health playerHealth;
    [SerializeField] private LockOnSystem lockOnSystem;
    [SerializeField] private WaveSpawner waveSpawner;

    [Header("Player Health UI")]
    [SerializeField] private Slider playerHealthSlider;
    [SerializeField] private TMP_Text playerHealthText;

    [Header("Locked Target Health UI")]
    [SerializeField] private GameObject targetHealthRoot;
    [SerializeField] private Slider targetHealthSlider;
    [SerializeField] private TMP_Text targetNameText;

    [Header("Wave UI")]
    [SerializeField] private TMP_Text waveText;
    [SerializeField] private TMP_Text enemiesRemainingText;

    private Health currentTargetHealth;

    private void Awake()
    {
        if (playerHealth == null)
        {
            PlayerController pc = FindFirstObjectByType<PlayerController>();
            if (pc != null) playerHealth = pc.GetComponent<Health>();
        }

        if (lockOnSystem == null)
            lockOnSystem = FindFirstObjectByType<LockOnSystem>();

        if (waveSpawner == null)
            waveSpawner = FindFirstObjectByType<WaveSpawner>();
    }

    private void OnEnable()
    {
        if (playerHealth != null)
            playerHealth.OnHealthChanged += UpdatePlayerHealthUI;

        if (lockOnSystem != null)
            lockOnSystem.OnTargetChanged += HandleLockOnTargetChanged;

        if (waveSpawner != null)
        {
            waveSpawner.OnWaveStarted += HandleWaveStarted;
            waveSpawner.OnEnemyCountChanged += HandleEnemyCountChanged;
        }
    }

    private void OnDisable()
    {
        if (playerHealth != null)
            playerHealth.OnHealthChanged -= UpdatePlayerHealthUI;

        if (lockOnSystem != null)
            lockOnSystem.OnTargetChanged -= HandleLockOnTargetChanged;

        if (waveSpawner != null)
        {
            waveSpawner.OnWaveStarted -= HandleWaveStarted;
            waveSpawner.OnEnemyCountChanged -= HandleEnemyCountChanged;
        }

        UnsubscribeTargetHealth();
    }

    private void Start()
    {
        if (playerHealth != null)
            UpdatePlayerHealthUI(playerHealth.CurrentHealth, playerHealth.MaxHealth);

        HandleLockOnTargetChanged(lockOnSystem != null ? lockOnSystem.Target : null);

        if (waveSpawner != null && waveSpawner.CurrentWave > 0)
        {
            HandleWaveStarted(waveSpawner.CurrentWave, waveSpawner.TotalWaveEnemies);
            HandleEnemyCountChanged(waveSpawner.EnemiesRemaining, waveSpawner.TotalWaveEnemies);
        }
    }

    // ---------------- Player HP ----------------

    private void UpdatePlayerHealthUI(float current, float max)
    {
        if (playerHealthSlider != null)
        {
            playerHealthSlider.maxValue = max;
            playerHealthSlider.value = current;
        }

        if (playerHealthText != null)
            playerHealthText.text = $"{Mathf.CeilToInt(current)} / {Mathf.CeilToInt(max)}";
    }

    // ---------------- Locked Target HP ----------------

    private void HandleLockOnTargetChanged(LockOnTarget newTarget)
    {
        UnsubscribeTargetHealth();

        if (newTarget == null)
        {
            if (targetHealthRoot != null) targetHealthRoot.SetActive(false);
            return;
        }

        currentTargetHealth = newTarget.GetComponentInParent<Health>();
        if (currentTargetHealth == null)
        {
            if (targetHealthRoot != null) targetHealthRoot.SetActive(false);
            return;
        }

        if (targetHealthRoot != null) targetHealthRoot.SetActive(true);
        if (targetNameText != null) targetNameText.text = newTarget.transform.root.name.Replace("(Clone)", "").Trim();

        currentTargetHealth.OnHealthChanged += UpdateTargetHealthUI;
        UpdateTargetHealthUI(currentTargetHealth.CurrentHealth, currentTargetHealth.MaxHealth);
    }

    private void UpdateTargetHealthUI(float current, float max)
    {
        if (targetHealthSlider != null)
        {
            targetHealthSlider.maxValue = max;
            targetHealthSlider.value = current;
        }
    }

    private void UnsubscribeTargetHealth()
    {
        if (currentTargetHealth != null)
        {
            currentTargetHealth.OnHealthChanged -= UpdateTargetHealthUI;
            currentTargetHealth = null;
        }
    }

    // ---------------- Wave Info ----------------

    private void HandleWaveStarted(int waveNumber, int totalEnemies)
    {
        if (waveText != null)
            waveText.text = $"WAVE {waveNumber}";
    }

    private void HandleEnemyCountChanged(int remaining, int total)
    {
        if (enemiesRemainingText != null)
            enemiesRemainingText.text = $"Enemies: {remaining} / {total}";
    }
}