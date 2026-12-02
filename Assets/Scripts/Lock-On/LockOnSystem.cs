using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.InputSystem;

public class LockOnSystem : MonoBehaviour
{
    [Header("Input")]
    [Tooltip("Button")]
    [SerializeField] private InputActionReference lockAction;
    [Tooltip("Vector2 (right stick / Q,E composite)")]
    [SerializeField] private InputActionReference switchAction;

    [Header("Targeting")]
    [SerializeField] private LayerMask enemyLayers;
    [Tooltip("Walls/environment only, NOT enemies or the player.")]
    [SerializeField] private LayerMask obstacleMask;
    [SerializeField] private float maxRange = 20f;
    [SerializeField] private float breakRange = 25f;
    [Tooltip("Max angle from camera forward.")]
    [SerializeField] private float maxAngle = 60f;
    [Tooltip("Degrees of score per metre.")]
    [SerializeField] private float distanceWeight = 1f;
    [SerializeField] private float eyeHeight = 1.2f;


    [Header("Camera & UI")]
    [Tooltip("Starts disabled; should have higher priority than the normal camera.")]
    [SerializeField] private CinemachineCamera lockCamera;
    [Tooltip("Usually the player root. Defaults to this transform.")]
    [SerializeField] private Transform followTarget;
    [Tooltip("0 = look at player, 0.5 = midpoint, 1 = look at target.")]
    [SerializeField, Range(0f, 1f)] private float framingBias = 0.5f;
    [Tooltip("Lifts the player side of the pivot to chest height.")]
    [SerializeField] private float pivotHeight = 1.2f;
    [Tooltip("Optional reticle that follows the target.")]
    [SerializeField] private RectTransform reticle;

    private const int MaxOverlapResults = 64;
    private const float MinSwitchOffset = 0.1f;

    public bool HasTarget => target != null;
    public Vector3 TargetPosition => target.AimPoint.position;
    public LockOnTarget Target => target;
    public event Action<LockOnTarget> OnTargetChanged;

    private LockOnTarget target;
    private bool wasLocked;

    private Camera mainCam;
    private Transform cam;
    private Transform framingPivot;
    private Canvas reticleCanvas;
    private RectTransform reticleParent;

    private readonly List<LockOnTarget> candidates = new List<LockOnTarget>();
    private readonly HashSet<LockOnTarget> coneSeen = new HashSet<LockOnTarget>();
    private readonly Collider[] overlapBuffer = new Collider[MaxOverlapResults];

    // ---------------- Unity ----------------

    private void Awake()
    {
        cam = DirectionUtil.FindMainCamera(this);
        mainCam = cam != null ? cam.GetComponent<Camera>() : null;
        if (followTarget == null) followTarget = transform;

        // Pivot the lock camera looks at
        framingPivot = new GameObject("LockOnFramingPivot").transform;
        framingPivot.position = followTarget.position;

        SetupLockCamera();
        SetupReticle();
    }

    private void OnDestroy()
    {
        if (framingPivot != null) Destroy(framingPivot.gameObject);
    }

    private void OnEnable()
    {
        lockAction.SafeEnable();
        switchAction.SafeEnable();
        Canvas.willRenderCanvases += UpdateReticlePosition; // runs after cameras have moved this frame
    }

    private void OnDisable()
    {
        lockAction.SafeDisable();
        switchAction.SafeDisable();
        Canvas.willRenderCanvases -= UpdateReticlePosition;
    }

    private void Update()
    {
        if (lockAction.PressedThisFrame())
            SetTarget(target != null ? null : FindBest());

        // Target was destroyed
        if (wasLocked && target == null)
        {
            SetTarget(null);
            return;
        }

        if (target == null) return;

        if (!target.IsTargetable)
        {
            // Target died: auto-pick the next best one (or release if none)
            SetTarget(FindBest());
            if (target == null) return;
        }
        else if (Vector3.Distance(transform.position, target.AimPoint.position) > breakRange)
        {
            SetTarget(null);
            return;
        }

        HandleSwitchInput();
    }

    private void LateUpdate()
    {
        if (target != null) UpdateFramingPivot();
    }

    // ---------------- Setup ----------------

    private void SetupLockCamera()
    {
        if (lockCamera == null) return;

        var t = lockCamera.Target;
        t.TrackingTarget = followTarget;
        t.CustomLookAtTarget = true;
        t.LookAtTarget = framingPivot;
        lockCamera.Target = t;
        lockCamera.gameObject.SetActive(false);
    }

    private void SetupReticle()
    {
        if (reticle == null) return;

        reticleCanvas = reticle.GetComponentInParent<Canvas>();
        reticleParent = reticle.parent as RectTransform;
        reticle.localRotation = Quaternion.identity;
        reticle.gameObject.SetActive(false);
    }

    // ---------------- Camera & reticle ----------------

    private void UpdateFramingPivot()
    {
        Vector3 playerPoint = followTarget.position + Vector3.up * pivotHeight;
        framingPivot.position = Vector3.Lerp(playerPoint, target.AimPoint.position, framingBias);
    }

    private void UpdateReticlePosition()
    {
        if (reticle == null || target == null || mainCam == null) return;

        Vector3 screenPos = mainCam.WorldToScreenPoint(target.AimPoint.position);

        // Hide if the target is behind the camera
        bool inFront = screenPos.z >= 0f;
        if (reticle.gameObject.activeSelf != inFront)
            reticle.gameObject.SetActive(inFront);
        if (!inFront || reticleParent == null) return;

        Canvas rootCanvas = reticleCanvas != null ? reticleCanvas.rootCanvas : null;
        Camera uiCam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? rootCanvas.worldCamera
            : null;

        if (RectTransformUtility.ScreenPointToWorldPointInRectangle(reticleParent, screenPos, uiCam, out Vector3 worldPoint))
            reticle.position = worldPoint;
    }

