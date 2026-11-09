using System.Collections;
using FBTMod.IK;
using FBTMod.Models;
using MelonLoader;
using RumbleModdingAPI.RMAPI;
using UnityEngine;

namespace FBTMod.Services;

internal sealed class CalibrationService(OpenVrService openVr, SkeletonService skeleton)
{
    private readonly OpenVrService _openVr = openVr;
    private readonly SkeletonService _skeleton = skeleton;

    public bool IsCalibrated { get; private set; }
    public bool IsCalibrating { get; private set; }

    public Dictionary<TrackerRole, TrackerCalibration> TrackerOffsets { get; } = [];
    public Dictionary<TrackerRole, TrackerPose> RuntimeTrackerTransforms { get; private set; } = [];

    public LegIKSolver? LeftLegSolver { get; private set; }
    public LegIKSolver? RightLegSolver { get; private set; }

    public void Reset()
    {
        TrackerOffsets.Clear();
        RuntimeTrackerTransforms.Clear();

        IsCalibrating = false;
        IsCalibrated = false;

        LeftLegSolver = null;
        RightLegSolver = null;
    }

    public void StartCalibration()
    {
        if (!IsCalibrating)
            MelonCoroutines.Start(Calibration());
    }

    private IEnumerator Calibration()
    {
        static bool AreBothTriggersPressed()
        {
            return Calls.ControllerMap.LeftController.GetTrigger() > 0.75f &&
                   Calls.ControllerMap.RightController.GetTrigger() > 0.75f;
        }

        IsCalibrating = true;
        IsCalibrated = false;

        _skeleton.EnsureReferenceSkeleton();

        _skeleton.ToggleTPose(FbtMod.LocalPlayer.Controller, true);

        yield return null;

        while (AreBothTriggersPressed())
            yield return null;

        while (!AreBothTriggersPressed())
            yield return null;

        // Player is (hopefully) matching T-Pose, calibrate.

        CreateCalibrationTargets();

        if (!AssignNearestTrackers())
        {
            _skeleton.ToggleTPose(FbtMod.LocalPlayer.Controller, false);
            IsCalibrating = false;
            yield break;
        }

        if (!CreateLegSolvers())
        {
            _skeleton.ToggleTPose(FbtMod.LocalPlayer.Controller, false);
            IsCalibrating = false;
            yield break;
        }

        _skeleton.ToggleTPose(FbtMod.LocalPlayer.Controller, false);

        ToggleVrikLegSolving(false);

        IsCalibrating = false;
        IsCalibrated = true;
    }

    // Builds target calibration points based on the current pose of the player (should be T-Pose when ran)
    private void CreateCalibrationTargets()
    {
        var animator = FbtMod.LocalPlayer.Controller.PlayerAnimator.animator;

        var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        var chest = animator.GetBoneTransform(HumanBodyBones.Chest);

        var leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        var rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        var leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        var rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        var bendForward = animator.transform.forward;

        var hipTarget = new TrackerPose
        {
            Position = hips.position,
            Rotation = hips.rotation
        };

        var chestTarget = new TrackerPose
        {
            Position = chest.position,
            Rotation = chest.rotation
        };

        var leftKneeTarget = new TrackerPose
        {
            Position = leftLowerLeg.position + (bendForward * 0.05f),
            Rotation = leftLowerLeg.rotation
        };

        var rightKneeTarget = new TrackerPose
        {
            Position = rightLowerLeg.position + (bendForward * 0.05f),
            Rotation = rightLowerLeg.rotation
        };

        var leftFootTarget = new TrackerPose
        {
            Position = leftFoot.position,
            Rotation = leftFoot.rotation
        };

        var rightFootTarget = new TrackerPose
        {
            Position = rightFoot.position,
            Rotation = rightFoot.rotation
        };

        RuntimeTrackerTransforms = new Dictionary<TrackerRole, TrackerPose>()
        {
            { TrackerRole.Chest, chestTarget },
            { TrackerRole.Hips, hipTarget },
            { TrackerRole.LeftFoot, leftFootTarget },
            { TrackerRole.RightFoot, rightFootTarget },
            { TrackerRole.LeftKnee, leftKneeTarget },
            { TrackerRole.RightKnee, rightKneeTarget }
        };
    }

