using Engine.Logic;

namespace Engine.Recources
{
    public static class GameStats
    {
        //Meshes skipped by occlusion culling this frame (GameSettings.g_occlusionculling)
        public static int OccludedMeshes;
        //Lightmap Static gameobjects drawn with their lightmap this frame (Source 2 look, phase 4.2)
        public static int LightmappedMeshes;
        public static int MeshDraws = 0;
        public static int MaterialDraws = 0;
        public static int LightsDrawn = 0;

        public static int shadowMaps = 0;
        public static int activeShadowMaps = 0;
        public static int EmissiveMeshDraws = 0;

        
        // Froxel stats
        public static long d_froxelBuildTime = 0;
        public static bool d_froxelSystemReady = false;
        public static int d_froxelsLightCount = 0;
        
        public static bool UIIsHovered;
        public static bool e_EnableSelection = false;
        public static EditorLogic.GizmoModes e_gizmoMode = EditorLogic.GizmoModes.Translation;
        public static bool e_LocalTransformation = false;
        public static float sdf_load = 0;
    }
}
