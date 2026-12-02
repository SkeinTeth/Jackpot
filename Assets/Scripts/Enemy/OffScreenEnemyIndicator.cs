using System.Collections.Generic;
using UnityEngine;

public class OffScreenEnemyIndicator : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private WaveSpawner waveSpawner;
    [Tooltip("UI arrow prefab pointing UP (0, 1) by default.")]
    [SerializeField] private RectTransform indicatorPrefab;
    [Tooltip("Full-screen RectTransform container inside your HUD Canvas.")]
    [SerializeField] private RectTransform indicatorContainer;

    [Header("Screen Padding & Targeting")]
    [Tooltip("Pixel margin from the edges of the screen.")]
    [SerializeField] private float edgePadding = 48f;
    [Tooltip("Aim height offset above the enemy's feet.")]
    [SerializeField] private float targetHeightOffset = 1.2f;

    private Camera mainCam;
    private Canvas rootCanvas;

    private readonly List<RectTransform> indicatorPool = new List<RectTransform>();
    private readonly List<Transform> trackedEnemies = new List<Transform>();

    private void Awake()
    {
        Transform camTransform = DirectionUtil.FindMainCamera(this);
        mainCam = camTransform != null ? camTransform.GetComponent<Camera>() : null;

        if (indicatorContainer == null)
            indicatorContainer = transform as RectTransform;

        if (indicatorContainer != null)
        {
            Canvas c = indicatorContainer.GetComponentInParent<Canvas>();
            rootCanvas = c != null ? c.rootCanvas : null;
        }

        if (waveSpawner == null)
            waveSpawner = FindFirstObjectByType<WaveSpawner>();
    }

    private void OnEnable()
    {
        // Runs right after Cinemachine updates the camera so markers never jitter
        Canvas.willRenderCanvases += UpdateIndicators;
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= UpdateIndicators;
    }

    private void UpdateIndicators()
    {
        if (mainCam == null || indicatorPrefab == null || indicatorContainer == null) return;

        GatherActiveEnemies();

        int poolIndex = 0;
        float halfWidth = (Screen.width * 0.5f) - edgePadding;
        float halfHeight = (Screen.height * 0.5f) - edgePadding;
        Vector3 screenCenter = new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f);

        Camera uiCam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? rootCanvas.worldCamera
            : null;

        for (int i = 0; i < trackedEnemies.Count; i++)
        {
            Transform enemy = trackedEnemies[i];
            if (enemy == null) continue;

            Vector3 worldPos = enemy.position + Vector3.up * targetHeightOffset;
            Vector3 screenPos = mainCam.WorldToScreenPoint(worldPos);

            // Check if the enemy is already clearly visible on screen
            bool isOnScreen = screenPos.z > 0f
                && screenPos.x >= edgePadding && screenPos.x <= Screen.width - edgePadding
                && screenPos.y >= edgePadding && screenPos.y <= Screen.height - edgePadding;

            if (isOnScreen) continue;

            // Convert to vector relative to screen center; flip if behind the camera
            Vector3 dir = screenPos - screenCenter;
            if (screenPos.z < 0f)
                dir = -dir;

            dir.z = 0f;
            if (dir.sqrMagnitude < 0.001f)
                dir = Vector3.down;

            // Intersect ray from screen center with the padded screen rectangle
            float scaleX = Mathf.Abs(dir.x) > 0.001f ? halfWidth / Mathf.Abs(dir.x) : float.MaxValue;
            float scaleY = Mathf.Abs(dir.y) > 0.001f ? halfHeight / Mathf.Abs(dir.y) : float.MaxValue;
            float scale = Mathf.Min(scaleX, scaleY);

            Vector2 clampedScreenPos = new Vector2(screenCenter.x + dir.x * scale, screenCenter.y + dir.y * scale);

            RectTransform icon = GetOrCreateIcon(poolIndex++);
            if (!icon.gameObject.activeSelf)
                icon.gameObject.SetActive(true);

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                indicatorContainer, clampedScreenPos, uiCam, out Vector2 localPos))
            {
                icon.anchoredPosition = localPos;
            }

            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f;
            icon.localRotation = Quaternion.Euler(0f, 0f, angle);
        }

        // Hide any unused pooled icons
        for (int i = poolIndex; i < indicatorPool.Count; i++)
        {
            if (indicatorPool[i].gameObject.activeSelf)
                indicatorPool[i].gameObject.SetActive(false);
        }
    }

    private void GatherActiveEnemies()
    {
        trackedEnemies.Clear();

        if (waveSpawner != null)
        {
            foreach (Health h in waveSpawner.AliveEnemies)
            {
                if (h != null && !h.IsDead)
                    trackedEnemies.Add(h.transform);
            }
            return;
        }

        // Fallback if testing in a scene without WaveSpawner
        EnemyAI[] sceneEnemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
        for (int i = 0; i < sceneEnemies.Length; i++)
        {
            if (sceneEnemies[i] != null)
                trackedEnemies.Add(sceneEnemies[i].transform);
        }
    }

    private RectTransform GetOrCreateIcon(int index)
    {
        while (indicatorPool.Count <= index)
        {
            RectTransform created = Instantiate(indicatorPrefab, indicatorContainer);
            indicatorPool.Add(created);
        }
        return indicatorPool[index];
    }
}