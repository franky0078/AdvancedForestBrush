using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using Game.Prefabs;
using Unity.Entities;
using UnityEngine;

namespace AdvancedForestBrush
{
    internal sealed class ForestVegetationProfiles
    {
        private const string ProfileFileName = "VegetationProfiles.json";
        private const string LegacyProfileFileName = "SpeciesProfiles.json";

        private readonly DataContractJsonSerializer m_Serializer = new DataContractJsonSerializer(typeof(ProfileList));
        private readonly EntityManager m_Entities;
        private readonly PrefabSystem m_Prefabs;
        private ProfileList m_Data = new ProfileList();
        private bool m_ReadAttempted;
        private bool m_StorageReady;
        private string m_NamesJson = "[]";

        private readonly List<(Entity Entity, int Weight)> m_LoadedPlants = new List<(Entity, int)>();
        private readonly List<Plant> m_UnavailablePlants = new List<Plant>();
        private string m_ActiveName = "";
        private int m_LoadedDensity;
        private bool m_LoadedFillGaps;
        private int m_LoadedSpacing;

        public int MissingVegetation { get; private set; }
        public bool StorageError { get; private set; }

        private static string StorageDirectory => Path.Combine(Application.persistentDataPath, "ModsData", Mod.Id);
        private static string StoragePath => Path.Combine(StorageDirectory, ProfileFileName);
        private static string LegacyStorageDirectory => Path.Combine(Application.persistentDataPath, Mod.Id);
        public string ActiveName => m_ActiveName;

        public bool CanUpdate
        {
            get
            {
                var settings = Mod.Settings;
                int count = ForestVegetationPalette.Prefabs.Count;
                if (settings == null || !ForestVegetationPalette.Active || m_LoadedPlants.Count == 0 || count == 0)
                    return false;

                if (count != m_LoadedPlants.Count || ForestBrushState.DensityPercent != m_LoadedDensity ||
                    settings.FillVegetationGaps != m_LoadedFillGaps || settings.VegetationSpacing != m_LoadedSpacing)
                    return true;

                for (int i = 0; i < count; i++)
                {
                    if (ForestVegetationPalette.Prefabs[i] != m_LoadedPlants[i].Entity ||
                        ForestVegetationPalette.GetWeight(i) != m_LoadedPlants[i].Weight)
                        return true;
                }
                return false;
            }
        }

        public string NamesJson
        {
            get
            {
                ReadProfiles();
                return m_NamesJson;
            }
        }

        public ForestVegetationProfiles(EntityManager entities, PrefabSystem prefabs)
        {
            m_Entities = entities;
            m_Prefabs = prefabs;
        }

        public void Create(string name) => Save(name, update: false);

        public void Update(string name) => Save(name, update: true);

        private void Save(string name, bool update)
        {
            name = name?.Trim();
            var settings = Mod.Settings;
            if (settings == null || string.IsNullOrEmpty(name) || name.Length > 48 ||
                !ForestVegetationPalette.Active || ForestVegetationPalette.Prefabs.Count == 0) return;

            ReadProfiles(retry: true);
            int index = Find(name);
            if (update ? index < 0 || name != ActiveName || !CanUpdate : index >= 0) return;

            var profile = new Profile
            {
                Name = name,
                Density = ForestBrushState.DensityPercent,
                FillGaps = settings.FillVegetationGaps,
                Spacing = settings.VegetationSpacing,
                Plants = new List<Plant>()
            };

            for (int i = 0; i < ForestVegetationPalette.Prefabs.Count; i++)
            {
                Entity entity = ForestVegetationPalette.Prefabs[i];
                if (!m_Prefabs.TryGetPrefab<PrefabBase>(entity, out var prefab) || prefab == null)
                {
                    StorageError = true;
                    Mod.Log?.Warn($"Could not save vegetation profile '{name}': plant {entity.Index} has no prefab.");
                    return;
                }
                profile.Plants.Add(new Plant
                {
                    Id = prefab.GetPrefabID().ToUrlSegment(),
                    Weight = ForestVegetationPalette.GetWeight(i)
                });
            }

            var profiles = new List<Profile>(m_Data.Profiles);
            if (update)
            {
                // Preserve plants from temporarily unavailable assets when updating a profile.
                foreach (var plant in m_UnavailablePlants)
                {
                    if (!profile.Plants.Exists(current => current.Id == plant.Id))
                        profile.Plants.Add(plant);
                }
                profiles[index] = profile;
            }
            else
            {
                profiles.Add(profile);
            }

            if (!TryWriteProfiles(new ProfileList { Profiles = profiles })) return;

            if (!update)
            {
                m_UnavailablePlants.Clear();
                MissingVegetation = 0;
            }
            m_ActiveName = name;
            RememberLoadedValues(settings);
        }

