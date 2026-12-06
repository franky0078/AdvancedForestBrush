using Colossal.IO.AssetDatabase;
using Game.Modding;
using Game.Input;
using Game.Settings;
using Game.Tools;
using Unity.Mathematics;

namespace AdvancedForestBrush
{
    public enum ForestPreviewMode { Legacy, Detailed }
    public enum RoadPreviewMode { Legacy, Normal, Detailed }

    [FileLocation(nameof(AdvancedForestBrush))]
    [SettingsUITabOrder(kSection, kPreviewSection, kControlsSection)]
    [SettingsUIGroupOrder(kDefaultsGroup, kRotationGroup, kForestPreviewGroup, kRoadPreviewGroup, kControlsGroup, kAboutGroup)]
    [SettingsUIShowGroupName(kDefaultsGroup, kRotationGroup, kForestPreviewGroup, kRoadPreviewGroup, kControlsGroup, kAboutGroup)]
    [SettingsUIMouseAction(kRotateAction, ActionType.Button,
        SettingsUIInputActionAttribute.kDefaultRebindOptions,
        ModifierOptions.Allow, true, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kRotateAction, ActionType.Button,
        SettingsUIInputActionAttribute.kDefaultRebindOptions,
        ModifierOptions.Allow, true, usages: new[] { Usages.kToolUsage })]
    [SettingsUIMouseAction(kAddVegetationAction, ActionType.Button,
        RebindOptions.All, ModifierOptions.Allow, true, usages: new[] { Usages.kToolUsage })]
    [SettingsUIKeyboardAction(kAddVegetationAction, ActionType.Button,
        SettingsUIInputActionAttribute.kDefaultRebindOptions,
        ModifierOptions.Allow, true, usages: new[] { Usages.kToolUsage })]
    public sealed class Setting : ModSetting
    {
        public const string kSection = "Main";
        public const string kPreviewSection = "Preview";
        public const string kForestPreviewGroup = "ForestPreview";
        public const string kRoadPreviewGroup = "RoadPreview";
        public const string kControlsSection = "Controls";
        public const string kDefaultsGroup = "Defaults";
        public const string kControlsGroup = "Bindings";
        public const string kAboutGroup = "About";
        public const string kRotationGroup = "VegetationRotation";
        public const string kRotateAction = "RotateBrush";
        // The game uses this ID to restore existing custom key bindings.
        public const string kAddVegetationAction = "AddSpeciesToList";

        [SettingsUISection(kControlsSection, kControlsGroup)]
        [SettingsUIMouseBinding(BindingMouse.Right, kRotateAction, ctrl: true)]
        public ProxyBinding RotateMouse { get; set; }

        [SettingsUISection(kControlsSection, kControlsGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.None, kRotateAction)]
        public ProxyBinding RotateKeyboard { get; set; }

        [SettingsUISection(kControlsSection, kControlsGroup)]
        [SettingsUIMouseBinding(BindingMouse.Left, kAddVegetationAction, ctrl: true)]
        public ProxyBinding AddSpeciesMouse { get; set; }

        [SettingsUISection(kControlsSection, kControlsGroup)]
        [SettingsUIKeyboardBinding(BindingKeyboard.None, kAddVegetationAction)]
        public ProxyBinding AddSpeciesKeyboard { get; set; }

        [SettingsUISection(kControlsSection, kControlsGroup)]
        public bool ResetBindings
        {
            set
            {
                if (value)
                {
                    ResetKeyBindings();
                }
            }
        }

        private ForestBrushShape m_DefaultShape;
        private int m_DefaultCircleBrushSize;
        private int m_DefaultShapeWidth;
        private int m_DefaultRectangleLength;
        private int m_DefaultRotation;
        private int m_DefaultDensity;
        private ForestNoiseMode m_DefaultNoiseMode;
        private int m_DefaultNoiseScale;
        private int m_DefaultNoiseStrength;
        private ForestVegetationGrouping m_DefaultVegetationGrouping;
        private bool m_EnableDiagnosticLogging;
        private int m_TreeAgeMask;
        private int m_VegetationSpacing;

