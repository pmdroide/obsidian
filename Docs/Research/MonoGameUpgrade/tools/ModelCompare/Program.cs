using System.Runtime.InteropServices;
using Engine.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

// ModelCompare --bounds <dir>: the box around each model's vertices as built and as skinned in its bind pose.
// ModelCompare --images <dirA> <dirB>: textures (every mip level) and sprite fonts (metrics and pixels) instead.
// ModelCompare <dirA> <dirB> [tolerance]: every model .xnb of dirA against the one of the same name in dirB.
// Compared: raw vertices, vertices under their mesh's bone (what a static model is drawn with), the bind pose,
// and skinned vertices of every clip at three times. Exit code 1 when anything differs by more than the tolerance.
bool bounds = args[0] == "--bounds", images = args[0] == "--images";
if (images) args = args[1..];
string dirA = Path.GetFullPath(args[bounds ? 1 : 0]), dirB = Path.GetFullPath(args[1]);
float tolerance = args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1e-4f;

IntPtr window = CreateWindowEx(0, "STATIC", "ModelCompare", 0, 0, 0, 96, 96, 0, 0, 0, 0);
using var graphics = new GraphicsDevice(GraphicsAdapter.DefaultAdapter, GraphicsProfile.HiDef,
    new PresentationParameters { BackBufferWidth = 96, BackBufferHeight = 96, DeviceWindowHandle = window });
var services = new GameServiceContainer();
services.AddService<IGraphicsDeviceService>(new Device(graphics));
using var contentA = new FolderContent(services, dirA);
using var contentB = new FolderContent(services, dirB);

int compared = 0, different = 0;
foreach (string file in Directory.EnumerateFiles(dirA, "*.xnb", SearchOption.AllDirectories).OrderBy(f => f))
{
    string name = Path.GetRelativePath(dirA, file)[..^4].Replace('\\', '/');
    Model a, b;
    if (images)
    {
        object x = contentA.Load<object>(name);
        if (x is not (Texture2D or SpriteFont)) continue;
        CompareImages(name, x, contentB.Load<object>(name));
        continue;
    }
    try { if (contentA.Load<object>(name) is not Model m) continue; a = m; }
    catch (Exception e) when (e is ContentLoadException or InvalidCastException) { Console.WriteLine($"{name}: cannot load A: {e.Message}"); different++; continue; }
    if (bounds)
    {
        var v = Vertices(a); var s = SkinningData.From(a);
        string Box(IEnumerable<Vector3> p) { var box = BoundingBox.CreateFromPoints(p); return $"{box.Min.X:0.##},{box.Min.Y:0.##},{box.Min.Z:0.##} .. {box.Max.X:0.##},{box.Max.Y:0.##},{box.Max.Z:0.##}"; }
        if (v.Length > 0) Console.WriteLine($"{name,-36} raw [{Box(v.Select(x => x.Position))}] " + (s == null ? $"placed [{Box(v.Select(x => Vector3.Transform(x.Position, x.Bone)))}]" : $"skinned [{Box(Skin(v, s, World(s, null, 0)))}]"));
        if (s != null)
            foreach (var clip in s.Clips)
            {
                // Bones keep their length in an ordinary clip: how far the keys move them from the bind pose.
                var moved = clip.Tracks.Where(t => s.ParentIndices[t.BoneIndex] >= 1)
                    .Select(t => (Name: s.BoneNames[t.BoneIndex], By: t.Translations.Max(k => Vector3.Distance(k, s.BindPose[t.BoneIndex].Translation))))
                    .OrderByDescending(m => m.By).Take(3);
                Console.WriteLine($"      '{clip.Name}' stretches: " + string.Join(", ", moved.Select(m => $"{m.Name} {m.By:0.###}")));
            }
        if (s != null && s.BoneCount < 8)
        {
            var w = World(s, null, 0);
            Console.WriteLine("      bones " + string.Join("  ", s.BoneNames.Select((n, i) => $"{n}({w[i].Translation.X:0.##},{w[i].Translation.Y:0.##},{w[i].Translation.Z:0.##}) up({Vector3.Normalize(w[i].Up).X:0.##},{Vector3.Normalize(w[i].Up).Y:0.##},{Vector3.Normalize(w[i].Up).Z:0.##})")));
        }
        continue;
    }
    if (!File.Exists(Path.Combine(dirB, name + ".xnb"))) { Console.WriteLine($"{name}: missing in B"); different++; continue; }
    b = contentB.Load<Model>(name);
    compared++;

    var issues = new List<string>();
    Compare(a, b, issues, out string summary);
    if (issues.Count > 0) different++;
    Console.WriteLine($"{(issues.Count > 0 ? "DIFF" : "same")} {name}: {summary}{(issues.Count > 0 ? " | " + string.Join("; ", issues) : "")}");
}
Console.WriteLine($"{compared} assets compared, {different} differ (tolerance {tolerance}).");
return different == 0 ? 0 : 1;

