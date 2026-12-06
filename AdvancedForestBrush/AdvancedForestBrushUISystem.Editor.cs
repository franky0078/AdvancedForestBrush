using System;
using System.Collections.Generic;
using Game;
using Game.Prefabs;
using Game.SceneFlow;
using Game.UI.Editor;
using Game.UI.Widgets;
using Unity.Entities;

namespace AdvancedForestBrush
{
    public partial class AdvancedForestBrushUISystem
    {
        private EditorToolUISystem m_EditorToolUI;
        private EditorPanelUISystem m_EditorPanelUI;
        private ForestBrushEditorTool m_EditorBrush;
        private PrefabPickerAdapter m_EditorPrefabPicker;
        private ItemPicker<PrefabItem>.IAdapter m_EditorPickerItems;
        private bool m_EditorBrushUsesOpenBrowser;
        private int m_SelectEditorFoliageAt = -1;
        private float m_EditorVegetationClickAt = float.NegativeInfinity;

        private void RegisterEditorTool()
        {
            m_EditorToolUI = World.GetExistingSystemManaged<EditorToolUISystem>();
            m_EditorPanelUI = World.GetExistingSystemManaged<EditorPanelUISystem>();
            var browser = World.GetExistingSystemManaged<PrefabToolPanelSystem>();
            if (m_EditorToolUI == null || m_EditorPanelUI == null || browser == null) return;

            var tools = m_EditorToolUI.tools ?? Array.Empty<IEditorTool>();
            if (Array.Exists(tools, item => item?.id == Mod.Id)) return;

            m_EditorBrush = new ForestBrushEditorTool(World, browser, this);
            Array.Resize(ref tools, tools.Length + 1);
            tools[tools.Length - 1] = m_EditorBrush;
            m_EditorToolUI.tools = tools;
        }

        private void RegisterEditorPrefabPicker()
        {
            if (m_EditorPrefabPicker != null) return;

            var picker = FindEditorWidget<ItemPicker<PrefabItem>>(m_EditorBrush.panel.children);
            m_EditorPickerItems = picker?.adapter;
            m_EditorPrefabPicker = m_EditorPickerItems as PrefabPickerAdapter;
            if (m_EditorPrefabPicker != null)
                m_EditorPrefabPicker.EventPrefabSelected += OnEditorPrefabSelected;
        }

        private bool IsEditorBrushSelected =>
            GameManager.instance?.gameMode == GameMode.Editor &&
            m_EditorBrush != null && m_EditorToolUI.activeTool == m_EditorBrush;

        private bool IsEditorBrowserOpen =>
            m_EditorBrush != null && m_EditorPanelUI.activePanel == m_EditorBrush.panel;

        private void ToggleEditorLauncher()
        {
            if (m_EditorBrush == null || GameManager.instance?.gameMode != GameMode.Editor) return;
            if (TryCloseEditorBrush()) return;

            if (IsEditorBrowserOpen)
            {
                // Switching the native editor tool would stop the browser and reload its thumbnails.
                m_EditorBrushUsesOpenBrowser = true;
                OnEditorBrushOpened();
                return;
            }

            m_EditorToolUI.activeTool = m_EditorBrush;
        }

        private bool TryCloseEditorBrush()
        {
            if (m_EditorBrushUsesOpenBrowser)
            {
                OnEditorBrushClosed();
                return true;
            }

            if (!IsEditorBrushSelected) return false;
            m_EditorToolUI.activeTool = null;
            return true;
        }

        private void OnEditorPrefabSelected(PrefabBase prefab)
        {
            if (!IsPaletteOpen || !IsEditorBrowserOpen || prefab == null ||
                !m_PrefabSystem.TryGetEntity(prefab, out var entity) ||
                (!EntityManager.HasComponent<TreeData>(entity) && !EntityManager.HasComponent<PlantData>(entity)))
                return;

            bool matchingClick = UnityEngine.Time.realtimeSinceStartup - m_EditorVegetationClickAt < 0.35f;
            m_EditorVegetationClickAt = float.NegativeInfinity;
            if (matchingClick || ForestBrushInput.MatchesEditorVegetationSelection())
            {
                ForestVegetationPalette.Add(entity, prefab);
                return;
            }

            QueueVegetationShortcut(entity.Index);
        }

