using System;
using System.Collections.Generic;
using BepuPhysics;
using Engine.Editor;
using Engine.Entities;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Physics
{
    /// <summary>
    /// The flying pieces of broken things, shared by <see cref="FractureShatter"/> (a vase) and
    /// <see cref="Components.DismemberComponent"/> (limbs): a piece is a dynamic convex body with its own meshes
    /// that fades out after its lifetime. The whole scene keeps at most <see cref="MaxPieces"/> pieces, oldest first.
    /// Game thread only.
    /// </summary>
    internal static class DebrisPieces
    {
        /// <summary>Pieces alive in the whole scene before the oldest are removed.</summary>
        public static int MaxPieces = 200;
        public const float FadeTime = 0.5f;
        public const float MaxPieceSpeed = 80f;

        internal sealed class Piece
        {
            /// <summary>The list of the feature that spawned it (it leaves that list when removed).</summary>
            public List<Piece> List;
            public PhysicsSystem Physics;
            public MeshMaterialLibrary Library;
            public BodyHandle Body;
            public Vector3 LocalCenter;
            public readonly List<(ModelMeshPart Part, VertexBuffer Vertices, IndexBuffer Indices)> Parts = new();
            public TransformMatrix Transform;
            public float Radius;
            public float Age;
            /// <summary>False when the buffers belong to a cache that outlives the piece.</summary>
            public bool OwnsBuffers = true;
        }

        // Pieces of every feature, oldest first.
        private static readonly List<Piece> All = new();

        /// <summary>Total pieces alive in the scene.</summary>
        public static int Count => All.Count;

        /// <summary>Adds a spawned piece to its owner's list and the scene list; the oldest go when over the limit.</summary>
        public static void Add(Piece piece, List<Piece> own)
        {
            piece.List = own;
            own.Add(piece);
            All.Add(piece);
            while (All.Count > Math.Max(MaxPieces, 0)) Remove(All[0]);
        }

        public static Matrix World(Piece piece, float scale)
        {
            piece.Physics.GetBodyPose(piece.Body, out Vector3 position, out Quaternion orientation);
            return Matrix.CreateTranslation(-piece.LocalCenter) * Matrix.CreateScale(scale) * Matrix.CreateFromQuaternion(orientation)
                * Matrix.CreateTranslation(position);
        }

        /// <summary>Ages the pieces of <paramref name="list"/>, moves them to their bodies and removes the old or lost ones.</summary>
        public static void Step(List<Piece> list, float dt, float lifetime)
        {
            lifetime = Math.Max(lifetime, 0.1f);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Piece piece = list[i];
                piece.Age += dt;
                if (piece.Age >= lifetime)
                {
                    Remove(piece);
                    continue;
                }
                // A body the solver lost (non-finite or flung away) would poison the broad phase next step.
                piece.Physics.GetBodyState(piece.Body, out Vector3 position, out Quaternion orientation, out Vector3 velocity, out _);
                if (!IsFinite(position) || !float.IsFinite(orientation.W) || !IsFinite(velocity)
                    || velocity.LengthSquared() > MaxPieceSpeed * MaxPieceSpeed * 4)
                {
                    Remove(piece);
                    continue;
                }
                if (piece.Transform == null) continue;
                float scale = Math.Clamp((lifetime - piece.Age) / FadeTime, 0, 1);
                Matrix world = World(piece, scale);
                if (world == piece.Transform.World) continue;
                piece.Transform.World = world;
                piece.Transform.InverseWorld = Matrix.Invert(world);
                piece.Transform.Scale = new Vector3(Math.Max(scale, 1e-3f));
                piece.Transform.HasChanged = true;
            }
        }

        /// <summary>Clears last frame's moved flags (the renderer has drawn them).</summary>
        public static void BeginFrame(List<Piece> list)
        {
            foreach (Piece piece in list)
                if (piece.Transform != null) piece.Transform.HasChanged = false;
        }

        public static void Remove(Piece piece)
        {
            if (piece.List == null || !piece.List.Remove(piece)) return;
            All.Remove(piece);
            try { piece.Physics.RemoveDynamic(piece.Body); }
            catch (Exception ex) { EditorBridge.Log($"Debris: removing a piece body threw: {ex.Message}"); }
            foreach (var (part, vertices, indices) in piece.Parts)
            {
                piece.Library?.Unregister(part, piece.Transform);
                if (piece.OwnsBuffers)
                {
                    vertices.Dispose();
                    indices.Dispose();
                }
            }
            piece.Parts.Clear();
        }

        public static void RemoveAll(List<Piece> list)
        {
            for (int i = list.Count - 1; i >= 0; i--) Remove(list[i]);
        }

        public static bool IsFinite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    }
}
