using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Works out which bones move each vertex. From positions only, so vertices split by hard edges and parts that
    /// touch stay together, and nothing is stored per vertex.
    /// </summary>
    public static class RigWeights
    {
        private const double MinShare = 0.02;

        /// <summary>Fills <see cref="GenMesh.BoneIndices"/> and <see cref="GenMesh.BoneWeights"/>.</summary>
        public static void Bind(IReadOnlyList<GenMesh> meshes, IReadOnlyList<RigBone> bones, float falloff)
        {
            int count = bones.Count;
            if (count == 0) return;
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            var neighbours = new List<int>[count];
            for (int i = 0; i < count; i++)
            {
                index[bones[i].Name] = i;
                neighbours[i] = new List<int> { i };
            }
            for (int i = 0; i < count; i++)
                if (bones[i].Parent >= 0)
                {
                    neighbours[i].Add(bones[i].Parent);
                    neighbours[bones[i].Parent].Add(i);
                }
            int[][] near = neighbours.Select(n => n.OrderBy(b => b).ToArray()).ToArray();
            int[] all = Enumerable.Range(0, count).ToArray();

            foreach (GenMesh mesh in meshes)
            {
                int[] listed = null;
                if (mesh.Bones != null)
                {
                    listed = mesh.Bones.Where(index.ContainsKey).Select(n => index[n]).Distinct().OrderBy(b => b).ToArray();
                    if (listed.Length == 0) listed = null;
                }
                int vertices = mesh.Positions.Length;
                var indices = new byte[vertices * 4];
                var weights = new Vector4[vertices];
                Parallel.For(0, (vertices + 511) / 512, chunk =>
                {
                    Span<double> distance = stackalloc double[RigSpec.MaxBones];
                    Span<int> best = stackalloc int[4];
                    Span<double> share = stackalloc double[4];
                    int end = Math.Min(vertices, (chunk + 1) * 512);
                    for (int v = chunk * 512; v < end; v++)
                    {
                        Vector3 p = mesh.Positions[v];
                        int[] candidates = listed;
                        if (listed == null)
                        {
                            int closest = 0;
                            double nearest = double.MaxValue;
                            for (int b = 0; b < count; b++)
                            {
                                double d = Distance(p, bones[b].Head, bones[b].Tail);
                                distance[b] = d;
                                if (d < nearest) (nearest, closest) = (d, b);
                            }
                            candidates = near[closest];
                        }
                        else
                            foreach (int b in listed) distance[b] = Distance(p, bones[b].Head, bones[b].Tail);

                        // Relative to the closest candidate, so a high falloff cannot overflow.
                        double smallest = double.MaxValue;
                        foreach (int b in candidates) smallest = Math.Min(smallest, distance[b] + 0.001);
                        int kept = 0;
                        foreach (int b in candidates)
                        {
                            double w = Math.Pow(smallest / (distance[b] + 0.001), falloff);
                            int at = kept;
                            while (at > 0 && share[at - 1] < w) at--;
                            if (at >= 4) continue;
                            for (int k = Math.Min(kept, 3); k > at; k--) (share[k], best[k]) = (share[k - 1], best[k - 1]);
                            (share[at], best[at]) = (w, b);
                            if (kept < 4) kept++;
                        }

                        double sum = 0;
                        for (int k = 0; k < kept; k++)
                        {
                            if (share[k] < share[0] * MinShare) kept = k;
                            else sum += share[k];
                        }
                        var result = Vector4.Zero;
                        for (int k = 0; k < kept; k++)
                        {
                            indices[v * 4 + k] = (byte)best[k];
                            float w = (float)(share[k] / sum);
                            if (k == 0) result.X = w;
                            else if (k == 1) result.Y = w;
                            else if (k == 2) result.Z = w;
                            else result.W = w;
                        }
                        weights[v] = result;
                    }
                });
                mesh.BoneIndices = indices;
                mesh.BoneWeights = weights;
            }
        }

        /// <summary>
        /// Gives the vertices of an imported part the weights its file had, over the ones <see cref="Bind"/> made.
        /// A vertex the file gives nothing keeps the automatic ones.
        /// </summary>
        public static void FromFile(IReadOnlyList<GenMesh> meshes, IReadOnlyList<RigBone> bones)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < bones.Count; i++) index[bones[i].Name] = i;

            Span<int> best = stackalloc int[4];
            Span<float> share = stackalloc float[4];
            foreach (GenMesh mesh in meshes)
            {
                MeshData data = mesh.Imported;
                if (mesh.Skin == null || data?.Weights == null || mesh.BoneIndices == null) continue;
                int[] slots = mesh.Skin.Select(n => index.TryGetValue(n, out int i) ? i : -1).ToArray();
                for (int v = 0; v < mesh.Positions.Length; v++)
                {
                    int point = mesh.PointOf[v];
                    // Cutting loops adds points the file knows nothing about.
                    if (point >= data.Points.Length) continue;
                    int kept = 0;
                    Vector4 w = data.Weights[point];
                    for (int k = 0; k < 4; k++)
                    {
                        float weight = k == 0 ? w.X : k == 1 ? w.Y : k == 2 ? w.Z : w.W;
                        int slot = data.Slots[point * 4 + k];
                        if (weight <= 0 || slot >= slots.Length || slots[slot] < 0) continue;
                        // Two slots may name one bone after a bone was removed.
                        int at = 0;
                        while (at < kept && best[at] != slots[slot]) at++;
                        if (at == kept)
                        {
                            best[kept] = slots[slot];
                            share[kept++] = 0;
                        }
                        share[at] += weight;
                    }
                    float sum = 0;
                    for (int k = 0; k < kept; k++) sum += share[k];
                    if (sum <= 0) continue;

                    // Largest first, as Bind orders them.
                    for (int a = 1; a < kept; a++)
                    for (int b = a; b > 0 && share[b] > share[b - 1]; b--)
                    {
                        (share[b], share[b - 1]) = (share[b - 1], share[b]);
                        (best[b], best[b - 1]) = (best[b - 1], best[b]);
                    }
                    var result = Vector4.Zero;
                    for (int k = 0; k < 4; k++)
                    {
                        mesh.BoneIndices[v * 4 + k] = k < kept ? (byte)best[k] : (byte)0;
                        float value = k < kept ? share[k] / sum : 0;
                        if (k == 0) result.X = value;
                        else if (k == 1) result.Y = value;
                        else if (k == 2) result.Z = value;
                        else result.W = value;
                    }
                    mesh.BoneWeights[v] = result;
                }
            }
        }

        /// <summary>From a point to the segment a-b.</summary>
        public static float Distance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector3 along = b - a;
            float length = along.LengthSquared();
            float t = length < 1e-12f ? 0 : Math.Clamp(Vector3.Dot(p - a, along) / length, 0, 1);
            return Vector3.Distance(p, a + along * t);
        }

        /// <summary>The weight of one bone on one vertex.</summary>
        public static float WeightOf(GenMesh mesh, int vertex, int bone)
        {
            Vector4 w = mesh.BoneWeights[vertex];
            float sum = 0;
            if (mesh.BoneIndices[vertex * 4] == bone) sum += w.X;
            if (mesh.BoneIndices[vertex * 4 + 1] == bone) sum += w.Y;
            if (mesh.BoneIndices[vertex * 4 + 2] == bone) sum += w.Z;
            if (mesh.BoneIndices[vertex * 4 + 3] == bone) sum += w.W;
            return sum;
        }

        /// <summary>The bone with the largest weight on a vertex (slots are ordered by weight).</summary>
        public static int Dominant(GenMesh mesh, int vertex) => mesh.BoneIndices[vertex * 4];
    }
}
