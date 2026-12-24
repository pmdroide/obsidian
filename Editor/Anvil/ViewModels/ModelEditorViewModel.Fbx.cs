using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Anvil.Services;
using Engine.Animation;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework.Graphics;

namespace Anvil.ViewModels;

/// <summary>Saving the open model as an .fbx for other programs.</summary>
public partial class ModelEditorViewModel
{
    /// <summary>
    /// Writes the open model to <paramref name="path"/>. The .fbx is not the model's source, so the "*" stays.
    /// </summary>
    public async Task ExportFbx(string path)
    {
        if (_bridge == null || Document is not { } document) return;
        // Taken here: the document may change while the file is written.
        string text = document.Text;
        ImportedModel? imported = _imported;
        IReadOnlyList<string> folders = SpecDocumentStore.PaintFolders(document, _bridge.ContentSourceRoot);
        bool ownTextures = imported != null && imported.Parts.Any(p =>
            p.Effect is BasicEffect { TextureEnabled: true, Texture: not null });
        Status = "Exporting...";
        try
        {
            string result = await Task.Run(() => Export(path, text, imported, folders));
            if (ownTextures && result.StartsWith("Exported", StringComparison.Ordinal))
                result += ". The textures of the imported model are not exported.";
            Status = result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Could not export: " + ex.Message;
        }
    }

    private static string Export(string path, string text, ImportedModel? imported, IReadOnlyList<string> folders)
    {
        ModelBuildResult build = imported == null ? ModelBuilder.Build(text) : RigFile.Build(text, imported);
        if (!build.Ok) return "Not exported: " + build.Errors[0];
        int triangles = build.TriangleCount;
        if (triangles == 0) return "Not exported: the model has no meshes.";

        SkinningData? skeleton = imported != null ? GeneratedModelFactory.ImportedSkeleton(imported, build)
            : build.Bones.Count > 0 ? GeneratedModelFactory.Skeleton(build.Bones, build.Spec.Clips) : null;
        IReadOnlyList<string> files = FbxWriter.Write(build, skeleton, path, folders);

        var spaced = new NumberFormatInfo { NumberGroupSeparator = " " };
        var what = new[]
        {
            (triangles, "triangle"), (skeleton?.BoneCount ?? 0, "bone"),
            (skeleton?.Clips.Length ?? 0, "clip"), (files.Count - 1, "texture"),
        }.Where(c => c.Item1 > 0).Select(c => c.Item1.ToString("#,0", spaced) + " " + c.Item2 + (c.Item1 == 1 ? "" : "s"));
        return "Exported " + Path.GetFileName(path) + " (" + string.Join(", ", what) + ")";
    }
}
