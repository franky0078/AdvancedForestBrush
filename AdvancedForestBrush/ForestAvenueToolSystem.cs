using System.Collections.Generic;
using System.Reflection;
using Colossal.Collections;
using Colossal.Entities;
using Colossal.Mathematics;
using Colossal.Serialization.Entities;
using Game;
using Game.Common;
using Game.Net;
using Game.Prefabs;
using Game.Rendering;
using Game.Simulation;
using Game.Tools;
using Game.UI;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using AgeMask = Game.Tools.AgeMask;
using ObjectGeometryFlags = Game.Objects.GeometryFlags;
using ObjectSearchSystem = Game.Objects.SearchSystem;
using ObjectTransform = Game.Objects.Transform;
using NetSearchSystem = Game.Net.SearchSystem;

namespace AdvancedForestBrush
{
    public partial class ForestAvenueToolSystem : ToolBaseSystem
    {
        private const float CandidateClearance = 1.25f;
        private const float GeometryRefreshInterval = 0.1f;
        private float m_RowEdgeOffset;
        private int m_RejectedTerrain, m_RejectedWater, m_RejectedSpacing, m_RejectedObjects, m_RejectedNetworks;
        private readonly Dictionary<int2, int> m_CandidateCells = new Dictionary<int2, int>();
        private readonly List<int> m_CandidateLinks = new List<int>();
        private readonly Dictionary<Entity, (bool Valid, Bezier4x3 Curve, float Width)> m_NetworkCache =
            new Dictionary<Entity, (bool, Bezier4x3, float)>();
        private readonly List<PlantPlacement> m_Candidates = new List<PlantPlacement>();
        private readonly List<PlantPlacement> m_Positions = new List<PlantPlacement>();
        private readonly List<PlantPlacement> m_PreviousPositions = new List<PlantPlacement>();
        private readonly List<(Entity Prefab, uint WeightLimit)> m_Plants = new List<(Entity, uint)>();
        private readonly List<float> m_ArcLengths = new List<float>();
        private readonly List<float> m_RowLengths = new List<float>();
        private readonly List<List<Entity>> m_Undo = new List<List<Entity>>();
        private readonly List<PrefabBase> m_SelectedPlants = new List<PrefabBase>();
        private PrefabBase m_Prefab;
        private uint m_SelectionRevision;
        private ObjectToolSystem m_ObjectTool;
        private ToolOutputBarrier m_OutputBarrier;
        private TerrainSystem m_Terrain;
        private WaterSystem m_Water;
        private OverlayRenderSystem m_Overlay;
        private ObjectSearchSystem m_ObjectSearch;
        private NetSearchSystem m_NetSearch;
        private EntityQuery m_PreviewObjects;
        private readonly List<Entity> m_SelectedRoads = new List<Entity>();
        private readonly List<RoadSegment> m_Roads = new List<RoadSegment>();
        private uint m_PreviewSignature;
        private uint m_SelectedGeometry;
        private float m_NextGeometryRefresh;
        private float m_PreviewJunctionDistance;
        private float m_GapUpdateAfter;
        private bool m_PreviewBuilt;
        private bool m_ConfirmRequested;
        private bool m_UndoRequested;

        public override string toolID => "Advanced Forest Brush Avenue";
        internal int RoadCount => m_SelectedRoads.Count;
        internal string SelectionNamesJson { get; private set; } = "[]";
        internal string SelectionAssetsJson { get; private set; } = "[]";
        internal int PointCount => m_Positions.Count;
        internal bool CanUndo => m_Undo.Count > 0;
        internal bool IsBlocked { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            m_ObjectTool = World.GetOrCreateSystemManaged<ObjectToolSystem>();
            m_OutputBarrier = World.GetOrCreateSystemManaged<ToolOutputBarrier>();
            m_Terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            m_Water = World.GetOrCreateSystemManaged<WaterSystem>();
            m_Overlay = World.GetOrCreateSystemManaged<OverlayRenderSystem>();
            m_ObjectSearch = World.GetOrCreateSystemManaged<ObjectSearchSystem>();
            m_NetSearch = World.GetOrCreateSystemManaged<NetSearchSystem>();
            m_PreviewObjects = GetEntityQuery(
                ComponentType.ReadOnly<Temp>(), ComponentType.ReadOnly<Game.Objects.Object>(),
                ComponentType.ReadOnly<ObjectTransform>(), ComponentType.ReadOnly<PrefabRef>(),
                ComponentType.Exclude<Deleted>(), ComponentType.Exclude<Overridden>(),
                ComponentType.Exclude<Owner>(), ComponentType.Exclude<Applied>());
        }

        public override PrefabBase GetPrefab() => m_Prefab;

        public override bool TrySetPrefab(PrefabBase prefab)
        {
            if (m_ToolSystem.activeTool != this || !TryGetPlantEntity(prefab, out _)) return false;

            var keyboard = Keyboard.current;
            bool extend = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            if (extend && ForestVegetationPalette.Active)
            {
                // The existing palette shortcut owns Ctrl-click while the palette is open.
                m_Prefab = prefab;
                if (m_SelectedPlants.Count == 0) UpdateSelection();
                m_ToolSystem.EventPrefabChanged?.Invoke(m_Prefab);
            }
            else if (extend)
            {
                SetPlantSelected(prefab, !m_SelectedPlants.Contains(prefab));
            }
            else
            {
                m_SelectedPlants.Clear();
                SetPlantSelected(prefab, true);
            }

            return true;
        }

