using System;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Components;

namespace Anvil.Models;

public partial class CharacterControllerComponentViewModel : ComponentViewModel
{
    [ObservableProperty] private double _maxContactRise = 1;
    [ObservableProperty] private double _groundProbe = 0.15;

    public CharacterControllerComponentViewModel(SceneObjectViewModel owner) : base(owner, CharacterControllerComponent.TypeId) { }

    partial void OnMaxContactRiseChanged(double value)
    {
        if (!double.IsFinite(value)) return;
        float rise = (float)Math.Max(value, 0);
        Push(c => ((CharacterControllerComponent)c).MaxContactRise = rise);
    }

    partial void OnGroundProbeChanged(double value)
    {
        if (!double.IsFinite(value)) return;
        float probe = (float)Math.Max(value, 0);
        Push(c => ((CharacterControllerComponent)c).GroundProbe = probe);
    }

    public override void Apply(GameComponent component, bool freezeFields)
    {
        base.Apply(component, freezeFields);
        if (freezeFields) return;
        var character = (CharacterControllerComponent)component;
        if (Math.Abs(MaxContactRise - character.MaxContactRise) > 0.0001) MaxContactRise = character.MaxContactRise;
        if (Math.Abs(GroundProbe - character.GroundProbe) > 0.0001) GroundProbe = character.GroundProbe;
    }
}
