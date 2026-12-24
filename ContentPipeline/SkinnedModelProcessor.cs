using System.ComponentModel;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;

namespace Obsidian.ContentPipeline
{
    /// <summary>
    /// ModelProcessor that keeps what the stock processor throws away for skinned FBX files:
    /// the skeleton (bind pose, inverse bind pose, hierarchy) and every animation clip. The data
    /// is stored in <c>Model.Tag</c> and read at runtime as <c>Engine.Animation.SkinningData</c>.
    ///
    /// Vertices keep the stock BlendIndices0/BlendWeight0 channels, indexed in
    /// <see cref="MeshHelper.FlattenSkeleton"/> order — the same order used here. A file without
    /// a skeleton builds exactly like ModelProcessor (Tag stays null).
    /// </summary>
    [ContentProcessor(DisplayName = "Skinned Model - Obsidian")]
    public class SkinnedModelProcessor : ModelProcessor
    {
        /// <summary>Replace the FbxImporter's clips with ones read by <see cref="FbxAnimationReader"/>.</summary>
        [DisplayName("Read FBX Animations With Assimp")]
        [DefaultValue(true)]
        public bool ReadFbxAnimationsWithAssimp { get; set; } = true;

        /// <summary>
        /// For an .fbx: bring the file into the engine's space (Z up, metres) with its node transforms applied.
        /// Off by default, so models that are already in a manifest keep their size.
        /// </summary>
        [DisplayName("Engine Space")]
        [DefaultValue(false)]
        public bool EngineSpace { get; set; }

        public override ModelContent Process(NodeContent input, ContentProcessorContext context)
        {
            BoneContent skeleton = MeshHelper.FindSkeleton(input);
            string source = input.Identity?.SourceFilename;
            bool engineSpace = EngineSpace && IsFbx(source);
            if (engineSpace)
            {
                BakeMeshes(input, skeleton);
                SetEngineSpace(source, context, input.Identity);
            }
            // Animation-only files (Mixamo "Without Skin"): no mesh skin marks the bones, so the
            // importer leaves the rig as plain nodes. The nodes the clips animate become the skeleton.
            // A file with meshes is left alone: promoting an animated door or fan would turn its meshes into bones.
            if (skeleton == null && IsFbx(source) && !HasMesh(input)) skeleton = PromoteAnimatedNodes(input, source, context);
            if (skeleton == null)
            {
                context.Logger.LogWarning(null, input.Identity, "No skeleton found; building as a static model.");
                return base.Process(input, context);
            }

            // Skinning treats every mesh as authored in model space; bake any mesh-node transform
            // (and those of its non-bone parents) into the vertices.
            FlattenMeshTransforms(input, skeleton);

            if (ReadFbxAnimationsWithAssimp && IsFbx(source))
                ReplaceAnimations(input, skeleton, source, engineSpace, context);

            if (engineSpace) FoldIntoRootBone(input, skeleton);

            // Applies the Scale/Rotation parameters to meshes, bones and animation keys alike.
            ModelContent model = base.Process(input, context);

            IList<BoneContent> bones = MeshHelper.FlattenSkeleton(skeleton);
            var indexByName = new Dictionary<string, int>();
            var data = new SkinningDataContent();
            for (int i = 0; i < bones.Count; i++)
            {
                BoneContent bone = bones[i];
                indexByName[bone.Name] = i;
                data.BoneNames.Add(bone.Name);
                data.ParentIndices.Add(bone.Parent is BoneContent parent && indexByName.TryGetValue(parent.Name, out int p) ? p : -1);
                data.BindPose.Add(bone.Transform);
                data.InverseBindPose.Add(Matrix.Invert(bone.AbsoluteTransform));
            }
            // A bone whose parent isn't a bone still inherits every transform above it.
            data.RootTransform = skeleton.Parent?.AbsoluteTransform ?? Matrix.Identity;

            foreach (KeyValuePair<string, AnimationContent> animation in CollectAnimations(input))
                data.Clips.Add(BuildClip(animation.Key, animation.Value, indexByName, context, input.Identity));

            context.Logger.LogMessage("Skinned model: {0} bones, {1} clip(s).", bones.Count, data.Clips.Count);
            model.Tag = data;
            return model;
        }

