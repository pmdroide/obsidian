using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Anvil.Models;
using Avalonia.Media;
using Engine.Editor;
using Engine.Components;
using System.Linq;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace Anvil.Services;

/// <summary>
/// Reconciles a snapshot list from the engine into the existing
/// <see cref="ObservableCollection{SceneObjectViewModel}"/> the UI binds to. Avoids
/// recreating VMs on each tick so XAML bindings stay alive and selection persists.
/// All write paths set <see cref="SceneObjectViewModel.SuppressPush"/> so VM setters
/// don't re-enqueue the values we just applied — that would create a feedback loop.
/// </summary>
public static class BridgeReconciler
{
    /// <summary>
    /// True while the user is editing a control inside the inspector
    /// (NumericUpDown / Slider / ColorPicker, or anything inside the inspector
    /// ScrollViewer). The reconciler skips snapshot writes to the currently
    /// selected object while this is true so that focus is not stolen mid-edit
    /// and sliders/color-pickers don't snap back to engine-side values.
    /// </summary>
    public static bool IsInspectorFocused;

    /// <summary>
    /// The currently selected engine id, supplied by MainWindowViewModel before
    /// each <see cref="Apply"/> call. Combined with <see cref="IsInspectorFocused"/>
    /// to identify which VM should have its fields frozen.
    /// </summary>
    public static int? SelectedEngineId;

    public static void Apply(
        IReadOnlyList<EditorObjectSnapshot> snapshot,
        ObservableCollection<SceneObjectViewModel> target,
        IEditorBridge bridge)
    {
        // Index existing VMs by engine id for O(N+M) reconciliation.
        var byId = new Dictionary<int, SceneObjectViewModel>(target.Count);
        for (int i = 0; i < target.Count; i++)
        {
            var vm = target[i];
            if (vm.EngineId.HasValue) byId[vm.EngineId.Value] = vm;
        }

        var seenIds = new HashSet<int>();
        // Update or insert
        for (int i = 0; i < snapshot.Count; i++)
        {
            var snap = snapshot[i];
            seenIds.Add(snap.Id);
            if (byId.TryGetValue(snap.Id, out var vm) && vm.Kind != snap.Kind)
            {
                // Same id now names a different object (scene swap): drop the old editors so
                // nothing bound to them can push into the new object.
                target.Remove(vm);
                vm = null;
            }
            if (vm == null)
            {
                vm = new SceneObjectViewModel { Id = "engine-" + snap.Id };
                vm.AttachBridge(bridge, snap.Id, snap.Kind);
                target.Add(vm);
            }
            CopySnapshotInto(vm, snap, bridge);
            ApplyBones(vm, snap.Bones, bridge);
        }

        // Remove anything no longer in the snapshot.
        for (int i = target.Count - 1; i >= 0; i--)
        {
            var vm = target[i];
            if (!vm.EngineId.HasValue) continue;
            if (!seenIds.Contains(vm.EngineId.Value)) target.RemoveAt(i);
        }
    }

    /// <summary>
    /// A skinned gameobject's Armature and bones as its children (Armature > root bone > ... in skeleton order).
    /// The tree is rebuilt only when the set of bones changes (another model); otherwise the existing view models
    /// are updated so expansion and selection stay.
    /// </summary>
    private static void ApplyBones(SceneObjectViewModel owner, IReadOnlyList<BoneSnapshot>? bones, IEditorBridge bridge)
    {
        if (bones == null || bones.Count == 0)
        {
            if (owner.Children.Count > 0) owner.Children.Clear();
            return;
        }

        var existing = new Dictionary<int, SceneObjectViewModel>();
        CollectBones(owner.Children, existing);
        bool same = existing.Count == bones.Count;
        for (int i = 0; same && i < bones.Count; i++) same = existing.ContainsKey(bones[i].Id);
        if (!same)
        {
            owner.Children.Clear();
            existing.Clear();
            var byIndex = new Dictionary<int, SceneObjectViewModel>();
            foreach (var bone in bones) // parents come first
            {
                var vm = new SceneObjectViewModel { Id = "engine-" + bone.Id, IsExpanded = false };
                vm.AttachBridge(bridge, bone.Id, EditorObjectKind.Bone);
                var siblings = byIndex.TryGetValue(bone.ParentIndex, out var parent) ? parent.Children : owner.Children;
                siblings.Add(vm);
                byIndex[bone.Index] = vm;
                existing[bone.Id] = vm;
            }
        }

        foreach (var bone in bones)
        {
            var vm = existing[bone.Id];
            bool freezeFields = IsInspectorFocused && SelectedEngineId == bone.Id;
            vm.BeginSuppressPush();
            try
            {
                if (vm.Name != bone.Name) vm.Name = bone.Name;
                var type = bone.Index < 0 ? SceneObjectType.Armature : SceneObjectType.Bone;
                if (vm.Type != type) vm.Type = type;
                if (vm.Visible != owner.Visible) vm.Visible = owner.Visible;
                if (vm.IsPosed != bone.IsPosed) vm.IsPosed = bone.IsPosed;
                if (freezeFields) continue;
                SetIfChanged(v => vm.PositionX = v, vm.PositionX, bone.Position.X);
                SetIfChanged(v => vm.PositionY = v, vm.PositionY, bone.Position.Y);
                SetIfChanged(v => vm.PositionZ = v, vm.PositionZ, bone.Position.Z);
                var (rx, ry, rz) = RotationConversion.MatrixToEuler(bone.Rotation);
                SetIfChanged(v => vm.RotationX = v, vm.RotationX, rx);
                SetIfChanged(v => vm.RotationY = v, vm.RotationY, ry);
                SetIfChanged(v => vm.RotationZ = v, vm.RotationZ, rz);
            }
            finally
            {
                vm.EndSuppressPush();
            }
        }
    }