        internal void SetAssetSelected(int assetIndex, bool selected)
        {
            if (!ForestBrushState.PanelVisible || m_ToolSystem.activeTool != this ||
                ForestVegetationPalette.Active) return;

            // Only the currently focused asset can be reselected from an empty selection.
            PrefabBase plant = selected ? m_Prefab : m_SelectedPlants.Find(prefab =>
                TryGetPlantEntity(prefab, out Entity candidate) && candidate.Index == assetIndex);
            if (TryGetPlantEntity(plant, out Entity entity) && entity.Index == assetIndex &&
                (!selected || m_SelectedPlants.Count == 0))
            {
                SetPlantSelected(plant, selected);
            }
        }

        private void SetPlantSelected(PrefabBase plant, bool selected)
        {
            if (selected)
            {
                m_SelectedPlants.Add(plant);
                m_Prefab = plant;
            }
            else
            {
                m_SelectedPlants.Remove(plant);
                if (m_SelectedPlants.Count > 0 && !m_SelectedPlants.Contains(m_Prefab))
                    m_Prefab = m_SelectedPlants[0];
            }

            UpdateSelection();
            m_ToolSystem.EventPrefabChanged?.Invoke(m_Prefab);
        }

        internal bool StartPlantSelection(PrefabBase prefab)
        {
            if (!TryGetPlantEntity(prefab, out _)) return false;

            m_Prefab = prefab;
            m_SelectedPlants.Clear();
            m_SelectedPlants.Add(prefab);

            var tools = m_ToolSystem.tools;
            var treeController = tools.Find(tool => tool.toolID == "Tree Controller Tool");
            if (treeController != null)
            {
                // Use Tree Controller's public selection accessor without requiring the mod.
                var accessor = treeController.GetType().GetMethod("GetSelectedPrefabs", System.Type.EmptyTypes);
                try
                {
                    if (accessor?.Invoke(treeController, null) is List<PrefabBase> selection &&
                        selection.Contains(prefab))
                    {
                        foreach (PrefabBase plant in selection)
                        {
                            if (!m_SelectedPlants.Contains(plant) && TryGetPlantEntity(plant, out _))
                                m_SelectedPlants.Add(plant);
                        }
                    }
                }
                catch (TargetInvocationException error)
                {
                    Mod.LogDiagnosticInfo($"Could not read the Tree Controller selection: {error.InnerException?.Message ?? error.Message}");
                }
            }

            // Another tool may have changed the order since this system was created.
            tools.Remove(this);
            tools.Insert(0, this);
            UpdateSelection();
            return true;
        }

        private bool TryGetPlantEntity(PrefabBase prefab, out Entity entity)
        {
            entity = Entity.Null;
            return prefab != null && m_PrefabSystem.TryGetEntity(prefab, out entity) &&
                IsPlant(entity);
        }

        private bool IsPlant(Entity prefab) =>
            EntityManager.HasComponent<TreeData>(prefab) || EntityManager.HasComponent<PlantData>(prefab);

        private void UpdateSelection()
        {
            m_SelectionRevision++;
            SelectionNamesJson = ForestVegetationPalette.StringListJson(m_SelectedPlants.ConvertAll(plant => plant.name));

            var assets = new List<string>(m_SelectedPlants.Count);
            foreach (PrefabBase plant in m_SelectedPlants)
                AddSelectionAsset(assets, plant, true);

            // Keep the toolbar focused so its category stays open when the last asset is removed.
            if (m_SelectedPlants.Count == 0)
                AddSelectionAsset(assets, m_Prefab, false);

            SelectionAssetsJson = "[" + string.Join(",", assets) + "]";
        }

        private void AddSelectionAsset(List<string> assets, PrefabBase plant, bool selected)
        {
            if (!TryGetPlantEntity(plant, out Entity entity)) return;

            var images = new List<string>(2);
            string thumbnail = ImageSystem.GetThumbnail(plant);
            string icon = ImageSystem.GetIcon(plant);
            if (!string.IsNullOrEmpty(thumbnail)) images.Add(thumbnail);
            if (!string.IsNullOrEmpty(icon) && icon != thumbnail) images.Add(icon);

            assets.Add("{\"id\":" + entity.Index + ",\"selected\":" + (selected ? "true" : "false") +
                ",\"images\":" + ForestVegetationPalette.StringListJson(images) + "}");
        }

        public override void InitializeRaycast()
        {
            base.InitializeRaycast();
            m_ToolRaycastSystem.typeMask = TypeMask.Net;
            m_ToolRaycastSystem.collisionMask = CollisionMask.OnGround;
            m_ToolRaycastSystem.netLayerMask = Layer.Road | Layer.PublicTransportRoad;
        }

        protected override void OnStartRunning()
        {
            base.OnStartRunning();
            applyAction.shouldBeEnabled = true;
            cancelAction.shouldBeEnabled = true;
        }

        protected override void OnStopRunning()
        {
            ResetRoads();
            m_ConfirmRequested = false;
            m_UndoRequested = false;
            base.OnStopRunning();
        }

        protected override void OnGameLoadingComplete(Purpose purpose, GameMode mode)
        {
            base.OnGameLoadingComplete(purpose, mode);
            ResetRoads();
            m_Undo.Clear();
        }

        internal void RequestConfirm() => m_ConfirmRequested = true;
        internal void RequestUndo() => m_UndoRequested = true;

        internal void DeferJunctionPreview() => m_GapUpdateAfter = UnityEngine.Time.unscaledTime + 0.12f;