        private void AddEditorVegetationFromMouse(int button, string names)
        {
            if (!IsPaletteOpen || !IsEditorBrowserOpen) return;

            bool matchingBinding = ForestBrushInput.MatchesEditorVegetationMouseButton(button);
            if (button == 0)
            {
                // Capture modifiers at mouse down, before the native picker reports its selection.
                m_EditorVegetationClickAt = matchingBinding
                    ? UnityEngine.Time.realtimeSinceStartup : float.NegativeInfinity;
                return;
            }

            if (!matchingBinding || m_EditorPickerItems == null || string.IsNullOrWhiteSpace(names)) return;

            var labels = new HashSet<string>(names.Split('\n'), StringComparer.Ordinal);
            PrefabBase match = null;
            foreach (var item in m_EditorPickerItems.items)
            {
                var prefab = item?.prefab;
                if (prefab == null || !labels.Contains(prefab.name)) continue;
                if (match != null && match != prefab) return;
                match = prefab;
            }

            if (match != null && m_PrefabSystem.TryGetEntity(match, out var entity) &&
                (EntityManager.HasComponent<TreeData>(entity) || EntityManager.HasComponent<PlantData>(entity)))
                ForestVegetationPalette.Add(entity, match);
        }

        private void OnEditorBrushOpened()
        {
            ForestBrushState.PanelVisible = true;
            m_SelectEditorFoliageAt = UnityEngine.Time.frameCount + 1;
        }

        private void OnEditorBrushClosed()
        {
            m_SelectEditorFoliageAt = -1;
            m_EditorBrushUsesOpenBrowser = false;
            m_EditorVegetationClickAt = float.NegativeInfinity;
            ClosePanel(m_ToolSystem.activeTool == m_ObjectToolSystem || AvenueActive);
        }

        private void UpdateEditorBrush()
        {
            if (m_EditorBrushUsesOpenBrowser && !IsEditorBrowserOpen)
            {
                OnEditorBrushClosed();
                return;
            }
            if ((!IsEditorBrushSelected && !m_EditorBrushUsesOpenBrowser) || !ForestBrushState.PanelVisible) return;

            if (m_SelectEditorFoliageAt >= 0)
            {
                // Let the browser populate its categories before changing the selection.
                if (UnityEngine.Time.frameCount < m_SelectEditorFoliageAt) return;
                var menu = FindEditorWidget<HierarchyMenu<EditorAssetCategory>>(m_EditorBrush.panel.children);
                if (menu == null || menu.IsEmpty()) return;
                m_SelectEditorFoliageAt = -1;
                RegisterEditorPrefabPicker();
                var index = 0;
                foreach (var item in menu.items)
                {
                    if (item.m_Data?.id == "Foliage")
                    {
                        if (!item.m_Selected) menu.SetItemSelected(index, true);
                        break;
                    }
                    index++;
                }
            }

            if (!m_OwnsObjectToolState && IsVegetationContext())
            {
                AcquireObjectToolState();
            }
        }

        private static T FindEditorWidget<T>(IEnumerable<IWidget> widgets) where T : class, IWidget
        {
            foreach (var widget in widgets)
            {
                if (widget is T match) return match;
                var children = widget.visibleChildren;
                if (children == null) continue;
                var nested = FindEditorWidget<T>(children);
                if (nested != null) return nested;
            }
            return null;
        }

        private void UnregisterEditorTool()
        {
            if (m_EditorPrefabPicker != null)
            {
                m_EditorPrefabPicker.EventPrefabSelected -= OnEditorPrefabSelected;
                m_EditorPrefabPicker = null;
                m_EditorPickerItems = null;
            }
            if (m_EditorBrush == null) return;
            if (m_EditorToolUI.activeTool == m_EditorBrush) m_EditorToolUI.activeTool = null;
            m_EditorToolUI.tools = Array.FindAll(m_EditorToolUI.tools, item => item != m_EditorBrush);
            m_EditorBrush = null;
        }

        private sealed class ForestBrushEditorTool : EditorTool
        {
            private readonly AdvancedForestBrushUISystem m_BrushUI;

            public ForestBrushEditorTool(World world, PrefabToolPanelSystem browser, AdvancedForestBrushUISystem brushUI)
                : base(world)
            {
                m_BrushUI = brushUI;
                id = Mod.Id;
                icon = "coui://ui-mods/images/AdvancedForestBrushEditorIcon.svg";
                uiTag = "UITagPrefab:AdvancedForestBrushButton";
                panel = browser;
            }

            protected override void OnEnable()
            {
                base.OnEnable();
                m_BrushUI.OnEditorBrushOpened();
            }

            protected override void OnDisable()
            {
                m_BrushUI.OnEditorBrushClosed();
                base.OnDisable();
            }
        }
    }
}
