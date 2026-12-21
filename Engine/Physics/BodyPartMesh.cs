using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine.Editor;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Physics
{
    /// <summary>
    /// The bind-pose triangles of a skinned model: positions in the gameobject's scaled model space, the bone each
    /// vertex follows most, and the model part (material) of each triangle. Plain arrays, so cutting it up
    /// (<see cref="BodyPartMesh"/>) needs no graphics and can run on a worker thread.
    /// </summary>
    public sealed class BodyPartSource
    {
        public Vector3[] Positions = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector3[] Tangents = Array.Empty<Vector3>();
        public Vector2[] TextureCoordinates = Array.Empty<Vector2>();
        /// <summary>Most heavily weighted bone of each vertex; -1 when unweighted.</summary>
        public int[] Bones = Array.Empty<int>();
        /// <summary>Three vertex indices per triangle.</summary>
        public int[] Indices = Array.Empty<int>();
        /// <summary>The model part (material index) of each triangle.</summary>
        public int[] Groups = Array.Empty<int>();

        public int TriangleCount => Groups.Length;
    }

    /// <summary>
    /// Cuts a skinned character into one closed mesh per ragdoll part (<see cref="RagdollRig"/>), so a limb can burst
    /// into pieces wherever it was hit. Each triangle goes to the part most of its corners follow (ties to the part
    /// nearest the root); the open rings the cut leaves are closed with a fan to their centre (the
    /// <see cref="MeshFracture.InteriorGroup"/>). Pure CPU apart from <see cref="Read"/>.
    /// </summary>
    public static class BodyPartMesh
    {
        // Positions closer than this (m) are the same corner when the open edges are found (UV seams split vertices).
        private const float WeldDistance = 1e-4f;

        /// <summary>
        /// Reads the bind pose of every skinned part of <paramref name="model"/> (positions multiplied by
        /// <paramref name="scale"/>). Game thread (reads vertex buffers). Null when nothing is skinned.
        /// </summary>
        public static BodyPartSource Read(Model model, Vector3 scale)
        {
            if (model == null) return null;
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var tangents = new List<Vector3>();
            var uvs = new List<Vector2>();
            var bones = new List<int>();
            var indices = new List<int>();
            var groups = new List<int>();
            bool mirrored = scale.X * scale.Y * scale.Z < 0;
            var inverseScale = new Vector3(SafeInverse(scale.X), SafeInverse(scale.Y), SafeInverse(scale.Z));
            try
            {
                int group = 0;
                foreach (ModelMesh modelMesh in model.Meshes)
                    foreach (ModelMeshPart part in modelMesh.MeshParts)
                    {
                        int partGroup = group++;
                        VertexBuffer buffer = part.VertexBuffer;
                        IndexBuffer indexBuffer = part.IndexBuffer;
                        if (buffer == null || indexBuffer == null || part.PrimitiveCount <= 0) continue;
                        int position = -1, normal = -1, tangent = -1, texture = -1, blendIndices = -1, blendWeights = -1;
                        foreach (VertexElement element in buffer.VertexDeclaration.GetVertexElements())
                        {
                            if (element.UsageIndex != 0) continue;
                            bool vector3 = element.VertexElementFormat == VertexElementFormat.Vector3;
                            switch (element.VertexElementUsage)
                            {
                                case VertexElementUsage.Position when vector3: position = element.Offset; break;
                                case VertexElementUsage.Normal when vector3: normal = element.Offset; break;
                                case VertexElementUsage.Tangent when vector3: tangent = element.Offset; break;
                                case VertexElementUsage.TextureCoordinate when element.VertexElementFormat == VertexElementFormat.Vector2: texture = element.Offset; break;
                                case VertexElementUsage.BlendIndices when element.VertexElementFormat == VertexElementFormat.Byte4: blendIndices = element.Offset; break;
                                case VertexElementUsage.BlendWeight when element.VertexElementFormat == VertexElementFormat.Vector4: blendWeights = element.Offset; break;
                            }
                        }
                        if (position < 0) continue;
                        int stride = buffer.VertexDeclaration.VertexStride;
                        int first = part.VertexOffset, count = part.NumVertices;
                        if (count <= 0 || first + count > buffer.VertexCount) continue;
                        var data = new byte[count * stride];
                        buffer.GetData(first * stride, data, 0, data.Length, 1);

                        int indexCount = part.PrimitiveCount * 3;
                        var triangles = new int[indexCount];
                        if (indexBuffer.IndexElementSize == IndexElementSize.SixteenBits)
                        {
                            var shorts = new ushort[indexCount];
                            indexBuffer.GetData(part.StartIndex * 2, shorts, 0, indexCount);
                            for (int i = 0; i < indexCount; i++) triangles[i] = shorts[i];
                        }
                        else indexBuffer.GetData(part.StartIndex * 4, triangles, 0, indexCount);

                        int baseVertex = positions.Count;
                        for (int i = 0; i < count; i++)
                        {
                            int o = i * stride;
                            positions.Add(Unsafe.ReadUnaligned<Vector3>(ref data[o + position]) * scale);
                            Vector3 n = normal >= 0 ? Unsafe.ReadUnaligned<Vector3>(ref data[o + normal]) * inverseScale : Vector3.Zero;
                            Vector3 t = tangent >= 0 ? Unsafe.ReadUnaligned<Vector3>(ref data[o + tangent]) * scale : Vector3.Zero;
                            normals.Add(n.LengthSquared() > 1e-12f ? Vector3.Normalize(n) : Vector3.Zero);
                            tangents.Add(t.LengthSquared() > 1e-12f ? Vector3.Normalize(t) : Vector3.Zero);
                            uvs.Add(texture >= 0 ? Unsafe.ReadUnaligned<Vector2>(ref data[o + texture]) : Vector2.Zero);

                            int bone = -1;
                            if (blendIndices >= 0 && blendWeights >= 0)
                            {
                                Vector4 w = Unsafe.ReadUnaligned<Vector4>(ref data[o + blendWeights]);
                                int slot = 0;
                                float best = w.X;
                                if (w.Y > best) { best = w.Y; slot = 1; }
                                if (w.Z > best) { best = w.Z; slot = 2; }
                                if (w.W > best) { best = w.W; slot = 3; }
                                if (best > 0) bone = data[o + blendIndices + slot];
                            }
                            bones.Add(bone);
                        }
                        for (int i = 0; i + 2 < indexCount; i += 3)
                        {
                            int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                            if ((uint)a >= (uint)count || (uint)b >= (uint)count || (uint)c >= (uint)count) continue;
                            if (mirrored) (b, c) = (c, b);
                            indices.Add(baseVertex + a);
                            indices.Add(baseVertex + b);
                            indices.Add(baseVertex + c);
                            groups.Add(partGroup);
                        }
                    }
            }
            catch (Exception ex)
            {
                EditorBridge.Log($"Dismemberment: couldn't read the model: {ex.Message}");
                return null;
            }
            if (groups.Count == 0) return null;
            return new BodyPartSource
            {
                Positions = positions.ToArray(),
                Normals = normals.ToArray(),
                Tangents = tangents.ToArray(),
                TextureCoordinates = uvs.ToArray(),
                Bones = bones.ToArray(),
                Indices = indices.ToArray(),
                Groups = groups.ToArray(),
            };
        }

        /// <summary>
        /// One closed mesh per part of <paramref name="rig"/> (an empty mesh for a part that owns no triangle). The
        /// part of every triangle is the majority of its corners' parts, ties to the part with the fewest ancestors.
        /// </summary>
        public static FractureMesh[] Split(BodyPartSource source, RagdollRig rig, out int capped)
        {
            int parts = rig.Parts.Length;
            var meshes = new FractureMesh[parts];
            var maps = new Dictionary<int, int>[parts];
            for (int p = 0; p < parts; p++)
            {
                meshes[p] = new FractureMesh();
                maps[p] = new Dictionary<int, int>();
            }
            var depth = new int[parts];
            for (int p = 0; p < parts; p++)
                for (int walk = rig.Parts[p].Parent; walk >= 0; walk = rig.Parts[walk].Parent) depth[p]++;

            var votes = new int[3];
            var corner = new int[3];
            for (int t = 0; t < source.TriangleCount; t++)
            {
                for (int k = 0; k < 3; k++)
                {
                    int bone = source.Bones[source.Indices[t * 3 + k]];
                    int part = bone >= 0 && bone < rig.PartOfBone.Length ? rig.PartOfBone[bone] : -1;
                    corner[k] = part < 0 ? 0 : part;
                }
                int chosen = corner[0];
                int bestVotes = 0;
                for (int k = 0; k < 3; k++)
                {
                    votes[k] = 0;
                    for (int j = 0; j < 3; j++)
                        if (corner[j] == corner[k]) votes[k]++;
                    if (votes[k] > bestVotes || (votes[k] == bestVotes && depth[corner[k]] < depth[chosen]))
                    {
                        bestVotes = votes[k];
                        chosen = corner[k];
                    }
                }

                FractureMesh mesh = meshes[chosen];
                var map = maps[chosen];
                var local = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    int v = source.Indices[t * 3 + k];
                    if (!map.TryGetValue(v, out int index))
                    {
                        index = mesh.Vertices.Count;
                        mesh.Vertices.Add(new FractureVertex
                        {
                            Position = source.Positions[v],
                            Normal = source.Normals[v],
                            Tangent = source.Tangents[v],
                            TextureCoordinate = source.TextureCoordinates[v],
                        });
                        map[v] = index;
                    }
                    local[k] = index;
                }
                mesh.AddTriangle(local[0], local[1], local[2], source.Groups[t]);
            }

            capped = 0;
            foreach (FractureMesh mesh in meshes)
                if (mesh.TriangleCount > 0) capped += Close(mesh);
            return meshes;
        }

        /// <summary>
        /// Closes the open rings of <paramref name="mesh"/>: edges that no other triangle shares (after welding corners
        /// that sit at the same position) are traced into loops and each loop gets a fan of
        /// <see cref="MeshFracture.InteriorGroup"/> triangles to its centre, facing out. Returns the number of loops
        /// closed. A pinched or overlapping shell may leave some loops open.
        /// </summary>
        public static int Close(FractureMesh mesh)
        {
            int vertexCount = mesh.Vertices.Count;
            var weld = new Dictionary<(long, long, long), int>();
            var welded = new int[vertexCount];
            var representative = new List<int>();
            for (int i = 0; i < vertexCount; i++)
            {
                Vector3 p = mesh.Vertices[i].Position;
                var key = ((long)MathF.Round(p.X / WeldDistance), (long)MathF.Round(p.Y / WeldDistance), (long)MathF.Round(p.Z / WeldDistance));
                if (!weld.TryGetValue(key, out int id))
                {
                    id = representative.Count;
                    weld[key] = id;
                    representative.Add(i);
                }
                welded[i] = id;
            }

            // Directed edge counts: a closed shell has every edge once each way.
            var edges = new Dictionary<(int, int), int>();
            for (int t = 0; t < mesh.TriangleCount; t++)
            {
                int a = welded[mesh.Indices[t * 3]], b = welded[mesh.Indices[t * 3 + 1]], c = welded[mesh.Indices[t * 3 + 2]];
                if (a == b || b == c || c == a) continue;
                Count(edges, a, b);
                Count(edges, b, c);
                Count(edges, c, a);
            }
            var next = new Dictionary<int, List<int>>();
            foreach (var ((u, v), count) in edges)
            {
                edges.TryGetValue((v, u), out int back);
                for (int k = 0; k < count - back; k++)
                {
                    if (!next.TryGetValue(u, out List<int> list)) next[u] = list = new List<int>();
                    list.Add(v);
                }
            }
            if (next.Count == 0) return 0;

            int closed = 0;
            var starts = new List<int>(next.Keys);
            foreach (int start in starts)
            {
                while (next.TryGetValue(start, out List<int> outgoing) && outgoing.Count > 0)
                {
                    var loop = new List<int> { start };
                    int current = start;
                    bool ok = false;
                    for (int guard = 0; guard < 100000; guard++)
                    {
                        if (!next.TryGetValue(current, out List<int> list) || list.Count == 0) break;
                        int to = list[0];
                        list.RemoveAt(0);
                        if (to == start) { ok = true; break; }
                        loop.Add(to);
                        current = to;
                    }
                    if (ok && loop.Count >= 3 && Cap(mesh, loop, representative)) closed++;
                }
            }
            return closed;
        }

        private static void Count(Dictionary<(int, int), int> edges, int a, int b)
        {
            edges.TryGetValue((a, b), out int count);
            edges[(a, b)] = count + 1;
        }

        // The loop runs u0 -> u1 -> ... -> u0 along the open edges; the cap triangles run the other way round.
        private static bool Cap(FractureMesh mesh, List<int> loop, List<int> representative)
        {
            var points = new Vector3[loop.Count];
            Vector3 centre = Vector3.Zero;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = mesh.Vertices[representative[loop[i]]].Position;
                centre += points[i];
            }
            centre /= points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 u = points[i], w = points[(i + 1) % points.Length];
                Vector3 normal = Vector3.Cross(w - centre, u - centre);
                if (normal.LengthSquared() < 1e-16f) continue;
                normal.Normalize();
                Vector3 tangent = Vector3.Normalize(w - u);
                int first = mesh.Vertices.Count;
                foreach (Vector3 p in new[] { centre, w, u })
                    mesh.Vertices.Add(new FractureVertex
                    {
                        Position = p,
                        Normal = normal,
                        Tangent = tangent,
                        TextureCoordinate = new Vector2(Vector3.Dot(p, tangent), Vector3.Dot(p, Vector3.Cross(normal, tangent))) * 4f,
                    });
                mesh.AddTriangle(first, first + 1, first + 2, MeshFracture.InteriorGroup);
            }
            return true;
        }

        /// <summary>
        /// Fractures every part into about <paramref name="piecesPerPart"/> pieces (a part that gives none stays one
        /// whole piece). Index = part. Worker-thread safe.
        /// </summary>
        public static List<FracturePiece>[] Fracture(FractureMesh[] parts, int piecesPerPart, int seed)
        {
            var result = new List<FracturePiece>[parts.Length];
            for (int p = 0; p < parts.Length; p++)
            {
                FractureMesh mesh = parts[p];
                result[p] = new List<FracturePiece>();
                if (mesh.TriangleCount == 0) continue;
                try
                {
                    Vector3 min = new(float.MaxValue), max = new(float.MinValue);
                    foreach (FractureVertex v in mesh.Vertices)
                    {
                        min = Vector3.Min(min, v.Position);
                        max = Vector3.Max(max, v.Position);
                    }
                    Vector3 size = max - min;
                    float depth = Math.Max(Math.Min(size.X, Math.Min(size.Y, size.Z)) * 0.25f, 0.002f);
                    var random = new Random(seed + p * 7919);
                    List<Vector3> sites = MeshFracture.SurfaceSites(mesh, piecesPerPart, random, depth);
                    result[p] = MeshFracture.Fracture(mesh, sites, 4f);
                }
                catch (Exception ex)
                {
                    EditorBridge.Log($"Dismemberment: fracturing part {p} failed: {ex.Message}");
                }
                if (result[p].Count == 0)
                    result[p].Add(new FracturePiece { Mesh = mesh, Center = MeshFracture.Centroid(mesh), Volume = Math.Max(Math.Abs(MeshFracture.SignedVolume(mesh)), 1e-6f) });
            }
            return result;
        }

        private static float SafeInverse(float v) => Math.Abs(v) > 1e-8f ? 1f / v : 0f;
    }
}