        protected override JobHandle OnUpdate(JobHandle inputDeps)
        {
            applyMode = ApplyMode.Clear;
            bool pointerOverUI = ForestBrushState.PointerOverUI ||
                (m_ToolRaycastSystem.raycastFlags & RaycastFlags.UIDisable) != 0;
            var keyboard = Keyboard.current;
            bool extend = keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
            bool click = !pointerOverUI && (applyAction.WasPressedThisFrame() ||
                (extend && Mouse.current?.leftButton.wasPressedThisFrame == true));
            bool confirm = m_ConfirmRequested || (click && !extend && RoadCount > 0);
            m_ConfirmRequested = false;

            if (m_UndoRequested)
            {
                m_UndoRequested = false;
                Undo();
                ResetRoads();
                return inputDeps;
            }

            if ((!pointerOverUI && cancelAction.WasPressedThisFrame()) ||
                Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            {
                ResetRoads();
                return inputDeps;
            }

            if (!ForestBrushState.PanelVisible || Mod.Settings == null ||
                m_Prefab == null || !m_PrefabSystem.TryGetEntity(m_Prefab, out Entity prefab))
            {
                ResetRoads();
                return inputDeps;
            }

            Entity hoveredRoad = Entity.Null;
            Bezier4x3 hoveredCurve = default;
            bool showHover = !pointerOverUI && (RoadCount == 0 || extend) &&
                GetRaycastResult(out hoveredRoad, out _) &&
                TryGetNetwork(hoveredRoad, true, out _, out hoveredCurve, out _);
            if (showHover && click)
            {
                if (!m_SelectedRoads.Remove(hoveredRoad)) m_SelectedRoads.Add(hoveredRoad);
                m_PreviewBuilt = false;
            }

            Setting settings = Mod.Settings;
            float now = UnityEngine.Time.unscaledTime;
            if (!m_PreviewBuilt || confirm || now >= m_NextGeometryRefresh)
            {
                m_SelectedGeometry = CollectSelectedRoads();
                m_NextGeometryRefresh = now + GeometryRefreshInterval;
            }
            uint geometry = m_SelectedGeometry;
            showHover = showHover && !m_SelectedRoads.Contains(hoveredRoad);
            if (m_Roads.Count == 0)
            {
                ResetRoads();
                return DrawPreview(inputDeps, showHover, hoveredCurve);
            }

            uint signature = PreviewSignature(prefab, geometry, settings, DecorationModeCompat.Get(m_ObjectTool));
            bool refreshCandidates = !m_PreviewBuilt || signature != m_PreviewSignature;
            float junctionDistance = settings.AvenueJunctionDistance;
            bool gapChanged = junctionDistance != m_PreviewJunctionDistance;
            if (refreshCandidates || confirm || (gapChanged && now >= m_GapUpdateAfter))
            {
                m_PreviousPositions.Clear();
                m_PreviousPositions.AddRange(m_Positions);
                if (refreshCandidates || confirm) BuildCandidates(settings);
                FilterJunctionGap(junctionDistance);

                bool rebuild = refreshCandidates || !PositionsMatch(m_PreviousPositions, m_Positions);
                m_PreviewJunctionDistance = junctionDistance;
                m_PreviewSignature = signature;
                m_PreviewBuilt = true;
                if (rebuild)
                {
                    IsBlocked = false;
                    WriteDefinitions(settings);
                    return DrawPreview(inputDeps, showHover, hoveredCurve);
                }
            }

            applyMode = ApplyMode.None;
            if (confirm && m_Positions.Count > 0)
            {
                IsBlocked = !GetAllowApply() || !RememberPreviewObjects();
                if (!IsBlocked)
                {
                    applyMode = ApplyMode.Apply;
                    ResetRoads();
                    return inputDeps;
                }
            }

            return DrawPreview(inputDeps, showHover, hoveredCurve);
        }

        private struct RoadSegment
        {
            public Entity Road;
            public Edge Edge;
            public Bezier4x3 Curve;
            public float HalfWidth;
            public JunctionMouth StartMouth, EndMouth;
        }

        private struct JunctionMouth
        {
            public bool IsJunction, HasGeometry;
            public float2 Left, Right;

            public uint GeometryHash() => math.hash(new uint4(IsJunction ? 1u : 0u,
                HasGeometry ? 1u : 0u, math.hash(Left), math.hash(Right)));
        }

        private uint CollectSelectedRoads()
        {
            m_Roads.Clear();
            uint geometry = 0;
            for (int i = 0; i < m_SelectedRoads.Count; i++)
            {
                Entity road = m_SelectedRoads[i];
                if (!TryGetNetwork(road, true, out Edge edge, out Bezier4x3 curve, out float halfWidth))
                {
                    m_SelectedRoads.RemoveAt(i--);
                    continue;
                }

                bool hasGeometry = EntityManager.TryGetComponent(road, out EdgeGeometry roadGeometry);
                var segment = new RoadSegment
                {
                    Road = road,
                    Edge = edge,
                    Curve = curve,
                    HalfWidth = halfWidth,
                    StartMouth = GetJunctionMouth(edge.m_Start, hasGeometry,
                        roadGeometry.m_Start.m_Left.a.xz, roadGeometry.m_Start.m_Right.a.xz),
                    EndMouth = GetJunctionMouth(edge.m_End, hasGeometry,
                        roadGeometry.m_End.m_Left.d.xz, roadGeometry.m_End.m_Right.d.xz)
                };
                m_Roads.Add(segment);
                uint shape = math.hash(new uint4(math.hash(curve.a), math.hash(curve.b),
                    math.hash(curve.c), math.hash(curve.d)));
                uint profile = math.hash(new uint3(math.asuint(halfWidth),
                    segment.StartMouth.GeometryHash(), segment.EndMouth.GeometryHash()));
                uint identity = math.hash(new uint3(math.hash(new int2(road.Index, road.Version)),
                    math.hash(new int2(edge.m_Start.Index, edge.m_Start.Version)),
                    math.hash(new int2(edge.m_End.Index, edge.m_End.Version))));
                geometry = math.hash(new uint4(geometry, shape, profile, identity));
            }
            return geometry;
        }

        private bool?[] OrientSelectedRoads()
        {
            // Keep the chosen side consistent when the game stores neighboring edges in opposite directions.
            var reversed = new bool?[m_Roads.Count];
            var pending = new List<int>(m_Roads.Count);
            for (int first = 0; first < m_Roads.Count; first++)
            {
                if (reversed[first].HasValue) continue;
                reversed[first] = false;
                pending.Clear();
                pending.Add(first);
                for (int index = 0; index < pending.Count; index++)
                {
                    int current = pending[index];
                    Edge edge = m_Roads[current].Edge;
                    Entity entrance = reversed[current] == true ? edge.m_End : edge.m_Start;
                    Entity exit = reversed[current] == true ? edge.m_Start : edge.m_End;
                    for (int next = 0; next < m_Roads.Count; next++)
                    {
                        if (reversed[next].HasValue) continue;
                        Edge neighbor = m_Roads[next].Edge;
                        if (entrance == neighbor.m_Start || exit == neighbor.m_End)
                            reversed[next] = true;
                        else if (entrance == neighbor.m_End || exit == neighbor.m_Start)
                            reversed[next] = false;
                        else
                            continue;
                        pending.Add(next);
                    }
                }
            }
            return reversed;
        }

        private bool TryGetNetwork(Entity entity, bool roadOnly, out Edge edge,
            out Bezier4x3 curve, out float halfWidth)
        {
            curve = default;
            halfWidth = 0f;
            edge = default;
            if (!IsLive(entity) ||
                !EntityManager.TryGetComponent(entity, out edge) ||
                !EntityManager.TryGetComponent(entity, out Curve netCurve) ||
                !EntityManager.TryGetComponent(entity, out PrefabRef prefab) ||
                (roadOnly && !EntityManager.HasComponent<RoadData>(prefab.m_Prefab)) ||
                !EntityManager.TryGetComponent(prefab.m_Prefab, out NetGeometryData geometry) ||
                EntityManager.HasComponent<Game.Net.Marker>(entity) ||
                ForestPathNetworkSystem.IsMarkerGeometry(geometry))
                return false;

            if (EntityManager.TryGetComponent(entity, out Game.Net.Elevation elevation) &&
                math.cmax(math.abs(elevation.m_Elevation)) > 2f)
                return false;

            float width = geometry.m_DefaultWidth;
            if (EntityManager.TryGetComponent(entity, out Composition composition) &&
                EntityManager.TryGetComponent(composition.m_Edge, out NetCompositionData data) &&
                data.m_Width > 0f)
                width = data.m_Width;

            curve = netCurve.m_Bezier;
            halfWidth = width * 0.5f;
            return math.isfinite(width) && width > 0f &&
                math.all(math.isfinite(curve.a)) && math.all(math.isfinite(curve.b)) &&
                math.all(math.isfinite(curve.c)) && math.all(math.isfinite(curve.d));
        }

        private JunctionMouth GetJunctionMouth(Entity node, bool hasGeometry, float2 left, float2 right)
        {
            if (!EntityManager.HasBuffer<ConnectedEdge>(node)) return default;

            int roads = 0;
            foreach (ConnectedEdge connection in EntityManager.GetBuffer<ConnectedEdge>(node, true))
            {
                Entity road = connection.m_Edge;
                if (!IsLive(road) || !EntityManager.TryGetComponent(road, out PrefabRef prefab) ||
                    !EntityManager.HasComponent<RoadData>(prefab.m_Prefab))
                    continue;

                if (++roads == 3)
                {
                    return new JunctionMouth
                    {
                        IsJunction = true,
                        HasGeometry = hasGeometry && math.all(math.isfinite(left)) &&
                            math.all(math.isfinite(right)) && math.distancesq(left, right) > 0.01f,
                        Left = left,
                        Right = right
                    };
                }
            }

            return default;
        }

        private float JunctionClearance(JunctionMouth mouth, Bezier4x3 curve, float halfWidth, float length, bool start)
        {
            if (!mouth.IsJunction) return 3f;
            if (!mouth.HasGeometry) return halfWidth;

            // The road's border curves start/end where their junction geometry joins them.
            MathUtils.Distance(curve.xz, mouth.Left, out float leftT);
            MathUtils.Distance(curve.xz, mouth.Right, out float rightT);
            float t = start ? math.max(leftT, rightT) : math.min(leftT, rightT);
            if (!math.isfinite(t)) return halfWidth;

            float distance = DistanceAtParameter(m_ArcLengths, t);
            return start ? distance : length - distance;
        }

        private void FilterJunctionGap(float junctionDistance)
        {
            m_Positions.Clear();
            foreach (PlantPlacement plant in m_Candidates)
            {
                if (plant.DistanceFromJunction >= junctionDistance) m_Positions.Add(plant);
            }
        }

        private void BuildCandidates(Setting settings)
        {
            m_Candidates.Clear();
            m_CandidateCells.Clear();
            m_CandidateLinks.Clear();
            m_NetworkCache.Clear();
            CollectPlantWeights();
            if (m_Plants.Count == 0) return;

            // Every species uses the same road-edge offset, including randomly rotated plants.
            m_RowEdgeOffset = settings.AvenueOffset;
            foreach (var plant in m_Plants)
                m_RowEdgeOffset = math.max(m_RowEdgeOffset, MaximumRoadFacingFootprint(plant.Prefab));

            m_RejectedTerrain = m_RejectedWater = m_RejectedSpacing = m_RejectedObjects = m_RejectedNetworks = 0;
            var objects = m_ObjectSearch.GetStaticSearchTree(true, out JobHandle objectsReady);
            var networks = m_NetSearch.GetNetSearchTree(true, out JobHandle networksReady);
            var water = m_Water.GetSurfaceData(out JobHandle waterReady);
            JobHandle.CombineDependencies(objectsReady, networksReady, waterReady).Complete();
            var terrain = m_Terrain.GetHeightData();
            using var obstacles = new NativeList<Entity>(16, Allocator.Temp);

            bool?[] reversed = settings.AvenueSide != 0 && m_Roads.Count > 1 ? OrientSelectedRoads() : null;
            for (int i = 0; i < m_Roads.Count; i++)
            {
                AddSegmentPositions(m_Roads[i], reversed?[i] == true, settings,
                    objects, networks, obstacles, ref terrain, ref water);
            }
            if (Mod.DiagnosticLoggingEnabled)
                Mod.LogDiagnosticInfo($"Avenue preview: roads={m_Roads.Count}, species={m_Plants.Count}, spacing={settings.AvenueSpacing:F1}, edgeOffset={m_RowEdgeOffset:F2}, candidates={m_Candidates.Count}, rejected terrain={m_RejectedTerrain}, water={m_RejectedWater}, spacing={m_RejectedSpacing}, objects={m_RejectedObjects}, networks={m_RejectedNetworks}");
        }

        private void AddSegmentPositions(RoadSegment road, bool reverse, Setting settings,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> objects,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> networks,
            NativeList<Entity> obstacles,
            ref TerrainHeightData terrain, ref WaterSurfaceData<SurfaceWater> water)
        {
            Bezier4x3 curve = road.Curve;
            m_ArcLengths.Clear();
            float controlLength = math.distance(curve.a.xz, curve.b.xz) +
                math.distance(curve.b.xz, curve.c.xz) + math.distance(curve.c.xz, curve.d.xz);
            int steps = (int)math.clamp(math.ceil(controlLength / 2f), 32f, 4096f);
            float length = 0f;
            float2 previous = curve.a.xz;
            m_ArcLengths.Add(0f);
            for (int i = 1; i <= steps; i++)
            {
                float2 point = MathUtils.Position(curve, (float)i / steps).xz;
                length += math.distance(previous, point);
                m_ArcLengths.Add(length);
                previous = point;
            }

            float start = JunctionClearance(road.StartMouth, curve, road.HalfWidth, length, true);
            float end = JunctionClearance(road.EndMouth, curve, road.HalfWidth, length, false);
            if (start + end >= length) return;

            float startT = ParameterAtDistance(m_ArcLengths, start);
            float endT = ParameterAtDistance(m_ArcLengths, length - end);
            float side = reverse ? -1f : 1f;
            if (settings.AvenueSide != 2)
                AddRoadsidePositions(road, side, startT, endT, start, length - end, settings,
                    objects, networks, obstacles, ref terrain, ref water);
            if (settings.AvenueSide != 1)
                AddRoadsidePositions(road, -side, startT, endT, start, length - end, settings,
                    objects, networks, obstacles, ref terrain, ref water);
        }

        private void AddRoadsidePositions(RoadSegment road, float side, float startT, float endT,
            float startDistance, float endDistance, Setting settings,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> objects,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> networks,
            NativeList<Entity> obstacles,
            ref TerrainHeightData terrain, ref WaterSurfaceData<SurfaceWater> water)
        {
            Bezier4x3 curve = road.Curve;
            int steps = m_ArcLengths.Count - 1;
            float signedOffset = side * (road.HalfWidth + m_RowEdgeOffset);
            m_RowLengths.Clear();
            m_RowLengths.Add(0f);
            float2 previous = MathUtils.Position(curve, startT).xz + RoadLeft(curve, startT) * signedOffset;
            float length = 0f;
            for (int i = 1; i <= steps; i++)
            {
                float t = math.lerp(startT, endT, (float)i / steps);
                float2 point = MathUtils.Position(curve, t).xz + RoadLeft(curve, t) * signedOffset;
                length += math.distance(previous, point);
                m_RowLengths.Add(length);
                previous = point;
            }
            if (!math.isfinite(length) || length <= 0.001f) return;

            float spacing = settings.AvenueSpacing;
            int count = (int)math.floor(length / spacing) + 1;
            // Anchor the row to the zero-gap layout so junction gap edits only filter points.
            float first = (length - (count - 1) * spacing) * 0.5f;
            for (int i = 0; i < count; i++)
            {
                float rowT = ParameterAtDistance(m_RowLengths, first + i * spacing);
                float t = math.lerp(startT, endT, rowT);
                float3 center = MathUtils.Position(curve, t);
                float2 outward = RoadLeft(curve, t) * side;
                if (math.lengthsq(outward) == 0f) continue;

                float centerDistance = DistanceAtParameter(m_ArcLengths, t);
                float fromJunction = math.min(
                    road.StartMouth.IsJunction ? centerDistance - startDistance : float.PositiveInfinity,
                    road.EndMouth.IsJunction ? endDistance - centerDistance : float.PositiveInfinity);
                uint seed = PlantSeed(road.Road, side, i);
                TryAddPosition(road, center, outward, fromJunction, seed, settings,
                    objects, networks, obstacles, ref terrain, ref water);
            }
        }

        private static float2 RoadLeft(Bezier4x3 curve, float t)
        {
            float2 direction = MathUtils.Tangent(curve, t).xz;
            if (math.lengthsq(direction) < 0.000001f)
            {
                direction = MathUtils.Position(curve, math.saturate(t + 0.001f)).xz -
                    MathUtils.Position(curve, math.saturate(t - 0.001f)).xz;
            }
            return math.normalizesafe(new float2(-direction.y, direction.x));
        }

        private static float ParameterAtDistance(List<float> lengths, float distance)
        {
            int next = lengths.BinarySearch(distance);
            if (next >= 0) return (float)next / (lengths.Count - 1);

            next = math.clamp(~next, 1, lengths.Count - 1);
            float before = lengths[next - 1];
            float fraction = math.saturate((distance - before) / math.max(0.0001f, lengths[next] - before));
            return (next - 1 + fraction) / (lengths.Count - 1);
        }

        private static float DistanceAtParameter(List<float> lengths, float t)
        {
            float sample = math.saturate(t) * (lengths.Count - 1);
            int index = (int)sample;
            return math.lerp(lengths[index], lengths[math.min(index + 1, lengths.Count - 1)], sample - index);
        }

        private static uint PlantSeed(Entity road, float side, int index)
        {
            // Mix all bits before the weighted roll, including for a list of exactly two plants.
            uint seed = math.hash(new int4(road.Index, road.Version, side > 0f ? 1 : 2, index));
            unchecked
            {
                seed = (seed ^ (seed >> 16)) * 0x7feb352du;
                seed = (seed ^ (seed >> 15)) * 0x846ca68bu;
                return seed ^ (seed >> 16);
            }
        }

        private void TryAddPosition(RoadSegment road, float3 center, float2 side, float fromJunction, uint seed, Setting settings,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> objects,
            NativeQuadTree<Entity, QuadTreeBoundsXZ> networks,
            NativeList<Entity> obstacles,
            ref TerrainHeightData terrain, ref WaterSurfaceData<SurfaceWater> water)
        {
            Entity plant = SelectPlant(seed);
            quaternion rotation = PlantRotation(seed, settings);
            float offset = road.HalfWidth + m_RowEdgeOffset;
            float3 position = center + new float3(side.x, 0f, side.y) * offset;
            position.y = TerrainUtils.SampleHeight(ref terrain, position);
            // Plants follow the terrain beside a ground-level road, even on a sloped verge.
            if (!math.isfinite(position.y))
            {
                m_RejectedTerrain++;
                return;
            }
            if (water.isCreated && WaterUtils.SampleDepth(ref water, position) > 0.15f)
            {
                m_RejectedWater++;
                return;
            }

            int2 cell = (int2)math.floor(position.xz / CandidateClearance);
            // Only candidates in the same or adjacent cells can overlap.
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    if (!m_CandidateCells.TryGetValue(cell + new int2(x, z), out int index)) continue;
                    for (; index >= 0; index = m_CandidateLinks[index])
                    {
                        if (math.distancesq(position.xz, m_Candidates[index].Position.xz) <
                            CandidateClearance * CandidateClearance)
                        {
                            m_RejectedSpacing++;
                            return;
                        }
                    }
                }
            }