void CompareImages(string name, object a, object b)
{
    var notes = new List<string>();
    Texture2D x = a as Texture2D ?? ((SpriteFont)a).Texture, y = b as Texture2D ?? ((SpriteFont)b).Texture;
    if (a is SpriteFont f && b is SpriteFont g)
    {
        var (ga, gb) = (f.GetGlyphs(), g.GetGlyphs());
        if (f.LineSpacing != g.LineSpacing) notes.Add($"line spacing {f.LineSpacing}/{g.LineSpacing}");
        float advance = 0, offset = 0; int size = 0;
        foreach (var (c, p) in ga)
        {
            var q = gb[c];
            advance = Math.Max(advance, Math.Abs(p.WidthIncludingBearings - q.WidthIncludingBearings));
            offset = Math.Max(offset, Math.Max(Math.Abs(p.Cropping.X - q.Cropping.X), Math.Abs(p.Cropping.Y - q.Cropping.Y)));
            if (p.BoundsInTexture.Size != q.BoundsInTexture.Size) size++;
        }
        var bearings = ga.Keys.Select(c => (c, p: ga[c], q: gb[c]))
            .Where(g => g.p.LeftSideBearing != g.q.LeftSideBearing || g.p.Width != g.q.Width || g.p.RightSideBearing != g.q.RightSideBearing).ToList();
        if (Environment.GetEnvironmentVariable("MODELCOMPARE_GLYPHS") is { } wanted && name.EndsWith("Hero"))
            foreach (var (font, glyphs) in new[] { (f, ga), (g, gb) })
            {
                var all = new Color[font.Texture.Width * font.Texture.Height];
                font.Texture.GetData(all);
                foreach (char c in wanted)
                {
                    var q = glyphs[c];
                    var at = q.BoundsInTexture;
                    var inked = Enumerable.Range(0, at.Width).Where(x => Enumerable.Range(0, at.Height).Any(y => all[(at.Y + y) * font.Texture.Width + at.X + x].A > 0)).ToList();
                    Console.WriteLine($"  '{c}' bearings {q.LeftSideBearing}+{q.Width}+{q.RightSideBearing}, picture {at.Width} wide with ink {inked.DefaultIfEmpty(-1).First()}..{inked.DefaultIfEmpty(-1).Last()}, cropping x {q.Cropping.X}");
                }
            }
        if (bearings.Count > 0)
            notes.Add($"{bearings.Count}/{ga.Count} glyphs have other bearings, e.g. " + string.Join(" ", bearings.Where(g => "AELRT ".Contains(g.c)).Take(5)
                .Select(g => $"'{g.c}' {g.p.LeftSideBearing}+{g.p.Width}+{g.p.RightSideBearing} -> {g.q.LeftSideBearing}+{g.q.Width}+{g.q.RightSideBearing}")));
        if (advance > 0 || offset > 0 || size > 0) notes.Add($"advance up to {advance}, offset up to {offset}, {size}/{ga.Count} glyph sizes differ");
    }
    if (x.Width != y.Width || x.Height != y.Height || x.Format != y.Format || x.LevelCount != y.LevelCount)
        notes.Add($"{x.Width}x{x.Height} {x.Format} {x.LevelCount} mips / {y.Width}x{y.Height} {y.Format} {y.LevelCount} mips");
    else
        for (int level = 0; level < x.LevelCount; level++)
        {
            int w = Math.Max(1, x.Width >> level), h = Math.Max(1, x.Height >> level);
            bool block = x.Format.ToString().StartsWith("Dxt");
            int bytes = block ? Math.Max(1, (w + 3) / 4) * Math.Max(1, (h + 3) / 4) * (x.Format == SurfaceFormat.Dxt1 || x.Format == SurfaceFormat.Dxt1a ? 8 : 16) : w * h * (x.Format == SurfaceFormat.Single || x.Format == SurfaceFormat.Color ? 4 : throw new NotSupportedException(x.Format.ToString()));
            byte[] da = new byte[bytes], db = new byte[bytes];
            x.GetData(level, null, da, 0, bytes); y.GetData(level, null, db, 0, bytes);
            if (da.AsSpan().SequenceEqual(db)) continue;
            // MODELCOMPARE_DUMP=<folder> keeps the raw bytes of differing top levels, to look at them decoded.
            if (level == 0 && Environment.GetEnvironmentVariable("MODELCOMPARE_DUMP") is { } dump)
            {
                File.WriteAllBytes(Path.Combine(dump, $"{Path.GetFileName(name)}.a"), da);
                File.WriteAllBytes(Path.Combine(dump, $"{Path.GetFileName(name)}.b"), db);
            }
            int count = 0, max = 0; long sum = 0;
            for (int i = 0; i < bytes; i++) { int d = Math.Abs(da[i] - db[i]); if (d > 0) count++; max = Math.Max(max, d); sum += d; }
            notes.Add($"mip {level}: {100.0 * count / bytes:0.0}% of bytes, max {max}, mean {(double)sum / bytes:0.00}");
            if (notes.Count > 3) break;
        }
    compared++;
    if (notes.Count > 0) { different++; Console.WriteLine($"DIFF {name} ({x.Format}): {string.Join("; ", notes)}"); }
}