    private bool AssignNearestTrackers()
    {
        TrackerOffsets.Clear();

        var trackers = _openVr.Trackers;
        var root = FbtMod.LocalPlayer.Controller.PlayerVR.transform;
        var available = trackers.Keys.ToList();

        if (available.Count < 6)
        {
            Logger.Error($"Not enough trackers for full calibration. Found {trackers.Count}, expected 6.");
            return false;
        }

        foreach (var pair in RuntimeTrackerTransforms)
        {
            var role = pair.Key;
            var target = pair.Value;

            uint bestIndex = 0;
            var bestDistance = float.MaxValue;
            var found = false;

            foreach (var index in available)
            {
                var dist = Vector3.Distance(trackers[index].Position, target.Position);

                if (dist < bestDistance)
                {
                    bestDistance = dist;
                    bestIndex = index;
                    found = true;
                }
            }

            if (!found)
            {
                Logger.Warning($"Could not find tracker for {role}.");
                continue;
            }

            available.Remove(bestIndex);

            var localTrackerPos = root.InverseTransformPoint(trackers[bestIndex].Position);
            var localTargetPos = root.InverseTransformPoint(target.Position);

            var localTrackerRot = RotationHelpers.ToLocalRotation(root, trackers[bestIndex].Rotation);
            var localTargetRot = RotationHelpers.ToLocalRotation(root, target.Rotation);

            TrackerOffsets[role] = new TrackerCalibration
            {
                DeviceIndex = bestIndex,
                Offset = new TrackerPose
                {
                    Position = localTargetPos - localTrackerPos,
                    Rotation = Quaternion.Inverse(localTrackerRot) * localTargetRot
                }
            };

            Logger.Info($"{role} assigned to tracker {bestIndex}, distance {bestDistance:F3}");
        }

        var hasMinimum =
            TrackerOffsets.ContainsKey(TrackerRole.Hips) &&
            TrackerOffsets.ContainsKey(TrackerRole.Chest) &&
            TrackerOffsets.ContainsKey(TrackerRole.LeftFoot) &&
            TrackerOffsets.ContainsKey(TrackerRole.RightFoot) &&
            TrackerOffsets.ContainsKey(TrackerRole.LeftKnee) &&
            TrackerOffsets.ContainsKey(TrackerRole.RightKnee);

        if (!hasMinimum)
        {
            Logger.Error("Calibration failed: missing required trackers.");
            return false;
        }

        return true;
    }

    private bool CreateLegSolvers()
    {
        var animator = FbtMod.LocalPlayer.Controller.PlayerAnimator.animator;

        var leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        var leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        var leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);

        var rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        var rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        var rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        if (!RuntimeTrackerTransforms.TryGetValue(TrackerRole.LeftFoot, out var leftFootTarget) ||
            !RuntimeTrackerTransforms.TryGetValue(TrackerRole.RightFoot, out var rightFootTarget) ||
            !RuntimeTrackerTransforms.TryGetValue(TrackerRole.LeftKnee, out var leftKneeHint) ||
            !RuntimeTrackerTransforms.TryGetValue(TrackerRole.RightKnee, out var rightKneeHint))
        {
            Logger.Error("Could not create custom leg solvers. Missing FBT targets.");
            return false;
        }

        var defaultBendDir = animator.transform.forward;

        LeftLegSolver = new LegIKSolver(
            leftUpperLeg,
            leftLowerLeg,
            leftFoot,
            leftFootTarget,
            leftKneeHint,
            defaultBendDir
        );

        RightLegSolver = new LegIKSolver(
            rightUpperLeg,
            rightLowerLeg,
            rightFoot,
            rightFootTarget,
            rightKneeHint,
            defaultBendDir
        );

        LeftLegSolver.Weight = 1f;
        RightLegSolver.Weight = 1f;

        Logger.Info("Leg solvers created.");
        return true;
    }

    private static void ToggleVrikLegSolving(bool toggle)
    {
        var ik = FbtMod.LocalPlayer.Controller.PlayerIK.VrIK;
        var value = toggle ? 1f : 0f;

        ik.solver.leftLeg.positionWeight = value;
        ik.solver.rightLeg.positionWeight = value;

        ik.solver.leftLeg.rotationWeight = value;
        ik.solver.rightLeg.rotationWeight = value;

        ik.solver.leftLeg.bendGoalWeight = value;
        ik.solver.rightLeg.bendGoalWeight = value;
    }
}