            var extents = new float3(CandidateClearance, 2f, CandidateClearance);
            var visitor = new ObstacleVisitor
            {
                Bounds = new Bounds3(position - extents, position + extents),
                Matches = obstacles
            };

            obstacles.Clear();
            objects.Iterate(ref visitor, 0);
            foreach (Entity entity in obstacles)
            {
                if (IsLive(entity))
                {
                    m_RejectedObjects++;
                    return;
                }
            }

            obstacles.Clear();
            networks.Iterate(ref visitor, 0);
            foreach (Entity entity in obstacles)
            {
                if (!m_NetworkCache.TryGetValue(entity, out var network))
                {
                    bool valid = TryGetNetwork(entity, false, out _, out Bezier4x3 curve, out float width);
                    network = (valid, curve, width);
                    m_NetworkCache.Add(entity, network);
                }
                if (!network.Valid) continue;

                float margin = entity == road.Road ? -0.2f : CandidateClearance;
                if (MathUtils.Distance(network.Curve.xz, position.xz, out _) < network.Width + margin)
                {
                    m_RejectedNetworks++;
                    return;
                }
            }

            m_CandidateLinks.Add(m_CandidateCells.TryGetValue(cell, out int head) ? head : -1);
            m_CandidateCells[cell] = m_Candidates.Count;
            m_Candidates.Add(new PlantPlacement
            {
                Position = position,
                Prefab = plant,
                Seed = seed,
                Rotation = rotation,
                DistanceFromJunction = math.max(0f, fromJunction)
            });
        }

