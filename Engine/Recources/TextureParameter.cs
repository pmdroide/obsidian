using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Recources
{
    /// <summary>
    /// A shader texture read through two samplers. DirectX 11 has one parameter for it; on Vulkan and DirectX 12 the
    /// shader declares it once per sampler (<c>texture</c>, <c>sampler__texture</c>), and all of them have to be set.
    /// </summary>
    public sealed class TextureParameter
    {
        private readonly EffectParameter[] _parameters;

        public TextureParameter(Effect effect, string texture)
        {
            _parameters = effect.Parameters.Where(p => p.Name == texture || p.Name.EndsWith("__" + texture)).ToArray();
            if (_parameters.Length == 0) throw new KeyNotFoundException($"{effect.Name} has no texture '{texture}'.");
        }

        public void SetValue(Texture value)
        {
            foreach (EffectParameter parameter in _parameters) parameter.SetValue(value);
        }
    }
}