        [SettingsUIHidden]
        public int TreeAgeMask
        {
            get => m_TreeAgeMask;
            set
            {
                const int supportedAges = (int)(AgeMask.Sapling | AgeMask.Young | AgeMask.Mature | AgeMask.Elderly | AgeMask.Dead);
                int ages = value & supportedAges;
                m_TreeAgeMask = ages == 0 ? (int)AgeMask.Mature : ages;
            }
        }

        [SettingsUIHidden]
        public int PaletteWindowLeft { get; set; }

        [SettingsUIHidden]
        public int PaletteWindowTop { get; set; }

        [SettingsUIHidden]
        public int PaletteWindowHeight { get; set; }

        // Serialized keys retained for settings from earlier versions.
        [SettingsUIHidden]
        public string SpeciesProfiles { get; set; } = "";

        [SettingsUIHidden]
        public ForestVegetationGrouping DefaultSpeciesGrouping
        {
            get => DefaultVegetationGrouping;
            set => DefaultVegetationGrouping = value;
        }

        [SettingsUIHidden]
        public bool FillVegetationGaps { get; set; }

        [SettingsUIHidden]
        public int VegetationSpacing
        {
            get => m_VegetationSpacing;
            set => m_VegetationSpacing = math.clamp(value, 1, 50);
        }

        [SettingsUIHidden]
        public int PathGap { get; set; }

        [SettingsUIHidden]
        public int PathWidth { get; set; }

        [SettingsUIHidden]
        public int PathTransition { get; set; }

        [SettingsUIHidden]
        public int PathClearings { get; set; }

        [SettingsUIHidden]
        public int PathClearingSize { get; set; }

        [SettingsUIHidden]
        public int PathSeed { get; set; }

        private int m_AvenueSide = 0;
        private float m_AvenueSpacing = 12f;
        private float m_AvenueOffset = 2f;
        private float m_AvenueJunctionDistance = 3f;

        [SettingsUIHidden]
        public int AvenueSide
        {
            get => m_AvenueSide;
            set => m_AvenueSide = math.clamp(value, 0, 2);
        }

        [SettingsUIHidden]
        public float AvenueSpacing
        {
            get => m_AvenueSpacing;
            set => m_AvenueSpacing = AvenueDistance(value, 4f, 60f, 12f);
        }

        [SettingsUIHidden]
        public float AvenueOffset
        {
            get => m_AvenueOffset;
            set => m_AvenueOffset = AvenueDistance(value, 0f, 30f, 2f);
        }

        [SettingsUIHidden]
        public float AvenueJunctionDistance
        {
            get => m_AvenueJunctionDistance;
            set => m_AvenueJunctionDistance = AvenueDistance(value, 0f, 30f, 3f);
        }

        private static float AvenueDistance(float value, float min, float max, float fallback) =>
            math.isfinite(value) ? math.floor(math.clamp(value, min, max) * 2f + 0.5f) * 0.5f : fallback;

        public Setting(IMod mod)
            : base(mod)
        {
            SetDefaults();
        }

        [SettingsUISection(kSection, kDefaultsGroup)]
        public ForestBrushShape DefaultShape
        {
            get => m_DefaultShape;
            set
            {
                m_DefaultShape = (ForestBrushShape)math.clamp((int)value, 0, 3);
                ForestBrushState.SetShape((int)m_DefaultShape);
            }
        }

