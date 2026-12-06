using Game.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace AdvancedForestBrush
{
    internal static class ForestBrushInput
    {
        private static ProxyAction s_RotateAction;
        private static ProxyAction s_AddVegetationAction;
        private static float s_LastAddVegetationPressTime = -10f;
        private static bool s_MissingRotateActionLogged;
        private static bool s_MissingAddActionLogged;

        internal static bool IsRotating =>
            s_RotateAction != null && s_RotateAction.IsPressed();

        internal static bool IsAddingVegetation =>
            s_AddVegetationAction != null &&
            (s_AddVegetationAction.IsPressed() ||
             s_AddVegetationAction.WasPerformedThisFrame() ||
             Time.realtimeSinceStartup - s_LastAddVegetationPressTime < 0.35f);

        internal static bool MatchesEditorVegetationSelection()
        {
            var settings = Mod.Settings;
            if (settings == null) return false;
            var mouseButton = Mouse.current?.leftButton;
            if (mouseButton != null && (mouseButton.isPressed || mouseButton.wasReleasedThisFrame) &&
                MatchesBinding(settings.AddSpeciesMouse, mouseButton))
                return true;

            var keyboard = Keyboard.current;
            var binding = settings.AddSpeciesKeyboard;
            return keyboard != null && binding.isSet &&
                InputControlPath.TryFindControl(keyboard, binding.path) is ButtonControl key &&
                (key.isPressed || key.wasReleasedThisFrame) && HasBindingModifiers(binding);
        }

        internal static bool MatchesEditorVegetationMouseButton(int mouseButton)
        {
            var mouse = Mouse.current;
            var settings = Mod.Settings;
            if (mouse == null || settings == null) return false;

            ButtonControl button = mouseButton switch
            {
                0 => mouse.leftButton,
                1 => mouse.middleButton,
                2 => mouse.rightButton,
                3 => mouse.backButton,
                4 => mouse.forwardButton,
                _ => null
            };
            return button != null && MatchesBinding(settings.AddSpeciesMouse, button);
        }

        private static bool MatchesBinding(ProxyBinding binding, ButtonControl button) =>
            binding.isSet && InputControlPath.Matches(binding.path, button) && HasBindingModifiers(binding);

        private static bool HasBindingModifiers(ProxyBinding binding)
        {
            if (binding.ignoreModifiers || binding.modifiers == null) return true;

            foreach (var modifier in binding.modifiers)
            {
                var keyboard = Keyboard.current;
                var mouse = Mouse.current;
                var control = keyboard == null ? null : InputControlPath.TryFindControl(keyboard, modifier.m_Path);
                if (control == null && mouse != null) control = InputControlPath.TryFindControl(mouse, modifier.m_Path);
                if (!(control is ButtonControl button) || !button.isPressed) return false;
            }
            return true;
        }

        internal static void Update()
        {
            if (s_AddVegetationAction != null && s_AddVegetationAction.WasPerformedThisFrame())
            {
                s_LastAddVegetationPressTime = Time.realtimeSinceStartup;
            }
        }

        internal static void Activate()
        {
            if (Mod.Settings == null)
            {
                return;
            }

            s_RotateAction = Mod.Settings.GetAction(Setting.kRotateAction);
            if (s_RotateAction != null) s_RotateAction.shouldBeEnabled = true;
            else if (!s_MissingRotateActionLogged)
            {
                Mod.Log?.Error("Advanced Forest Brush rotation action is unavailable");
                s_MissingRotateActionLogged = true;
            }

            s_AddVegetationAction = Mod.Settings.GetAction(Setting.kAddVegetationAction);
            if (s_AddVegetationAction != null) s_AddVegetationAction.shouldBeEnabled = true;
            else if (!s_MissingAddActionLogged)
            {
                Mod.Log?.Warn("Advanced Forest Brush add-to-list action is unavailable");
                s_MissingAddActionLogged = true;
            }
        }

        internal static void Deactivate()
        {
            if (s_RotateAction != null)
            {
                s_RotateAction.shouldBeEnabled = false;
            }

            if (s_AddVegetationAction != null) s_AddVegetationAction.shouldBeEnabled = false;

            s_RotateAction = null;
            s_AddVegetationAction = null;
            s_LastAddVegetationPressTime = -10f;
        }
    }
}