        public void Load(string name)
        {
            var settings = Mod.Settings;
            if (settings == null || !ForestVegetationPalette.Active) return;

            ReadProfiles();
            int index = Find(name);
            if (index < 0) return;

            var profile = m_Data.Profiles[index];
            m_ActiveName = profile.Name;
            m_LoadedPlants.Clear();
            m_UnavailablePlants.Clear();

            var resolved = new List<(Entity Entity, PrefabBase Prefab, int Weight)>();
            foreach (var plant in profile.Plants)
            {
                if (TryResolve(plant.Id, out var prefab, out var entity))
                    resolved.Add((entity, prefab, plant.Weight));
                else
                    m_UnavailablePlants.Add(plant);
            }

            MissingVegetation = m_UnavailablePlants.Count;
            if (resolved.Count == 0)
            {
                MissingVegetation = -MissingVegetation;
                return;
            }

            ForestVegetationPalette.Clear();
            foreach (var plant in resolved)
            {
                int previousCount = ForestVegetationPalette.Prefabs.Count;
                ForestVegetationPalette.Add(plant.Entity, plant.Prefab);
                if (ForestVegetationPalette.Prefabs.Count > previousCount)
                    ForestVegetationPalette.SetWeight(previousCount, plant.Weight);
            }

            settings.FillVegetationGaps = profile.FillGaps;
            settings.VegetationSpacing = profile.Spacing;
            ForestBrushState.SetDensity(profile.Density);
            RememberLoadedValues(settings);
        }

        public void Delete(string name)
        {
            var settings = Mod.Settings;
            if (settings == null || !ForestVegetationPalette.Active) return;
            ReadProfiles(retry: true);
            int index = Find(name);
            if (index < 0) return;
            var profiles = new List<Profile>(m_Data.Profiles);
            profiles.RemoveAt(index);
            if (!TryWriteProfiles(new ProfileList { Profiles = profiles })) return;
            if (name == ActiveName)
            {
                if (m_LoadedPlants.Count > 0) ForestVegetationPalette.Clear();
                ClearSelection();
            }
        }

        private void RememberLoadedValues(Setting settings)
        {
            m_LoadedPlants.Clear();
            for (int i = 0; i < ForestVegetationPalette.Prefabs.Count; i++)
                m_LoadedPlants.Add((ForestVegetationPalette.Prefabs[i], ForestVegetationPalette.GetWeight(i)));

            m_LoadedDensity = ForestBrushState.DensityPercent;
            m_LoadedFillGaps = settings.FillVegetationGaps;
            m_LoadedSpacing = settings.VegetationSpacing;
        }

        private void ClearSelection()
        {
            m_ActiveName = "";
            m_LoadedPlants.Clear();
            m_UnavailablePlants.Clear();
            MissingVegetation = 0;
        }

        private bool TryResolve(string id, out PrefabBase prefab, out Entity entity)
        {
            prefab = null;
            entity = Entity.Null;
            string[] parts = id.Split('/');
            if (parts.Length != 2 && parts.Length != 3) return false;
            Colossal.Hash128 hash = default;
            if (parts.Length == 3 && !Colossal.Hash128.TryParse(parts[2], out hash)) return false;
            var prefabId = new PrefabID(Uri.UnescapeDataString(parts[0]), Uri.UnescapeDataString(parts[1]), hash);
            return m_Prefabs.TryGetPrefab(prefabId, out prefab) && prefab != null &&
                m_Prefabs.TryGetEntity(prefab, out entity) &&
                (m_Entities.HasComponent<PlantData>(entity) || m_Entities.HasComponent<TreeData>(entity));
        }

        private int Find(string name) =>
            m_Data.Profiles.FindIndex(profile => string.Equals(profile.Name, name, StringComparison.Ordinal));