        private float MaximumRoadFacingFootprint(Entity plant)
        {
            if (!EntityManager.TryGetComponent(plant, out ObjectGeometryData geometry)) return 0f;

            bool hasLegs = Game.Objects.ObjectUtils.GetStandingLegCount(geometry, out int legCount);
            float reach = 0f;
            if (!hasLegs || (geometry.m_Flags & ObjectGeometryFlags.IgnoreBottomCollision) == 0)
            {
                if ((geometry.m_Flags & ObjectGeometryFlags.Circular) != 0)
                    reach = geometry.m_Size.x * 0.5f;
                else
                    reach = math.length(math.max(math.abs(geometry.m_Bounds.min.xz), math.abs(geometry.m_Bounds.max.xz)));
            }

            if (hasLegs && (geometry.m_Flags & ObjectGeometryFlags.IgnoreLegCollision) == 0)
            {
                float legReach = (geometry.m_Flags & ObjectGeometryFlags.CircularLeg) != 0
                    ? geometry.m_LegSize.x * 0.5f : math.length(geometry.m_LegSize.xz * 0.5f);
                var local = new ObjectTransform(float3.zero, quaternion.identity);
                for (int i = 0; i < legCount; i++)
                {
                    float2 leg = Game.Objects.ObjectUtils.GetStandingLegPosition(geometry, local, i).xz;
                    reach = math.max(reach, math.length(leg) + legReach);
                }
            }

            return math.isfinite(reach) && reach > 0f ? reach + 0.15f : 0f;
        }

