using UnityEngine;

namespace FBTMod.Models;

internal sealed class FootPoseDefinition
{
    public Vector3 LeftPosition { get; set; }
    public Quaternion LeftRotation { get; set; }

    public Vector3 RightPosition { get; set; }
    public Quaternion RightRotation { get; set; }

    public float PositionMargin { get; set; } = 0.25f;
    public float RotationMargin { get; set; } = 45f;
}

internal sealed class FootPoseSequence
{
    public string? Name { get; set; }
    public List<FootPoseDefinition> Steps { get; set; } = [];

    public int CurrentStep { get; set; }
    public float LastStepTime { get; set; }
    public float MaxTimeBetweenSteps { get; set; } = 1.5f;

    public float LastTriggerTime { get; set; }
    public float Cooldown { get; set; } = 0.25f;

    public Action? OnStepCompleted { get; set; }
    public Action? OnSequenceCompleted { get; set; }
    public Action? OnSequenceFailed { get; set; }

    public bool WasInsideCurrentStep { get; set; }
}
