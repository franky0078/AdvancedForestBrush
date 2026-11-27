using System;
using Colossal.Collections;
using Colossal.Mathematics;
using Game.Common;
using Game.Objects;
using Game.Prefabs;
using Game.Tools;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace AdvancedForestBrush
{
    internal struct ForestVegetationSpacing : IDisposable
    {
        private NativeQuadTree<Entity, QuadTreeBoundsXZ> m_WorldObjects;
        private NativeParallelMultiHashMap<int2, float2> m_Accepted;
        private NearbyVegetation m_Visitor;
        private float m_Distance;

        public ForestVegetationSpacing(SearchSystem search, NearbyVegetation visitor,
            int distance, int capacity)
        {
            m_WorldObjects = search.GetStaticSearchTree(true, out var ready);
            ready.Complete();
            m_Distance = distance;
            m_Visitor = visitor;
            m_Visitor.DistanceSquared = distance * distance;
            m_Accepted = new NativeParallelMultiHashMap<int2, float2>(capacity, Allocator.Temp);
        }

        public readonly bool Allows(float2 position)
        {
            if (!m_Accepted.IsCreated) return true;

            // With cells as wide as the minimum distance, only the neighboring cells can overlap.
            int2 cell = (int2)math.floor(position / m_Distance);
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    if (!m_Accepted.TryGetFirstValue(cell + new int2(x, z), out float2 previous, out var iterator))
                        continue;
                    do
                    {
                        if (math.distancesq(position, previous) < m_Visitor.DistanceSquared) return false;
                    }
                    while (m_Accepted.TryGetNextValue(out previous, ref iterator));
                }
            }

            var visitor = m_Visitor;
            visitor.Position = position;
            visitor.Bounds = new Bounds2(position - m_Distance, position + m_Distance);
            m_WorldObjects.Iterate(ref visitor, 0);
            if (visitor.Occupied) return false;

            m_Accepted.Add(cell, position);
            return true;
        }

        public void Dispose()
        {
            if (m_Accepted.IsCreated) m_Accepted.Dispose();
        }

        internal struct NearbyVegetation : INativeQuadTreeIterator<Entity, QuadTreeBoundsXZ>
        {
            public ComponentLookup<Transform> Transforms;
            public ComponentLookup<PrefabRef> Prefabs;
            public ComponentLookup<PlantData> Plants;
            public ComponentLookup<TreeData> Trees;
            public ComponentLookup<Temp> Temporary;
            public ComponentLookup<Deleted> Deleted;
            public ComponentLookup<Overridden> Overridden;
            public Bounds2 Bounds;
            public float2 Position;
            public float DistanceSquared;
            public bool Occupied;

            public bool Intersect(QuadTreeBoundsXZ bounds) =>
                !Occupied && MathUtils.Intersect(bounds.m_Bounds.xz, Bounds);

            public void Iterate(QuadTreeBoundsXZ bounds, Entity entity)
            {
                if (!Intersect(bounds) || !Prefabs.HasComponent(entity) || !Transforms.HasComponent(entity) ||
                    Deleted.HasComponent(entity) || Overridden.HasComponent(entity) || Temporary.HasComponent(entity))
                    return;

                Entity prefab = Prefabs[entity].m_Prefab;
                if ((Plants.HasComponent(prefab) || Trees.HasComponent(prefab)) &&
                    math.distancesq(Position, Transforms[entity].m_Position.xz) < DistanceSquared)
                    Occupied = true;
            }
        }
    }
}