    // ---------------- Switching ----------------

    private void HandleSwitchInput()
    {
        if (switchAction.PressedThisFrame())
        CycleTarget();
    }
    /// <summary>Cycles through visible targets from left to right on screen, wrapping around.</summary>
    private void CycleTarget()
    {
        if (cam == null) return;
        GatherCandidates();
        if (candidates.Count <= 1) return;

        // Sort candidates left-to-right in camera space
        candidates.Sort((a, b) =>
            cam.InverseTransformPoint(a.AimPoint.position).x
                .CompareTo(cam.InverseTransformPoint(b.AimPoint.position).x));

    int currentIndex = candidates.IndexOf(target);
    int nextIndex = (currentIndex + 1) % candidates.Count;
    SetTarget(candidates[nextIndex]);
}

    //Switches to the nearest candidate on screen in the given horizontal direction (-1 left, +1 right).
    private void TrySwitch(float direction)
    {
        if (cam == null) return;
        GatherCandidates();

        float currentX = cam.InverseTransformPoint(target.AimPoint.position).x;
        LockOnTarget best = null;
        float bestDelta = float.MaxValue;

        foreach (var t in candidates)
        {
            if (t == target) continue;
            float delta = (cam.InverseTransformPoint(t.AimPoint.position).x - currentX) * direction;
            if (delta > MinSwitchOffset && delta < bestDelta)
            {
                bestDelta = delta;
                best = t;
            }
        }

        if (best != null) SetTarget(best);
    }

    // ---------------- Target search ----------------

    private LockOnTarget FindBest()
    {
        if (cam == null) return null;
        GatherCandidates();

        LockOnTarget best = null;
        float bestScore = float.MaxValue;

        foreach (var t in candidates)
        {
            float angle = Vector3.Angle(cam.forward, t.AimPoint.position - cam.position);
            float dist = Vector3.Distance(transform.position, t.AimPoint.position);
            float score = angle + dist * distanceWeight;
            if (score < bestScore)
            {
                bestScore = score;
                best = t;
            }
        }
        return best;
    }

    /// <summary>
    /// Aim assist: finds the best enemy inside a cone around a direction.
    /// Used by the stinger and attacks when the player isn't locked on.
    /// </summary>
    public LockOnTarget FindInCone(Vector3 origin, Vector3 direction, float range, float coneAngle)
    {
        direction = DirectionUtil.Flat(direction);
        if (direction.sqrMagnitude < 0.001f) return null;
        direction.Normalize();

        int count = OverlapEnemies(origin, range);
        LockOnTarget best = null;
        float bestScore = float.MaxValue;
        coneSeen.Clear();

        for (int i = 0; i < count; i++)
        {
            var t = overlapBuffer[i].GetComponentInParent<LockOnTarget>();
            if (t == null || !t.IsTargetable || !coneSeen.Add(t)) continue;

            Vector3 to = DirectionUtil.Flat(t.AimPoint.position - origin);
            if (to.sqrMagnitude < 0.001f) continue;

            float angle = Vector3.Angle(direction, to);
            if (angle > coneAngle || !HasLineOfSight(t)) continue;

            float score = angle + to.magnitude * distanceWeight;
            if (score < bestScore)
            {
                bestScore = score;
                best = t;
            }
        }
        return best;
    }

    private void GatherCandidates()
    {
        candidates.Clear();
        int count = OverlapEnemies(transform.position, maxRange);

        for (int i = 0; i < count; i++)
        {
            var t = overlapBuffer[i].GetComponentInParent<LockOnTarget>();
            if (t == null || !t.IsTargetable || candidates.Contains(t)) continue;

            Vector3 toTarget = t.AimPoint.position - cam.position;
            if (Vector3.Angle(cam.forward, toTarget) > maxAngle) continue;
            if (!HasLineOfSight(t)) continue;

            candidates.Add(t);
        }
    }

    private int OverlapEnemies(Vector3 origin, float range)
        => Physics.OverlapSphereNonAlloc(origin, range, overlapBuffer, enemyLayers, QueryTriggerInteraction.Ignore);

    private bool HasLineOfSight(LockOnTarget t)
    {
        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        return !Physics.Linecast(origin, t.AimPoint.position, obstacleMask, QueryTriggerInteraction.Ignore);
    }

    private void SetTarget(LockOnTarget newTarget)
    {
        target = newTarget;
        bool locked = newTarget != null;
        wasLocked = locked;

        // Snap the pivot so the camera doesn't sweep in from a stale position
        if (locked)
        {
            UpdateFramingPivot();
            UpdateReticlePosition();
        }

        if (lockCamera != null) lockCamera.gameObject.SetActive(locked);
        if (reticle != null) reticle.gameObject.SetActive(locked);

        OnTargetChanged?.Invoke(newTarget);
    }

    // ---------------- Gizmos ----------------

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, maxRange);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(transform.position, breakRange);

        if (target == null) return;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(transform.position + Vector3.up * eyeHeight, target.AimPoint.position);
        Gizmos.DrawWireSphere(target.AimPoint.position, 0.3f);

        if (framingPivot != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(framingPivot.position, 0.25f);
        }
    }
}
