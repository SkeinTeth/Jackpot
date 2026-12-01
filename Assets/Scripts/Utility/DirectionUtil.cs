using UnityEngine;

/// <summary>
/// Shared direction math for ground-plane movement and aiming.
/// </summary>
public static class DirectionUtil
{
    public const float MinSqrMagnitude = 0.01f;

    /// <summary>Removes the vertical component of a vector.</summary>
    public static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v;
    }

    /// <summary>Flat, normalized direction from one point to another, or zero if they are (nearly) on top of each other.</summary>
    public static Vector3 FlatDirection(Vector3 from, Vector3 to)
    {
        Vector3 d = Flat(to - from);
        return d.sqrMagnitude > MinSqrMagnitude ? d.normalized : Vector3.zero;
    }

    /// <summary>
    /// Converts a 2D move input into a world direction relative to the camera (magnitude clamped to 1).
    /// Falls back to world axes if there is no camera.
    /// </summary>
    public static Vector3 CameraRelative(Transform cam, Vector2 input)
    {
        Vector3 forward = cam != null ? Flat(cam.forward).normalized : Vector3.forward;
        Vector3 right = cam != null ? Flat(cam.right).normalized : Vector3.right;
        return Vector3.ClampMagnitude(forward * input.y + right * input.x, 1f);
    }

    /// <summary>Main camera transform, or null (with an error) if no camera is tagged MainCamera.</summary>
    public static Transform FindMainCamera(Object context)
    {
        Camera main = Camera.main;
        if (main == null)
        {
            Debug.LogError("No camera tagged 'MainCamera' found in the scene.", context);
            return null;
        }
        return main.transform;
    }
}
