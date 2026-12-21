using System;
using System.Collections.Generic;
using Engine.Entities;
using Engine.Renderer.Helper;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Destruction
{
    /// <summary>
    /// The drawn side of one <see cref="VoxelGrid"/> (a standing structure or a falling piece): one mesh per 32³ chunk,
    /// registered in the <see cref="MeshMaterialLibrary"/> like a model's mesh parts, all under one
    /// <see cref="TransformMatrix"/> (so moving the structure is one matrix) that carries the gameobject's id (so the
    /// editor can select it). Vertices are in the grid's local space, textures repeat per metre. Without a graphics
    /// device it keeps counts only (GPU-free checks). Game thread only.
    /// </summary>
    internal sealed class GridVisual : IDisposable
    {
        /// <summary>Texture repeats per metre of surface: 2 makes a brick course about 12 cm high.</summary>
        public const float TexturesPerMetre = 2f;
        public static readonly VoxelMeshOptions Options = new(LocalSpace: true, TexturesPerMetre: TexturesPerMetre, DrawUnderside: true);

        private sealed class Chunk
        {
            public VertexBuffer Vertices;
            public IndexBuffer Indices;
            public readonly List<ModelMeshPart> Parts = new();
            public int Triangles;
        }

        private readonly GraphicsDevice _graphics;
        private readonly MeshMaterialLibrary _library;
        private readonly VoxelMaterialSet _materials;
        private readonly List<int> _dirty = new();
        private Chunk[] _chunks;

        public GridVisual(GraphicsDevice graphics, MeshMaterialLibrary library, VoxelMaterialSet materials, int ownerId)
        {
            _graphics = graphics;
            _library = library;
            _materials = materials;
            Transform = new TransformMatrix(Matrix.Identity, ownerId) { Scale = Vector3.One, HasChanged = true, InverseWorld = Matrix.Identity };
        }

        public TransformMatrix Transform { get; }
        public int TriangleCount { get; private set; }
        /// <summary>True when something is drawn (a graphics device and at least one triangle).</summary>
        public bool IsDrawn => TriangleCount > 0 && _graphics != null;

        public void SetWorld(Matrix world)
        {
            if (world == Transform.World) return;
            Transform.World = world;
            Transform.InverseWorld = Matrix.Invert(world);
            Transform.HasChanged = true;
        }

        /// <summary>Meshes every chunk of the grid from scratch.</summary>
        public void Rebuild(VoxelGrid grid)
        {
            Release();
            _chunks = new Chunk[grid.ChunkCount];
            for (int i = 0; i < _chunks.Length; i++) _chunks[i] = Upload(VoxelMesher.Build(grid.AsSource(), i, Options));
            grid.TakeDirtyChunks(_dirty);
            Recount();
        }

        /// <summary>Uploads meshes that were built elsewhere (a worker thread), one per chunk.</summary>
        public void Adopt(VoxelChunkMesh[] meshes)
        {
            Release();
            _chunks = new Chunk[meshes.Length];
            for (int i = 0; i < meshes.Length; i++) _chunks[i] = Upload(meshes[i]);
            Recount();
        }

        /// <summary>Remeshes the chunks edited since the last call; returns their indices.</summary>
        public IReadOnlyList<int> Remesh(VoxelGrid grid)
        {
            grid.TakeDirtyChunks(_dirty);
            if (_dirty.Count == 0 || _chunks == null) return _dirty;
            foreach (int index in _dirty)
            {
                VoxelChunkMesh mesh = VoxelMesher.Build(grid.AsSource(), index, Options);
                ReleaseChunk(_chunks[index]);
                _chunks[index] = Upload(mesh);
            }
            Recount();
            return _dirty;
        }

        private void Recount()
        {
            int triangles = 0;
            foreach (Chunk chunk in _chunks)
                if (chunk != null) triangles += chunk.Triangles;
            TriangleCount = triangles;
        }

        private Chunk Upload(VoxelChunkMesh mesh)
        {
            var chunk = new Chunk { Triangles = mesh.TriangleCount };
            if (_graphics == null || _library == null || _materials == null || mesh.IsEmpty) return chunk;
            chunk.Vertices = new VertexBuffer(_graphics, VoxelVertex.Declaration, mesh.Vertices.Length, BufferUsage.WriteOnly);
            chunk.Vertices.SetData(mesh.Vertices);
            chunk.Indices = new IndexBuffer(_graphics, IndexElementSize.ThirtyTwoBits, mesh.Indices.Length, BufferUsage.WriteOnly);
            chunk.Indices.SetData(mesh.Indices);
            foreach (VoxelMeshPart part in mesh.Parts)
            {
                // MonoGame marks this constructor obsolete, but it is the only way to make a part outside the content
                // pipeline, and the mesh library draws parts.
#pragma warning disable CS0618
                var meshPart = new ModelMeshPart
#pragma warning restore CS0618
                {
                    VertexBuffer = chunk.Vertices,
                    IndexBuffer = chunk.Indices,
                    NumVertices = mesh.Vertices.Length,
                    StartIndex = part.StartIndex,
                    PrimitiveCount = part.PrimitiveCount,
                };
                _library.Register(_materials.Materials[(int)part.Surface], meshPart, Transform, mesh.Bounds);
                chunk.Parts.Add(meshPart);
            }
            Transform.HasChanged = true;
            return chunk;
        }

        private void ReleaseChunk(Chunk chunk)
        {
            if (chunk == null) return;
            foreach (ModelMeshPart part in chunk.Parts) _library?.Unregister(part, Transform);
            chunk.Parts.Clear();
            chunk.Vertices?.Dispose();
            chunk.Indices?.Dispose();
        }

        private void Release()
        {
            if (_chunks == null) return;
            foreach (Chunk chunk in _chunks) ReleaseChunk(chunk);
            _chunks = null;
            TriangleCount = 0;
        }

        public void Dispose() => Release();
    }
}
