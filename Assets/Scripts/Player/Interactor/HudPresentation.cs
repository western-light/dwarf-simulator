using System;
using DwarfSimulator.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DwarfSimulator.Player.Interactor
{
    public struct InteractionPresentation
    {
        public string Title, Detail, ShortTitle;
        public HudGlyph Glyph;
        public InteractionPresentation(string title, string detail, HudGlyph glyph = HudGlyph.Interact)
        { Title = title; Detail = detail; Glyph = glyph; ShortTitle = title; }
    }

    public interface IInteractionPresentation
    {
        InteractionPresentation DescribeChoice(int index, Player player);
    }

    public interface IJourneyHudSource
    {
        JourneyHudData ReadHud(Player player);
    }

    public struct JourneyHudData
    {
        public bool VehicleKnown, Seated, Steering, Pedals, DriverPresent, PedalsPresent, SwapPending;
        public float Speed, DriverFatigue, OwnFatigue;
        public string Role, Checkpoint;
    }

    public struct CarriedItemHud
    {
        public UnityEngine.Object Source;
        public string Name, Category, Detail;
        public Color Color;
    }

    /// <summary>One input family at a time; rebinding and keyboard layouts are respected.</summary>
    public static class HudInput
    {
        public static bool Gamepad { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Gamepad = false;

        public static void Poll()
        {
            if (Keyboard.current?.anyKey.wasPressedThisFrame == true ||
                (Mouse.current != null && (Mouse.current.delta.ReadValue().sqrMagnitude > 1f || Mouse.current.leftButton.wasPressedThisFrame)))
                Gamepad = false;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > .1f || pad.rightStick.ReadValue().sqrMagnitude > .1f ||
                pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame ||
                pad.buttonEast.wasPressedThisFrame || pad.leftTrigger.wasPressedThisFrame || pad.rightTrigger.wasPressedThisFrame || pad.dpad.ReadValue() != Vector2.zero))
                Gamepad = true;
        }

        public static string Key(string actionName)
        {
            var action = InputSystem.actions?.FindAction(actionName);
            if (action == null) return "?";
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var binding = action.bindings[i];
                if (binding.isComposite || binding.isPartOfComposite) continue;
                string path = binding.effectivePath ?? "";
                if (Gamepad ? !path.StartsWith("<Gamepad>", StringComparison.Ordinal) :
                    !(path.StartsWith("<Keyboard>", StringComparison.Ordinal) || path.StartsWith("<Mouse>", StringComparison.Ordinal))) continue;
                return action.GetBindingDisplayString(i).ToUpperInvariant();
            }
            return "?";
        }

    }

    public static class RadialSelection
    {
        // Sector zero points upwards; indices run clockwise. Shared by drawing and input.
        public static int Index(float x, float y, int count)
        {
            if (count < 1 || x * x + y * y < .0001f) return -1;
            double angle = Math.Atan2(x, y) * 180.0 / Math.PI;
            if (angle < 0) angle += 360.0;
            return (int)Math.Floor((angle + 180.0 / count) / (360.0 / count)) % count;
        }
    }
}
