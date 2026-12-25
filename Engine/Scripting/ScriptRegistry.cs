namespace Engine.Scripting;

/// <param name="ScriptType">The behaviour's C# type; its serialized fields come from <see cref="ScriptFields"/>.</param>
public sealed record ScriptDefinition(string Id, string DisplayName, Func<ScriptBehaviour> Create, Type ScriptType = null)
{
    public IReadOnlyList<ScriptFieldInfo> Fields => ScriptFields.For(ScriptType);
}

/// <summary>Stable script IDs are saved in scenes; register compiled C# behaviours here.</summary>
public static class ScriptRegistry
{
    private static readonly Dictionary<string, ScriptDefinition> Definitions = new();

    static ScriptRegistry()
    {
        Register<SpinExampleScript>(SpinExampleScript.ScriptId, "Spin Example");
        Register<TimerExampleScript>(TimerExampleScript.ScriptId, "Timer Example");
        Register<FreecamScript>(FreecamScript.ScriptId, "Freecam");
        Register<CameraBodyScript>(CameraBodyScript.ScriptId, "Camera Body");
        Register<MainMenuScript>(MainMenuScript.ScriptId, "Main Menu");
        Register<UIShowcaseScript>(UIShowcaseScript.ScriptId, "UI Showcase");
        Register<MultiplayerTestScript>(MultiplayerTestScript.ScriptId, "Multiplayer Test");
        Register<CollisionTestPlayerScript>(CollisionTestPlayerScript.ScriptId, "Collision Test Player");
        Register<TriggerZoneScript>(TriggerZoneScript.ScriptId, "Trigger Zone");
        Register<ImpactReporterScript>(ImpactReporterScript.ScriptId, "Impact Reporter");
        Register<LaunchPadScript>(LaunchPadScript.ScriptId, "Launch Pad");
        Register<BallDispenserScript>(BallDispenserScript.ScriptId, "Ball Dispenser");
        Register<GateLeverScript>(GateLeverScript.ScriptId, "Gate Lever");
        Register<ColorCycleScript>(ColorCycleScript.ScriptId, "Color Cycle");
        Register<ClothReporterScript>(ClothReporterScript.ScriptId, "Cloth Reporter");
        Register<WeatherTestScript>(WeatherTestScript.ScriptId, "Weather Test");
        Register<PersistentPlayerScript>(PersistentPlayerScript.ScriptId, "Persistent Player");
        Register<ScenePortalScript>(ScenePortalScript.ScriptId, "Scene Portal");
        Register<CompanionOrbScript>(CompanionOrbScript.ScriptId, "Companion Orb");
        Register<PauseMenuScript>(PauseMenuScript.ScriptId, "Pause Menu");
        Register<RagdollTestScript>(RagdollTestScript.ScriptId, "Ragdoll Test");
        Register<AnimatorActionsScript>(AnimatorActionsScript.ScriptId, "Animator Actions");
        Register<NpcTestPlayerScript>(NpcTestPlayerScript.ScriptId, "NPC Test Player");
        Register<NpcReporterScript>(NpcReporterScript.ScriptId, "NPC Reporter");
        Register<VoxelTestScript>(VoxelTestScript.ScriptId, "Voxel Test");
        Register<ParticleTestScript>(ParticleTestScript.ScriptId, "Particle Test");
        Register<SmokeTestScript>(SmokeTestScript.ScriptId, "Smoke Test");
        Register<WaterTestScript>(WaterTestScript.ScriptId, "Water Test");
        Register<LiquidTestScript>(LiquidTestScript.ScriptId, "Liquid Test");
        Register<AudioTestSceneScript>(AudioTestSceneScript.ScriptId, "Audio Test");
        Register<SceneLoadingTestScript>(SceneLoadingTestScript.ScriptId, "Scene Loading Test");
        Register<CutsceneTriggerScript>(CutsceneTriggerScript.ScriptId, "Cutscene Trigger");
        Register<PunchPlayerScript>(PunchPlayerScript.ScriptId, "Punch Player");
        Register<DemolitionTestScript>(DemolitionTestScript.ScriptId, "Demolition Test");
        Register<PunchEnemyScript>(PunchEnemyScript.ScriptId, "Punch Enemy");
        Register<PunchGameScript>(PunchGameScript.ScriptId, "Punch Game");
        Register<PunchIntroScript>(PunchIntroScript.ScriptId, "Punch Intro");
        Register<PunchGunScript>(PunchGunScript.ScriptId, "Punch Gun");
        Register<IkTestScript>(IkTestScript.ScriptId, "IK Test");
        Register<DungeonPlayerScript>(DungeonPlayerScript.ScriptId, "Dungeon Player");
        Register<DungeonWeaponScript>(DungeonWeaponScript.ScriptId, "Dungeon Weapon");
        Register<DungeonEffectsScript>(DungeonEffectsScript.ScriptId, "Dungeon Effects");
        Register<DungeonBarrelScript>(DungeonBarrelScript.ScriptId, "Dungeon Barrel");
        Register<DungeonBotScript>(DungeonBotScript.ScriptId, "Dungeon Bot");
        Register<DungeonPickupScript>(DungeonPickupScript.ScriptId, "Dungeon Pickups");
        Register<DungeonChestScript>(DungeonChestScript.ScriptId, "Dungeon Chest");
        Register<DungeonRoomScript>(DungeonRoomScript.ScriptId, "Dungeon Room");
        Register<DungeonBossScript>(DungeonBossScript.ScriptId, "Dungeon Boss");
        Register<DungeonGameScript>(DungeonGameScript.ScriptId, "Dungeon Game");
        Register<DungeonHudScript>(DungeonHudScript.ScriptId, "Dungeon HUD");
    }

    public static IReadOnlyCollection<ScriptDefinition> All => Definitions.Values;

    public static void Register<T>(string id, string displayName) where T : ScriptBehaviour, new()
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Script id is required.", nameof(id));
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("Script name is required.", nameof(displayName));
        Definitions.Add(id, new ScriptDefinition(id, displayName, () => new T(), typeof(T)));
    }

    public static ScriptDefinition Find(string id) =>
        id != null && Definitions.TryGetValue(id, out var definition) ? definition : null;
}
