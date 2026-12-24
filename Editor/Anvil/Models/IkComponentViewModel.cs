using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Engine.Components;

namespace Anvil.Models;

public partial class IkComponentViewModel : ComponentViewModel
{
    [ObservableProperty] private double _blendTime = 0.2;
    public ObservableCollection<IkGoalViewModel> Goals { get; } = new();
    public IRelayCommand<string> AddGoalCommand { get; }

    // Set while Apply rebuilds or refreshes the rows, whose setters would otherwise push them back.
    private bool _applying;

    public IkComponentViewModel(SceneObjectViewModel owner) : base(owner, IkComponent.TypeId)
    {
        AddGoalCommand = new RelayCommand<string>(kind =>
        {
            Goals.Add(new IkGoalViewModel(this, new IkGoal { Kind = Enum.Parse<IkGoalKind>(kind!) }));
            PushGoals();
        });
    }

    partial void OnBlendTimeChanged(double value)
    {
        if (!double.IsFinite(value)) return;
        float blend = (float)Math.Max(value, 0);
        Push(c => ((IkComponent)c).BlendTime = blend);
    }

    internal void RemoveGoal(IkGoalViewModel goal)
    {
        if (Goals.Remove(goal)) PushGoals();
    }

    /// <summary>Sends the whole goal list.</summary>
    internal void PushGoals()
    {
        if (_applying) return;
        var goals = Goals.Select(g => g.ToGoal()).ToList();
        Push(c => ((IkComponent)c).Goals = goals);
    }

    public override void Apply(GameComponent component, bool freezeFields)
    {
        base.Apply(component, freezeFields);
        if (freezeFields) return;
        var ik = (IkComponent)component;
        if (Math.Abs(BlendTime - ik.BlendTime) > 0.0001) BlendTime = ik.BlendTime;
        var goals = ik.Goals ?? new List<IkGoal>();
        _applying = true;
        try
        {
            if (goals.Count != Goals.Count || goals.Where((g, i) => g.Kind != Goals[i].Kind).Any())
            {
                Goals.Clear();
                foreach (var goal in goals) Goals.Add(new IkGoalViewModel(this, goal ?? new IkGoal()));
                return;
            }
            // Same rows: update in place so a focused field keeps its control.
            for (int i = 0; i < goals.Count; i++) Goals[i].Apply(goals[i] ?? new IkGoal());
        }
        finally
        {
            _applying = false;
        }
    }
}

/// <summary>One goal of the Inverse Kinematics component.</summary>
public partial class IkGoalViewModel : ObservableObject
{
    private readonly IkComponentViewModel _parent;
    private IkGoal _goal = new();
    [ObservableProperty] private string _bone = "";
    [ObservableProperty] private string _target = "";
    [ObservableProperty] private double _weight = 1;
    [ObservableProperty] private double _stepHeight = 0.35;
    [ObservableProperty] private double _soleHeight;
    [ObservableProperty] private bool _turnFeet = true;
    [ObservableProperty] private bool _lowerHips = true;
    [ObservableProperty] private double _maxAngle = 70;
    [ObservableProperty] private double _spineShare = 0.3;
    public IRelayCommand RemoveCommand { get; }
    private bool _applying;

    public IkGoalKind Kind => _goal.Kind;
    public string Title => Kind == IkGoalKind.LookAt ? "Look At" : Kind.ToString();
    public bool IsFeet => Kind == IkGoalKind.Feet;
    public bool IsLookAt => Kind == IkGoalKind.LookAt;
    public bool HasTarget => Kind != IkGoalKind.Feet;
    public string BoneHint => Kind switch { IkGoalKind.Feet => "Every foot", IkGoalKind.LookAt => "The head", _ => "RightHand" };

    public IkGoalViewModel(IkComponentViewModel parent, IkGoal goal)
    {
        _parent = parent;
        RemoveCommand = new RelayCommand(() => _parent.RemoveGoal(this));
        Apply(goal);
    }

    internal IkGoal ToGoal()
    {
        IkGoal goal = _goal.Clone();
        goal.Bone = Bone?.Trim() ?? "";
        goal.Target = Target?.Trim() ?? "";
        goal.Weight = Number(Weight, goal.Weight);
        goal.StepHeight = Number(StepHeight, goal.StepHeight);
        goal.SoleHeight = Number(SoleHeight, goal.SoleHeight);
        goal.TurnFeet = TurnFeet;
        goal.LowerHips = LowerHips;
        goal.MaxAngle = Number(MaxAngle, goal.MaxAngle);
        goal.SpineShare = Number(SpineShare, goal.SpineShare);
        return goal;
    }

    private static float Number(double value, float otherwise) => double.IsFinite(value) ? (float)value : otherwise;

    internal void Apply(IkGoal goal)
    {
        _applying = true;
        try
        {
            _goal = goal.Clone();
            Bone = goal.Bone ?? "";
            Target = goal.Target ?? "";
            // Floats come back as slightly different doubles: only real changes move a control.
            if (Math.Abs(Weight - goal.Weight) > 0.0001) Weight = goal.Weight;
            if (Math.Abs(StepHeight - goal.StepHeight) > 0.0001) StepHeight = goal.StepHeight;
            if (Math.Abs(SoleHeight - goal.SoleHeight) > 0.0001) SoleHeight = goal.SoleHeight;
            TurnFeet = goal.TurnFeet;
            LowerHips = goal.LowerHips;
            if (Math.Abs(MaxAngle - goal.MaxAngle) > 0.0001) MaxAngle = goal.MaxAngle;
            if (Math.Abs(SpineShare - goal.SpineShare) > 0.0001) SpineShare = goal.SpineShare;
        }
        finally
        {
            _applying = false;
        }
    }

    partial void OnBoneChanged(string value) => Changed();
    partial void OnTargetChanged(string value) => Changed();
    partial void OnWeightChanged(double value) => Changed();
    partial void OnStepHeightChanged(double value) => Changed();
    partial void OnSoleHeightChanged(double value) => Changed();
    partial void OnTurnFeetChanged(bool value) => Changed();
    partial void OnLowerHipsChanged(bool value) => Changed();
    partial void OnMaxAngleChanged(double value) => Changed();
    partial void OnSpineShareChanged(double value) => Changed();

    private void Changed()
    {
        if (!_applying) _parent.PushGoals();
    }
}
