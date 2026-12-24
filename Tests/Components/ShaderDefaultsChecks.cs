using Engine.Recources;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Obsidian.Shaders;

/// <summary>
/// Vulkan and DirectX 12 load shader parameters without their default values, so the build writes them to files.
/// DirectX 11 keeps them: there MonoGame's loaded values show whether our parser reads the sources right.
/// </summary>
internal static class ShaderDefaultsChecks
{
    public static void Run(Action<bool, string> check)
    {
        string folder = Directory.CreateTempSubdirectory("obsidian-defaults").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, "inc.fxh"), "float Included = 2.5f; // float Commented = 1;\n");
            File.WriteAllText(Path.Combine(folder, "a.fx"),
                "#include \"inc.fxh\"\nbool On = true;\nfloat3 Grey = 0.5;\nfloat2 Inverse = float2(1.0f / 4, 1.0f / 8);\n" +
                "float Zero = 0;\nstatic const float Fixed = 3;\nconst float Scale = 0.1f;\nbool Off;\nfloat4 Sized[N * 2];\nfloat4 Rows[2] = { float4(1, 2, 3, 4), float4(5, 6, 7, 8) };\n" +
                "cbuffer B { int Count = -3; };\nfloat F(float x = 1) { float local = 2; return x + local; }\n");
            var read = ShaderDefaultsFile.Read(Path.Combine(folder, "a.fx"));
            string got = string.Join(" ", read.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Key + "=" + string.Join(",", d.Value.Values.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)))));
            check(got == "Count=-3 Grey=0.5,0.5,0.5 Included=2.5 Inverse=0.25,0.125 Off=0 On=1 Rows=1,2,3,4,5,6,7,8 Scale=0.1",
                "shader defaults: global values are read, locals, statics and zeros are not (" + got + ")");

            File.WriteAllText(Path.Combine(folder, "b.fx"), "float Fine = 1;\nfloat Bad = 2 * FINE;\n");
            string error = "";
            try { ShaderDefaultsFile.Read(Path.Combine(folder, "b.fx")); }
            catch (InvalidDataException e) { error = e.Message; }
            check(error.Contains("b.fx(2,1)") && error.Contains("'Bad'"), "shader defaults: a value it cannot read names the line");
        }
        finally { Directory.Delete(folder, true); }
    }

    public static void RunGraphics(ContentManager content, Action<bool, string> check)
    {
        string manifest = Path.Combine(AssetImporter.LocateEngineContentRoot(), "Content.mgcb");
        var shaders = File.ReadLines(manifest).Where(l => l.StartsWith("/build:") && l.EndsWith(".fx"))
            .Select(l => l.Substring("/build:".Length, l.Length - "/build:".Length - ".fx".Length)).ToList();
        var wrong = new List<string>();
        int values = 0;
        foreach (string shader in shaders)
        {
            Effect effect = content.Load<Effect>(shader);
            var built = ShaderDefaults.Read(content.RootDirectory, shader);
            foreach (EffectParameter parameter in effect.Parameters)
            {
                float[] loaded = Values(parameter);
                if (loaded == null) continue;
                float[] expected = built.TryGetValue(parameter.Name, out var v) ? v.Values : new float[loaded.Length];
                if (expected.Length != loaded.Length || expected.Zip(loaded).Any(p => Math.Abs(p.First - p.Second) > 1e-6f))
                    wrong.Add($"{shader}.{parameter.Name}: file {string.Join(",", expected)} != {string.Join(",", loaded)}");
                else if (built.ContainsKey(parameter.Name)) values++;
            }
        }
        check(shaders.Count >= 49 && values > 100 && wrong.Count == 0,
            $"shader defaults: {values} values in {shaders.Count} shaders equal what MonoGame loads" +
            (wrong.Count == 0 ? "" : ". Wrong: " + string.Join("; ", wrong.Take(8))));
    }

    // The loaded value, row by row and element by element; null for textures, samplers and strings.
    private static float[]? Values(EffectParameter p)
    {
        if (p.Elements.Count > 0)
        {
            var all = new List<float>();
            foreach (EffectParameter element in p.Elements)
            {
                float[]? one = Values(element);
                if (one == null) return null;
                all.AddRange(one);
            }
            return all.ToArray();
        }
        if (p.ParameterType is not (EffectParameterType.Single or EffectParameterType.Int32 or EffectParameterType.Bool)) return null;
        switch (p.ParameterClass)
        {
            case EffectParameterClass.Scalar:
                return p.ParameterType == EffectParameterType.Single ? [p.GetValueSingle()]
                    : p.ParameterType == EffectParameterType.Int32 ? [p.GetValueInt32()] : [p.GetValueBoolean() ? 1f : 0f];
            case EffectParameterClass.Vector when p.ColumnCount == 2: var two = p.GetValueVector2(); return [two.X, two.Y];
            case EffectParameterClass.Vector when p.ColumnCount == 3: var three = p.GetValueVector3(); return [three.X, three.Y, three.Z];
            case EffectParameterClass.Vector when p.ColumnCount == 4: var four = p.GetValueVector4(); return [four.X, four.Y, four.Z, four.W];
            case EffectParameterClass.Matrix when p.RowCount == 4 && p.ColumnCount == 4:
                var m = p.GetValueMatrix();
                return [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];
            default: return null;
        }
    }
}
