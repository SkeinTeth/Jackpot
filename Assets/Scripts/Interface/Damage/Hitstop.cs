using UnityEngine;

/// <summary>
/// Brief freeze-frame pause on melee impact using unscaled time.
/// </summary>
public class Hitstop : MonoBehaviour
{
    private static Hitstop instance;
    private static float unfreezeTime;
    private static bool isFrozen;

    public static void Freeze(float duration)
    {
        if (duration <= 0f) return;

        EnsureInstance();
        unfreezeTime = Mathf.Max(unfreezeTime, Time.unscaledTime + duration);

        if (!isFrozen)
        {
            isFrozen = true;
            Time.timeScale = 0f;
        }
    }

    private static void EnsureInstance()
    {
        if (instance != null) return;

        var go = new GameObject("HitstopRunner");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<Hitstop>();
    }

    private void Update()
    {
        if (!isFrozen) return;

        if (Time.unscaledTime >= unfreezeTime)
            RestoreTimeScale();
    }

    private void OnDisable() => RestoreTimeScale();
    private void OnDestroy() => RestoreTimeScale();

    private static void RestoreTimeScale()
    {
        if (!isFrozen) return;
        isFrozen = false;
        Time.timeScale = 1f;
    }
}