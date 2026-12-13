using FBTMod.IK;
using FBTMod.Models;
using Il2CppRUMBLE.Managers;
using Il2CppRUMBLE.Players;
using RumbleRelay.Protocol;
using UnityEngine;

namespace FBTMod.Networking;

internal sealed class RemoteBody
{
    private const float StaleSeconds = 1f;
    private const float Smoothing = 20f;
    private const int LegSolveIterations = 3;

    private readonly PlayerController _controller;
    private readonly Transform _hips;
    private readonly Transform _chest;
    private readonly LegIKSolver _leftLeg;
    private readonly LegIKSolver _rightLeg;

    private readonly Dictionary<TrackerSlot, TrackerPose> _target = [];
    private readonly Dictionary<TrackerSlot, TrackerPose> _shown = [];

    private readonly TrackerPose _leftFoot = NewPose();
    private readonly TrackerPose _rightFoot = NewPose();
    private readonly TrackerPose _leftKnee = NewPose();
    private readonly TrackerPose _rightKnee = NewPose();

    private float _lastReceived;

    private RemoteBody(PlayerController controller, Animator animator)
    {
        _controller = controller;
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _chest = animator.GetBoneTransform(HumanBodyBones.Chest);

        var bendDir = animator.transform.forward;
        _leftLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftFoot),
            _leftFoot, _leftKnee, bendDir);
        _rightLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.RightUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.RightFoot),
            _rightFoot, _rightKnee, bendDir);

        VrikLegs.SetEnabled(controller, false);
    }

    public int ActorNumber { get; private init; }

    public static RemoteBody? TryCreate(int actorNumber)
    {
        var controller = PlayerManager.instance?.GetPlayerByActorNo(actorNumber)?.Controller;
        if (controller == null || controller.PlayerAnimator?.animator == null)
            return null;

        Logger.Debug($"FBT: driving body of Photon actor {actorNumber}");
        return new RemoteBody(controller, controller.PlayerAnimator.animator) { ActorNumber = actorNumber };
    }

    public void Receive(PoseFrame frame, float now)
    {
        foreach (var (_, slot) in PoseMapping.Roles)
        {
            if (!frame.Has(slot))
                continue;

            var position = frame.Positions[(int)slot].ToUnity();
            var rotation = frame.Rotations[(int)slot].ToUnity();

            if (!_target.TryGetValue(slot, out var target))
            {
                _target[slot] = target = NewPose();
                _shown[slot] = new TrackerPose { Position = position, Rotation = rotation };
            }

            target.Position = position;
            target.Rotation = rotation;
        }

        _lastReceived = now;
    }

    public bool Apply(float deltaTime, float now)
    {
        if (!IsAlive)
            return false;

        if (now - _lastReceived > StaleSeconds)
        {
            Release();
            return false;
        }

        var root = _controller.PlayerVR.transform;
        var t = 1f - Mathf.Exp(-Smoothing * deltaTime);

        foreach (var (slot, target) in _target)
        {
            var shown = _shown[slot];
            shown.Position = Vector3.Lerp(shown.Position, target.Position, t);
            shown.Rotation = Quaternion.Slerp(shown.Rotation, target.Rotation, t);
        }

        if (_shown.TryGetValue(TrackerSlot.Hips, out var hips))
        {
            _hips.position = root.TransformPoint(hips.Position);
            _hips.rotation = RotationHelpers.ToWorldRotation(root, hips.Rotation);
        }

        if (_shown.TryGetValue(TrackerSlot.Chest, out var chest))
            _chest.rotation = RotationHelpers.ToWorldRotation(root, chest.Rotation);

        if (ToWorld(root, TrackerSlot.LeftFoot, _leftFoot) && ToWorld(root, TrackerSlot.LeftKnee, _leftKnee) &&
            ToWorld(root, TrackerSlot.RightFoot, _rightFoot) && ToWorld(root, TrackerSlot.RightKnee, _rightKnee))
        {
            for (var i = 0; i < LegSolveIterations; i++)
            {
                _leftLeg.Solve();
                _rightLeg.Solve();
            }
        }

        return true;
    }

    public void Release()
    {
        if (IsAlive)
            VrikLegs.SetEnabled(_controller, true);
    }

    private bool IsAlive => _controller != null && !_controller.WasCollected && _controller.PlayerVR != null;

    private bool ToWorld(Transform root, TrackerSlot slot, TrackerPose into)
    {
        if (!_shown.TryGetValue(slot, out var local))
            return false;

        into.Position = root.TransformPoint(local.Position);
        into.Rotation = RotationHelpers.ToWorldRotation(root, local.Rotation);
        return true;
    }

    private static TrackerPose NewPose() => new() { Position = Vector3.zero, Rotation = Quaternion.identity };
}
