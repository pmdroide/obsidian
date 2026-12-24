using Engine.Recources;
using System;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Renderer.RenderModules
{
    //Just a template
    public class TemporalAntialiasingRenderModule : IDisposable
    {
        private Effect _taaShader;

        private EffectParameter _paramDepthMap;
        private EffectParameter _paramAccumulationMap;
        private EffectParameter _paramUpdateMap;
        private EffectParameter _paramCurrentToPrevious;
        private EffectParameter _paramResolution;
        private EffectParameter _paramFrustumCorners;
        private EffectParameter _paramUseTonemap;

        public TemporalAntialiasingRenderModule(ContentManager content, string shaderPath)
        {
            Load(content, shaderPath);
            Initialize();
        }

        private Vector3[] _frustumCorners;
        private Vector2 _resolution;
        private RenderTarget2D _depthMap;
        private EffectPass _taaPass;
        private EffectPass _invTonemapPass;

        private bool _useTonemap;

        public Vector3[] FrustumCorners
        {
            get { return _frustumCorners; }
            set
            {
                _frustumCorners = value; 
                _paramFrustumCorners.SetValue(_frustumCorners);
            }
        }

        public Vector2 Resolution
        {
            get { return _resolution; }
            set
            {
                _resolution = value;
                _paramResolution.SetValue(_resolution);
            }
        }

        /// <summary>G-buffer motion vectors (UV units, this frame - last frame).</summary>
        public RenderTarget2D VelocityMap
        {
            set { _taaShader.Parameters["VelocityMap"]?.SetValue(value); }
        }

        public RenderTarget2D DepthMap
        {
            get { return _depthMap; }
            set
            {
                _depthMap = value; 
                _paramDepthMap.SetValue(value);
            }
        }

        public bool UseTonemap
        {
            get { return _useTonemap; }
            set
            {
                if (value != _useTonemap)
                {
                    _useTonemap = value;
                    _paramUseTonemap.SetValue(value);
                }
            }
        }

        public void Initialize()
        {
            _paramAccumulationMap = _taaShader.Parameters["AccumulationMap"];
            _paramUpdateMap = _taaShader.Parameters["UpdateMap"];
            _paramDepthMap = _taaShader.Parameters["DepthMap"];
            _paramCurrentToPrevious = _taaShader.Parameters["CurrentToPrevious"];
            _paramResolution = _taaShader.Parameters["Resolution"];
            _paramFrustumCorners = _taaShader.Parameters["FrustumCorners"];
            _paramUseTonemap = _taaShader.Parameters["UseTonemap"];

            // Set rather than read back: GetValueBoolean throws on Vulkan.
            _useTonemap = true;
            _paramUseTonemap.SetValue(_useTonemap);

            _taaPass = _taaShader.Techniques["TemporalAntialiasing"].Passes[0];
            _invTonemapPass = _taaShader.Techniques["InverseTonemap"].Passes[0];
        }
        
        public void Load(ContentManager content, string shaderPath)
        {
            _taaShader = content.LoadEffect(shaderPath);


        }


        public void Draw(GraphicsDevice _graphicsDevice, bool useTonemap, RenderTarget2D currentFrame, RenderTarget2D previousFrames, RenderTarget2D output, Matrix currentViewToPreviousViewProjection, FullScreenTriangle fullScreenTriangle)
        {

            UseTonemap = useTonemap;
            _taaShader.Parameters["UseVelocity"]?.SetValue(Recources.GameSettings.g_taa_velocity);
            _taaShader.Parameters["Sharpness"]?.SetValue(MathHelper.Clamp(Recources.GameSettings.g_taa_sharpness, 0, 1));

            _graphicsDevice.SetRenderTarget(output);
            _graphicsDevice.BlendState = BlendState.Opaque;

            _paramAccumulationMap.SetValue(previousFrames);
            _paramUpdateMap.SetValue(currentFrame);
            _paramCurrentToPrevious.SetValue(currentViewToPreviousViewProjection);

            _taaPass.Apply();
            fullScreenTriangle.Draw(_graphicsDevice);
            
            if (useTonemap)
            {
                _graphicsDevice.SetRenderTarget(currentFrame);
                _paramUpdateMap.SetValue(output);
                _invTonemapPass.Apply();
                fullScreenTriangle.Draw(_graphicsDevice);
            }
        }

        public void Dispose()
        {
            _taaShader?.Dispose();
            _depthMap?.Dispose();
        }
    }
}
