using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Null-safe helpers for InputActionReference so an unassigned inspector slot
/// never throws a NullReferenceException.
/// </summary>
public static class InputActionReferenceExtensions
{
    public static InputAction GetAction(this InputActionReference reference)
        => reference != null ? reference.action : null;

    public static void SafeEnable(this InputActionReference reference)
        => reference.GetAction()?.Enable();

    public static void SafeDisable(this InputActionReference reference)
        => reference.GetAction()?.Disable();

    public static bool PressedThisFrame(this InputActionReference reference)
    {
        InputAction action = reference.GetAction();
        return action != null && action.WasPressedThisFrame();
    }

    public static bool ReleasedThisFrame(this InputActionReference reference)
    {
        InputAction action = reference.GetAction();
        return action != null && action.WasReleasedThisFrame();
    }

    public static Vector2 ReadVector2(this InputActionReference reference)
    {
        InputAction action = reference.GetAction();
        return action != null ? action.ReadValue<Vector2>() : Vector2.zero;
    }
}