    private static void CollectBones(IEnumerable<SceneObjectViewModel> list, Dictionary<int, SceneObjectViewModel> result)
    {
        foreach (var vm in list)
        {
            if (vm.Kind == EditorObjectKind.Bone && vm.EngineId is int id) result[id] = vm;
            CollectBones(vm.Children, result);
        }
    }

    // Epsilon for float-precision compares. NumericUpDown re-renders/loses focus
    // on every Value change notification — even when the snapshot delivers what
    // is effectively the same number with one bit of float noise. Skip writes
    // smaller than this so the user can keep typing without losing focus.
    private const double FloatEpsilon = 1e-4;

    private static bool SameOverrides(IReadOnlyList<string>? a, IReadOnlyList<string>? b) =>
        a == null ? b == null : b != null && a.SequenceEqual(b);

    private static void SetIfChanged(Action<double> setter, double current, double next)
    {
        if (Math.Abs(current - next) > FloatEpsilon) setter(next);
    }

    private static void CopySnapshotInto(SceneObjectViewModel vm, EditorObjectSnapshot snap, IEditorBridge bridge)
    {
        // Freeze numeric writes for the selected object while the inspector has
        // focus — otherwise engine-side jitter (physics, gizmo, camera follow)
        // overwrites whatever the user is mid-typing/dragging.
        bool freezeFields = IsInspectorFocused
            && vm.EngineId is int eid
            && SelectedEngineId is int sel
            && eid == sel;

        vm.BeginSuppressPush();
        try
        {
            if (vm.Name != snap.Name) vm.Name = snap.Name;
            var newObjectType = MapKindToType(snap.Kind);
            if (vm.Type != newObjectType) vm.Type = newObjectType;
            if (vm.Visible != snap.IsEnabled) vm.Visible = snap.IsEnabled;
            vm.ApplyClassifications(bridge.Classifications);
            if (vm.Tag != snap.Tag) vm.Tag = snap.Tag;
            if (vm.Layer != snap.Layer) vm.Layer = snap.Layer;
            if (vm.Role != snap.Role) vm.Role = snap.Role;
            if (vm.RoleName != snap.RoleName) vm.RoleName = snap.RoleName;
            if (vm.Persistent != snap.IsPersistent) vm.Persistent = snap.IsPersistent;
            if (vm.LightmapStatic != snap.LightmapStatic) vm.LightmapStatic = snap.LightmapStatic;
            if (snap.Kind == EditorObjectKind.BasicEntity) SetIfChanged(v => vm.LightmapScale = v, vm.LightmapScale, snap.LightmapScale);
            if (vm.DecalTexture != snap.DecalTexture) vm.DecalTexture = snap.DecalTexture;
            if (vm.PrefabPath != snap.PrefabPath) vm.PrefabPath = snap.PrefabPath;
            vm.IsFromMap = snap.MapNode != null;
            if (vm.PrefabMissing != snap.PrefabMissing) vm.PrefabMissing = snap.PrefabMissing;
            // Only the selected instance carries its overrides; keep the list while it is unchanged.
            if (!SameOverrides(vm.PrefabOverrides, snap.PrefabOverrides)) vm.PrefabOverrides = snap.PrefabOverrides;

            // Structural changes must reconcile even while the Add Component menu has focus.
            var componentIds = snap.Components.Select(c => (c.Type, c.InstanceId)).ToHashSet();
            for (int i = vm.Components.Count - 1; i >= 0; i--)
                if (!componentIds.Contains((vm.Components[i].TypeId, vm.Components[i].InstanceId))) vm.Components.RemoveAt(i);
            foreach (var record in snap.Components)
            {
                var editor = vm.Components.FirstOrDefault(c => c.TypeId == record.Type && c.InstanceId == record.InstanceId);
                bool added = editor == null;
                if (added)
                {
                    editor = ComponentEditorRegistry.Create(record.Type, vm);
                    if (editor == null) continue;
                    vm.Components.Add(editor);
                }
                var component = ComponentRegistry.Restore(record);
                if (component != null) editor!.Apply(component, freezeFields && !added);
            }

            if (!freezeFields)
            {
                SetIfChanged(v => vm.PositionX = v, vm.PositionX, snap.Position.X);
                SetIfChanged(v => vm.PositionY = v, vm.PositionY, snap.Position.Y);
                SetIfChanged(v => vm.PositionZ = v, vm.PositionZ, snap.Position.Z);

                var (rx, ry, rz) = RotationConversion.MatrixToEuler(snap.Rotation);
                SetIfChanged(v => vm.RotationX = v, vm.RotationX, rx);
                SetIfChanged(v => vm.RotationY = v, vm.RotationY, ry);
                SetIfChanged(v => vm.RotationZ = v, vm.RotationZ, rz);

                SetIfChanged(v => vm.ScaleX = v, vm.ScaleX, snap.Scale.X);
                SetIfChanged(v => vm.ScaleY = v, vm.ScaleY, snap.Scale.Y);
                SetIfChanged(v => vm.ScaleZ = v, vm.ScaleZ, snap.Scale.Z);
            }

            // Light
            if (snap.Light.HasValue)
            {
                var l = snap.Light.Value;
                vm.Light ??= new LightInfo();
                vm.Light.AttachToParent(vm);
                if (!freezeFields)
                {
                    var newType = l.IsDirectional ? LightType.Directional : l.IsSpot ? LightType.Spot : LightType.Point;
                    if (vm.Light.Type != newType) vm.Light.Type = newType;
                    var newColor = FromXnaColor(l.Color);
                    if (vm.Light.Color != newColor) vm.Light.Color = newColor;
                    SetIfChanged(v => vm.Light.Intensity = v, vm.Light.Intensity, l.Intensity);
                    SetIfChanged(v => vm.Light.Radius = v, vm.Light.Radius, l.Radius);
                    if (vm.Light.CastShadows != l.CastShadows) vm.Light.CastShadows = l.CastShadows;
                    SetIfChanged(v => vm.Light.ShadowResolution = v, vm.Light.ShadowResolution, l.ShadowResolution);
                    if (vm.Light.StaticShadows != l.StaticShadows) vm.Light.StaticShadows = l.StaticShadows;
                    if (vm.Light.BakedShadows != l.BakedShadows) vm.Light.BakedShadows = l.BakedShadows;
                    SetIfChanged(v => vm.Light.SourceRadius = v, vm.Light.SourceRadius, l.SourceRadius);
                    SetIfChanged(v => vm.Light.SourceLength = v, vm.Light.SourceLength, l.SourceLength);
                    string cookie = l.CookiePath ?? "";
                    if (vm.Light.CookiePath != cookie) vm.Light.CookiePath = cookie;
                    if (l.IsDirectional)
                    {
                        SetIfChanged(v => vm.Light.CascadeCount = v, vm.Light.CascadeCount, l.CascadeCount);
                        SetIfChanged(v => vm.Light.ShadowDistance = v, vm.Light.ShadowDistance, l.ShadowDistance);
                        SetIfChanged(v => vm.Light.SplitLambda = v, vm.Light.SplitLambda, l.SplitLambda);
                    }
                    if (l.IsSpot)
                    {
                        SetIfChanged(v => vm.Light.SpotAngle = v, vm.Light.SpotAngle, l.SpotAngle);
                        SetIfChanged(v => vm.Light.InnerSpotAngle = v, vm.Light.InnerSpotAngle, l.InnerSpotAngle);
                    }
                }
            }
            else if (!freezeFields)
            {
                vm.Light = null;
            }

            // Camera info — only Camera kind shows the camera expander.
            if (snap.Kind == EditorObjectKind.Camera)
            {
                vm.Camera ??= new CameraInfo();
            }
            else if (!freezeFields)
            {
                vm.Camera = null;
            }
        }
        finally
        {
            vm.EndSuppressPush();
        }
    }

