using System;
using System.Collections.Generic;
using System.Diagnostics;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    public enum FailureKind { Crush, Hang, Span, Balance }

    /// <summary>One place where a structure is overloaded and about to give way.</summary>
    public sealed class LoadFailure
    {
        public FailureKind Kind;
        /// <summary>Load divided by strength (above 1 = fails); for a span, how far past the limit.</summary>
        public float Ratio;
        /// <summary>Stable identity of the failure between analyses (the first cell of its footprint).</summary>
        public int Key;
        /// <summary>Cells that go: turned to debris, or (<see cref="ToPiece"/>) cut loose as a falling piece.</summary>
        public int[] Cells;
        public bool ToPiece;
        /// <summary>Where it gives way, in the grid's local space (metres).</summary>
        public Vector3 Point;
        /// <summary>Mass carried at the failure, in kg.</summary>
        public float Mass;
    }

    /// <summary>What <see cref="StructureAnalysis.Analyze"/> found.</summary>
    public sealed class AnalysisResult
    {
        /// <summary>Groups of cells no longer connected to an anchor (cell indices).</summary>
        public List<int[]> Loose = new List<int[]>();
        public List<LoadFailure> Failures = new List<LoadFailure>();
        /// <summary>The worst load divided by strength anywhere (below 1 stands).</summary>
        public float Integrity;
        /// <summary>Per cell, load/strength x 200 (255 = failing); only filled when asked for.</summary>
        public byte[] Stress;
        public int Sections;
        /// <summary>Weight reaching the anchors, in kg (the whole structure, when nothing is lost on the way).</summary>
        public float AnchoredMass;
        public int ReachedCells;
        public double Milliseconds;
        /// <summary>The grid version the copy was taken at.</summary>
        public int Version;
    }

    /// <summary>
    /// Works out what holds a structure up, on a copy of its cells (safe on a worker thread). First connectivity: a
    /// flood fill from the anchored cells finds what has come loose. Then a load check by horizontal slice: every
    /// connected patch of one layer is a section; sections in neighbouring layers touch where their cells overlap;
    /// each section hands its weight (plus what it carries) to the touching sections nearer the ground in proportion
    /// to the contact area. A contact fails when load over area passes the weakest material's crush (held from below)
    /// or hang (held from above) strength. A section's unsupported cells fail when they lie further from support than
    /// their material's longest span, and a section fails when the centre of mass of what it carries lies outside the
    /// hull of what it stands on. Load is shared by area, not by leverage: the balance rule covers the obvious cases.
    /// Everything inside works on a copy padded by one empty cell on every side, so neighbours need no bounds checks
    /// and no division; indices handed out are converted back to the grid's own.
    /// </summary>
    public static class StructureAnalysis
    {
        public const float Gravity = 9.81f;

        /// <summary>Set by checks to collect how long each phase took (per thread unsafe; debugging only).</summary>
        internal static List<string> Phases;

        private sealed class Contact
        {
            public int A, B;            // lower patch, upper patch
            public int Layer;           // padded layer of the lower patch
            public int Count;
            public float Crush = float.MaxValue, Hang = float.MaxValue;
            public int MinX = int.MaxValue, MaxX = int.MinValue, MinY = int.MaxValue, MaxY = int.MinValue;
            public int MinS = int.MaxValue, MaxS = int.MinValue, MinD = int.MaxValue, MaxD = int.MinValue;
            public long SumX, SumY;
            public float Load;          // transferred from the farther patch to the nearer one
        }

        public static AnalysisResult Analyze(byte[] cells, int sx, int sy, int sz, float voxelSize, bool anchorBottom,
            bool collapse, float strengthScale, bool wantStress, int version = 0)
        {
            var timer = Stopwatch.StartNew();
            var result = new AnalysisResult { Version = version };
            var lap = Stopwatch.StartNew();
            void Lap(string name) { if (Phases != null) Phases.Add($"{name} {lap.Elapsed.TotalMilliseconds:0.0}"); lap.Restart(); }
            int psx = sx + 2, psy = sy + 2, psz = sz + 2, pl = psx * psy, total = pl * psz;
            var pc = new byte[total];
            int solid = 0;
            for (int z = 0; z < sz; z++)
            for (int y = 0; y < sy; y++)
            {
                int src = (z * sy + y) * sx, dst = ((z + 1) * psy + y + 1) * psx + 1;
                Array.Copy(cells, src, pc, dst, sx);
                for (int x = 0; x < sx; x++)
                    if (cells[src + x] != 0) solid++;
            }

            Lap("pad");
            // ---- Connectivity -------------------------------------------------------------------------------
            var reached = new bool[total];
            var queue = new int[Math.Max(solid, 1)];
            int head = 0, tail = 0;
            if (anchorBottom)
                for (int y = 1; y <= sy; y++)
                for (int x = 1; x <= sx; x++)
                {
                    int i = pl + y * psx + x;
                    if (pc[i] == 0) continue;
                    reached[i] = true;
                    queue[tail++] = i;
                }
            Flood(pc, reached, queue, ref head, ref tail, psx, pl);
            result.ReachedCells = tail;

            var seen = new bool[total];
            for (int z = 1; z <= sz; z++)
            for (int y = 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = z * pl + y * psx + x;
                if (pc[i] == 0 || reached[i] || seen[i]) continue;
                head = tail = 0;
                seen[i] = true;
                queue[tail++] = i;
                Flood(pc, seen, queue, ref head, ref tail, psx, pl);
                var group = new int[tail];
                for (int k = 0; k < tail; k++) group[k] = ToOuter(queue[k], psx, pl, sx, sy);
                result.Loose.Add(group);
            }

            Lap("connectivity");
            if (wantStress) result.Stress = new byte[cells.Length];
            if (collapse && anchorBottom && result.ReachedCells > 0)
                LoadCheck(pc, reached, sx, sy, sz, psx, pl, voxelSize, strengthScale, result);
            Lap("load");
            result.Milliseconds = timer.Elapsed.TotalMilliseconds;
            return result;
        }

        private static int ToOuter(int padded, int psx, int pl, int sx, int sy)
        {
            int z = padded / pl, rem = padded - z * pl, y = rem / psx, x = rem - y * psx;
            return (z - 1) * sx * sy + (y - 1) * sx + (x - 1);
        }

        // 6-neighbour flood fill over solid cells of the padded grid; marks `mark`, uses the queue [head, tail).
        private static void Flood(byte[] pc, bool[] mark, int[] queue, ref int head, ref int tail, int psx, int pl)
        {
            int h = head, t = tail;
            while (h < t)
            {
                int i = queue[h++];
                int j = i - 1; if (pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
                j = i + 1; if (pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
                j = i - psx; if (pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
                j = i + psx; if (pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
                j = i - pl; if (j >= 0 && pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
                j = i + pl; if (j < pc.Length && pc[j] != 0 && !mark[j]) { mark[j] = true; queue[t++] = j; }
            }
            head = h;
            tail = t;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  LOAD CHECK
        ////////////////////////////////////////////////////////////////////////////////

        private static void LoadCheck(byte[] pc, bool[] reached, int sx, int sy, int sz, int psx, int pl, float vs,
            float strengthScale, AnalysisResult result)
        {
            var lap = Stopwatch.StartNew();
            void Lap(string name) { if (Phases != null) Phases.Add($"  {name} {lap.Elapsed.TotalMilliseconds:0.0}"); lap.Restart(); }
            int total = pc.Length;
            float cellArea = vs * vs;
            var voxelMass = new float[256];
            var crushOf = new float[256];
            var hangOf = new float[256];
            for (int b = 0; b < 256; b++)
            {
                StructureMaterial m = StructureMaterials.Of((byte)b);
                voxelMass[b] = m.VoxelMass(vs);
                crushOf[b] = m.CrushStrength;
                hangOf[b] = m.HangStrength;
            }

            // ---- Sections: connected patches of each layer (union-find over runs, then compact ids) ----------
            var label = new int[total];
            var parent = new int[result.ReachedCells + 2];
            int labels = 1;
            var patch = new int[total]; // patch id + 1; 0 = none
            var pLayer = new List<int>();
            var pMass = new List<float>();
            var pMx = new List<double>();
            var pMy = new List<double>();
            var rootToPatch = new int[result.ReachedCells + 2];
            Array.Fill(rootToPatch, -1);

            for (int z = 1; z <= sz; z++)
            {
                for (int y = 1; y <= sy; y++)
                for (int x = 1; x <= sx; x++)
                {
                    int i = z * pl + y * psx + x;
                    if (!reached[i]) continue;
                    int left = reached[i - 1] ? label[i - 1] : 0, up = reached[i - psx] ? label[i - psx] : 0;
                    if (left == 0 && up == 0)
                    {
                        label[i] = labels;
                        parent[labels] = labels;
                        labels++;
                    }
                    else if (left != 0 && up != 0)
                    {
                        int a = Find(parent, left), b = Find(parent, up);
                        if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b);
                        label[i] = Math.Min(a, b);
                    }
                    else label[i] = left != 0 ? left : up;
                }
                for (int y = 1; y <= sy; y++)
                for (int x = 1; x <= sx; x++)
                {
                    int i = z * pl + y * psx + x;
                    if (!reached[i]) continue;
                    int root = Find(parent, label[i]);
                    int pid = rootToPatch[root];
                    if (pid < 0)
                    {
                        pid = pLayer.Count;
                        rootToPatch[root] = pid;
                        pLayer.Add(z);
                        pMass.Add(0);
                        pMx.Add(0);
                        pMy.Add(0);
                    }
                    patch[i] = pid + 1;
                    float m = voxelMass[pc[i]];
                    pMass[pid] += m;
                    pMx[pid] += (double)m * (x - 0.5) * vs;
                    pMy[pid] += (double)m * (y - 0.5) * vs;
                }
            }
            int patches = pLayer.Count;
            result.Sections = patches;
            Lap("sections");

            // ---- Contacts between patches of neighbouring layers ---------------------------------------------
            var contacts = new List<Contact>();
            var byKey = new Dictionary<long, int>();
            for (int z = 1; z < sz; z++)
            for (int y = 1; y <= sy; y++)
            {
                long lastKey = -1;
                Contact last = null;
                for (int x = 1; x <= sx; x++)
                {
                    int i = z * pl + y * psx + x;
                    int pa = patch[i];
                    if (pa == 0) continue;
                    int pb = patch[i + pl];
                    if (pb == 0) continue;
                    long key = ((long)pa << 32) | (uint)pb;
                    if (key != lastKey)
                    {
                        if (!byKey.TryGetValue(key, out int index))
                        {
                            index = contacts.Count;
                            contacts.Add(new Contact { A = pa - 1, B = pb - 1, Layer = z });
                            byKey[key] = index;
                        }
                        last = contacts[index];
                        lastKey = key;
                    }
                    last.Count++;
                    float crush = Math.Min(crushOf[pc[i]], crushOf[pc[i + pl]]);
                    float hang = Math.Min(hangOf[pc[i]], hangOf[pc[i + pl]]);
                    if (crush < last.Crush) last.Crush = crush;
                    if (hang < last.Hang) last.Hang = hang;
                    int s = x + y, d = x - y;
                    if (x < last.MinX) last.MinX = x;
                    if (x > last.MaxX) last.MaxX = x;
                    if (y < last.MinY) last.MinY = y;
                    if (y > last.MaxY) last.MaxY = y;
                    if (s < last.MinS) { last.MinS = s; }
                    if (s > last.MaxS) { last.MaxS = s; }
                    if (d < last.MinD) { last.MinD = d; }
                    if (d > last.MaxD) { last.MaxD = d; }
                    last.SumX += x;
                    last.SumY += y;
                }
            }

            Lap("contacts");
            // ---- Distance from the anchors (hops through contacts) -------------------------------------------
            var adjacency = new List<int>[patches];
            for (int p = 0; p < patches; p++) adjacency[p] = new List<int>();
            for (int c = 0; c < contacts.Count; c++)
            {
                adjacency[contacts[c].A].Add(c);
                adjacency[contacts[c].B].Add(c);
            }
            var dist = new int[patches];
            Array.Fill(dist, -1);
            var order = new List<int>(patches);
            var pq = new Queue<int>();
            for (int p = 0; p < patches; p++)
                if (pLayer[p] == 1)
                {
                    dist[p] = 0;
                    pq.Enqueue(p);
                }
            while (pq.Count > 0)
            {
                int p = pq.Dequeue();
                order.Add(p);
                foreach (int c in adjacency[p])
                {
                    int other = contacts[c].A == p ? contacts[c].B : contacts[c].A;
                    if (dist[other] >= 0) continue;
                    dist[other] = dist[p] + 1;
                    pq.Enqueue(other);
                }
            }

            // ---- Route the load down: farthest first, split by contact area ---------------------------------
            var load = new double[patches];
            var momentX = new double[patches];
            var momentY = new double[patches];
            // Load only this section carries (what rests on it alone): the balance rule looks at that, since a load
            // shared by several supports is balanced by all of them together, where the sharing section checks it.
            var exclusive = new double[patches];
            var exclusiveX = new double[patches];
            var exclusiveY = new double[patches];
            var nearerArea = new double[patches];
            for (int p = 0; p < patches; p++)
            {
                load[p] = exclusive[p] = pMass[p] * Gravity;
                momentX[p] = exclusiveX[p] = pMx[p] * Gravity;
                momentY[p] = exclusiveY[p] = pMy[p] * Gravity;
            }
            for (int k = order.Count - 1; k >= 0; k--)
            {
                int p = order[k];
                double area = 0;
                int nearerCount = 0, onlyNearer = -1;
                foreach (int c in adjacency[p])
                {
                    int other = contacts[c].A == p ? contacts[c].B : contacts[c].A;
                    if (dist[other] != dist[p] - 1) continue;
                    area += contacts[c].Count;
                    nearerCount++;
                    onlyNearer = other;
                }
                nearerArea[p] = area;
                if (area <= 0) continue;
                if (nearerCount == 1)
                {
                    exclusive[onlyNearer] += exclusive[p];
                    exclusiveX[onlyNearer] += exclusiveX[p];
                    exclusiveY[onlyNearer] += exclusiveY[p];
                }
                foreach (int c in adjacency[p])
                {
                    Contact contact = contacts[c];
                    int other = contact.A == p ? contact.B : contact.A;
                    if (dist[other] != dist[p] - 1) continue;
                    double share = contact.Count / area;
                    contact.Load = (float)(load[p] * share);
                    load[other] += load[p] * share;
                    momentX[other] += momentX[p] * share;
                    momentY[other] += momentY[p] * share;
                }
            }
            for (int p = 0; p < patches; p++)
                if (dist[p] == 0) result.AnchoredMass += (float)(load[p] / Gravity);

            Lap("routing");
            // ---- Failures -------------------------------------------------------------------------------------
            var ratio = new float[patches];
            float integrity = 0;
            int thick = Math.Max(1, (int)MathF.Round(0.4f / vs));
            foreach (Contact contact in contacts)
            {
                if (contact.Load <= 0) continue;
                bool heldFromBelow = dist[contact.A] < dist[contact.B];
                float strength = (heldFromBelow ? contact.Crush : contact.Hang) * strengthScale;
                float stress = contact.Load / (contact.Count * cellArea);
                float r = strength > 0 ? stress / strength : float.MaxValue;
                integrity = Math.Max(integrity, r);
                ratio[contact.A] = Math.Max(ratio[contact.A], r);
                ratio[contact.B] = Math.Max(ratio[contact.B], r);
                if (r <= 1) continue;
                result.Failures.Add(new LoadFailure
                {
                    Kind = heldFromBelow ? FailureKind.Crush : FailureKind.Hang,
                    Ratio = r,
                    Key = Footprint(contact, patch, pc, pl, psx, sx, sy, thick, out int[] remove),
                    Cells = remove,
                    Point = new Vector3((contact.SumX / (float)contact.Count - 0.5f) * vs, (contact.SumY / (float)contact.Count - 0.5f) * vs, contact.Layer * vs),
                    Mass = contact.Load / Gravity,
                });
            }

            // ---- Balance: the centre of what a section carries must lie over what it stands on --------------
            for (int p = 0; p < patches; p++)
            {
                if (dist[p] <= 0 || nearerArea[p] <= 0 || exclusive[p] <= 0) continue;
                var points = new List<Vector2>();
                var nearer = new List<Contact>();
                foreach (int c in adjacency[p])
                {
                    Contact contact = contacts[c];
                    int other = contact.A == p ? contact.B : contact.A;
                    if (dist[other] != dist[p] - 1) continue;
                    nearer.Add(contact);
                    AddExtremes(points, contact, vs);
                }
                var centre = new Vector2((float)(exclusiveX[p] / exclusive[p]), (float)(exclusiveY[p] / exclusive[p]));
                if (InsideHull(points, centre, vs * 0.5f)) continue;
                var remove = new List<int>();
                int key = int.MaxValue;
                foreach (Contact contact in nearer)
                {
                    key = Math.Min(key, Footprint(contact, patch, pc, pl, psx, sx, sy, thick, out int[] part));
                    remove.AddRange(part);
                }
                ratio[p] = Math.Max(ratio[p], 1.2f);
                integrity = Math.Max(integrity, 1.2f);
                result.Failures.Add(new LoadFailure
                {
                    Kind = FailureKind.Balance,
                    Ratio = 1.2f,
                    Key = key,
                    Cells = remove.ToArray(),
                    Point = new Vector3(centre.X, centre.Y, nearer[0].Layer * vs),
                    Mass = (float)(exclusive[p] / Gravity),
                });
            }

            Lap("failures+balance");
            // ---- Span: unsupported cells too far from support break off --------------------------------------
            SpanCheck(pc, patch, patches, dist, sx, sy, sz, psx, pl, vs, result, ratio);
            integrity = Math.Max(integrity, result.Integrity);

            Lap("span");
            // ---- Debug stress ---------------------------------------------------------------------------------
            result.Integrity = integrity;
            if (result.Stress != null)
            {
                for (int z = 1; z <= sz; z++)
                for (int y = 1; y <= sy; y++)
                for (int x = 1; x <= sx; x++)
                {
                    int p = patch[z * pl + y * psx + x];
                    if (p > 0) result.Stress[(z - 1) * sx * sy + (y - 1) * sx + (x - 1)] = (byte)Math.Clamp(ratio[p - 1] * 200f, 0, 254);
                }
                foreach (LoadFailure f in result.Failures)
                    if (f.Kind == FailureKind.Span)
                        foreach (int cell in f.Cells) result.Stress[cell] = 255;
            }
        }

        private static int Find(int[] parent, int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }
            return i;
        }

        // Cells (grid indices) a failing contact turns to debris: its footprint in the lower patch, `thick` layers
        // down from the contact. Returns the key (the first footprint cell) that identifies the failure.
        private static int Footprint(Contact contact, int[] patch, byte[] pc, int pl, int psx, int sx, int sy, int thick, out int[] cells)
        {
            var list = new List<int>();
            int z = contact.Layer;
            int key = int.MaxValue;
            for (int y = 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = z * pl + y * psx + x;
                if (patch[i] != contact.A + 1 || patch[i + pl] != contact.B + 1) continue;
                if (key == int.MaxValue) key = (z - 1) * sx * sy + (y - 1) * sx + (x - 1);
                for (int dz = 0; dz < thick && z - dz >= 1; dz++)
                {
                    int cell = i - dz * pl;
                    if (pc[cell] != 0) list.Add(ToOuter(cell, psx, pl, sx, sy));
                }
            }
            cells = list.ToArray();
            return key;
        }

        // The convex hull of a contact's footprint, as the bounding octagon of its cells: the rectangle clipped by the
        // lowest and highest x + y and x - y any cell reached. Exact for the usual footprints (rectangles, rings,
        // pillars), a hair generous for odd ones.
        private static void AddExtremes(List<Vector2> points, Contact c, float vs)
        {
            var poly = new List<Vector2>
            {
                new((c.MinX - 1) * vs, (c.MinY - 1) * vs), new(c.MaxX * vs, (c.MinY - 1) * vs),
                new(c.MaxX * vs, c.MaxY * vs), new((c.MinX - 1) * vs, c.MaxY * vs),
            };
            poly = Clip(poly, 1, 1, c.MaxS * vs);          // x + y <= highest corner sum
            poly = Clip(poly, -1, -1, -(c.MinS - 2) * vs); // x + y >= lowest corner sum
            poly = Clip(poly, 1, -1, (c.MaxD + 1) * vs);   // x - y <= highest corner difference
            poly = Clip(poly, -1, 1, -(c.MinD - 1) * vs);  // x - y >= lowest corner difference
            points.AddRange(poly);
        }

        // Sutherland-Hodgman: keeps the part of a convex polygon where nx * x + ny * y <= limit.
        private static List<Vector2> Clip(List<Vector2> poly, float nx, float ny, float limit)
        {
            var result = new List<Vector2>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
                float da = nx * a.X + ny * a.Y - limit, db = nx * b.X + ny * b.Y - limit;
                if (da <= 1e-5f) result.Add(a);
                if ((da < -1e-5f && db > 1e-5f) || (da > 1e-5f && db < -1e-5f))
                    result.Add(a + (b - a) * (da / (da - db)));
            }
            return result.Count > 0 ? result : poly;
        }

        private static void SpanCheck(byte[] pc, int[] patch, int patches, int[] dist, int sx, int sy, int sz, int psx, int pl,
            float vs, AnalysisResult result, float[] ratio)
        {
            int total = pc.Length;
            // A cell is supported when it touches a patch nearer the ground (below it, or above it for a hanging patch),
            // or a patch at the same distance (mutual support).
            var supported = new bool[total];
            for (int z = 1; z < sz; z++)
            for (int y = 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = z * pl + y * psx + x;
                int pa = patch[i], pb = patch[i + pl];
                if (pa == 0 || pb == 0) continue;
                int da = dist[pa - 1], db = dist[pb - 1];
                if (da <= db) supported[i + pl] = true;
                if (db <= da) supported[i] = true;
            }
            for (int y = 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = pl + y * psx + x;
                if (patch[i] != 0) supported[i] = true;
            }

            var needs = new bool[patches];
            var layerNeeds = new bool[sz + 2];
            bool any = false;
            for (int z = 1; z <= sz; z++)
            for (int y = 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = z * pl + y * psx + x;
                if (patch[i] != 0 && !supported[i])
                {
                    needs[patch[i] - 1] = true;
                    layerNeeds[z] = true;
                    any = true;
                }
            }
            if (!any) return;

            // Distance along the section from the nearest supported cell (a chamfer transform, repeated until stable),
            // only in the layers that have an unsupported cell.
            var distance = new float[total];
            const float Diagonal = 1.4142f;
            for (int z = 1; z <= sz; z++)
            {
                if (!layerNeeds[z]) continue;
                for (int y = 1; y <= sy; y++)
                for (int x = 1; x <= sx; x++)
                {
                    int i = z * pl + y * psx + x;
                    distance[i] = patch[i] != 0 && needs[patch[i] - 1] ? (supported[i] ? 0 : float.MaxValue) : 0;
                }
                for (int pass = 0; pass < 8; pass++)
                {
                    bool changed = false;
                    for (int y = 1; y <= sy; y++)
                    for (int x = 1; x <= sx; x++)
                        changed |= Relax(distance, patch, z * pl + y * psx + x, psx, vs, Diagonal, forward: true);
                    for (int y = sy; y >= 1; y--)
                    for (int x = sx; x >= 1; x--)
                        changed |= Relax(distance, patch, z * pl + y * psx + x, psx, vs, Diagonal, forward: false);
                    if (!changed) break;
                }
            }

            var failing = new Dictionary<int, List<int>>();
            var worstOf = new Dictionary<int, float>();
            for (int z = 1; z <= sz; z++)
            for (int y = layerNeeds[z] ? 1 : sy + 1; y <= sy; y++)
            for (int x = 1; x <= sx; x++)
            {
                int i = z * pl + y * psx + x;
                int p = patch[i];
                if (p == 0 || supported[i] || !needs[p - 1]) continue;
                float limit = StructureMaterials.Of(pc[i]).MaxSpan;
                if (distance[i] <= limit) continue;
                if (!failing.TryGetValue(p - 1, out List<int> list))
                {
                    failing[p - 1] = list = new List<int>();
                    worstOf[p - 1] = 0;
                }
                list.Add(ToOuter(i, psx, pl, sx, sy));
                worstOf[p - 1] = Math.Max(worstOf[p - 1], distance[i] / limit);
            }
            foreach (var (p, list) in failing)
            {
                float worst = worstOf[p];
                ratio[p] = Math.Max(ratio[p], worst);
                float mass = 0;
                Vector3 c = Vector3.Zero;
                foreach (int cell in list)
                {
                    mass += StructureMaterials.Of(OuterCell(cell, pc, psx, pl, sx, sy)).VoxelMass(vs);
                    c += new Vector3((cell % sx + 0.5f) * vs, (cell / sx % sy + 0.5f) * vs, (cell / (sx * sy) + 0.5f) * vs);
                }
                result.Failures.Add(new LoadFailure
                {
                    Kind = FailureKind.Span,
                    Ratio = worst,
                    Key = list[0],
                    Cells = list.ToArray(),
                    ToPiece = true,
                    Point = c / list.Count,
                    Mass = mass,
                });
                result.Integrity = Math.Max(result.Integrity, worst);
            }
        }

        private static byte OuterCell(int cell, byte[] pc, int psx, int pl, int sx, int sy)
        {
            int layer = sx * sy;
            int z = cell / layer, rem = cell - z * layer, y = rem / sx, x = rem - y * sx;
            return pc[(z + 1) * pl + (y + 1) * psx + x + 1];
        }

        // Pulls a cell's distance from four neighbours of the same patch (the ones already visited in this sweep).
        private static bool Relax(float[] distance, int[] patch, int i, int psx, float vs, float diagonal, bool forward)
        {
            int p = patch[i];
            if (p == 0 || distance[i] == 0) return false;
            float best = distance[i];
            if (forward)
            {
                Try(i - 1, vs);
                Try(i - psx, vs);
                Try(i - psx - 1, vs * diagonal);
                Try(i - psx + 1, vs * diagonal);
            }
            else
            {
                Try(i + 1, vs);
                Try(i + psx, vs);
                Try(i + psx + 1, vs * diagonal);
                Try(i + psx - 1, vs * diagonal);
            }
            if (best >= distance[i]) return false;
            distance[i] = best;
            return true;

            void Try(int j, float step)
            {
                if (patch[j] != p || distance[j] == float.MaxValue) return;
                float d = distance[j] + step;
                if (d < best) best = d;
            }
        }

        // True when `p` lies inside the convex hull of `points`, grown by `slack`.
        private static bool InsideHull(List<Vector2> points, Vector2 p, float slack)
        {
            var hull = ConvexHull(points);
            if (hull.Count < 3) return Vector2.Distance(hull.Count > 0 ? hull[0] : p, p) <= slack;
            for (int i = 0; i < hull.Count; i++)
            {
                Vector2 a = hull[i], b = hull[(i + 1) % hull.Count];
                Vector2 edge = b - a;
                float length = edge.Length();
                if (length < 1e-6f) continue;
                // Hull is counter-clockwise: inside means to the left of every edge.
                float side = (edge.X * (p.Y - a.Y) - edge.Y * (p.X - a.X)) / length;
                if (side < -slack) return false;
            }
            return true;
        }

        // Andrew's monotone chain, counter-clockwise.
        private static List<Vector2> ConvexHull(List<Vector2> input)
        {
            var pts = new List<Vector2>(input);
            pts.Sort((a, b) => a.X != b.X ? a.X.CompareTo(b.X) : a.Y.CompareTo(b.Y));
            var unique = new List<Vector2>();
            foreach (Vector2 v in pts)
                if (unique.Count == 0 || Vector2.DistanceSquared(unique[^1], v) > 1e-10f) unique.Add(v);
            if (unique.Count < 3) return unique;
            var hull = new List<Vector2>();
            foreach (Vector2 v in unique)
            {
                while (hull.Count >= 2 && Cross(hull[^2], hull[^1], v) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(v);
            }
            int lower = hull.Count + 1;
            for (int i = unique.Count - 2; i >= 0; i--)
            {
                Vector2 v = unique[i];
                while (hull.Count >= lower && Cross(hull[^2], hull[^1], v) <= 0) hull.RemoveAt(hull.Count - 1);
                hull.Add(v);
            }
            hull.RemoveAt(hull.Count - 1);
            return hull;
        }

        private static float Cross(Vector2 o, Vector2 a, Vector2 b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);
    }
}