void Compare(Model a, Model b, List<string> issues, out string summary)
{
    var va = Vertices(a); var vb = Vertices(b);
    summary = $"{va.Length} vertices";
    if (va.Length != vb.Length) { issues.Add($"vertex count {va.Length} / {vb.Length}"); return; }
    Max("raw", va.Select(v => v.Position).ToArray(), vb.Select(v => v.Position).ToArray(), issues);
    Max("placed", va.Select(v => Vector3.Transform(v.Position, v.Bone)).ToArray(),
                  vb.Select(v => Vector3.Transform(v.Position, v.Bone)).ToArray(), issues);

    Channels(a, b, issues);
    var sa = SkinningData.From(a); var sb = SkinningData.From(b);
    if (sa == null || sb == null) { if ((sa == null) != (sb == null)) issues.Add("one has no skeleton"); return; }
    summary += $", {sa.BoneCount} bones, {sa.Clips.Length} clips";
    if (!sa.BoneNames.SequenceEqual(sb.BoneNames)) { issues.Add("bone names differ: " + string.Join(",", sa.BoneNames.Take(4)) + " / " + string.Join(",", sb.BoneNames.Take(4))); return; }
    var wa = World(sa, null, 0); var wb = World(sb, null, 0);
    Max("bind bones", wa.Select(m => m.Translation).ToArray(), wb.Select(m => m.Translation).ToArray(), issues);
    float axes = 0;
    for (int i = 0; i < wa.Length; i++)
        axes = Math.Max(axes, Math.Max(Vector3.Distance(Vector3.Normalize(wa[i].Right), Vector3.Normalize(wb[i].Right)),
                                       Vector3.Distance(Vector3.Normalize(wa[i].Up), Vector3.Normalize(wb[i].Up))));
    if (axes > 1e-3f) issues.Add($"bone axes {axes:0.####}");
    Max("skinned bind", Skin(va, sa, wa), Skin(vb, sb, wb), issues);
    foreach (var clip in sa.Clips)
    {
        var other = sb.FindClip(clip.Name);
        if (other == null) { issues.Add($"clip '{clip.Name}' missing"); continue; }
        if (Math.Abs(clip.Duration - other.Duration) > 1e-3f) issues.Add($"clip '{clip.Name}' duration");
        foreach (float at in new[] { 0.1f, 0.47f, 0.83f })
            Max($"clip '{clip.Name}' @{at}", Skin(va, sa, World(sa, clip, clip.Duration * at)),
                                             Skin(vb, sb, World(sb, other, other.Duration * at)), issues);
    }
}

