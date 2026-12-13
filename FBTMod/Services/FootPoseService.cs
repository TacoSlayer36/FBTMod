using FBTMod.Models;
using Il2CppRUMBLE.Tutorial.MoveLearning;
using RumbleModdingAPI.RMAPI;
using UnityEngine;
using AudioManager = Il2CppRUMBLE.Managers.AudioManager;

namespace FBTMod.Services;

internal sealed class FootPoseService(CalibrationService calibration)
{
    private readonly CalibrationService _calibration = calibration;
    private readonly List<FootPoseSequence> _customPoses = [];
    private readonly List<FootPoseDefinition> _currentRecordedPose = [];

    public void AddCurrentPose()
    {
        if (!_calibration.IsCalibrated)
        {
            Logger.Warning("Cannot save foot pose before FBT calibration.");
            return;
        }

        if (!_calibration.RuntimeTrackerTransforms.ContainsKey(TrackerRole.LeftFoot) ||
            !_calibration.RuntimeTrackerTransforms.ContainsKey(TrackerRole.RightFoot))
        {
            Logger.Warning("Cannot save foot pose without both foot trackers.");
            return;
        }

        _currentRecordedPose.Add(CreateFootPoseFromCurrentFeet());
    }

    public void SaveCurrentSequence(Func<string> moveName)
    {
        if (_currentRecordedPose.Count > 0)
        {
            var sequence = new FootPoseSequence
            {
                Name = moveName(),
                Steps = _currentRecordedPose.ToList(),
                OnStepCompleted = () =>
                {
                    Logger.Info("Triggered foot step");

                    var poseHitAudioCall = GameObjects.Gym.INTERACTABLES.PoseGhost.Ghost.GetGameObject().GetComponent<PoseGhost>().moveSuccessSFX;
                    AudioManager.instance.Play(poseHitAudioCall, FbtMod.LocalPlayer.Controller.PlayerVR.transform.position);
                },

                OnSequenceFailed = () =>
                {
                    Logger.Info("Foot step failed");

                    var poseHitAudioCall = GameObjects.Gym.INTERACTABLES.PoseGhost.Ghost.GetGameObject().GetComponent<PoseGhost>().moveTooLateSuccessSFX;
                    AudioManager.instance.Play(poseHitAudioCall, FbtMod.LocalPlayer.Controller.PlayerVR.transform.position);
                },

                OnSequenceCompleted = () =>
                {
                    Logger.Info("Foot sequence completed.");

                    var name = moveName();
                    var straightStack = FbtMod.LocalPlayer.Controller.PlayerProcessor.availableStacks.ToArray().FirstOrDefault(s => s.name == name);

                    if (straightStack == null)
                    {
                        Logger.Warning($"No move with the name {name} could be found. Did you type a matching rumble stack name?");
                        return;
                    }

                    FbtMod.LocalPlayer.Controller.PlayerProcessor.Execute(straightStack);
                }
            };

            _customPoses.Add(sequence);
            _currentRecordedPose.Clear();
        }
    }

    public void ClearPoses() => _customPoses.Clear();

    public void UpdateSequences()
    {
        foreach (var pose in _customPoses)
        {
            if (pose != null)
                UpdateFootPoseSequence(pose);
        }
    }

    private FootPoseDefinition CreateFootPoseFromCurrentFeet()
    {
        var root = FbtMod.LocalPlayer.Controller.PlayerVR.transform;

        var leftFoot = _calibration.RuntimeTrackerTransforms[TrackerRole.LeftFoot];
        var rightFoot = _calibration.RuntimeTrackerTransforms[TrackerRole.RightFoot];

        return new FootPoseDefinition
        {
            LeftPosition = root.InverseTransformPoint(leftFoot.Position),
            LeftRotation = Quaternion.Inverse(root.rotation) * leftFoot.Rotation,

            RightPosition = root.InverseTransformPoint(rightFoot.Position),
            RightRotation = Quaternion.Inverse(root.rotation) * rightFoot.Rotation,

            PositionMargin = 0.25f,
            RotationMargin = 45f
        };
    }

    private bool IsInsideFootPose(FootPoseDefinition pose)
    {
        var root = FbtMod.LocalPlayer.Controller.PlayerVR.transform;

        if (!_calibration.RuntimeTrackerTransforms.TryGetValue(TrackerRole.LeftFoot, out var leftFoot) ||
            !_calibration.RuntimeTrackerTransforms.TryGetValue(TrackerRole.RightFoot, out var rightFoot))
            return false;

        var leftPos = root.InverseTransformPoint(leftFoot.Position);
        var leftRot = Quaternion.Inverse(root.rotation) * leftFoot.Rotation;

        var rightPos = root.InverseTransformPoint(rightFoot.Position);
        var rightRot = Quaternion.Inverse(root.rotation) * rightFoot.Rotation;

        var leftPositionOk =
            Vector3.Distance(leftPos, pose.LeftPosition) <= pose.PositionMargin;

        var rightPositionOk =
            Vector3.Distance(rightPos, pose.RightPosition) <= pose.PositionMargin;

        var leftRotationOk =
            Quaternion.Angle(leftRot, pose.LeftRotation) <= pose.RotationMargin;

        var rightRotationOk =
            Quaternion.Angle(rightRot, pose.RightRotation) <= pose.RotationMargin;

        return leftPositionOk && rightPositionOk && leftRotationOk && rightRotationOk;
    }

    private void UpdateFootPoseSequence(FootPoseSequence sequence)
    {
        if (sequence == null || sequence.Steps.Count == 0)
            return;

        if (sequence.CurrentStep > 0 &&
            Time.time > sequence.LastStepTime + sequence.MaxTimeBetweenSteps)
        {
            ResetFootPoseSequence(sequence);
            sequence.OnSequenceFailed?.Invoke();
            return;
        }

        var currentStep = sequence.Steps[sequence.CurrentStep];
        var inside = IsInsideFootPose(currentStep);

        if (inside && !sequence.WasInsideCurrentStep)
        {
            sequence.LastStepTime = Time.time;
            sequence.CurrentStep++;
            sequence.WasInsideCurrentStep = true;
            sequence.OnStepCompleted?.Invoke();

            if (sequence.CurrentStep >= sequence.Steps.Count)
            {
                if (Time.time >= sequence.LastTriggerTime + sequence.Cooldown)
                {
                    sequence.LastTriggerTime = Time.time;
                    sequence.OnSequenceCompleted?.Invoke();
                }

                ResetFootPoseSequence(sequence);
                return;
            }

            sequence.WasInsideCurrentStep = IsInsideFootPose(sequence.Steps[sequence.CurrentStep]);
            return;
        }

        sequence.WasInsideCurrentStep = inside;
    }

    private void ResetFootPoseSequence(FootPoseSequence sequence)
    {
        sequence.CurrentStep = 0;
        sequence.LastStepTime = 0f;

        sequence.WasInsideCurrentStep = sequence.Steps.Count > 0 && IsInsideFootPose(sequence.Steps[0]);
    }
}
