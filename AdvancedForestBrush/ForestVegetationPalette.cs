using System;
using System.Collections.Generic;
using System.Text;
using Game.Prefabs;
using Game.UI;
using Unity.Entities;

namespace AdvancedForestBrush
{

    public static class ForestVegetationPalette
    {
        public static bool Active;
        public static readonly List<Entity> Prefabs = new List<Entity>();
        public static readonly List<string> Names = new List<string>();
        private static readonly List<string> Icons = new List<string>();
        private static readonly List<int> Weights = new List<int>();
        private static int TotalWeight;
        internal static uint Revision { get; private set; }

        private static uint s_JsonRevision;
        private static string s_NamesJson = "[]";
        private static string s_IconsJson = "[]";
        private static string s_WeightsJson = "[]";

        private static void RefreshJson()
        {
            if (s_JsonRevision == Revision) return;
            s_NamesJson = StringListJson(Names);
            s_IconsJson = StringListJson(Icons);
            s_WeightsJson = "[" + string.Join(",", Weights) + "]";
            s_JsonRevision = Revision;
        }

        public static string WeightsJson
        {
            get { RefreshJson(); return s_WeightsJson; }
        }

        public static void SetWeight(int index, int value)
        {
            if (index < 0 || index >= Weights.Count) return;
            value = Math.Max(0, Math.Min(100, value));
            if (Weights[index] == value) return;
            TotalWeight += value - Weights[index];
            Weights[index] = value;
            Revision++;
        }

        public static Entity Select(uint hash)
        {
            if (TotalWeight == 0) return Entity.Null;
            int choice = (int)(hash % (uint)TotalWeight);
            for (int i = 0; i < Weights.Count; i++)
            {
                if (choice < Weights[i]) return Prefabs[i];
                choice -= Weights[i];
            }
            return Entity.Null;
        }

        internal static int GetWeight(int index) => Weights[index];

        public static string NamesJson
        {
            get { RefreshJson(); return s_NamesJson; }
        }

        public static string IconsJson
        {
            get { RefreshJson(); return s_IconsJson; }
        }

        internal static string StringListJson(List<string> values)
        {
            var json = new StringBuilder("[");
            for (int i = 0; i < values.Count; i++)
            {
                if (i > 0) json.Append(',');
                json.Append('"');
                foreach (char c in values[i])
                {
                    if (c == '"' || c == '\\') json.Append('\\');
                    if (c < 32) json.Append("\\u").Append(((int)c).ToString("x4"));
                    else json.Append(c);
                }
                json.Append('"');
            }
            return json.Append(']').ToString();
        }

        internal static void Add(Entity entity, PrefabBase prefab)
        {
            string icon = ImageSystem.GetThumbnail(prefab);
            if (string.IsNullOrEmpty(icon)) icon = ImageSystem.GetIcon(prefab);
            Add(entity, prefab.name, icon);
        }

        public static void Add(Entity prefab, string name, string icon)
        {
            if (prefab == Entity.Null || Prefabs.Contains(prefab)) return;
            Prefabs.Add(prefab);
            Names.Add(name);
            Icons.Add(icon ?? "");
            Weights.Add(100);
            TotalWeight += 100;
            Revision++;
        }

        public static void Remove(int index)
        {
            if (index < 0 || index >= Prefabs.Count) return;
            TotalWeight -= Weights[index];
            Weights.RemoveAt(index);
            Prefabs.RemoveAt(index);
            Names.RemoveAt(index);
            Revision++;
            Icons.RemoveAt(index);
        }

        public static void Clear()
        {
            if (Prefabs.Count > 0) Revision++;
            Prefabs.Clear();
            Names.Clear();
            Icons.Clear();
            Weights.Clear();
            TotalWeight = 0;
        }
    }
}