// Every other number in the model: vertex channels, indices and the stored skeleton and keys.
void Channels(Model a, Model b, List<string> issues)
{
    var notes = new SortedDictionary<string, float>();
    void Note(string what, float difference) { if (difference > 0) notes[what] = Math.Max(notes.GetValueOrDefault(what), difference); }
    foreach (var (x, y) in a.Meshes.SelectMany(m => m.MeshParts).Zip(b.Meshes.SelectMany(m => m.MeshParts)))
    {
        var declaration = x.VertexBuffer.VertexDeclaration;
        int stride = declaration.VertexStride;
        if (y.VertexBuffer.VertexDeclaration.VertexStride != stride || x.NumVertices != y.NumVertices || x.PrimitiveCount != y.PrimitiveCount)
        { issues.Add("mesh layout"); return; }
        byte[] va = new byte[x.NumVertices * stride], vb = new byte[y.NumVertices * stride];
        x.VertexBuffer.GetData(x.VertexOffset * stride, va, 0, va.Length, 1);
        y.VertexBuffer.GetData(y.VertexOffset * stride, vb, 0, vb.Length, 1);
        foreach (var e in declaration.GetVertexElements())
        {
            int floats = e.VertexElementFormat switch { VertexElementFormat.Single => 1, VertexElementFormat.Vector2 => 2, VertexElementFormat.Vector3 => 3, VertexElementFormat.Vector4 => 4, _ => 0 };
            string name = $"{e.VertexElementUsage}{e.UsageIndex}";
            for (int i = 0; i < x.NumVertices; i++)
            {
                int at = i * stride + e.Offset;
                for (int f = 0; f < floats; f++) Note(name, Math.Abs(BitConverter.ToSingle(va, at + f * 4) - BitConverter.ToSingle(vb, at + f * 4)));
                if (floats == 0) Note(name, va.AsSpan(at, 4).SequenceEqual(vb.AsSpan(at, 4)) ? 0 : 1);
            }
        }
        int size = x.IndexBuffer.IndexElementSize == IndexElementSize.SixteenBits ? 2 : 4;
        byte[] ia = new byte[x.PrimitiveCount * 3 * size], ib = new byte[ia.Length];
        x.IndexBuffer.GetData(x.StartIndex * size, ia, 0, ia.Length);
        y.IndexBuffer.GetData(y.StartIndex * size, ib, 0, ib.Length);
        // Triangles as a set, each started at its lowest corner so the winding still counts.
        List<(int, int, int)> Triangles(byte[] bytes) => Enumerable.Range(0, x.PrimitiveCount).Select(t =>
        {
            int At(int c) => size == 2 ? BitConverter.ToUInt16(bytes, (t * 3 + c) * 2) : BitConverter.ToInt32(bytes, (t * 3 + c) * 4);
            int i = At(0), j = At(1), k = At(2);
            return i < j && i < k ? (i, j, k) : j < k ? (j, k, i) : (k, i, j);
        }).Order().ToList();
        Note("triangle order", ia.SequenceEqual(ib) ? 0 : 1);
        var onlyA = Triangles(ia).Except(Triangles(ib)).ToList();
        var onlyB = Triangles(ib).Except(Triangles(ia)).ToList();
        // The outline of the triangles that differ (edges two of them share cancel out). The same outline and count
        // on both sides means the same polygons, only cut into triangles differently.
        static HashSet<(int, int)> Outline(List<(int A, int B, int C)> triangles)
        {
            var edges = new HashSet<(int, int)>();
            foreach (var t in triangles)
                foreach (var (from, to) in new[] { (t.A, t.B), (t.B, t.C), (t.C, t.A) })
                    if (!edges.Remove((to, from))) edges.Add((from, to));
            return edges;
        }
        if (onlyA.Count > 0)
            Note(onlyA.Count == onlyB.Count && Outline(onlyA).SetEquals(Outline(onlyB)) ? "polygons cut differently (triangles)" : "other triangles", onlyA.Count);
    }
    var sa = SkinningData.From(a); var sb = SkinningData.From(b);
    if (sa != null && sb != null && sa.BoneCount == sb.BoneCount)
    {
        static float M(Matrix p, Matrix q) { float m = 0; for (int i = 0; i < 16; i++) m = Math.Max(m, Math.Abs(p[i] - q[i])); return m; }
        for (int i = 0; i < sa.BoneCount; i++) { Note("bindpose", M(sa.BindPose[i], sb.BindPose[i])); Note("inversebind", M(sa.InverseBindPose[i], sb.InverseBindPose[i])); }
        Note("root", M(sa.RootTransform, sb.RootTransform));
        foreach (var (c, d) in sa.Clips.Zip(sb.Clips))
            foreach (var (t, u) in c.Tracks.Zip(d.Tracks))
            {
                if (t.Times.Length != u.Times.Length) { Note("keycount", 1); continue; }
                for (int k = 0; k < t.Times.Length; k++)
                {
                    Note("keytime", Math.Abs(t.Times[k] - u.Times[k]));
                    Note("keytranslation", Vector3.Distance(t.Translations[k], u.Translations[k]));
                    Note("keyrotation", 1 - Math.Abs(Quaternion.Dot(t.Rotations[k], u.Rotations[k])));
                    Note("keyscale", Vector3.Distance(t.Scales[k], u.Scales[k]));
                }
            }
    }
    if (notes.Count > 0) Console.WriteLine("      numbers that differ: " + string.Join(", ", notes.Select(n => $"{n.Key} {n.Value:0.0e0}")));
}