        private static bool HasMesh(NodeContent node) => node is MeshContent || node.Children.Any(HasMesh);

        // Puts every mesh directly under the root with its absolute transform baked into its vertices.
        private static void BakeMeshes(NodeContent root, BoneContent skeleton)
        {
            var meshes = new List<(MeshContent mesh, Matrix absolute)>();
            void Find(NodeContent node)
            {
                if (node == skeleton) return;
                if (node is MeshContent mesh) meshes.Add((mesh, mesh.AbsoluteTransform));
                foreach (NodeContent child in node.Children) Find(child);
            }
            Find(root);

            // Out of the tree first: TransformScene also moves what hangs below a node.
            foreach (var (mesh, _) in meshes)
            {
                NodeContent parent = mesh.Parent;
                foreach (NodeContent child in mesh.Children.ToList())
                {
                    mesh.Children.Remove(child);
                    child.Transform *= mesh.Transform;
                    parent.Children.Add(child);
                }
                parent.Children.Remove(mesh);
            }
            foreach (var (mesh, absolute) in meshes)
            {
                mesh.Transform = Matrix.Identity;
                MeshHelper.TransformScene(mesh, absolute);
                mesh.Transform = Matrix.Identity;
                root.Children.Add(mesh);
            }
            // The meshes now hold the root's own transform; without bones nothing else needs it, and leaving it would
            // turn them twice (a file with Z up has one).
            if (skeleton == null && meshes.Count > 0) root.Transform = Matrix.Identity;
        }

        // Z up, metres. Assimp has already turned the file Y up, whatever its own up axis is.
        private void SetEngineSpace(string source, ContentProcessorContext context, ContentIdentity identity)
        {
            double unit = 1;
            try
            {
                unit = FbxAnimationReader.UnitScale(source);
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning(null, identity, "Reading the file's units failed ({0}); taking centimetres.", ex.Message);
            }
            RotationX = 90;
            Scale = (float)(unit * 0.01);
        }

        // Whatever stands above the root bone goes into the bone and its keys. Without this a shared clip would
        // move the hips along the wrong axis.
        private static void FoldIntoRootBone(NodeContent input, BoneContent skeleton)
        {
            if (skeleton.Parent is not { } above || above.AbsoluteTransform == Matrix.Identity) return;
            Matrix fold = above.AbsoluteTransform;
            foreach (AnimationContent animation in skeleton.Animations.Values)
                if (animation.Channels.TryGetValue(skeleton.Name, out AnimationChannel keys))
                    foreach (AnimationKeyframe key in keys) key.Transform *= fold;
            above.Children.Remove(skeleton);
            skeleton.Transform *= fold;
            input.Transform = Matrix.Identity;
            input.Children.Add(skeleton);
        }

        private static bool IsFbx(string path) => string.Equals(Path.GetExtension(path), ".fbx", StringComparison.OrdinalIgnoreCase);

        // Turns the topmost node the file's clips animate (and everything below it) into bones. Null when nothing is animated.
        private static BoneContent PromoteAnimatedNodes(NodeContent input, string source, ContentProcessorContext context)
        {
            HashSet<string> animated;
            try
            {
                animated = FbxAnimationReader.AnimatedNodes(source);
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning(null, input.Identity, "Reading animated nodes with Assimp failed ({0}).", ex.Message);
                return null;
            }
            if (animated.Count == 0) return null;

            // Breadth first: the shallowest animated node is the root of the rig.
            var queue = new Queue<NodeContent>(input.Children);
            while (queue.Count > 0)
            {
                NodeContent node = queue.Dequeue();
                if (!animated.Contains(node.Name))
                {
                    foreach (NodeContent child in node.Children) queue.Enqueue(child);
                    continue;
                }
                NodeContentCollection siblings = node.Parent.Children;
                int index = siblings.IndexOf(node);
                siblings.RemoveAt(index);
                BoneContent root = ToBone(node);
                siblings.Insert(index, root);
                context.Logger.LogMessage("No skinned mesh: using the animated node '{0}' as the skeleton root.", root.Name);
                return root;
            }
            return null;
        }

