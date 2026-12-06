using Colossal.UI.Binding;
using Game;
using Game.Prefabs;
using Game.Tools;
using Game.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using AgeMask = Game.Tools.AgeMask;

namespace AdvancedForestBrush
{
    public partial class AdvancedForestBrushUISystem : UISystemBase
    {
        private enum PlacementMode { Brush, Single, Avenue }

        private static PlacementMode s_LastPlacementMode;
        private ToolSystem m_ToolSystem;
        private ObjectToolSystem m_ObjectToolSystem;
        private ForestAvenueToolSystem m_AvenueTool;
        private PrefabSystem m_PrefabSystem;
        private ToolBaseSystem m_PreviousTool;
        private ObjectToolSystem.Mode m_PreviousMode;
        private Entity m_PreviousSelected;
        private float m_PreviousBrushSize;
        private float m_PreviousBrushStrength;
        private bool m_OwnsObjectToolState;
        private int m_ShortcutAddFrames;
        private int m_ShortcutPrefabIndex;
        private bool m_ShortcutConfirmed;
        private EntityQuery m_PlantPrefabs;
        private ForestVegetationProfiles m_VegetationProfiles;
        private readonly System.Random m_PathSeedRandom = new System.Random();

        public override GameMode gameMode => GameMode.GameOrEditor;

