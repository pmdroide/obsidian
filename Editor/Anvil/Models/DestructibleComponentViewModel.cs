using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Components;
using Engine.Destruction;
using Engine.Recources;
using Engine.Voxels;

namespace Anvil.Models;

public partial class DestructibleComponentViewModel : ComponentViewModel
{
    public static DestructibleSource[] Sources { get; } = Enum.GetValues<DestructibleSource>();
    public static DestructibleAnchor[] Anchors { get; } = Enum.GetValues<DestructibleAnchor>();
    public static VoxelBlock[] Materials { get; } = Enum.GetValues<VoxelBlock>().Where(b => b != VoxelBlock.Air).ToArray();

    public static List<string> StructureNames
    {
        get
        {
            var names = new List<string>();
            foreach (string root in new[] { GameInfo.SourceContentRoot, System.IO.Path.Combine(AppContext.BaseDirectory, "Content") })
                if (!string.IsNullOrEmpty(root))
                    foreach (string name in StructureFile.List(root))
                        if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFile), nameof(IsModel))]
    private DestructibleSource _source = DestructibleSource.StructureFile;
    [ObservableProperty] private string _structure = "";
    [ObservableProperty] private VoxelBlock _material = VoxelBlock.Concrete;
    [ObservableProperty] private double _voxelSize = 0.2;
    [ObservableProperty] private DestructibleAnchor _anchor = DestructibleAnchor.Bottom;
    [ObservableProperty] private bool _collapse = true;
    [ObservableProperty] private double _strengthScale = 1;
    [ObservableProperty] private double _toughnessScale = 1;
    [ObservableProperty] private double _dustAmount = 1;
    [ObservableProperty] private double _effectsScale = 1;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _errorText = "";

    public bool IsFile => Source == DestructibleSource.StructureFile;
    public bool IsModel => Source == DestructibleSource.FromModel;
    public bool HasError => !string.IsNullOrEmpty(ErrorText);

    public DestructibleComponentViewModel(SceneObjectViewModel owner) : base(owner, DestructibleComponent.TypeId) { }

    partial void OnSourceChanged(DestructibleSource value) => Push(c => ((DestructibleComponent)c).Source = value);
    partial void OnStructureChanged(string value) => Push(c => ((DestructibleComponent)c).Structure = value ?? "");
    partial void OnMaterialChanged(VoxelBlock value) => Push(c => ((DestructibleComponent)c).Material = value);
    partial void OnAnchorChanged(DestructibleAnchor value) => Push(c => ((DestructibleComponent)c).Anchor = value);
    partial void OnCollapseChanged(bool value) => Push(c => ((DestructibleComponent)c).Collapse = value);
    partial void OnVoxelSizeChanged(double value) => PushNumber(value, 0.1, 0.5, (d, v) => d.VoxelSize = v);
    partial void OnStrengthScaleChanged(double value) => PushNumber(value, 0.05, 100, (d, v) => d.StrengthScale = v);
    partial void OnToughnessScaleChanged(double value) => PushNumber(value, 0, 100, (d, v) => d.ToughnessScale = v);
    partial void OnDustAmountChanged(double value) => PushNumber(value, 0, 5, (d, v) => d.DustAmount = v);
    partial void OnEffectsScaleChanged(double value) => PushNumber(value, 0, 2, (d, v) => d.EffectsScale = v);

    public override void Apply(GameComponent component, bool freezeFields)
    {
        base.Apply(component, freezeFields);
        var d = (DestructibleComponent)component;
        string error = d.Error ?? "";
        if (ErrorText != error) ErrorText = error;
        if (freezeFields) return;
        static bool Differs(double shown, float value) => Math.Abs(shown - value) > 0.00001;
        if (Source != d.Source) Source = d.Source;
        if (Structure != (d.Structure ?? "")) Structure = d.Structure ?? "";
        if (Material != d.Material) Material = d.Material;
        if (Anchor != d.Anchor) Anchor = d.Anchor;
        if (Collapse != d.Collapse) Collapse = d.Collapse;
        if (Differs(VoxelSize, d.VoxelSize)) VoxelSize = d.VoxelSize;
        if (Differs(StrengthScale, d.StrengthScale)) StrengthScale = d.StrengthScale;
        if (Differs(ToughnessScale, d.ToughnessScale)) ToughnessScale = d.ToughnessScale;
        if (Differs(DustAmount, d.DustAmount)) DustAmount = d.DustAmount;
        if (Differs(EffectsScale, d.EffectsScale)) EffectsScale = d.EffectsScale;
    }

    private void PushNumber(double value, double min, double max, Action<DestructibleComponent, float> set)
    {
        if (!double.IsFinite(value)) return;
        float clamped = (float)Math.Clamp(value, min, max);
        Push(c => set((DestructibleComponent)c, clamped));
    }
}
