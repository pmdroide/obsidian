using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>Turns a map into gameobjects. Pure CPU; the same file always gives the same result.</summary>
    public static partial class MapCompiler
    {
        private const float SlabThickness = 0.2f;
        private const int MaxObjects = 1500;
        private const int MaxTriangles = 500000;

        public static MapBuildResult Compile(string json, MapSources sources = null)
        {
            MapSpec spec = MapSpecParser.Parse(json, out SpecReader reader);
            var result = new MapBuildResult { Spec = spec };
            result.Errors.AddRange(reader.Errors);
            result.Warnings.AddRange(reader.Warnings);
            if (result.Errors.Count == 0) new Builder(spec, result, sources ?? new MapSources()).Build();
            return result;
        }

        private sealed partial class Builder
        {
            private readonly MapSpec _spec;
            private readonly MapBuildResult _result;
            private readonly MapSources _sources;
            private readonly List<MapNode> _nodes = new List<MapNode>();
            private readonly Dictionary<string, MapNode> _byId = new Dictionary<string, MapNode>(StringComparer.Ordinal);
            private readonly Dictionary<(MapNode node, string part, string material), List<GenMesh>> _meshes =
                new Dictionary<(MapNode, string, string), List<GenMesh>>();

            public Builder(MapSpec spec, MapBuildResult result, MapSources sources)
            {
                _spec = spec;
                _result = result;
                _sources = sources;
            }

            private void Error(MapNode node, string field, string message) =>
                _result.Errors.Add(new SpecIssue(node.Path + (field.Length > 0 ? "." + field : ""), message, node.Id));

            private void Warn(MapNode node, string field, string message) =>
                _result.Warnings.Add(new SpecIssue(node.Path + (field.Length > 0 ? "." + field : ""), message, node.Id));

            public void Build()
            {
                Flatten(_spec.Nodes, "", Vector2.Zero, 0, new HashSet<string>());
                foreach (MapNode node in _nodes) _byId.TryAdd(node.Id, node);

                Rooms();
                Terrain();
                Walls();
                Stairs();
                Slabs();
                Blocks();
                Outdoor();
                Emit();
                RoomContents();

                if (_result.Objects.Count > MaxObjects)
                    _result.Errors.Add(new SpecIssue("nodes", "the map makes " + _result.Objects.Count + " gameobjects, at most " +
                        MaxObjects + "; scatter fewer items or repeat less", null));
                if (_result.Triangles > MaxTriangles)
                    _result.Errors.Add(new SpecIssue("nodes", "the map has " + _result.Triangles + " triangles, at most " +
                        MaxTriangles + "; use a larger terrain cell", null));
            }

            private void Add(MapNode node, string part, string material, GenMesh mesh)
            {
                if (mesh.TriangleCount == 0) return;
                var key = (node, part, material);
                if (!_meshes.TryGetValue(key, out List<GenMesh> list)) _meshes[key] = list = new List<GenMesh>();
                list.Add(mesh);
            }

            // One object per node and surface, centred on its own base.
            private void Emit()
            {
                foreach (var group in _meshes.GroupBy(m => (m.Key.node, m.Key.part)))
                {
                    int index = 0;
                    foreach (var entry in group)
                    {
                        GenMesh mesh = MapGeometry.Join(entry.Value);
                        BoundingBox bounds = mesh.Bounds();
                        var origin = new Vector3((bounds.Min.X + bounds.Max.X) / 2, (bounds.Min.Y + bounds.Max.Y) / 2, bounds.Min.Z);
                        mesh.Translate(-origin);
                        string part = group.Key.part;
                        // A second material on the same surface needs its own gameobject.
                        if (index++ > 0) part = (part.Length == 0 ? "mesh" : part) + "_" + index;
                        mesh.Part = part;
                        mesh.Material = entry.Key.material;
                        _result.Objects.Add(new MapObject
                        {
                            NodeId = group.Key.node.Id, Part = part, Mesh = mesh, Position = origin, Material = entry.Key.material,
                            Level = true, Components = group.Key.node.Components, Bounds = bounds,
                        });
                    }
                }
            }

            ////////////////////////////////////////////////////////////////////////////////
            //  GROUPS
            ////////////////////////////////////////////////////////////////////////////////

            // Groups disappear here: their children are moved into map space. "use" repeats another group.
            private void Flatten(List<MapNode> nodes, string prefix, Vector2 offset, float turn, HashSet<string> using_)
            {
                var local = nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
                string Ref(string id) => id != null && local.Contains(id) ? prefix + id : id;

                foreach (MapNode source in nodes)
                {
                    if (source.Type == "group")
                    {
                        Vector2 at = offset + MapGeometry.Turn(source.Position ?? Vector2.Zero, turn);
                        List<MapNode> children = source.Children;
                        if (source.Use != null)
                        {
                            MapNode used = Find(_spec.Nodes, source.Use);
                            if (used == null || !using_.Add(source.Use))
                            {
                                Error(source, "use", "a group cannot repeat itself");
                                continue;
                            }
                            children = used.Children;
                        }
                        Flatten(children, prefix + source.Id + "/", at, turn + source.Rotate, using_);
                        if (source.Use != null) using_.Remove(source.Use);
                        continue;
                    }

                    var node = (MapNode)typeof(object).GetMethod("MemberwiseClone",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(source, null)!;
                    node.Id = prefix + source.Id;
                    node.In = Ref(source.In);
                    node.On = Ref(source.On);
                    if (source.Between != null) node.Between = source.Between.Select(Ref).ToArray();
                    if (prefix.Length > 0) Place(node, offset, turn);
                    _nodes.Add(node);
                }
            }

            private static MapNode Find(List<MapNode> nodes, string id)
            {
                foreach (MapNode node in nodes)
                {
                    if (node.Id == id) return node;
                    if (Find(node.Children, id) is { } child) return child;
                }
                return null;
            }

            private void Place(MapNode node, Vector2 offset, float turn)
            {
                Vector2 Move(Vector2 p) => offset + MapGeometry.Turn(p, turn);
                bool square = Math.Abs(turn / 90 - MathF.Round(turn / 90)) < 1e-4f;
                if (node.Rect is { } rect)
                {
                    Vector2[] corners = MapGeometry.Corners(rect).Select(Move).ToArray();
                    if (square) node.Rect = MapGeometry.BoundsOf(corners);
                    else if (node.Type is "room" or "floor" or "scatter")
                    {
                        node.Outline = corners.ToList();
                        node.Rect = null;
                    }
                    else
                    {
                        Warn(node, "rect", "only quarter turns keep this rectangle's shape; its bounds are used");
                        node.Rect = MapGeometry.BoundsOf(corners);
                    }
                }
                else if (node.Outline != null) node.Outline = node.Outline.Select(Move).ToList();
                if (node.Points != null) node.Points = node.Points.Select(Move).ToList();
                if (node.Position is { } position) node.Position = Move(position);
                node.From = new Vector3(Move(new Vector2(node.From.X, node.From.Y)), node.From.Z);
                node.To = new Vector3(Move(new Vector2(node.To.X, node.To.Y)), node.To.Z);
                node.Rotate += turn;

                // Room sides are named after the compass, so they turn with the group.
                if (!square) return;
                int quarters = ((int)MathF.Round(turn / 90) % 4 + 4) % 4;
                string[] ring = { "east", "north", "west", "south" };
                string Side(string side)
                {
                    int at = Array.IndexOf(ring, side);
                    return at < 0 ? side : ring[(at + quarters) % 4];
                }
                node.Side = Side(node.Side);
                node.Against = Side(node.Against);
                node.Facing = Side(node.Facing);
                if (node.Walls != null) node.Walls = node.Walls.Select(Side).ToList();
            }

            ////////////////////////////////////////////////////////////////////////////////
            //  ROOMS AND SLABS
            ////////////////////////////////////////////////////////////////////////////////

            private void Rooms()
            {
                foreach (MapNode node in _nodes.Where(n => n.Type == "room"))
                {
                    Vector2[] outline = node.Outline?.ToArray() ?? MapGeometry.Corners(node.Rect.Value);
                    _result.Rooms.Add(new MapRoom
                    {
                        Id = node.Id, Outline = outline, Level = node.Level, Height = node.Height ?? _spec.WallHeight,
                        Area = MathF.Round(MathF.Abs(Triangulator.SignedArea(outline)), 2),
                    });
                }
            }

            private void Slabs()
            {
                var floors = new List<(MapNode node, Vector2[] outline, float top, float thickness, string material, string part)>();
                var ceilings = new List<(MapNode node, Vector2[] outline, float top, float thickness, string material, string part)>();
                foreach (MapNode node in _nodes)
                {
                    if (node.Type == "floor")
                        floors.Add((node, node.Outline?.ToArray() ?? MapGeometry.Corners(node.Rect.Value), node.Level,
                            node.Thickness ?? SlabThickness, node.Material ?? _spec.FloorMaterial, ""));
                    if (node.Type != "room") continue;
                    Vector2[] outline = node.Outline?.ToArray() ?? MapGeometry.Corners(node.Rect.Value);
                    floors.Add((node, outline, node.Level, SlabThickness, node.Floor ?? _spec.FloorMaterial, "floor"));
                    // A gable roof closes the room itself.
                    if (node.HasCeiling && node.Roof == null)
                        ceilings.Add((node, outline, node.Level + (node.Height ?? _spec.WallHeight) + SlabThickness, SlabThickness,
                            node.Ceiling ?? _spec.CeilingMaterial ?? node.Wall ?? _spec.WallMaterial, "ceiling"));
                }

                // Stairs make a hole in every slab between head height and their top.
                List<Vector4> HolesFor(float bottom, float top) => _result.Stairs
                    .Where(s => bottom <= s.To.Z + 0.05f && top >= s.From.Z + 1.2f)
                    .Select(s =>
                    {
                        var a = new Vector2(s.From.X, s.From.Y);
                        var b = new Vector2(s.To.X, s.To.Y);
                        Vector2 side = MapGeometry.Left(Vector2.Normalize(b - a)) * (s.Width / 2);
                        return MapGeometry.BoundsOf(new[] { a + side, a - side, b + side, b - side });
                    }).ToList();

                foreach (var slab in floors)
                    Slab(slab.node, slab.part, slab.material, slab.outline, slab.top, slab.thickness,
                        HolesFor(slab.top - slab.thickness, slab.top), false);
                foreach (var slab in ceilings)
                {
                    float bottom = slab.top - slab.thickness;
                    List<Vector4> holes = HolesFor(bottom, slab.top);
                    // A floor in the same height band takes over: one slab, not two on top of each other.
                    foreach (var floor in floors)
                        if (floor.top > bottom + 0.01f && floor.top - floor.thickness < slab.top - 0.01f)
                            holes.Add(MapGeometry.BoundsOf(floor.outline));
                    Slab(slab.node, slab.part, slab.material, slab.outline, slab.top, slab.thickness, holes, true);
                }

                foreach (MapNode node in _nodes.Where(n => n.Type == "room" && n.Roof != null && n.Rect != null))
                    Add(node, "roof", node.Ceiling ?? _spec.CeilingMaterial ?? node.Wall ?? _spec.WallMaterial,
                        MapGeometry.Gable(node.Rect.Value, node.Level + (node.Height ?? _spec.WallHeight),
                            node.RoofHeight, 0.3f));
            }

            private void Slab(MapNode node, string part, string material, Vector2[] outline, float top, float thickness,
                List<Vector4> holes, bool ceiling)
            {
                Vector4 bounds = MapGeometry.BoundsOf(outline);
                holes = holes.Where(h => h.X < bounds.Z - 0.01f && h.Z > bounds.X + 0.01f && h.Y < bounds.W - 0.01f && h.W > bounds.Y + 0.01f).ToList();
                bool rectangle = outline.Length == 4 && outline.All(p => (p.X == bounds.X || p.X == bounds.Z) && (p.Y == bounds.Y || p.Y == bounds.W));
                if (holes.Count > 0 && rectangle)
                {
                    foreach (Vector4 piece in MapGeometry.Subtract(bounds, holes))
                    {
                        Vector2[] corners = MapGeometry.Corners(piece);
                        Add(node, part, material, MapGeometry.Prism(corners, top - thickness, top));
                        _result.Slabs.Add(new MapSlab(node.Id, corners, top, thickness, ceiling));
                    }
                    return;
                }

                var cut = new List<Vector2[]>();
                foreach (Vector4 hole in holes)
                {
                    if (hole.X <= bounds.X && hole.Y <= bounds.Y && hole.Z >= bounds.Z && hole.W >= bounds.W) return;
                    Vector2[] corners = MapGeometry.Corners(hole);
                    if (corners.All(c => MapGeometry.Inside(outline, c))) cut.Add(corners.Reverse().ToArray());
                    else Warn(node, "outline", "a stair or floor overlaps the edge of this odd-shaped slab; no hole was cut there");
                }
                Add(node, part, material, MapGeometry.Prism(outline, top - thickness, top, cut));
                _result.Slabs.Add(new MapSlab(node.Id, outline, top, thickness, ceiling));
            }

            private void Stairs()
            {
                foreach (MapNode node in _nodes.Where(n => n.Type is "stairs" or "ramp"))
                {
                    var from = new Vector2(node.From.X, node.From.Y);
                    var to = new Vector2(node.To.X, node.To.Y);
                    float rise = node.To.Z - node.From.Z, run = Vector2.Distance(from, to), width = node.Width.Value;
                    bool ramp = node.Type == "ramp";
                    int steps = ramp ? 0 : Math.Max(1, (int)MathF.Ceiling(rise / node.Step - 0.001f));
                    string material = node.Material ?? _spec.FloorMaterial;
                    _result.Stairs.Add(new MapStairs(node.Id, node.From, node.To, width, ramp, steps));
                    if (ramp)
                    {
                        Add(node, "", material, MapGeometry.Wedge(from, to, width, node.From.Z, node.To.Z));
                        continue;
                    }

                    Vector2 along = (to - from) / run;
                    Vector2 side = MapGeometry.Left(along) * (width / 2);
                    for (int i = 0; i < steps; i++)
                    {
                        Vector2 a = from + along * (run * i / steps), b = from + along * (run * (i + 1) / steps);
                        float top = i == steps - 1 ? node.To.Z : node.From.Z + rise * (i + 1) / steps;
                        Add(node, "", material, MapGeometry.Prism(new[] { a - side, b - side, b + side, a + side }, node.From.Z, top));
                    }
                }
            }

            private void Blocks()
            {
                foreach (MapNode node in _nodes.Where(n => n.Type == "block"))
                {
                    Vector3 size = node.Size.Value;
                    Vector2 centre = node.Position ?? Vector2.Zero;
                    float z = node.Z ?? node.Level;
                    Vector2[] corners = MapGeometry.Corners(new Vector4(-size.X / 2, -size.Y / 2, size.X / 2, size.Y / 2))
                        .Select(c => centre + MapGeometry.Turn(c, node.Rotate)).ToArray();
                    Add(node, "", node.Material ?? _spec.WallMaterial, MapGeometry.Prism(corners, z, z + size.Z));
                    _result.Slabs.Add(new MapSlab(node.Id, corners, z + size.Z, size.Z, false));
                }
            }
        }
    }
}