        protected override void OnCreate()
        {
            base.OnCreate();
            m_ToolSystem = World.GetOrCreateSystemManaged<ToolSystem>();
            m_ObjectToolSystem = World.GetOrCreateSystemManaged<ObjectToolSystem>();
            m_PrefabSystem = World.GetOrCreateSystemManaged<PrefabSystem>();
            m_AvenueTool = World.GetOrCreateSystemManaged<ForestAvenueToolSystem>();
            m_VegetationProfiles = new ForestVegetationProfiles(EntityManager, m_PrefabSystem);
            m_PlantPrefabs = GetEntityQuery(new EntityQueryDesc
            {
                Any = new[] { ComponentType.ReadOnly<PlantData>(), ComponentType.ReadOnly<TreeData>() }
            });
            ForestVegetationPalette.Clear();
            ForestVegetationPalette.Active = false;
            RegisterEditorTool();

            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "EditorLauncherAvailable", () => m_EditorBrush != null));
            AddBinding(new TriggerBinding(Mod.Id, "ToggleEditorLauncher", ToggleEditorLauncher));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "IsVisible", IsVegetationContext));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "PanelVisible", () => ForestBrushState.PanelVisible));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "SingleTreeAvailable", CanUseSingleTree));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "SingleTreeMode", () => ForestBrushState.SingleTreeMode));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "DecorationModeAvailable", () => DecorationModeCompat.Available));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "DecorationMode", () => DecorationModeCompat.Get(m_ObjectToolSystem)));
            AddBinding(new TriggerBinding<bool>(Mod.Id, "SetDecorationMode", value => DecorationModeCompat.TrySet(m_ObjectToolSystem, value)));
            AddBinding(new TriggerBinding(Mod.Id, "SelectSingleTree", () =>
            {
                if (ForestBrushState.PanelVisible && m_OwnsObjectToolState && CanUseSingleTree())
                {
                    SetSingleTreeMode(true);
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "ForestPreview",
                () => (int)(Mod.Settings?.ForestPreview ?? ForestPreviewMode.Legacy)));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "RoadPreview",
                () => (int)(Mod.Settings?.RoadPreview ?? RoadPreviewMode.Normal)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetForestPreview", value =>
            {
                if (Mod.Settings == null) return;
                Mod.Settings.ForestPreview = (ForestPreviewMode)value;
                Mod.Settings.ApplyAndSave();
            }));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetRoadPreview", value =>
            {
                if (Mod.Settings == null) return;
                Mod.Settings.RoadPreview = (RoadPreviewMode)value;
                Mod.Settings.ApplyAndSave();
            }));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "RandomVegetationRotation",
                () => Mod.Settings?.RandomVegetationRotation ?? false));
            AddBinding(new TriggerBinding(Mod.Id, "ToggleRandomVegetationRotation", () =>
            {
                if (Mod.Settings == null) return;
                Mod.Settings.RandomVegetationRotation = !Mod.Settings.RandomVegetationRotation;
                Mod.MarkSettingsForSave();
            }));
            AddRotationOption("RandomRotationMin", settings => settings.RandomRotationMin,
                (settings, value) => settings.RandomRotationMin = value, 0);
            AddRotationOption("RandomRotationMax", settings => settings.RandomRotationMax,
                (settings, value) => settings.RandomRotationMax = value, 360);
            AddRotationOption("RandomRotationChance", settings => settings.RandomRotationChance,
                (settings, value) => settings.RandomRotationChance = value, 100);
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "VegetationPalette", () => ForestVegetationPalette.NamesJson));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "VegetationIcons", () => ForestVegetationPalette.IconsJson));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "VegetationWeights", () => ForestVegetationPalette.WeightsJson));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "VegetationPaletteActive", () => ForestVegetationPalette.Active));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "VegetationProfiles", () => m_VegetationProfiles.NamesJson));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "ActiveVegetationProfile", () => m_VegetationProfiles.ActiveName));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "CanUpdateVegetationProfile", () => m_VegetationProfiles.CanUpdate));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "VegetationProfileStorageError", () => m_VegetationProfiles.StorageError));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "MissingProfileVegetation", () => m_VegetationProfiles.MissingVegetation));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "FillVegetationGaps", () => Mod.Settings?.FillVegetationGaps == true));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "VegetationSpacing", () => Mod.Settings?.VegetationSpacing ?? 6));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "PaletteWindowLayout", () =>
                $"{Mod.Settings?.PaletteWindowLeft ?? -1},{Mod.Settings?.PaletteWindowTop ?? -1},{Mod.Settings?.PaletteWindowHeight ?? 320}"));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "AddableVegetationIndex", GetAddableVegetationIndex));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "Density", () => ForestBrushState.DensityPercent));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "NoiseMode", () => (int)ForestBrushState.NoiseMode));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "NoiseScale", () => ForestBrushState.NoiseScale));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "NoiseStrength", () => ForestBrushState.NoiseStrength));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "VegetationGrouping", () => ForestBrushState.VegetationGrouping));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "Shape", () => (int)ForestBrushState.Shape));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "ShapeWidth", () => ForestBrushState.ShapeWidth));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "ShapeLength", () => ForestBrushState.ShapeLength));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "CircleBrushSize", () => (int)math.round(ForestBrushState.CircleBrushSize)));
            AddUpdateBinding(new GetterValueBinding<float>(Mod.Id, "Rotation", () => ForestBrushState.RotationDegrees));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PolygonPointCount", () => ForestBrushState.PolygonPoints.Count));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "PolygonClosed", () => ForestBrushState.PolygonClosed));

            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "AvenueMode", () => AvenueActive));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "AvenueAvailable", CanUseAvenue));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "AvenueSelectionNames",
                () => m_AvenueTool.SelectionNamesJson));
            AddUpdateBinding(new GetterValueBinding<string>(Mod.Id, "AvenueSelectionAssets",
                () => m_AvenueTool.SelectionAssetsJson));
            AddBinding(new TriggerBinding<int, bool>(Mod.Id, "SetAvenueAssetSelected", m_AvenueTool.SetAssetSelected));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "AvenueRoadSelected", () => m_AvenueTool.RoadCount > 0));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "AvenueCanUndo", () => m_AvenueTool.CanUndo));
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "AvenueBlocked", () => m_AvenueTool.IsBlocked));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "AvenuePointCount", () => m_AvenueTool.PointCount));
            AddBinding(new TriggerBinding(Mod.Id, "ToggleAvenue", ToggleAvenue));
            AddBinding(new TriggerBinding(Mod.Id, "ConfirmAvenue", () =>
            {
                if (AvenueActive) m_AvenueTool.RequestConfirm();
            }));
            AddBinding(new TriggerBinding(Mod.Id, "UndoAvenue", () =>
            {
                if (AvenueActive) m_AvenueTool.RequestUndo();
            }));
            AddAvenueOption("AvenueSide", settings => settings.AvenueSide, (settings, value) => settings.AvenueSide = value, 0);
            AddAvenueDistance("AvenueSpacing", settings => settings.AvenueSpacing, (settings, value) => settings.AvenueSpacing = value, 12);
            AddAvenueDistance("AvenueOffset", settings => settings.AvenueOffset, (settings, value) => settings.AvenueOffset = value, 2f);
            AddAvenueDistance("AvenueJunctionDistance", settings => settings.AvenueJunctionDistance,
                (settings, value) => settings.AvenueJunctionDistance = value, 3f, () =>
                {
                    Mod.MarkSettingsForSave();
                    m_AvenueTool.DeferJunctionPreview();
                });
            AddUpdateBinding(new GetterValueBinding<bool>(Mod.Id, "PathForest", () => ForestBrushState.PathForest));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathCount", () =>
                World.GetOrCreateSystemManaged<ForestPathNetworkSystem>().PathCount));
            AddBinding(new TriggerBinding(Mod.Id, "TogglePathForest", () =>
            {
                ForestBrushState.PathForest = !ForestBrushState.PathForest;
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathGap", () => ForestBrushState.PathGap));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathGap", value =>
            {
                ForestBrushState.PathGap = math.clamp(value, 0, 50);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathGap = ForestBrushState.PathGap;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathWidth", () => ForestBrushState.PathWidth));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathWidth", value =>
            {
                ForestBrushState.PathWidth = math.clamp(value, 10, 300);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathWidth = ForestBrushState.PathWidth;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathTransition", () => ForestBrushState.PathTransition));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathTransition", value =>
            {
                ForestBrushState.PathTransition = math.clamp(value, 1, 100);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathTransition = ForestBrushState.PathTransition;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathClearings", () => ForestBrushState.PathClearings));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathClearings", value =>
            {
                ForestBrushState.PathClearings = math.clamp(value, 0, 80);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathClearings = ForestBrushState.PathClearings;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathClearingSize", () => ForestBrushState.PathClearingSize));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathClearingSize", value =>
            {
                ForestBrushState.PathClearingSize = math.clamp(value, 10, 200);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathClearingSize = ForestBrushState.PathClearingSize;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "PathSeed", () => ForestBrushState.PathSeed));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetPathSeed", value =>
            {
                ForestBrushState.PathSeed = math.clamp(value, 1, 999999);
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathSeed = ForestBrushState.PathSeed;
                    Mod.Settings.ApplyAndSave();
                }
            }));
            AddBinding(new TriggerBinding(Mod.Id, "RerollPathForest", () =>
            {
                ForestBrushState.PathSeed = 1 +
                    (ForestBrushState.PathSeed - 1 + m_PathSeedRandom.Next(1, 999999)) % 999999;
                if (Mod.Settings != null)
                {
                    Mod.Settings.PathSeed = ForestBrushState.PathSeed;
                    Mod.Settings.ApplyAndSave();
                }
            }));

            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, "TreeAgeMask",
                () => Mod.Settings?.TreeAgeMask ?? (int)AgeMask.Mature));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetTreeAgeMask", SetTreeAgeMask));
            AddBinding(new TriggerBinding<int>(Mod.Id, "ToggleTreeAge", age =>
                SetTreeAgeMask((Mod.Settings?.TreeAgeMask ?? (int)AgeMask.Mature) ^ age)));
            AddBinding(new TriggerBinding(Mod.Id, "TogglePanel", TogglePanel));
            AddBinding(new TriggerBinding<int>(Mod.Id, "AddCurrentVegetation", AddVegetationByIndex));
            AddBinding(new TriggerBinding<int>(Mod.Id, "QueueVegetationShortcut", QueueVegetationShortcut));
            AddBinding(new TriggerBinding<int, string>(Mod.Id, "AddEditorVegetationFromMouse", AddEditorVegetationFromMouse));
            AddBinding(new TriggerBinding(Mod.Id, "ToggleVegetationPalette", () =>
            {
                ForestVegetationPalette.Active = !ForestVegetationPalette.Active;
                m_ShortcutAddFrames = 0;
            }));
            AddBinding(new TriggerBinding<string>(Mod.Id, "CreateVegetationProfile", m_VegetationProfiles.Create));
            AddBinding(new TriggerBinding<string>(Mod.Id, "UpdateVegetationProfile", m_VegetationProfiles.Update));
            AddBinding(new TriggerBinding<string>(Mod.Id, "LoadVegetationProfile", m_VegetationProfiles.Load));
            AddBinding(new TriggerBinding<string>(Mod.Id, "DeleteVegetationProfile", m_VegetationProfiles.Delete));
            AddBinding(new TriggerBinding(Mod.Id, "ToggleFillVegetationGaps", () =>
            {
                if (Mod.Settings == null) return;
                Mod.Settings.FillVegetationGaps = !Mod.Settings.FillVegetationGaps;
                Mod.MarkSettingsForSave();
            }));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetVegetationSpacing", Mod.SetVegetationSpacing));
            AddBinding(new TriggerBinding<string>(Mod.Id, "SavePaletteWindowLayout", SavePaletteWindowLayout));
            AddBinding(new TriggerBinding<int>(Mod.Id, "RemoveVegetation", ForestVegetationPalette.Remove));
            AddBinding(new TriggerBinding<int, int>(Mod.Id, "SetVegetationWeight", ForestVegetationPalette.SetWeight));
            AddBinding(new TriggerBinding(Mod.Id, "ClearVegetation", ForestVegetationPalette.Clear));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetDensity", value => ForestBrushState.SetDensity(value)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "StepDensity", direction => ForestBrushState.StepDensity(direction)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetNoiseMode", value => ForestBrushState.NoiseMode = (ForestNoiseMode)math.clamp(value, 0, 4)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetNoiseScale", value => ForestBrushState.NoiseScale = math.clamp(value, 10, 200)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetNoiseStrength", value => ForestBrushState.NoiseStrength = math.clamp(value, 0, 100)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetVegetationGrouping", value => ForestBrushState.VegetationGrouping = math.clamp(value, 0, 3)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetShape", SetShape));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetShapeWidth", SetShapeWidth));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetShapeLength", SetShapeLength));
            AddBinding(new TriggerBinding<int>(Mod.Id, "SetCircleBrushSize", SetCircleBrushSize));
            AddBinding(new TriggerBinding<float>(Mod.Id, "SetRotation", value => ForestBrushState.SetRotation(value)));
            AddBinding(new TriggerBinding(Mod.Id, "ResetPolygon", ForestBrushState.ResetPolygon));
            AddBinding(new TriggerBinding<bool>(Mod.Id, "SetPointerOverUI", value => ForestBrushState.PointerOverUI = value));
        }

        private void AddRotationOption(string name, System.Func<Setting, int> read,
            System.Action<Setting, int> write, int fallback)
        {
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, name,
                () => Mod.Settings != null ? read(Mod.Settings) : fallback));
            AddBinding(new TriggerBinding<int>(Mod.Id, "Set" + name, value =>
            {
                var settings = Mod.Settings;
                if (settings == null) return;
                write(settings, value);
                settings.ApplyAndSave();
            }));
        }

        private static void SavePaletteWindowLayout(string layout)
        {
            var values = layout?.Split(',');
            if (values == null || values.Length != 3 ||
                !int.TryParse(values[0], out var left) ||
                !int.TryParse(values[1], out var top) ||
                !int.TryParse(values[2], out var height) ||
                left < 0 || top < 0 || height < 230 || Mod.Settings == null)
            {
                return;
            }

            Mod.Settings.PaletteWindowLeft = left;
            Mod.Settings.PaletteWindowTop = top;
            Mod.Settings.PaletteWindowHeight = height;
            Mod.Settings.ApplyAndSave();
        }

        private bool AvenueActive => m_ToolSystem.activeTool == m_AvenueTool;

        private bool CanUseAvenue() => IsVegetationContext();

        private void ToggleAvenue()
        {
            if (!ForestBrushState.PanelVisible || !m_OwnsObjectToolState) return;
            if (AvenueActive)
            {
                m_ObjectToolSystem.TrySetPrefab(m_AvenueTool.GetPrefab());
                m_ObjectToolSystem.mode = ObjectToolSystem.Mode.Brush;
                m_ToolSystem.activeTool = m_ObjectToolSystem;
                s_LastPlacementMode = PlacementMode.Brush;
                return;
            }

            if (CanUseAvenue()) TryEnterAvenue(m_ToolSystem.activePrefab);
        }

        private bool TryEnterAvenue(PrefabBase prefab)
        {
            if (!m_AvenueTool.StartPlantSelection(prefab)) return false;

            if (ForestBrushState.SingleTreeMode) SetSingleTreeMode(false);
            ForestBrushState.HasValidCursor = false;
            m_ShortcutAddFrames = 0;
            m_ToolSystem.activeTool = m_AvenueTool;
            s_LastPlacementMode = PlacementMode.Avenue;
            return true;
        }

        private void AddAvenueOption(string name, System.Func<Setting, int> getter,
            System.Action<Setting, int> setter, int fallback)
        {
            AddUpdateBinding(new GetterValueBinding<int>(Mod.Id, name,
                () => Mod.Settings == null ? fallback : getter(Mod.Settings)));
            AddBinding(new TriggerBinding<int>(Mod.Id, "Set" + name, value =>
            {
                if (Mod.Settings == null || !AvenueActive || getter(Mod.Settings) == value) return;
                setter(Mod.Settings, value);
                Mod.Settings.ApplyAndSave();
            }));
        }

        private void AddAvenueDistance(string name, System.Func<Setting, float> getter,
            System.Action<Setting, float> setter, float fallback, System.Action onChanged = null)
        {
            AddUpdateBinding(new GetterValueBinding<float>(Mod.Id, name,
                () => Mod.Settings == null ? fallback : getter(Mod.Settings)));
            AddBinding(new TriggerBinding<float>(Mod.Id, "Set" + name, value =>
            {
                var settings = Mod.Settings;
                if (settings == null || !AvenueActive || !math.isfinite(value)) return;

                float previous = getter(settings);
                setter(settings, value);
                if (getter(settings) == previous) return;
                if (onChanged == null) settings.ApplyAndSave();
                else onChanged();
            }));
        }

        protected override void OnUpdate()
        {
            base.OnUpdate();
            UpdateEditorBrush();
            if (!ForestBrushState.PanelVisible || !m_OwnsObjectToolState)
            {
                return;
            }

            if (!AvenueActive)
            {
                if (ForestBrushState.SingleTreeMode &&
                    m_ToolSystem.activeTool == m_ObjectToolSystem &&
                    m_ObjectToolSystem.mode == ObjectToolSystem.Mode.Create &&
                    !CanUseSingleTree())
                {
                    SetSingleTreeMode(false);
                }

                ObjectToolSystem.Mode expectedMode = ForestBrushState.SingleTreeMode
                    ? ObjectToolSystem.Mode.Create : ObjectToolSystem.Mode.Brush;
                if (!IsVegetationContext() || m_ToolSystem.activeTool != m_ObjectToolSystem ||
                    m_ObjectToolSystem.mode != expectedMode)
                {
                    if (TryCloseEditorBrush()) return;
                    ClosePanel(m_ToolSystem.activeTool == m_ObjectToolSystem);
                    return;
                }
            }

            ForestBrushInput.Activate();
            ForestBrushInput.Update();
            if (m_ShortcutAddFrames > 0)
            {
                m_ShortcutConfirmed |= ForestBrushInput.IsAddingVegetation;
                if (--m_ShortcutAddFrames == 0 && m_ShortcutConfirmed)
                {
                    int prefabIndex = m_ShortcutPrefabIndex > 0 ? m_ShortcutPrefabIndex : GetAddableVegetationIndex();
                    AddVegetationByIndex(prefabIndex);
                }
            }

            if (AvenueActive || ForestBrushState.SingleTreeMode)
            {
                return;
            }

            if (ForestBrushState.Shape == ForestBrushShape.Circle)
            {
                m_ObjectToolSystem.brushSize =
                    math.max(10f, ForestBrushState.CircleBrushSize);
            }
            else if (ForestBrushState.Shape == ForestBrushShape.Square ||
                     ForestBrushState.Shape == ForestBrushShape.Rectangle)
            {
                ApplyShapeBrushBounds();
            }
            else if (ForestBrushState.Shape == ForestBrushShape.Polygon &&
                     ForestBrushState.PolygonClosed)
            {
                ApplyPolygonBrushBounds();
            }
        }

        private static void SetTreeAgeMask(int ages)
        {
            var settings = Mod.Settings;
            if (!ForestBrushState.PanelVisible || settings == null || ages == 0) return;

            int previousAges = settings.TreeAgeMask;
            settings.TreeAgeMask = ages;
            if (settings.TreeAgeMask != previousAges)
            {
                Mod.MarkSettingsForSave();
            }
        }

        private void TogglePanel()
        {
            if (TryCloseEditorBrush()) return;

            ForestBrushState.PanelVisible = !ForestBrushState.PanelVisible;
            if (!ForestBrushState.PanelVisible)
            {
                ClosePanel(true);
                return;
            }

            AcquireObjectToolState();
        }

        private bool IsPaletteOpen =>
            ForestBrushState.PanelVisible && !ForestBrushState.SingleTreeMode && ForestVegetationPalette.Active;

        private int GetAddableVegetationIndex() =>
            IsPaletteOpen && TryGetCurrentVegetation(out _, out Entity entity) &&
            !ForestVegetationPalette.Prefabs.Contains(entity) ? entity.Index : 0;

        private void AddVegetationByIndex(int prefabIndex)
        {
            if (prefabIndex <= 0 || !IsPaletteOpen) return;

            if (TryGetCurrentVegetation(out PrefabBase prefab, out Entity current) && current.Index == prefabIndex)
            {
                ForestVegetationPalette.Add(current, prefab);
                return;
            }

            using var plants = m_PlantPrefabs.ToEntityArray(Allocator.Temp);
            foreach (var plant in plants)
            {
                if (plant.Index != prefabIndex) continue;
                if (m_PrefabSystem.TryGetPrefab<PrefabBase>(plant, out prefab))
                    ForestVegetationPalette.Add(plant, prefab);
                return;
            }
        }

        private void QueueVegetationShortcut(int prefabIndex)
        {
            if (!IsPaletteOpen) return;

            // Cohtml may deliver the click before the game samples the shortcut or updates selection.
            m_ShortcutPrefabIndex = prefabIndex;
            m_ShortcutConfirmed = ForestBrushInput.IsAddingVegetation;
            m_ShortcutAddFrames = 2;
        }

        private void AcquireObjectToolState()
        {
            if (m_OwnsObjectToolState)
            {
                return;
            }

            m_PreviousTool = m_ToolSystem.activeTool;
            m_PreviousMode = m_ObjectToolSystem.mode;
            m_PreviousSelected = m_ToolSystem.selected;
            m_PreviousBrushSize = m_ObjectToolSystem.brushSize;
            m_PreviousBrushStrength = m_ObjectToolSystem.brushStrength;
            m_OwnsObjectToolState = true;

            PrefabBase selectedVegetation = m_ToolSystem.activePrefab;
            m_ToolSystem.selected = Entity.Null;
            m_ObjectToolSystem.mode = ObjectToolSystem.Mode.Brush;
            m_ToolSystem.activeTool = m_ObjectToolSystem;

            // Keep the last explicit tool choice in memory. Brush shape and dimensions
            // already live in ForestBrushState for the duration of the game process.
            if (s_LastPlacementMode == PlacementMode.Avenue)
                TryEnterAvenue(selectedVegetation);
            else if (s_LastPlacementMode == PlacementMode.Single && CanUseSingleTree())
                SetSingleTreeMode(true);

            ForestBrushInput.Activate();
        }

        private void ClosePanel(bool restorePreviousTool)
        {
            Mod.SavePendingSettings();
            if (AvenueActive)
            {
                m_ObjectToolSystem.TrySetPrefab(m_AvenueTool.GetPrefab());
                m_ToolSystem.activeTool = m_ObjectToolSystem;
            }

            ForestBrushState.PanelVisible = false;
            ForestBrushState.SingleTreeMode = false;
            ForestVegetationPalette.Active = false;
            ForestBrushState.PointerOverUI = false;
            ForestBrushState.HasValidCursor = false;
            ForestBrushInput.Deactivate();
            m_ShortcutAddFrames = 0;

            if (!m_OwnsObjectToolState)
            {
                return;
            }

            m_ObjectToolSystem.brushSize = m_PreviousBrushSize;
            m_ObjectToolSystem.brushStrength = m_PreviousBrushStrength;
            m_ObjectToolSystem.mode = m_PreviousMode;

            if (restorePreviousTool &&
                m_ToolSystem.activeTool == m_ObjectToolSystem &&
                m_PreviousTool != null)
            {
                m_ToolSystem.selected = m_PreviousSelected;
                m_ToolSystem.activeTool = m_PreviousTool;
            }

            m_PreviousTool = null;
            m_OwnsObjectToolState = false;
        }

        private bool CanUseSingleTree()
        {
            return Mod.SingleTreeAddonEnabled &&
                m_ToolSystem.activeTool == m_ObjectToolSystem &&
                m_ToolSystem.activePrefab != null &&
                m_PrefabSystem.TryGetEntity(m_ToolSystem.activePrefab, out Entity prefab) &&
                (EntityManager.HasComponent<PlantData>(prefab) || EntityManager.HasComponent<TreeData>(prefab));
        }

        private void SetSingleTreeMode(bool enabled)
        {
            ForestBrushState.SingleTreeMode = enabled;
            s_LastPlacementMode = enabled ? PlacementMode.Single : PlacementMode.Brush;
            ForestBrushState.HasValidCursor = false;
            m_ObjectToolSystem.mode = enabled ? ObjectToolSystem.Mode.Create : ObjectToolSystem.Mode.Brush;
            if (enabled)
            {
                m_ShortcutAddFrames = 0;
            }
        }

        private void SetShape(int value)
        {
            ForestBrushState.SetShape(value);

            if (!ForestBrushState.PanelVisible || !m_OwnsObjectToolState)
            {
                return;
            }

            if (ForestBrushState.SingleTreeMode)
            {
                SetSingleTreeMode(false);
            }
            else if (!AvenueActive)
            {
                s_LastPlacementMode = PlacementMode.Brush;
            }

            if (ForestBrushState.Shape == ForestBrushShape.Circle ||
                (ForestBrushState.Shape == ForestBrushShape.Polygon &&
                 !ForestBrushState.PolygonClosed))
            {
                m_ObjectToolSystem.brushSize =
                    math.max(10f, ForestBrushState.CircleBrushSize);
            }
            else if (ForestBrushState.Shape == ForestBrushShape.Polygon)
            {
                ApplyPolygonBrushBounds();
            }
            else
            {
                ApplyShapeBrushBounds();
            }
        }

        private void SetShapeWidth(int value)
        {
            ForestBrushState.ShapeWidth = math.clamp(value, 10, 1000);
            if (ForestBrushState.PanelVisible && m_OwnsObjectToolState)
            {
                ApplyShapeBrushBounds();
            }
        }

        private void SetShapeLength(int value)
        {
            ForestBrushState.ShapeLength = math.clamp(value, 10, 1000);
            if (ForestBrushState.PanelVisible && m_OwnsObjectToolState)
            {
                ApplyShapeBrushBounds();
            }
        }

        private void SetCircleBrushSize(int value)
        {
            ForestBrushState.CircleBrushSize = math.clamp(value, 10, 1000);
            if (ForestBrushState.PanelVisible &&
                ForestBrushState.Shape == ForestBrushShape.Circle &&
                m_OwnsObjectToolState)
            {
                m_ObjectToolSystem.brushSize = ForestBrushState.CircleBrushSize;
            }
        }

        private void ApplyShapeBrushBounds()
        {
            float width = ForestBrushState.ShapeWidth;
            float length = ForestBrushState.Shape == ForestBrushShape.Square
                ? width
                : ForestBrushState.ShapeLength;

            m_ObjectToolSystem.brushSize =
                math.sqrt(width * width + length * length) * 1.5f;
        }

        private void ApplyPolygonBrushBounds()
        {
            m_ObjectToolSystem.brushSize =
                math.max(10f, ForestBrushState.PolygonBoundingRadius * 3f);
        }

        private bool IsVegetationContext() =>
            (AvenueActive || m_ToolSystem.activeTool == m_ObjectToolSystem ||
             m_ToolSystem.activeTool?.toolID == "Tree Controller Tool") &&
            TryGetCurrentVegetation(out _, out _);

        private bool TryGetCurrentVegetation(out PrefabBase prefab, out Entity entity)
        {
            prefab = m_ToolSystem.activePrefab;
            entity = Entity.Null;
            return prefab != null && m_PrefabSystem.TryGetEntity(prefab, out entity) &&
                (EntityManager.HasComponent<PlantData>(entity) || EntityManager.HasComponent<TreeData>(entity));
        }

        protected override void OnStopRunning()
        {
            if (!TryCloseEditorBrush() && m_OwnsObjectToolState)
                ClosePanel(true);
            Mod.SavePendingSettings();
            base.OnStopRunning();
        }

        protected override void OnDestroy()
        {
            UnregisterEditorTool();
            ClosePanel(true);
            ForestVegetationPalette.Clear();
            base.OnDestroy();
        }
    }
}
