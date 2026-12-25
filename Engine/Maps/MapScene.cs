using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Engine.Components;
using GameComponent = Engine.Components.GameComponent;
using Engine.Editor;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using DirectionalLight = Engine.Entities.DirectionalLight;

namespace Engine.Maps
{
    /// <summary>
    /// Something a person did to a generated gameobject in the viewport, for the map file to follow:
    /// the node was moved by <see cref="By"/>, or removed.
    /// </summary>
    public sealed record MapGizmoEdit(string NodeId, Vector3 By, bool Removed);

    /// <summary>
    /// Puts a compiled map into a scene. Everything a map makes carries its <c>MapNode</c> key, so a later compile
    /// changes only what differs and keeps gameobject IDs, scripts' references and person-added components.
    /// </summary>
    public static class MapScene
    {
        public const string ModelPrefix = "map:";

        // ---------- files ----------

        public static string FullPath(string relative) => GameInfo.ResolveContentFile(relative);

        public static string Hash(string text) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")))).Substring(0, 16);

        /// <summary>Writes through a temporary file, so a crash never leaves half a map.</summary>
        public static void Save(string relative, string text)
        {
            string root = GameInfo.SourceContentRoot;
            string full = string.IsNullOrEmpty(root) ? FullPath(relative)
                : System.IO.Path.Combine(root, relative.Replace('/', System.IO.Path.DirectorySeparatorChar));
            if (File.Exists(full) && File.ReadAllText(full) == text) return;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full));
            File.WriteAllText(full + ".tmp", text);
            File.Move(full + ".tmp", full, overwrite: true);
        }

        /// <summary>"My House" -> "Maps/My House.omap"; null for names that are not a plain file name.</summary>
        public static string PathFor(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 64 && name.All(c => char.IsLetterOrDigit(c) || c is ' ' or '_' or '-')
                ? "Maps/" + name.Trim() + MapSpec.Extension : null;

        /// <summary>Which gameobjects and lights the map makes, for noticing later viewport edits.</summary>
        public static Dictionary<string, MapEntry> Entries(MapBuildResult map)
        {
            var objects = Objects(map).ToList();
            var copies = objects.GroupBy(o => o.NodeId).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
            var result = new Dictionary<string, MapEntry>(StringComparer.Ordinal);
            foreach (MapObject o in objects)
                result[o.Key] = new MapEntry(o.NodeId, !o.Level && !o.Water && !IsZone(o) && copies[o.NodeId] == 1);
            foreach (MapLight light in map.Lights) result[light.NodeId] = new MapEntry(light.NodeId, true);
            return result;
        }

        // ---------- compiling ----------

        public static MapSources Sources(Assets assets) => new MapSources
        {
            Bounds = asset => Bounds(assets, asset),
            ReadFile = path =>
            {
                string full = FullPath(path);
                return File.Exists(full) ? File.ReadAllBytes(full) : null;
            },
        };

        internal static BoundingBox? Bounds(Assets assets, string asset)
        {
            int colon = asset.IndexOf(':');
            if (colon < 0) return null;
            string kind = asset.Substring(0, colon), name = asset.Substring(colon + 1);
            if (kind == "model") return assets?.FindModel(name)?.BoundingBox;
            if (kind == "prefab")
            {
                Prefab prefab = Prefab.Load(name);
                if (prefab == null || assets?.FindModel(prefab.ModelKey) is not { } model) return null;
                Vector3 scale = prefab.Record.Scale;
                return new BoundingBox(model.BoundingBox.Min * scale, model.BoundingBox.Max * scale);
            }
            if (kind == "structure" && Destruction.StructureFile.TryLoad(FullPath(name), out var definition, out _))
                return new BoundingBox(Vector3.Zero, definition.Size);
            return null;
        }

        // ---------- models ----------

        /// <summary>
        /// The registered model of a generated mesh. The key holds the content, so equal meshes share one model and a
        /// changed mesh never replaces buffers something is still drawing.
        /// </summary>
        public static string Model(Assets assets, MapBuildResult map, MapObject made)
        {
            string material = made.Material ?? ModelSpec.DefaultMaterial;
            ModelMaterialSpec spec = map.Spec.Materials.TryGetValue(material, out var found) ? found : new ModelMaterialSpec();
            string key = ModelPrefix + map.Spec.Name + "/" + Hash(MeshText(made.Mesh) + "|" + material + "|" + Describe(spec));
            if (assets.FindModel(key) != null) return key;

            var mesh = new GenMesh
            {
                Part = made.Key, Material = material, Positions = made.Mesh.Positions, Normals = made.Mesh.Normals,
                Uvs = made.Mesh.Uvs, Indices = made.Mesh.Indices,
            };
            ModelDefinition model = GeneratedModelFactory.CreateModel(assets.GraphicsDevice, assets, new[] { mesh },
                _ => spec, BoundingBox.CreateFromPoints(mesh.Positions));
            assets.RegisterModel(key, model);
            assets.MarkOwnMaterials(key);
            return key;
        }

        private static string Describe(ModelMaterialSpec spec) =>
            spec.Color.PackedValue + "," + spec.Roughness.ToString("R", CultureInfo.InvariantCulture) + "," +
            spec.Metallic.ToString("R", CultureInfo.InvariantCulture) + "," + spec.Mat +
            // Only when set, so maps without it keep their model keys.
            (spec.Emissive > 0 ? "," + spec.Emissive.ToString("R", CultureInfo.InvariantCulture) : "");

        private static string MeshText(GenMesh mesh)
        {
            var text = new StringBuilder();
            foreach (Vector3 p in mesh.Positions) text.Append(p.X.ToString("R", CultureInfo.InvariantCulture)).Append(',')
                .Append(p.Y.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(p.Z.ToString("R", CultureInfo.InvariantCulture)).Append(';');
            foreach (int i in mesh.Indices) text.Append(i).Append(',');
            foreach (Vector2 uv in mesh.Uvs) text.Append(uv.X.ToString("R", CultureInfo.InvariantCulture)).Append(uv.Y.ToString("R", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        /// <summary>Frees generated models nothing in the scene uses any more. Call in Edit mode only.</summary>
        public static void Collect(Assets assets, Scene scene)
        {
            var used = scene.BasicEntities.Select(e => e.ModelDefinition).ToHashSet();
            foreach (var (key, model) in assets.DynamicModels.ToList())
                if (key.StartsWith(ModelPrefix, StringComparison.Ordinal) && !used.Contains(model))
                {
                    assets.UnregisterModel(key);
                    GeneratedModelFactory.Dispose(model);
                }
        }

        // ---------- signatures ----------

        public static string Signature(MapBuildResult map, MapObject made)
        {
            var text = new StringBuilder().Append(made.Asset).Append(made.Position).Append(made.RotateZ).Append(made.Scale)
                .Append(made.Level).Append(made.Water);
            if (made.Mesh != null) text.Append(MeshText(made.Mesh));
            if (made.Material != null && map.Spec.Materials.TryGetValue(made.Material, out var spec))
                text.Append(made.Material).Append(Describe(spec));
            foreach (JsonElement component in made.Components) text.Append(component.GetRawText());
            return Hash(text.ToString());
        }

        // A zone is an object like any other: an invisible box that triggers.
        public static IEnumerable<MapObject> Objects(MapBuildResult map)
        {
            foreach (MapObject made in map.Objects) yield return made;
            foreach (MapZone zone in map.Zones)
            {
                Vector3 size = zone.Max - zone.Min;
                var origin = new Vector3((zone.Min.X + zone.Max.X) / 2, (zone.Min.Y + zone.Max.Y) / 2, zone.Min.Z);
                GenMesh mesh = MapGeometry.Prism(MapGeometry.Corners(new Vector4(-size.X / 2, -size.Y / 2, size.X / 2, size.Y / 2)), 0, size.Z);
                var components = new List<JsonElement>(zone.Components);
                if (!string.IsNullOrEmpty(zone.Script))
                    components.Add(JsonSerializer.SerializeToElement(new { type = ScriptBehaviourComponent.TypeId, ScriptId = zone.Script }));
                yield return new MapObject
                {
                    NodeId = zone.NodeId, Part = "zone", Mesh = mesh, Position = origin, Components = components,
                    Bounds = new BoundingBox(zone.Min, zone.Max),
                };
            }
        }

        private static bool IsZone(MapObject made) => made.Part == "zone";

        // ---------- gameobjects ----------

        /// <summary>What a map entity needs besides its saved values, after loading a scene or creating it.</summary>
        public static void Mark(BasicEntity entity, MapObject made, string signature)
        {
            entity.MapNode = made.Key;
            entity.MapSignature = signature;
            entity.MapPosition = entity.Position;
            entity.MapComponents = made.Components.Select(TypeOf).Where(t => t != null).ToList();
            if (IsZone(made)) entity.WorldTransform.Hidden = true;
        }

        private static string TypeOf(JsonElement component) =>
            component.TryGetProperty("type", out var type) ? ComponentRegistry.Find(type.GetString())?.Id : null;

        private static BasicEntity Create(Assets assets, MapBuildResult map, MapObject made)
        {
            var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathHelper.ToRadians(made.RotateZ));
            BasicEntity entity;
            if (made.Mesh != null)
            {
                entity = new BasicEntity(assets.FindModel(Model(assets, map, made)), null, made.Position,
                    Matrix.CreateFromQuaternion(turn), made.Scale);
            }
            else
            {
                string name = made.Asset.Substring(made.Asset.IndexOf(':') + 1);
                if (made.Asset.StartsWith("prefab:", StringComparison.Ordinal))
                {
                    Prefab prefab = Prefab.Load(name);
                    var record = PrefabUtility.Clone(prefab.Record);
                    record.Position = made.Position;
                    record.Rotation = turn * record.Rotation;
                    record.Scale *= made.Scale;
                    record.Prefab = prefab.Path;
                    foreach (var component in record.Components) component.InstanceId = Guid.NewGuid();
                    entity = SceneSerialization.RestoreEntity(record, SceneSerialization.CurrentVersion, assets);
                }
                else if (made.Asset.StartsWith("structure:", StringComparison.Ordinal))
                {
                    entity = new BasicEntity(assets.Cube, null, made.Position, Matrix.CreateFromQuaternion(turn), new Vector3(0.1f));
                    // The map names the file (Structures/x.structure); the component wants the bare name.
                    entity.AddComponent(new DestructibleComponent { Source = DestructibleSource.StructureFile, Structure = Path.GetFileNameWithoutExtension(name) });
                }
                else
                {
                    ModelDefinition model = assets.FindModel(name);
                    if (model.Model == null && assets.ErrorModel != null) model = assets.ErrorModel;
                    MaterialEffect material = assets.TryGetDynamicMaterial(name, out var bound) ? bound.Clone()
                        : assets.HasOwnMaterials(name) || !assets.DynamicModels.ContainsKey(name) ? null
                        : (assets.ErrorMaterial ?? assets.BaseMaterial)?.Clone();
                    entity = new BasicEntity(model, material, made.Position, Matrix.CreateFromQuaternion(turn), made.Scale);
                }
            }

            entity.Name = made.Key;
            entity.IsEnabled = true;
            entity.LightmapStatic = made.Level;
            if (made.Water) entity.Role = GameObjectRole.Water;
            if (IsZone(made))
                Replace(entity, new PhysicsComponent { BodyType = PhysicsBodyType.Static, IsTrigger = true });
            foreach (JsonElement data in made.Components)
            {
                if (TypeOf(data) is not { } type) continue;
                var definition = ComponentRegistry.Find(type);
                if (data.Deserialize(definition.ComponentType, SceneSerialization.JsonOptions) is GameComponent component)
                    Replace(entity, component);
            }
            if (!made.Water && !IsZone(made) && entity.Physics == null && !made.Asset.StartsWithOrNull("structure:"))
                entity.AddComponent(new PhysicsComponent { BodyType = PhysicsBodyType.Static });
            return entity;
        }

        private static bool StartsWithOrNull(this string text, string start) =>
            text != null && text.StartsWith(start, StringComparison.Ordinal);

        private static void Replace(BasicEntity entity, GameComponent component)
        {
            var definition = ComponentRegistry.All.FirstOrDefault(d => d.ComponentType == component.GetType());
            if (definition?.AllowMultiple != true)
                foreach (GameComponent old in entity.Components.Where(c => c.GetType() == component.GetType()).ToList())
                    entity.RemoveComponent(old);
            entity.AddComponent(component);
        }

        // What a person changed on the old gameobject moves to the new one.
        private static void CarryOver(BasicEntity from, BasicEntity to)
        {
            to.Id = from.Id;
            if (from.Name != from.MapNode) to.Name = from.Name;
            to.LayerId = from.LayerId;
            to.TagId = from.TagId;
            to.Persistent = from.Persistent;
            to.LightmapScale = from.LightmapScale;
            var fromMap = from.MapComponents ?? new List<string>();
            foreach (GameComponent component in from.Components)
            {
                var definition = ComponentRegistry.All.FirstOrDefault(d => d.ComponentType == component.GetType());
                if (definition == null || fromMap.Contains(definition.Id) || component is PhysicsComponent) continue;
                Replace(to, ComponentRegistry.Restore(ComponentRegistry.Capture(component)));
            }
        }

        // ---------- synchronising ----------

        /// <summary>
        /// Makes the open scene match the map. Game thread, Edit mode. Returns how many gameobjects and lights were
        /// created, rebuilt or removed.
        /// </summary>
        public static int Sync(MainSceneLogic logic, Assets assets, MapBuildResult map)
        {
            Scene scene = logic.ActiveScene;
            var changed = 0;
            bool geometry = false;
            var wanted = Objects(map).ToDictionary(o => o.Key, StringComparer.Ordinal);
            var existing = new Dictionary<string, BasicEntity>(StringComparer.Ordinal);
            var gone = new List<BasicEntity>();
            foreach (BasicEntity entity in scene.BasicEntities.Where(e => e.MapNode != null))
                if (!wanted.ContainsKey(entity.MapNode) || !existing.TryAdd(entity.MapNode, entity)) gone.Add(entity);
            foreach (BasicEntity entity in gone)
            {
                geometry |= entity.LightmapStatic;
                logic.EditorDelete(entity.Id);
                changed++;
            }

            foreach (var (key, made) in wanted)
            {
                string signature = Signature(map, made);
                existing.TryGetValue(key, out BasicEntity old);
                if (old != null && old.MapSignature == signature) continue;

                BasicEntity entity = Create(assets, map, made);
                if (entity == null) continue;
                if (old != null)
                {
                    CarryOver(old, entity);
                    logic.EditorDelete(old.Id);
                }
                Mark(entity, made, signature);
                logic.EditorInsert(entity);
                geometry |= made.Level;
                changed++;
            }

            changed += SyncLights(scene, map);
            scene.MapObjects = Entries(map);
            MapSpawn player = map.Spawns.FirstOrDefault(s => s.Kind == "player" && s.Camera);
            string camera = player == null ? null : player.Position + player.Facing;
            if (camera != null && camera != scene.MapSpawn)
            {
                Vector3 eye = player.Position + new Vector3(0, 0, 1.7f);
                scene.MainCamera ??= new Camera(eye, eye + Vector3.UnitY);
                scene.MainCamera.Position = eye;
                scene.MainCamera.Forward = Facing(player.Facing);
                scene.MapSpawn = camera;
            }

            scene.Map = map;
            if (changed > 0) scene.IsDirty = true;
            if (geometry && scene.BakedLightmaps != null && !scene.MapLightingStale)
            {
                scene.MapLightingStale = true;
                EditorBridge.Log("Map: the geometry changed. Lighting needs a rebake.");
            }
            Collect(assets, scene);
            return changed;
        }

        private static Vector3 Facing(string facing)
        {
            switch (facing)
            {
                case "east": return Vector3.UnitX;
                case "south": return -Vector3.UnitY;
                case "west": return -Vector3.UnitX;
                case "north": return Vector3.UnitY;
                default:
                    if (!float.TryParse(facing, NumberStyles.Float, CultureInfo.InvariantCulture, out float degrees)) return Vector3.UnitY;
                    float radians = MathHelper.ToRadians(degrees);
                    return new Vector3(MathF.Cos(radians), MathF.Sin(radians), 0);
            }
        }

        private static int SyncLights(Scene scene, MapBuildResult map)
        {
            var wanted = map.Lights.ToDictionary(l => l.NodeId, StringComparer.Ordinal);
            var existing = new Dictionary<string, TransformableObject>(StringComparer.Ordinal);
            int changed = scene.PointLights.RemoveAll(l => l.MapNode != null && !wanted.ContainsKey(l.MapNode)) +
                          scene.DirectionalLights.RemoveAll(l => l.MapNode != null && !wanted.ContainsKey(l.MapNode));
            foreach (TransformableObject light in scene.PointLights.Cast<TransformableObject>().Concat(scene.DirectionalLights))
                if (light.MapNode != null) existing.TryAdd(light.MapNode, light);

            foreach (var (node, made) in wanted)
            {
                string signature = made.ToString();
                existing.TryGetValue(node, out TransformableObject old);
                if (old != null && old.MapSignature == signature) continue;

                Vector3 direction = made.Target - made.Position;
                direction = direction.LengthSquared() > 1e-6f ? Vector3.Normalize(direction) : -Vector3.UnitZ;
                TransformableObject light = made.Kind switch
                {
                    "sun" => new DirectionalLight(made.Color, made.Intensity, direction, made.Position, made.Shadows, 60, 120, 2048,
                        DirectionalLight.ShadowFilteringTypes.SoftPCF3x),
                    "spot" => new SpotLight(made.Position, made.Radius, made.Color, made.Intensity, direction, made.Angle,
                        made.Angle * 0.75f, castShadows: made.Shadows),
                    _ => new PointLight(made.Position, made.Radius, made.Color, made.Intensity, castShadows: made.Shadows,
                        isVolumetric: false, shadowResolution: 256, softShadowBlurAmount: 0, staticShadow: false, volumeDensity: 1),
                };
                light.Name = node;
                light.IsEnabled = true;
                light.MapNode = node;
                light.MapSignature = signature;
                light.MapPosition = light.Position;
                if (old != null)
                {
                    light.Id = old.Id;
                    if (old.Name != node) light.Name = old.Name;
                    if (old is PointLight point) scene.PointLights.Remove(point);
                    else scene.DirectionalLights.Remove((DirectionalLight)old);
                }
                if (light is PointLight p) scene.PointLights.Add(p);
                else scene.DirectionalLights.Add((DirectionalLight)light);
                changed++;
            }
            return changed;
        }

        // ---------- viewport edits ----------

        /// <summary>
        /// Generated gameobjects a person moved or deleted since the last sync. What the map cannot follow (level
        /// geometry, one copy of several) is marked to be put back by the next <see cref="Sync"/>.
        /// </summary>
        public static List<MapGizmoEdit> ViewportEdits(Scene scene, out bool restore)
        {
            restore = false;
            var edits = new List<MapGizmoEdit>();
            if (scene.MapObjects == null) return edits;

            var keys = new HashSet<string>(StringComparer.Ordinal);
            var moved = new List<TransformableObject>();
            void Look(TransformableObject item)
            {
                if (item.MapNode == null) return;
                keys.Add(item.MapNode);
                if ((item.Position - item.MapPosition).LengthSquared() >= 1e-6f) moved.Add(item);
            }
            foreach (BasicEntity entity in scene.BasicEntities) Look(entity);
            foreach (PointLight light in scene.PointLights) Look(light);
            foreach (DirectionalLight light in scene.DirectionalLights) Look(light);

            foreach (string key in scene.MapObjects.Keys.Where(k => !keys.Contains(k)).ToList())
            {
                MapEntry entry = scene.MapObjects[key];
                scene.MapObjects.Remove(key);
                if (entry.Follows) edits.Add(new MapGizmoEdit(entry.NodeId, Vector3.Zero, true));
                else restore = true;
            }
            foreach (TransformableObject item in moved)
            {
                Vector3 by = item.Position - item.MapPosition;
                item.MapPosition = item.Position;
                if (scene.MapObjects.TryGetValue(item.MapNode, out MapEntry entry) && entry.Follows)
                    edits.Add(new MapGizmoEdit(entry.NodeId, by, false));
                else
                {
                    item.MapSignature = null;
                    restore = true;
                }
            }
            return edits;
        }
    }
}
