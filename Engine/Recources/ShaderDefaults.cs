using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Engine.Editor;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Obsidian.Shaders;

namespace Engine.Recources
{
    /// <summary>
    /// Loads effects. Vulkan and DirectX 12 lose a shader's default values (MonoGame #9471), so there they are
    /// set from the <c>.defaults</c> file the build writes beside the effect. Load every effect through here.
    /// </summary>
    public static class ShaderDefaults
    {
        // ContentManager caches effects: set the values once, not over what the game changed since.
        private static readonly ConditionalWeakTable<Effect, object> Applied = new ConditionalWeakTable<Effect, object>();

        public static Effect LoadEffect(this ContentManager content, string asset)
        {
            Effect effect = content.Load<Effect>(asset);
            if (!GraphicsBackendInfo.IsDirectX11 && Applied.TryAdd(effect, null))
                Apply(effect, Read(content.RootDirectory, asset));
            return effect;
        }

        /// <summary>The values built with an effect; empty when it has no file.</summary>
        internal static Dictionary<string, ShaderDefaultsFile.Default> Read(string contentRoot, string asset)
        {
            string path = Path.Combine(contentRoot, asset + ShaderDefaultsFile.Extension);
            try
            {
                using Stream stream = Path.IsPathRooted(path) ? File.OpenRead(path) : TitleContainer.OpenStream(path.Replace('\\', '/'));
                return ShaderDefaultsFile.Load(stream);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                EditorBridge.Log($"ShaderDefaults: no default values for '{asset}': {e.Message}");
                return new Dictionary<string, ShaderDefaultsFile.Default>();
            }
        }

        // MonoGame's Vulkan effects call a bool an int, and SetValue(bool) then throws. There is no public way
        // to say otherwise; the value is stored as an int either way.
        private static readonly PropertyInfo ParameterType = typeof(EffectParameter).GetProperty(nameof(EffectParameter.ParameterType));

        private static void Apply(Effect effect, Dictionary<string, ShaderDefaultsFile.Default> defaults)
        {
            foreach ((string name, (float[] values, bool isBool)) in defaults)
            {
                EffectParameter parameter = effect.Parameters[name];
                if (parameter == null) continue; // compiled out
                if (isBool && parameter.ParameterType == EffectParameterType.Int32)
                    ParameterType.SetValue(parameter, EffectParameterType.Bool);
                if (parameter.Elements.Count == 0) Set(parameter, values, 0);
                else
                {
                    int size = parameter.RowCount * parameter.ColumnCount;
                    for (int i = 0; i < parameter.Elements.Count && (i + 1) * size <= values.Length; i++)
                        Set(parameter.Elements[i], values, i * size);
                }
            }
        }

        private static void Set(EffectParameter parameter, float[] v, int i)
        {
            switch (parameter.ParameterClass, parameter.ParameterType, parameter.ColumnCount)
            {
                case (EffectParameterClass.Scalar, EffectParameterType.Single, _): parameter.SetValue(v[i]); break;
                case (EffectParameterClass.Scalar, EffectParameterType.Int32, _): parameter.SetValue((int)v[i]); break;
                case (EffectParameterClass.Scalar, EffectParameterType.Bool, _): parameter.SetValue(v[i] != 0); break;
                case (EffectParameterClass.Vector, EffectParameterType.Single, 2): parameter.SetValue(new Vector2(v[i], v[i + 1])); break;
                case (EffectParameterClass.Vector, EffectParameterType.Single, 3): parameter.SetValue(new Vector3(v[i], v[i + 1], v[i + 2])); break;
                case (EffectParameterClass.Vector, EffectParameterType.Single, 4): parameter.SetValue(new Vector4(v[i], v[i + 1], v[i + 2], v[i + 3])); break;
                case (EffectParameterClass.Matrix, EffectParameterType.Single, 4) when v.Length >= i + 16:
                    parameter.SetValue(new Matrix(v[i], v[i + 1], v[i + 2], v[i + 3], v[i + 4], v[i + 5], v[i + 6], v[i + 7],
                        v[i + 8], v[i + 9], v[i + 10], v[i + 11], v[i + 12], v[i + 13], v[i + 14], v[i + 15]));
                    break;
                default:
                    EditorBridge.Log($"ShaderDefaults: can't set '{parameter.Name}' ({parameter.ParameterClass} {parameter.ParameterType})");
                    break;
            }
        }
    }
}
