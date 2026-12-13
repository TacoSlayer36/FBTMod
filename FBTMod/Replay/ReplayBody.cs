using FBTMod.IK;
using FBTMod.Models;
using Il2CppRUMBLE.Players;
using UnityEngine;

namespace FBTMod.Replay;

internal sealed class ReplayBody
{
    private readonly PlayerController _controller;
    private readonly Transform _hips;
    private readonly Transform _chest;
    private readonly LegIKSolver _leftLeg;
    private readonly LegIKSolver _rightLeg;
    private readonly Dictionary<TrackerRole, TrackerPose> _poses = [];

    public ReplayBody(PlayerController controller)
    {
        _controller = controller;

        var animator = controller.PlayerAnimator.animator;
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _chest = animator.GetBoneTransform(HumanBodyBones.Chest);

        var bendDir = animator.transform.forward;
        _leftLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftFoot),
            Pose(TrackerRole.LeftFoot), Pose(TrackerRole.LeftKnee), bendDir);
        _rightLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.RightUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.RightFoot),
            Pose(TrackerRole.RightFoot), Pose(TrackerRole.RightKnee), bendDir);

        VrikLegs.SetEnabled(controller, false);
    }

    public float LastFrameTime { get; private set; }

    public bool IsAlive => _controller != null && !_controller.WasCollected;

    private HashSet<TrackerRole> Present { get; } = [];

    public void SetPoses(IReadOnlyDictionary<TrackerRole, TrackerPose> poses, float now)
    {
        Present.Clear();

        foreach (var (role, pose) in poses)
        {
            var target = Pose(role);
            target.Position = pose.Position;
            target.Rotation = pose.Rotation;
            Present.Add(role);
        }

        LastFrameTime = now;
    }

    public void Apply()
    {
        if (!IsAlive)
            return;

        if (Present.Contains(TrackerRole.Hips))
        {
            var hips = _poses[TrackerRole.Hips];
            _hips.SetPositionAndRotation(hips.Position, hips.Rotation);
        }

        if (Present.Contains(TrackerRole.Chest))
            _chest.rotation = _poses[TrackerRole.Chest].Rotation;

        if (Present.Contains(TrackerRole.LeftFoot) && Present.Contains(TrackerRole.LeftKnee))
            _leftLeg.Solve();

        if (Present.Contains(TrackerRole.RightFoot) && Present.Contains(TrackerRole.RightKnee))
            _rightLeg.Solve();
    }

    public void Release()
    {
        if (IsAlive)
            VrikLegs.SetEnabled(_controller, true);
    }

    private TrackerPose Pose(TrackerRole role)
    {
        if (!_poses.TryGetValue(role, out var pose))
            _poses[role] = pose = new TrackerPose { Rotation = Quaternion.identity };

        return pose;
    }
}
