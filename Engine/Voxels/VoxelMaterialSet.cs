using System;
using System.Collections.Generic;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Voxels
{
    /// <summary>
    /// One <see cref="MaterialEffect"/> and its painted textures per <see cref="VoxelSurface"/>, shared by the voxel
    /// world and the destructible structures. Disposing it frees the materials and the textures.
    /// </summary>
    public sealed class VoxelMaterialSet : IDisposable
    {
        private readonly List<Texture2D> _textures = new List<Texture2D>();

        public VoxelMaterialSet(GraphicsDevice graphics)
        {
            Materials = new MaterialEffect[VoxelBlocks.SurfaceCount];
            for (int i = 0; i < Materials.Length; i++)
            {
                var surface = (VoxelSurface)i;
                VoxelSurfaceStyle style = VoxelSurfaceStyle.For(surface);
                VoxelTextures.Create(graphics, surface, out Texture2D albedo, out Texture2D normal);
                _textures.Add(albedo);
                _textures.Add(normal);
                var material = new MaterialEffect(Shaders.DeferredClear);
                // Emissive surfaces carry their strength in the metallic channel (DeferredCompose: albedo x metallic x 8).
                material.Initialize(Color.White, style.Roughness, style.Glow > 0 ? style.Glow / 8 : 0,
                    albedoMap: albedo, normalMap: normal, type: style.Type, emissiveStrength: style.Glow);
                material.WeatherWetness = style.RainWet;
                material.PuddleAmount = style.Puddles ? 0.35f : 0;
                material.PuddleSize = 3;
                Materials[i] = material;
            }
        }

        /// <summary>Indexed by <see cref="VoxelSurface"/>.</summary>
        public MaterialEffect[] Materials { get; }

        public void Dispose()
        {
            foreach (MaterialEffect material in Materials) material.Dispose();
            foreach (Texture2D texture in _textures) texture.Dispose();
            _textures.Clear();
        }
    }
}