    private static SceneObjectType MapKindToType(EditorObjectKind kind) => kind switch
    {
        EditorObjectKind.BasicEntity => SceneObjectType.Mesh,
        EditorObjectKind.PointLight => SceneObjectType.Light,
        EditorObjectKind.SpotLight => SceneObjectType.Light,
        EditorObjectKind.DirectionalLight => SceneObjectType.Light,
        EditorObjectKind.Camera => SceneObjectType.Camera,
        EditorObjectKind.Decal => SceneObjectType.Mesh,
        _ => SceneObjectType.Empty,
    };

    internal static Color FromVector3(Microsoft.Xna.Framework.Vector3 v)
    {
        byte r = (byte)System.Math.Clamp((int)(v.X * 255f), 0, 255);
        byte g = (byte)System.Math.Clamp((int)(v.Y * 255f), 0, 255);
        byte b = (byte)System.Math.Clamp((int)(v.Z * 255f), 0, 255);
        return Color.FromRgb(r, g, b);
    }

    private static Color FromXnaColor(XnaColor c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public static XnaColor ToXnaColor(Color c) => new XnaColor(c.R, c.G, c.B, c.A);

    public static Microsoft.Xna.Framework.Vector3 ToVector3(Color c)
        => new Microsoft.Xna.Framework.Vector3(c.R / 255f, c.G / 255f, c.B / 255f);
}