        private void ReadProfiles(bool retry = false)
        {
            if (Mod.Settings == null || (m_ReadAttempted && (m_StorageReady || !retry))) return;
            m_ReadAttempted = true;

            try
            {
                string storage = ReadIfPresent(StoragePath);
                ProfileList data = ParseProfiles(storage, StoragePath);
                bool needsMigration = data == null;
                if (needsMigration)
                {
                    if (storage != null)
                    {
                        string backup = StoragePath + ".invalid-" + Guid.NewGuid().ToString("N");
                        File.Copy(StoragePath, backup);
                        Mod.Log?.Warn($"Unreadable vegetation profile data was copied to '{backup}'.");
                    }

                    data = ReadProfileFile(Path.Combine(LegacyStorageDirectory, ProfileFileName)) ??
                        ReadProfileFile(Path.Combine(StorageDirectory, LegacyProfileFileName)) ??
                        ReadProfileFile(Path.Combine(LegacyStorageDirectory, LegacyProfileFileName)) ??
                        ParseProfiles(string.IsNullOrWhiteSpace(Mod.Settings.SpeciesProfiles) ? null : Mod.Settings.SpeciesProfiles,
                            "previous mod settings");
                }

                m_Data = data ?? new ProfileList();
                m_StorageReady = true;
                StorageError = false;
                UpdateNames();
                if (needsMigration && (data != null || storage != null)) TryWriteProfiles(m_Data);
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                StorageError = true;
                Mod.Log?.Warn($"Could not read Advanced Forest Brush profiles at '{StoragePath}': {ex.Message}");
            }
        }

        private ProfileList ReadProfileFile(string path) => ParseProfiles(ReadIfPresent(path), path);

        private ProfileList ParseProfiles(string storage, string source)
        {
            if (storage == null) return null;
            try
            {
                using var input = new MemoryStream(Encoding.UTF8.GetBytes(storage));
                var data = (ProfileList)m_Serializer.ReadObject(input);
                if (data?.Profiles == null)
                    throw new SerializationException("The profile list is missing.");

                bool hadProfiles = data.Profiles.Count > 0;
                data.Profiles.RemoveAll(profile => string.IsNullOrWhiteSpace(profile?.Name) ||
                    profile.Plants == null || profile.Plants.Count == 0);
                foreach (var profile in data.Profiles)
                    profile.Plants.RemoveAll(plant => string.IsNullOrEmpty(plant?.Id));
                data.Profiles.RemoveAll(profile => profile.Plants.Count == 0);
                if (hadProfiles && data.Profiles.Count == 0)
                    throw new SerializationException("The file contains no usable profiles.");

                return data;
            }
            catch (Exception ex) when (ex is SerializationException || ex is XmlException || ex is ArgumentException)
            {
                Mod.Log?.Warn($"Invalid Advanced Forest Brush profile data in '{source}': {ex.Message}");
                return null;
            }
        }

        private static bool IsFileError(Exception ex) =>
            ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is NotSupportedException;

        private static string ReadIfPresent(string path)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
            {
                return null;
            }
        }

        private bool TryWriteProfiles(ProfileList data)
        {
            if (!m_StorageReady) return false;

            try
            {
                string path = StoragePath;
                string pending = path + ".tmp";
                Directory.CreateDirectory(StorageDirectory);
                using (var output = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    m_Serializer.WriteObject(output, data);
                    output.Flush(flushToDisk: true);
                }
                if (File.Exists(path)) File.Replace(pending, path, null);
                else File.Move(pending, path);

                m_Data = data;
                UpdateNames();
                StorageError = false;
                Mod.Log?.Info($"Saved {data.Profiles.Count} vegetation profiles to '{path}'.");
                return true;
            }
            catch (Exception ex) when (IsFileError(ex) || ex is SerializationException || ex is XmlException)
            {
                StorageError = true;
                Mod.Log?.Warn($"Could not save Advanced Forest Brush profiles at '{StoragePath}': {ex.Message}");
                return false;
            }
        }

        private void UpdateNames()
        {
            m_NamesJson = ForestVegetationPalette.StringListJson(m_Data.Profiles.ConvertAll(profile => profile.Name));
        }

        [DataContract]
        private sealed class ProfileList
        {
            [DataMember]
            public List<Profile> Profiles = new List<Profile>();
        }

        [DataContract]
        private sealed class Profile
        {
            [DataMember]
            public string Name;
            [DataMember]
            public int Density;
            [DataMember]
            public bool FillGaps;
            [DataMember]
            public int Spacing;
            [DataMember]
            public List<Plant> Plants;
        }

        [DataContract]
        private sealed class Plant
        {
            [DataMember]
            public string Id;
            [DataMember]
            public int Weight;
        }
    }
}
