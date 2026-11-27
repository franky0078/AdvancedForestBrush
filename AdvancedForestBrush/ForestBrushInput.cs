using Game.Input;
using UnityEngine;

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