        [SettingsUISlider(min = 10, max = 1000, step = 10)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultCircleBrushSize
        {
            get => m_DefaultCircleBrushSize;
            set
            {
                m_DefaultCircleBrushSize = math.clamp(value, 10, 1000);
                ForestBrushState.CircleBrushSize = m_DefaultCircleBrushSize;
            }
        }

        [SettingsUISlider(min = 10, max = 1000, step = 10)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultShapeWidth
        {
            get => m_DefaultShapeWidth;
            set
            {
                m_DefaultShapeWidth = math.clamp(value, 10, 1000);
                ForestBrushState.ShapeWidth = m_DefaultShapeWidth;
            }
        }

        [SettingsUISlider(min = 10, max = 1000, step = 10)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultRectangleLength
        {
            get => m_DefaultRectangleLength;
            set
            {
                m_DefaultRectangleLength = math.clamp(value, 10, 1000);
                ForestBrushState.ShapeLength = m_DefaultRectangleLength;
            }
        }

        [SettingsUISlider(min = 0, max = 355, step = 5)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultRotation
        {
            get => m_DefaultRotation;
            set
            {
                m_DefaultRotation = math.clamp(value, 0, 355);
                ForestBrushState.SetRotation(m_DefaultRotation);
            }
        }

        [SettingsUISlider(min = 10, max = 300, step = 5)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultDensity
        {
            get => m_DefaultDensity;
            set
            {
                m_DefaultDensity = math.clamp(value, 10, 300);
                ForestBrushState.SetDensity(m_DefaultDensity);
            }
        }

        [SettingsUISection(kSection, kDefaultsGroup)]
        public ForestNoiseMode DefaultNoiseMode
        {
            get => m_DefaultNoiseMode;
            set
            {
                m_DefaultNoiseMode = (ForestNoiseMode)math.clamp((int)value, 0, 4);
                ForestBrushState.NoiseMode = m_DefaultNoiseMode;
            }
        }

        [SettingsUISlider(min = 10, max = 200, step = 5)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultNoiseScale
        {
            get => m_DefaultNoiseScale;
            set
            {
                m_DefaultNoiseScale = math.clamp(value, 10, 200);
                ForestBrushState.NoiseScale = m_DefaultNoiseScale;
            }
        }

        [SettingsUISlider(min = 0, max = 100, step = 5)]
        [SettingsUISection(kSection, kDefaultsGroup)]
        public int DefaultNoiseStrength
        {
            get => m_DefaultNoiseStrength;
            set
            {
                m_DefaultNoiseStrength = math.clamp(value, 0, 100);
                ForestBrushState.NoiseStrength = m_DefaultNoiseStrength;
            }
        }

        [SettingsUISection(kSection, kDefaultsGroup)]
        public ForestVegetationGrouping DefaultVegetationGrouping
        {
            get => m_DefaultVegetationGrouping;
            set
            {
                m_DefaultVegetationGrouping = (ForestVegetationGrouping)math.clamp((int)value, 0, 3);
                ForestBrushState.VegetationGrouping = (int)m_DefaultVegetationGrouping;
            }
        }

        // Missing preview modes fall back to legacy settings regardless of load order.
        private int m_ForestPreviewMode = -1;
        private int m_RoadPreviewMode = -1;

        [SettingsUIHidden]
        public bool DetailedPathPreview { get; set; }

        [SettingsUIHidden]
        public bool LegacyPathPreview { get; set; }

        [SettingsUISection(kPreviewSection, kForestPreviewGroup)]
        public ForestPreviewMode ForestPreview
        {
            get => m_ForestPreviewMode < 0
                ? (DetailedPathPreview ? ForestPreviewMode.Detailed : ForestPreviewMode.Legacy)
                : (ForestPreviewMode)m_ForestPreviewMode;
            set => m_ForestPreviewMode = math.clamp((int)value, 0, 1);
        }

        [SettingsUISection(kPreviewSection, kRoadPreviewGroup)]
        public RoadPreviewMode RoadPreview
        {
            get => m_RoadPreviewMode < 0
                ? (LegacyPathPreview ? RoadPreviewMode.Legacy
                    : DetailedPathPreview ? RoadPreviewMode.Detailed : RoadPreviewMode.Normal)
                : (RoadPreviewMode)m_RoadPreviewMode;
            set => m_RoadPreviewMode = math.clamp((int)value, 0, 2);
        }

        private int m_RandomRotationMin;
        private int m_RandomRotationMax = 360;
        private int m_RandomRotationChance;

        [SettingsUIHidden]
        public bool RandomVegetationRotation { get; set; }

        [SettingsUISlider(min = 0, max = 360, step = 5)]
        [SettingsUISection(kSection, kRotationGroup)]
        public int RandomRotationMin
        {
            get => m_RandomRotationMin;
            set => m_RandomRotationMin = math.clamp(value, 0, m_RandomRotationMax);
        }

        [SettingsUISlider(min = 0, max = 360, step = 5)]
        [SettingsUISection(kSection, kRotationGroup)]
        public int RandomRotationMax
        {
            get => m_RandomRotationMax;
            set => m_RandomRotationMax = math.clamp(value, m_RandomRotationMin, 360);
        }

        [SettingsUISlider(min = 0, max = 100, step = 5)]
        [SettingsUISection(kSection, kRotationGroup)]
        public int RandomRotationChance
        {
            get => m_RandomRotationChance;
            set => m_RandomRotationChance = math.clamp(value, 0, 100);
        }

        [SettingsUISection(kSection, kDefaultsGroup)]
        public bool ResetToDefaults
        {
            set => SetDefaults();
        }

        [SettingsUISection(kSection, kAboutGroup)]
        public bool EnableDiagnosticLogging
        {
            get => m_EnableDiagnosticLogging;
            set
            {
                if (m_EnableDiagnosticLogging == value) return;
                m_EnableDiagnosticLogging = value;
                Mod.Log?.Info($"Advanced Forest Brush diagnostic logging {(value ? "enabled" : "disabled")}.");
            }
        }

        [SettingsUISection(kSection, kAboutGroup)]
        public string Version => Mod.ModVersion;

        public override void SetDefaults()
        {
            TreeAgeMask = (int)AgeMask.Mature;
            AvenueSide = 0;
            AvenueSpacing = 12;
            AvenueOffset = 2f;
            AvenueJunctionDistance = 3f;
            PathGap = ForestBrushState.PathGap = 4;
            PathWidth = ForestBrushState.PathWidth = 100;
            PathTransition = ForestBrushState.PathTransition = 20;
            PathClearings = ForestBrushState.PathClearings = 25;
            PathClearingSize = ForestBrushState.PathClearingSize = 60;
            PathSeed = ForestBrushState.PathSeed = 1977;
            ForestBrushState.PathForest = false;
            DetailedPathPreview = false;
            LegacyPathPreview = false;
            m_ForestPreviewMode = -1;
            m_RoadPreviewMode = -1;
            RandomVegetationRotation = false;
            RandomRotationMin = 0;
            RandomRotationMax = 360;
            RandomRotationChance = 100;
            DefaultShape = ForestBrushShape.Circle;
            DefaultCircleBrushSize = 100;
            DefaultShapeWidth = 100;
            DefaultRectangleLength = 150;
            DefaultRotation = 0;
            DefaultDensity = 100;
            DefaultNoiseMode = ForestNoiseMode.Uniform;
            DefaultNoiseScale = 45;
            DefaultNoiseStrength = 50;
            DefaultVegetationGrouping = ForestVegetationGrouping.Off;
            EnableDiagnosticLogging = false;
            PaletteWindowLeft = -1;
            PaletteWindowTop = -1;
            PaletteWindowHeight = 320;
            FillVegetationGaps = false;
            VegetationSpacing = 6;
        }

        public void ApplyToState()
        {
            ForestBrushState.PathGap = math.clamp(PathGap, 0, 50);
            ForestBrushState.PathWidth = math.clamp(PathWidth, 10, 300);
            ForestBrushState.PathTransition = math.clamp(PathTransition, 1, 100);
            ForestBrushState.PathClearings = math.clamp(PathClearings, 0, 80);
            ForestBrushState.PathClearingSize = math.clamp(PathClearingSize, 10, 200);
            ForestBrushState.PathSeed = math.clamp(PathSeed, 1, 999999);
            ForestBrushState.SetShape((int)DefaultShape);
            ForestBrushState.CircleBrushSize = DefaultCircleBrushSize;
            ForestBrushState.ShapeWidth = DefaultShapeWidth;
            ForestBrushState.ShapeLength = DefaultRectangleLength;
            ForestBrushState.SetRotation(DefaultRotation);
            ForestBrushState.SetDensity(DefaultDensity);
            ForestBrushState.NoiseMode = DefaultNoiseMode;
            ForestBrushState.NoiseScale = DefaultNoiseScale;
            ForestBrushState.NoiseStrength = DefaultNoiseStrength;
            ForestBrushState.VegetationGrouping = (int)DefaultVegetationGrouping;
        }
    }
}
