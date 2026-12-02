using System;
using System.Reflection;
using Game.Tools;

namespace AdvancedForestBrush
{
    /// <summary>
    /// Version-tolerant access to ObjectToolSystem.decorationMode ("Preserve age").
    /// Game 1.7.0f1 removed the vanilla UI binding "toolbar.decorationMode", so the UI
    /// now reads this value through our own binding. The member is looked up via
    /// reflection so that a further rename/removal in a later patch only disables the
    /// feature instead of breaking the mod (MissingMethodException) or the game UI.
    /// </summary>
    internal static class DecorationModeCompat
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Func<ObjectToolSystem, bool> s_Getter;
        private static readonly Action<ObjectToolSystem, bool> s_Setter;

        static DecorationModeCompat()
        {
            try
            {
                PropertyInfo property = typeof(ObjectToolSystem).GetProperty("decorationMode", Flags);
                if (property != null && property.PropertyType == typeof(bool))
                {
                    MethodInfo get = property.GetGetMethod(true);
                    MethodInfo set = property.GetSetMethod(true);
                    if (get != null)
                        s_Getter = (Func<ObjectToolSystem, bool>)Delegate.CreateDelegate(typeof(Func<ObjectToolSystem, bool>), get);
                    if (set != null)
                        s_Setter = (Action<ObjectToolSystem, bool>)Delegate.CreateDelegate(typeof(Action<ObjectToolSystem, bool>), set);
                }
                else
                {
                    FieldInfo field = typeof(ObjectToolSystem).GetField("decorationMode", Flags)
                                      ?? typeof(ObjectToolSystem).GetField("m_DecorationMode", Flags);
                    if (field != null && field.FieldType == typeof(bool))
                    {
                        s_Getter = tool => (bool)field.GetValue(tool);
                        s_Setter = (tool, value) => field.SetValue(tool, value);
                    }
                }
            }
            catch (Exception e)
            {
                Mod.Log?.Warn($"DecorationModeCompat: lookup failed: {e.Message}");
            }

            if (s_Getter == null)
                Mod.Log?.Warn("DecorationModeCompat: ObjectToolSystem.decorationMode not found – 'Preserve age' is disabled for this game version.");
            else if (s_Setter == null)
                Mod.Log?.Warn("DecorationModeCompat: ObjectToolSystem.decorationMode is read-only – 'Preserve age' toggle is disabled.");
        }

        /// <summary>True when the toggle can be both read and written.</summary>
        public static bool Available => s_Getter != null && s_Setter != null;

        public static bool Get(ObjectToolSystem tool)
        {
            if (tool == null || s_Getter == null) return false;
            try { return s_Getter(tool); }
            catch { return false; }
        }

        public static bool TrySet(ObjectToolSystem tool, bool value)
        {
            if (tool == null || s_Setter == null) return false;
            try { s_Setter(tool, value); return true; }
            catch (Exception e)
            {
                Mod.Log?.Warn($"DecorationModeCompat: set failed: {e.Message}");
                return false;
            }
        }
    }
}
