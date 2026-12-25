using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Engine.Editor;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace Engine.Renderer.Helper
{
    public sealed partial class ModelPreviewRenderer
    {
        private readonly Dictionary<string, (DateTime Written, Texture2D Picture)> _referencePictures =
            new Dictionary<string, (DateTime, Texture2D)>(StringComparer.OrdinalIgnoreCase);
        private BasicEffect _referenceEffect;

        /// <summary>The view a camera angle is closest to: "front", "side" or "top".</summary>
        public static string ReferenceView(float yawDegrees, float pitchDegrees)
        {
            if (Math.Abs(pitchDegrees) > 60) return "top";
            float yaw = MathHelper.ToRadians(yawDegrees);
            return Math.Abs(MathF.Sin(yaw)) > Math.Abs(MathF.Cos(yaw)) ? "side" : "front";
        }

        // Behind everything: drawn before the grid and the model, without depth.
        private void DrawReference(Camera camera, ModelPreviewOptions options)
        {
            Vector3 toCamera = Vector3.Normalize(camera.Position - (camera.Position + Vector3.Cross(camera.Up, camera.Right)));
            float yaw = MathHelper.ToDegrees(MathF.Atan2(toCamera.X, -toCamera.Y));
            float pitch = MathHelper.ToDegrees(MathF.Asin(MathHelper.Clamp(toCamera.Z, -1, 1)));
            // Straight down, the yaw is only in the camera's right.
            string view = ReferenceView(yaw, pitch);
            ModelReference reference = options.References.FirstOrDefault(r => r.View == view);
            if (reference == null || ReferencePicture(reference.Path) is not { } picture) return;

            float height = Math.Max(reference.Height, 0.01f), width = height * picture.Width / picture.Height;
            Vector3 right = view == "side" ? Vector3.UnitY : Vector3.UnitX;
            Vector3 up = view == "top" ? Vector3.UnitY : Vector3.UnitZ;
            Vector3 foot = right * reference.Across + up * (view == "top" ? reference.Up - height * 0.5f : reference.Up);
            Vector3 left = foot - right * (width * 0.5f), across = right * width, rise = up * height;
            var quad = new[]
            {
                new VertexPositionTexture(left + rise, new Vector2(0, 0)),
                new VertexPositionTexture(left + rise + across, new Vector2(1, 0)),
                new VertexPositionTexture(left, new Vector2(0, 1)),
                new VertexPositionTexture(left + across, new Vector2(1, 1)),
            };
            _referenceEffect ??= new BasicEffect(_graphics) { TextureEnabled = true };
            _referenceEffect.View = camera.View;
            _referenceEffect.Projection = camera.Projection;
            _referenceEffect.Texture = picture;
            _referenceEffect.Alpha = MathHelper.Clamp(reference.Opacity, 0.05f, 1);
            _graphics.BlendState = BlendState.NonPremultiplied;
            _graphics.DepthStencilState = DepthStencilState.None;
            _graphics.SamplerStates[0] = SamplerState.LinearClamp;
            foreach (EffectPass pass in _referenceEffect.CurrentTechnique.Passes)
            {
                pass.Apply();
                _graphics.DrawUserPrimitives(PrimitiveType.TriangleStrip, quad, 0, 2);
            }
            _graphics.BlendState = BlendState.Opaque;
        }

        // Loaded once, and again when the file changes. A file that can't be read draws nothing.
        private Texture2D ReferencePicture(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            DateTime written = File.GetLastWriteTimeUtc(path);
            if (_referencePictures.TryGetValue(path, out var cached))
            {
                if (cached.Written == written) return cached.Picture;
                cached.Picture?.Dispose();
            }
            Texture2D picture = null;
            try
            {
                using FileStream stream = File.OpenRead(path);
                picture = Texture2D.FromStream(_graphics, stream);
            }
            catch (Exception ex) { EditorBridge.Log($"Reference picture '{path}' could not be read: {ex.Message}"); }
            _referencePictures[path] = (written, picture);
            return picture;
        }

        private void DisposeReferences()
        {
            foreach (var (_, picture) in _referencePictures.Values) picture?.Dispose();
            _referencePictures.Clear();
            _referenceEffect?.Dispose();
        }
    }
}
