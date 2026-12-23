using System;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Components;
using Engine.Particles;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace Anvil.Models;

public partial class DismemberComponentViewModel : ComponentViewModel
{
    public static BreakEffect[] Effects { get; } = Enum.GetValues<BreakEffect>();

    [ObservableProperty] private int _piecesPerPart = 4;
    [ObservableProperty] private double _breakForce = 4;
    [ObservableProperty] private double _debrisLifetime = 8;
    [ObservableProperty] private double _fallBurstSpeed = 11;
    [ObservableProperty] private double _chainTime = 0.25;
    [ObservableProperty] private Color _interiorColor = Color.FromRgb(110, 10, 12);
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEffect))]
    private BreakEffect _effect = BreakEffect.Blood;
    [ObservableProperty] private Color _effectColor = ToAvalonia(BreakableComponent.BloodColor);
    [ObservableProperty] private double _effectAmount = 1;

    public bool HasEffect => Effect != BreakEffect.None;

    public DismemberComponentViewModel(SceneObjectViewModel owner) : base(owner, DismemberComponent.TypeId) { }

    partial void OnPiecesPerPartChanged(int value)
    {
        int pieces = Math.Clamp(value, 2, 12);
        Push(c => ((DismemberComponent)c).PiecesPerPart = pieces);
    }

    partial void OnBreakForceChanged(double value) => PushNumber(value, 0, 40, (d, v) => d.BreakForce = v);
    partial void OnDebrisLifetimeChanged(double value) => PushNumber(value, 0.1, 600, (d, v) => d.DebrisLifetime = v);
    partial void OnFallBurstSpeedChanged(double value) => PushNumber(value, 0, 200, (d, v) => d.FallBurstSpeed = v);
    partial void OnChainTimeChanged(double value) => PushNumber(value, 0, 5, (d, v) => d.ChainTime = v);
    partial void OnEffectAmountChanged(double value) => PushNumber(value, 0, 5, (d, v) => d.EffectAmount = v);

    partial void OnInteriorColorChanged(Color value)
    {
        var color = new XnaColor(value.R, value.G, value.B, (byte)255);
        Push(c => ((DismemberComponent)c).InteriorColor = color);
    }

    partial void OnEffectChanged(BreakEffect oldValue, BreakEffect newValue)
    {
        Push(c => ((DismemberComponent)c).Effect = newValue);
        if (!Owner.SuppressPush && EffectColor == DefaultColor(oldValue) && DefaultColor(newValue) is { } color) EffectColor = color;
    }

    partial void OnEffectColorChanged(Color value)
    {
        var color = new XnaColor(value.R, value.G, value.B, (byte)255);
        Push(c => ((DismemberComponent)c).EffectColor = color);
    }

    public override void Apply(GameComponent component, bool freezeFields)
    {
        base.Apply(component, freezeFields);
        if (freezeFields) return;
        var dismember = (DismemberComponent)component;
        static bool Differs(double shown, float value) => Math.Abs(shown - value) > 0.00001;
        if (PiecesPerPart != dismember.PiecesPerPart) PiecesPerPart = dismember.PiecesPerPart;
        if (Differs(BreakForce, dismember.BreakForce)) BreakForce = dismember.BreakForce;
        if (Differs(DebrisLifetime, dismember.DebrisLifetime)) DebrisLifetime = dismember.DebrisLifetime;
        if (Differs(FallBurstSpeed, dismember.FallBurstSpeed)) FallBurstSpeed = dismember.FallBurstSpeed;
        if (Differs(ChainTime, dismember.ChainTime)) ChainTime = dismember.ChainTime;
        if (Differs(EffectAmount, dismember.EffectAmount)) EffectAmount = dismember.EffectAmount;
        Color interior = ToAvalonia(dismember.InteriorColor);
        if (InteriorColor != interior) InteriorColor = interior;
        if (Effect != dismember.Effect) Effect = dismember.Effect;
        Color effectColor = ToAvalonia(dismember.EffectColor);
        if (EffectColor != effectColor) EffectColor = effectColor;
    }

    private void PushNumber(double value, double min, double max, Action<DismemberComponent, float> set)
    {
        if (!double.IsFinite(value)) return;
        float clamped = (float)Math.Clamp(value, min, max);
        Push(c => set((DismemberComponent)c, clamped));
    }

    private static Color? DefaultColor(BreakEffect effect) => effect switch
    {
        BreakEffect.Dust => ToAvalonia(BreakableComponent.DustColor),
        BreakEffect.Blood => ToAvalonia(BreakableComponent.BloodColor),
        _ => null,
    };

    private static Color ToAvalonia(XnaColor color) => Color.FromRgb(color.R, color.G, color.B);
}
