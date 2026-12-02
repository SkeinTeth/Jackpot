using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class WaveSpawner : MonoBehaviour
{
    [Header("Wave Settings")]
    [SerializeField] private GameObject[] enemyPrefabs;
    [SerializeField, Min(1)] private int minEnemiesPerWave = 10;
    [SerializeField, Min(1)] private int maxEnemiesPerWave = 20;
    [SerializeField] private float initialStartDelay = 1.5f;
    [SerializeField] private float timeBetweenWaves = 2.5f;
    [SerializeField] private float minDistanceBetweenSpawns = 3.5f;

    [Header("Brotato Spawn Pacing")]
    [Tooltip("How many enemies spawn together per burst.")]
    [SerializeField, Min(1)] private int spawnBatchSize = 4;
    [Tooltip("Delay between spawn bursts within the same wave.")]
    [SerializeField] private float delayBetweenBatches = 0.6f;
    [Tooltip("Optional ground marker prefab shown before an enemy pops in.")]
    [SerializeField] private GameObject spawnTelegraphPrefab;
    [Tooltip("Warning time before the enemy materializes at the telegraph.")]
    [SerializeField] private float telegraphDuration = 0.8f;

    [Header("Spawn Area")]
    [SerializeField] private Transform player;
    [SerializeField] private Transform arenaCenter;
    [SerializeField] private float arenaRadius = 18f;
    [Tooltip("Prevents enemies from spawning directly on top of the player.")]
    [SerializeField] private float minDistanceFromPlayer = 5f;
    [SerializeField] private LayerMask groundLayer = ~0;
    [Tooltip("Optional fixed spawn points. Leave empty to pick random points inside Arena Radius.")]
    [SerializeField] private Transform[] customSpawnPoints;

    [Header("Corpse Cleanup")]
    [Tooltip("Seconds before a dead enemy object is destroyed (used when Health.destroyOnDeath is false).")]
    [SerializeField] private float corpseCleanupDelay = 2f;

    // Public state for HUD / GameManager
    public int CurrentWave { get; private set; }
    public int TotalWaveEnemies { get; private set; }
    public int EnemiesRemaining => unspawnedInWave + aliveEnemies.Count;
    public IReadOnlyCollection<Health> AliveEnemies => aliveEnemies;
    public bool IsWaveActive { get; private set; }

    /// <summary>(waveNumber, totalEnemies)</summary>
    public event Action<int, int> OnWaveStarted;
    /// <summary>(waveNumber)</summary>
    public event Action<int> OnWaveCompleted;
    /// <summary>(remaining, total)</summary>
    public event Action<int, int> OnEnemyCountChanged;

    private readonly HashSet<Health> aliveEnemies = new HashSet<Health>();
    private readonly List<Vector3> waveSpawnPositions = new List<Vector3>();
    private int unspawnedInWave;
    private Coroutine waveLoopRoutine;

    private void OnValidate()
    {
        if (maxEnemiesPerWave < minEnemiesPerWave)
            maxEnemiesPerWave = minEnemiesPerWave;
    }

    private void Start()
    {
        if (arenaCenter == null) arenaCenter = transform;
        if (player == null)
        {
            var pc = FindFirstObjectByType<PlayerController>();
            if (pc != null) player = pc.transform;
        }

        waveLoopRoutine = StartCoroutine(EndlessWaveLoop());
    }

    private IEnumerator EndlessWaveLoop()
    {
        yield return new WaitForSeconds(initialStartDelay);

        while (true)
        {
            CurrentWave++;
            TotalWaveEnemies = UnityEngine.Random.Range(minEnemiesPerWave, maxEnemiesPerWave + 1);
            unspawnedInWave = TotalWaveEnemies;
            IsWaveActive = true;

            OnWaveStarted?.Invoke(CurrentWave, TotalWaveEnemies);
            OnEnemyCountChanged?.Invoke(EnemiesRemaining, TotalWaveEnemies);

            // Spawn the wave in staggered bursts
            yield return StartCoroutine(SpawnWaveEnemies(TotalWaveEnemies));

            // Wait until every enemy in this wave has been killed
            yield return new WaitUntil(() => EnemiesRemaining <= 0);

            IsWaveActive = false;
            OnWaveCompleted?.Invoke(CurrentWave);

            yield return new WaitForSeconds(timeBetweenWaves);
        }
    }

    private IEnumerator SpawnWaveEnemies(int count)
    {
        int spawnedSoFar = 0;

        while (spawnedSoFar < count)
        {
            int batchCount = Mathf.Min(spawnBatchSize, count - spawnedSoFar);

            for (int i = 0; i < batchCount; i++)
            {
                Vector3 spawnPos = GetValidSpawnPosition();
                GameObject prefab = PickRandomEnemyPrefab();
                if (prefab != null)
                    StartCoroutine(TelegraphAndSpawnRoutine(prefab, spawnPos));

                spawnedSoFar++;
            }

            if (spawnedSoFar < count)
                yield return new WaitForSeconds(delayBetweenBatches);
        }
    }

    private IEnumerator TelegraphAndSpawnRoutine(GameObject prefab, Vector3 position)
    {
        GameObject telegraph = null;
        if (spawnTelegraphPrefab != null && telegraphDuration > 0f)
        {
            telegraph = Instantiate(spawnTelegraphPrefab, position + Vector3.up * 0.03f, Quaternion.identity);
            yield return new WaitForSeconds(telegraphDuration);
            if (telegraph != null) Destroy(telegraph);
        }

        Quaternion facing = Quaternion.identity;
        if (player != null)
        {
            Vector3 toPlayer = DirectionUtil.FlatDirection(position, player.position);
            if (toPlayer != Vector3.zero)
                facing = Quaternion.LookRotation(toPlayer);
        }

        GameObject enemyObj = Instantiate(prefab, position, facing);
        unspawnedInWave = Mathf.Max(0, unspawnedInWave - 1);

        Health enemyHealth = enemyObj.GetComponentInChildren<Health>();
        if (enemyHealth != null)
        {
            aliveEnemies.Add(enemyHealth);
            enemyHealth.OnDied += () => HandleEnemyDied(enemyHealth);
        }
        else
        {
            Debug.LogWarning($"WaveSpawner: Spawned '{prefab.name}' has no Health component; wave count may stall.", enemyObj);
        }

        OnEnemyCountChanged?.Invoke(EnemiesRemaining, TotalWaveEnemies);
    }

    private void HandleEnemyDied(Health enemyHealth)
    {
        if (!aliveEnemies.Remove(enemyHealth)) return;

        OnEnemyCountChanged?.Invoke(EnemiesRemaining, TotalWaveEnemies);

        if (enemyHealth == null) return;

        // Disable CharacterController immediately so corpses don't block player movement or Stinger
        if (enemyHealth.TryGetComponent<CharacterController>(out var cc))
            cc.enabled = false;

        if (corpseCleanupDelay > 0f)
            Destroy(enemyHealth.gameObject, corpseCleanupDelay);
    }

    private GameObject PickRandomEnemyPrefab()
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0)
        {
            Debug.LogError("WaveSpawner: No enemy prefabs assigned!", this);
            return null;
        }

        return enemyPrefabs[UnityEngine.Random.Range(0, enemyPrefabs.Length)];
    }

    private Vector3 GetValidSpawnPosition()
    {
        if (customSpawnPoints != null && customSpawnPoints.Length > 0)
        {
            Transform pt = customSpawnPoints[UnityEngine.Random.Range(0, customSpawnPoints.Length)];
            if (pt != null) return SnapToGround(pt.position);
        }

        Vector3 center = arenaCenter != null ? arenaCenter.position : Vector3.zero;

        for (int attempt = 0; attempt < 25; attempt++)
        {
            Vector2 circle = UnityEngine.Random.insideUnitCircle * arenaRadius;
            Vector3 candidate = center + new Vector3(circle.x, 0f, circle.y);

            if (player != null)
            {
                float distToPlayer = Vector3.Distance(DirectionUtil.Flat(candidate), DirectionUtil.Flat(player.position));
                if (distToPlayer < minDistanceFromPlayer) continue;
            }

            bool tooCloseToOtherSpawn = false;
            for (int i = 0; i < waveSpawnPositions.Count; i++)
            {
                if (Vector3.Distance(DirectionUtil.Flat(candidate), DirectionUtil.Flat(waveSpawnPositions[i])) < minDistanceBetweenSpawns)
                {
                    tooCloseToOtherSpawn = true;
                    break;
                }
            }
            if (tooCloseToOtherSpawn) continue;

            Vector3 grounded = SnapToGround(candidate);
            waveSpawnPositions.Add(grounded);
            return grounded;
        }

        Vector2 edge = UnityEngine.Random.insideUnitCircle.normalized * arenaRadius;
        Vector3 fallback = SnapToGround(center + new Vector3(edge.x, 0f, edge.y));
        waveSpawnPositions.Add(fallback);
        return fallback;
    }

    private Vector3 SnapToGround(Vector3 pos)
    {
        if (Physics.Raycast(pos + Vector3.up * 10f, Vector3.down, out RaycastHit hit, 30f, groundLayer, QueryTriggerInteraction.Ignore))
            return hit.point;

        return pos;
    }

    private void OnDrawGizmosSelected()
    {
        Vector3 center = arenaCenter != null ? arenaCenter.position : transform.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(center, arenaRadius);

        if (player != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(player.position, minDistanceFromPlayer);
        }
    }
}