        private static BoneContent ToBone(NodeContent node)
        {
            var bone = new BoneContent { Name = node.Name, Identity = node.Identity, Transform = node.Transform };
            foreach (KeyValuePair<string, AnimationContent> animation in node.Animations) bone.Animations.Add(animation.Key, animation.Value);
            foreach (KeyValuePair<string, object> data in node.OpaqueData) bone.OpaqueData.Add(data.Key, data.Value);
            List<NodeContent> children = node.Children.ToList();
            node.Children.Clear();
            foreach (NodeContent child in children) bone.Children.Add(ToBone(child));
            return bone;
        }

        // Clips go on the skeleton root so base.Process transforms them with the bones.
        private static void ReplaceAnimations(NodeContent input, BoneContent skeleton, string source, bool shortNames,
            ContentProcessorContext context)
        {
            Dictionary<string, AnimationContent> clips;
            try
            {
                var boneNames = MeshHelper.FlattenSkeleton(skeleton).Select(b => b.Name).ToList();
                clips = FbxAnimationReader.Read(source, boneNames, shortNames, context, input.Identity);
            }
            catch (Exception ex)
            {
                context.Logger.LogWarning(null, input.Identity, "Reading animations with Assimp failed ({0}); keeping the importer's clips.", ex.Message);
                return;
            }

            ClearAnimations(input);
            foreach (KeyValuePair<string, AnimationContent> clip in clips) skeleton.Animations.Add(clip.Key, clip.Value);
        }

        private static void ClearAnimations(NodeContent node)
        {
            node.Animations.Clear();
            foreach (NodeContent child in node.Children) ClearAnimations(child);
        }

        private static void FlattenMeshTransforms(NodeContent node, BoneContent skeleton)
        {
            if (node == skeleton) return;
            if (node is MeshContent mesh && node.Transform != Matrix.Identity)
            {
                Matrix absolute = mesh.AbsoluteTransform;
                MeshHelper.TransformScene(mesh, absolute);
                mesh.Transform = Matrix.Identity;
            }
            foreach (NodeContent child in node.Children) FlattenMeshTransforms(child, skeleton);
        }

        // Importers attach clips to the skeleton root, but some put them on other nodes.
        private static IEnumerable<KeyValuePair<string, AnimationContent>> CollectAnimations(NodeContent node)
        {
            foreach (KeyValuePair<string, AnimationContent> animation in node.Animations) yield return animation;
            foreach (NodeContent child in node.Children)
                foreach (KeyValuePair<string, AnimationContent> animation in CollectAnimations(child))
                    yield return animation;
        }

        private static ClipContent BuildClip(string name, AnimationContent animation, Dictionary<string, int> indexByName,
            ContentProcessorContext context, ContentIdentity identity)
        {
            var clip = new ClipContent { Name = name, Duration = (float)animation.Duration.TotalSeconds };
            foreach (KeyValuePair<string, AnimationChannel> channel in animation.Channels)
            {
                if (!indexByName.TryGetValue(channel.Key, out int boneIndex))
                {
                    context.Logger.LogWarning(null, identity, "Clip '{0}' animates '{1}', which is not a skeleton bone; ignored.", name, channel.Key);
                    continue;
                }

                var track = new TrackContent { BoneIndex = boneIndex };
                foreach (AnimationKeyframe key in channel.Value)
                {
                    key.Transform.Decompose(out Vector3 scale, out Quaternion rotation, out Vector3 translation);
                    track.Times.Add((float)key.Time.TotalSeconds);
                    track.Translations.Add(translation);
                    track.Rotations.Add(Quaternion.Normalize(rotation));
                    track.Scales.Add(scale);
                }
                if (track.Times.Count > 0) clip.Tracks.Add(track);
            }
            return clip;
        }
    }
}