void Max(string what, Vector3[] a, Vector3[] b, List<string> issues)
{
    float max = 0;
    for (int i = 0; i < a.Length; i++) max = Math.Max(max, Vector3.Distance(a[i], b[i]));
    if (max > tolerance) issues.Add($"{what} {max:0.#####}");
}

static Matrix[] World(SkinningData data, AnimationClip clip, float time)
{
    var local = (Matrix[])data.BindPose.Clone();
    if (clip != null)
        foreach (var track in clip.Tracks)
        {
            track.Sample(time, out var t, out var r, out var s);
            local[track.BoneIndex] = Matrix.CreateScale(s) * Matrix.CreateFromQuaternion(r) * Matrix.CreateTranslation(t);
        }
    var world = new Matrix[local.Length];
    for (int i = 0; i < local.Length; i++)
        world[i] = local[i] * (data.ParentIndices[i] < 0 ? data.RootTransform : world[data.ParentIndices[i]]);
    return world;
}

static Vector3[] Skin(Vertex[] vertices, SkinningData data, Matrix[] world)
{
    var skin = world.Select((w, i) => data.InverseBindPose[i] * w).ToArray();
    return vertices.Select(v =>
    {
        if (v.Indices == null) return v.Position;
        Vector3 p = Vector3.Zero;
        for (int i = 0; i < 4; i++)
            if (v.Weights[i] > 0) p += Vector3.Transform(v.Position, skin[v.Indices[i]]) * v.Weights[i];
        return p;
    }).ToArray();
}

static Vertex[] Vertices(Model model)
{
    var bones = new Matrix[model.Bones.Count];
    model.CopyAbsoluteBoneTransformsTo(bones);
    var result = new List<Vertex>();
    foreach (var mesh in model.Meshes)
        foreach (var part in mesh.MeshParts)
        {
            var declaration = part.VertexBuffer.VertexDeclaration;
            int stride = declaration.VertexStride;
            var bytes = new byte[part.NumVertices * stride];
            part.VertexBuffer.GetData(part.VertexOffset * stride, bytes, 0, bytes.Length, 1);
            VertexElement? Find(VertexElementUsage usage) =>
                declaration.GetVertexElements().Where(e => e.VertexElementUsage == usage && e.UsageIndex == 0).Select(e => (VertexElement?)e).FirstOrDefault();
            var position = Find(VertexElementUsage.Position)!.Value;
            var indices = Find(VertexElementUsage.BlendIndices);
            var weights = Find(VertexElementUsage.BlendWeight);
            for (int i = 0; i < part.NumVertices; i++)
            {
                int at = i * stride;
                var v = new Vertex { Position = MemoryMarshal.Read<Vector3>(bytes.AsSpan(at + position.Offset)), Bone = bones[mesh.ParentBone.Index] };
                if (indices != null && weights != null)
                {
                    v.Indices = bytes.AsSpan(at + indices.Value.Offset, 4).ToArray();
                    var w = MemoryMarshal.Read<Vector4>(bytes.AsSpan(at + weights.Value.Offset));
                    v.Weights = new[] { w.X, w.Y, w.Z, w.W };
                }
                result.Add(v);
            }
        }
    return result.ToArray();
}

[DllImport("user32.dll", CharSet = CharSet.Unicode)]
static extern IntPtr CreateWindowEx(int exStyle, string className, string windowName, int style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

struct Vertex { public Vector3 Position; public Matrix Bone; public byte[] Indices; public float[] Weights; }

sealed class Device(GraphicsDevice graphics) : IGraphicsDeviceService
{
    public GraphicsDevice GraphicsDevice => graphics;
    public event EventHandler<EventArgs> DeviceCreated { add { } remove { } }
    public event EventHandler<EventArgs> DeviceDisposing { add { } remove { } }
    public event EventHandler<EventArgs> DeviceReset { add { } remove { } }
    public event EventHandler<EventArgs> DeviceResetting { add { } remove { } }
}

// MonoGame's ContentManager refuses absolute root folders.
sealed class FolderContent(IServiceProvider services, string folder) : ContentManager(services)
{
    protected override Stream OpenStream(string assetName) => File.OpenRead(Path.Combine(folder, assetName + ".xnb"));
}