        private bool IsLive(Entity entity) =>
            EntityManager.Exists(entity) && !EntityManager.HasComponent<Deleted>(entity) &&
            !EntityManager.HasComponent<Overridden>(entity) && !EntityManager.HasComponent<Temp>(entity);

        private struct ObstacleVisitor : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public Bounds3 Bounds;
            public NativeList<Entity> Matches;

            public bool Intersect(QuadTreeBoundsXZ bounds) => MathUtils.Intersect(Bounds, bounds.m_Bounds);

            public void Iterate(QuadTreeBoundsXZ bounds, Entity entity)
            {
                if (Intersect(bounds)) Matches.Add(entity);
            }
        }

        private uint PreviewSignature(Entity prefab, uint geometry, Setting settings, bool preserveAge)
        {
            uint placement = math.hash(new uint4((uint)settings.AvenueSide, math.asuint(settings.AvenueSpacing),
                math.asuint(settings.AvenueOffset), (uint)settings.TreeAgeMask));
            uint rotation = math.hash(new int4(settings.RandomRotationMin, settings.RandomRotationMax,
                settings.RandomRotationChance, settings.RandomVegetationRotation ? 1 : 0));
            uint palette = ForestVegetationPalette.Active ? ForestVegetationPalette.Revision : 0u;
            uint source = math.hash(new uint4((uint)prefab.Index, (uint)prefab.Version,
                preserveAge ? 1u : 0u, math.hash(new uint2(palette, m_SelectionRevision))));
            return math.hash(new uint4(geometry, placement, rotation, source));
        }

        private struct PlantPlacement
        {
            public float3 Position;
            public Entity Prefab;
            public uint Seed;
            public quaternion Rotation;
            public float DistanceFromJunction;
        }

        private static bool PositionsMatch(List<PlantPlacement> before, List<PlantPlacement> after)
        {
            if (before.Count != after.Count) return false;
            for (int i = 0; i < after.Count; i++)
            {
                if (before[i].Prefab != after[i].Prefab || before[i].Seed != after[i].Seed ||
                    math.distancesq(before[i].Position, after[i].Position) > 0.0001f)
                    return false;
            }

            return true;
        }

        private void CollectPlantWeights()
        {
            m_Plants.Clear();
            uint totalWeight = 0;
            if (ForestVegetationPalette.Active)
            {
                for (int i = 0; i < ForestVegetationPalette.Prefabs.Count; i++)
                {
                    Entity plant = ForestVegetationPalette.Prefabs[i];
                    int weight = ForestVegetationPalette.GetWeight(i);
                    if (weight <= 0 || !IsPlant(plant)) continue;

                    totalWeight += (uint)weight;
                    m_Plants.Add((plant, totalWeight));
                }
            }

            if (totalWeight == 0)
            {
                foreach (PrefabBase selected in m_SelectedPlants)
                {
                    if (TryGetPlantEntity(selected, out Entity plant))
                        m_Plants.Add((plant, ++totalWeight));
                }
            }

            if (m_Plants.Count == 0 && ForestVegetationPalette.Active &&
                TryGetPlantEntity(m_Prefab, out Entity fallback))
            {
                m_Plants.Add((fallback, 1));
            }
        }

        private Entity SelectPlant(uint seed)
        {
            var last = m_Plants[m_Plants.Count - 1];
            uint roll = seed % last.WeightLimit;
            foreach (var entry in m_Plants)
            {
                if (roll < entry.WeightLimit) return entry.Prefab;
            }
            return last.Prefab;
        }

        private static quaternion PlantRotation(uint seed, Setting settings)
        {
            var random = new Unity.Mathematics.Random(math.max(1u, seed ^ 0xc2b2ae35u));
            float yaw = settings.RandomVegetationRotation && random.NextFloat() < settings.RandomRotationChance / 100f
                ? math.lerp(settings.RandomRotationMin, settings.RandomRotationMax, random.NextFloat()) : 0f;
            return quaternion.RotateY(math.radians(yaw));
        }

        private void WriteDefinitions(Setting settings)
        {
            if (m_Positions.Count == 0) return;

            var commands = m_OutputBarrier.CreateCommandBuffer();
            bool preserveAge = DecorationModeCompat.Get(m_ObjectTool);
            foreach (PlantPlacement plant in m_Positions)
            {
                var ageRandom = new Unity.Mathematics.Random(math.max(1u, plant.Seed ^ 0x85ebca6bu));
                bool isTree = EntityManager.HasComponent<TreeData>(plant.Prefab);
                Entity definition = commands.CreateEntity();
                commands.AddComponent(definition, new CreationDefinition
                {
                    m_Prefab = plant.Prefab,
                    m_Flags = CreationFlags.Optional,
                    m_RandomSeed = (int)plant.Seed
                });
                commands.AddComponent(definition, new ObjectDefinition
                {
                    m_Position = plant.Position,
                    m_Rotation = plant.Rotation,
                    m_Scale = new float3(1f),
                    m_Intensity = 1f,
                    m_ParentMesh = -1,
                    m_PrefabSubIndex = -1,
                    m_Probability = 100,
                    m_IsDecoration = isTree && preserveAge,
                    m_Age = isTree ? ToolUtils.GetRandomAge(ref ageRandom, (AgeMask)settings.TreeAgeMask) : 0f
                });
                commands.AddComponent(definition, default(Updated));
            }
        }

        private bool MatchesPreviewPosition(Entity prefab, float2 position)
        {
            int2 cell = (int2)math.floor(position / CandidateClearance);
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    if (!m_CandidateCells.TryGetValue(cell + new int2(x, z), out int index)) continue;
                    for (; index >= 0; index = m_CandidateLinks[index])
                    {
                        PlantPlacement plant = m_Candidates[index];
                        if (plant.Prefab == prefab && plant.DistanceFromJunction >= m_PreviewJunctionDistance &&
                            math.distancesq(plant.Position.xz, position) < 0.01f) return true;
                    }
                }
            }
            return false;
        }

        private bool RememberPreviewObjects()
        {
            var batch = new List<Entity>();
            using NativeArray<Entity> entities = m_PreviewObjects.ToEntityArray(Allocator.Temp);
            foreach (Entity entity in entities)
            {
                Temp temp = EntityManager.GetComponentData<Temp>(entity);
                if (temp.m_Original != Entity.Null || (temp.m_Flags & TempFlags.Create) == 0 ||
                    (temp.m_Flags & (TempFlags.Cancel | TempFlags.Delete)) != 0)
                    continue;

                Entity prefab = EntityManager.GetComponentData<PrefabRef>(entity).m_Prefab;
                float2 position = EntityManager.GetComponentData<ObjectTransform>(entity).m_Position.xz;
                if (MatchesPreviewPosition(prefab, position))
                    batch.Add(entity);
            }

            if (Mod.DiagnosticLoggingEnabled)
                Mod.LogDiagnosticInfo($"Avenue confirmation: planned={m_Positions.Count}, matched={batch.Count}, junctionFiltered={m_Candidates.Count - m_Positions.Count}");
            if (batch.Count == 0) return false;
            if (m_Undo.Count == 20) m_Undo.RemoveAt(0);
            m_Undo.Add(batch);
            return true;
        }

        private void Undo()
        {
            while (m_Undo.Count > 0)
            {
                int last = m_Undo.Count - 1;
                bool removed = false;
                foreach (Entity entity in m_Undo[last])
                {
                    if (!IsLive(entity) || EntityManager.HasComponent<Owner>(entity) ||
                        !EntityManager.TryGetComponent(entity, out PrefabRef prefab) || !IsPlant(prefab.m_Prefab))
                        continue;

                    EntityManager.AddComponent<Deleted>(entity);
                    removed = true;
                }

                m_Undo.RemoveAt(last);
                if (removed) return;
            }
        }

        private void ResetRoads()
        {
            m_SelectedRoads.Clear();
            m_Roads.Clear();
            m_Candidates.Clear();
            m_Positions.Clear();
            m_CandidateCells.Clear();
            m_CandidateLinks.Clear();
            m_NetworkCache.Clear();
            m_SelectedGeometry = 0;
            m_NextGeometryRefresh = 0f;
            m_PreviewBuilt = false;
            IsBlocked = false;
        }

        private JobHandle DrawPreview(JobHandle input, bool showHover, Bezier4x3 hoveredCurve)
        {
            if (m_Roads.Count == 0 && !showHover) return input;

            var curves = new NativeArray<Bezier4x3>(m_Roads.Count, Allocator.TempJob);
            for (int i = 0; i < m_Roads.Count; i++) curves[i] = m_Roads[i].Curve;
            var buffer = m_Overlay.GetBuffer(out JobHandle ready);
            var handle = new DrawAvenueJob
            {
                Buffer = buffer,
                SelectedCurves = curves,
                ShowHover = showHover,
                HoveredCurve = hoveredCurve
            }.Schedule(JobHandle.CombineDependencies(input, ready));
            m_Overlay.AddBufferWriter(handle);
            return handle;
        }

        private struct DrawAvenueJob : IJob
        {
            public OverlayRenderSystem.Buffer Buffer;
            [DeallocateOnJobCompletion] public NativeArray<Bezier4x3> SelectedCurves;
            public bool ShowHover;
            public Bezier4x3 HoveredCurve;

            public void Execute()
            {
                var selectedColor = new Color(0.25f, 0.95f, 0.45f, 1f);
                foreach (Bezier4x3 curve in SelectedCurves) DrawCurve(curve, selectedColor);
                if (ShowHover) DrawCurve(HoveredCurve, new Color(0.2f, 0.82f, 1f, 1f));
            }

            private void DrawCurve(Bezier4x3 curve, Color color)
            {
                float3 lift = new float3(0f, 0.3f, 0f);
                curve.a += lift;
                curve.b += lift;
                curve.c += lift;
                curve.d += lift;
                Buffer.DrawCurve(color, curve, 0.85f);
            }
        }
    }
}
