using System.Collections.Generic;
using Engine.Entities;
using Engine.Renderer.Lighting;
using DirectionalLight = Engine.Entities.DirectionalLight;

namespace Engine.Logic
{
    /// <summary>
    /// Scene content: the data a user creates, edits, and saves to a <c>.obsc</c> file.
    /// Runtime drivers (physics space, mesh/material library, SDF generator, editor camera)
    /// stay on <see cref="MainSceneLogic"/> — Scene holds only what should round-trip to disk.
    /// </summary>
    public class Scene
    {
        public string Name = "Untitled";
        public string FilePath;
        public bool IsDirty;

        /// <summary>Content-relative .omap this scene is generated from, or null.</summary>
        public string MapPath;
        /// <summary>The map's JSON as last applied; saving the scene writes it to <see cref="MapPath"/>.</summary>
        public string MapText;
        /// <summary>The linked map could not be read: saving is refused, or its geometry would be lost.</summary>
        public bool MapMissing;
        /// <summary>The saved gameobjects are older than the map file; synchronised as soon as the scene is live.</summary>
        public bool MapStale;
        internal Maps.MapBuildResult Map;
        internal System.Collections.Generic.Dictionary<string, Maps.MapEntry> MapObjects;
        internal string MapSpawn;
        internal bool MapLightingStale;

        public readonly List<BasicEntity> BasicEntities = new List<BasicEntity>();
        public readonly List<Decal> Decals = new List<Decal>();
        public readonly List<PointLight> PointLights = new List<PointLight>();
        public readonly List<DirectionalLight> DirectionalLights = new List<DirectionalLight>();

        public EnvironmentSample EnvironmentSample;
        public EnvironmentSettings Environment = new EnvironmentSettings();

        /// <summary>
        /// The scene's game camera. The editor camera lives on <see cref="MainSceneLogic"/>
        /// and is not part of saved scene data.
        /// </summary>
        public Camera MainCamera;

        /// <summary>Baked lighting settings (Anvil > Inspector > Lighting). Saved with the scene.</summary>
        public LightingSettings Lighting = new LightingSettings();

        /// <summary>
        /// Result of the last probe volume bake, or null. Persisted as a <c>.probes</c> file next to
        /// the .obsc; uploaded to the GPU by <see cref="LightingSystem"/>.
        /// </summary>
        public ProbeVolumeData BakedProbes;

        /// <summary>
        /// Lightmaps of the Lightmap Static gameobjects from the last bake (Source 2 look, phase 4.2), or null. Persisted as a
        /// <c>.lightmaps</c> file next to the .obsc.
        /// </summary>
        public LightmapData BakedLightmaps;

        /// <summary>Filtered reflection captures by component instance ID; saved in a sibling .reflections file.</summary>
        public readonly Dictionary<System.Guid, ReflectionProbeData> ReflectionCaptures = new();

        public void Clear()
        {
            BasicEntities.Clear();
            Decals.Clear();
            PointLights.Clear();
            DirectionalLights.Clear();
            EnvironmentSample = null;
            MainCamera = null;
            BakedProbes = null;
            BakedLightmaps = null;
            ReflectionCaptures.Clear();
        }
    }
}
