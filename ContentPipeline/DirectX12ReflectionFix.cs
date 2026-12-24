using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

namespace Obsidian.Shaders
{
    /// <summary>
    /// MonoGame 3.8.6.1 reads a DirectX 12 shader's parameters from the compiler's text listing, and wants a space
    /// where a long declaration (<c>name;; Offset</c>) or a large offset (<c>Offset:10256</c>) has none, so those
    /// parameters are missing (MonoGame #9525). This relaxes its two patterns in the running content build.
    /// </summary>
    internal static class DirectX12ReflectionFix
    {
        private static bool _applied;
        private static readonly object Gate = new object();

        public static void Apply()
        {
            lock (Gate)
            {
                if (_applied) return;
                Type profile = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType("MonoGame.Effect.DirectX12ShaderProfile", throwOnError: false))
                    .FirstOrDefault(t => t != null)
                    ?? throw new InvalidOperationException("MonoGame's DirectX 12 shader compiler was not found; " +
                        "check whether DirectX12ReflectionFix is still needed.");
                Relax(profile, "CBufferParam");
                Relax(profile, "CBufferStruct");
                _applied = true;
            }
        }

        private static void Relax(Type profile, string name)
        {
            FieldInfo field = profile.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException($"{profile.Name}.{name} is gone; check DirectX12ReflectionFix.");
            string pattern = ((Regex)field.GetValue(null)).ToString()
                .Replace(@"[\W]+; Offset:[\W]+", @"\W*; Offset:\W*")
                .Replace(@"Size:[\W]+", @"Size:\W*");

            // The field is readonly, which reflection refuses to set; emitted code may.
            var set = new DynamicMethod("Set" + name, null, new[] { typeof(Regex) }, typeof(DirectX12ReflectionFix), true);
            ILGenerator il = set.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Stsfld, field);
            il.Emit(OpCodes.Ret);
            set.Invoke(null, new object[] { new Regex(pattern, RegexOptions.Compiled) });
        }
    }
}
