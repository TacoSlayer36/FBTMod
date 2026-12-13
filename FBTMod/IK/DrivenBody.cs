using FBTMod.Models;
using Il2CppRUMBLE.Players;
using UnityEngine;

namespace FBTMod.IK;

internal sealed class DrivenBody
{
    private static readonly Dictionary<IntPtr, DrivenBody> Bodies = [];
    private readonly bool _rootRelative;
    private readonly float _smoothing;
    private readonly Transform _hips;
    private readonly Transform _chest;
    private readonly LegIKSolver _leftLeg;
    private readonly LegIKSolver _rightLeg;

    private readonly Dictionary<TrackerRole, TrackerPose> _target = [];
    private readonly Dictionary<TrackerRole, TrackerPose> _shown = [];
    private readonly Dictionary<TrackerRole, TrackerPose> _world = [];
    private readonly HashSet<TrackerRole> _present = [];

    private bool _legsTaken;

    private DrivenBody(PlayerController controller, bool rootRelative, float smoothing)
    {
        Controller = controller;
        _rootRelative = rootRelative;
        _smoothing = smoothing;

        var animator = controller.PlayerAnimator.animator;
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _chest = animator.GetBoneTransform(HumanBodyBones.Chest);

        var bendDir = animator.transform.forward;
        _leftLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.LeftFoot),
            World(TrackerRole.LeftFoot), World(TrackerRole.LeftKnee), bendDir);
        _rightLeg = new LegIKSolver(
            animator.GetBoneTransform(HumanBodyBones.RightUpperLeg),
            animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
            animator.GetBoneTransform(HumanBodyBones.RightFoot),
            World(TrackerRole.RightFoot), World(TrackerRole.RightKnee), bendDir);
    }

    public PlayerController Controller { get; }

    public float LastReceived { get; private set; }

    public bool IsAlive => Controller != null && !Controller.WasCollected && (!_rootRelative || Controller.PlayerVR != null);

    public Dictionary<TrackerRole, TrackerPose> WorldPoses { get; } = [];

    public static DrivenBody? TryCreate(PlayerController? controller, bool rootRelative, float smoothing)
    {
        if (controller == null || controller.PlayerAnimator?.animator == null)
            return null;

        if (Bodies.Remove(controller.Pointer, out var previous))
            previous.Release();

        var body = new DrivenBody(controller, rootRelative, smoothing);
        Bodies[controller.Pointer] = body;
        return body;
    }

    public static bool TryGet(PlayerController controller, out DrivenBody body) =>
        Bodies.TryGetValue(controller.Pointer, out body!) && body.IsAlive;

    public void BeginFrame(float now)
    {
        _present.Clear();
        LastReceived = now;
    }

    public void SetPose(TrackerRole role, Vector3 position, Quaternion rotation)
    {
        if (!_target.TryGetValue(role, out var target))
        {
            _target[role] = target = new TrackerPose();
            _shown[role] = new TrackerPose { Position = position, Rotation = rotation };
        }

        target.Position = position;
        target.Rotation = rotation;
        _present.Add(role);
    }

    public void Apply(float deltaTime)
    {
        if (!IsAlive)
            return;

        var root = _rootRelative ? Controller.PlayerVR.transform : null;
        var t = _smoothing > 0f ? 1f - Mathf.Exp(-_smoothing * deltaTime) : 1f;

        WorldPoses.Clear();
        foreach (var role in _present)
        {
            var target = _target[role];
            var shown = _shown[role];
            shown.Position = Vector3.Lerp(shown.Position, target.Position, t);
            shown.Rotation = Quaternion.Slerp(shown.Rotation, target.Rotation, t);

            var world = World(role);
            world.Position = root != null ? root.TransformPoint(shown.Position) : shown.Position;
            world.Rotation = root != null ? RotationHelpers.ToWorldRotation(root, shown.Rotation) : shown.Rotation;
            WorldPoses[role] = world;
        }

        var leftLeg = _present.Contains(TrackerRole.LeftFoot) && _present.Contains(TrackerRole.LeftKnee);
        var rightLeg = _present.Contains(TrackerRole.RightFoot) && _present.Contains(TrackerRole.RightKnee);

        if ((leftLeg || rightLeg) && !_legsTaken)
        {
            VrikLegs.SetEnabled(Controller, false);
            _legsTaken = true;
        }

        if (WorldPoses.TryGetValue(TrackerRole.Hips, out var hips))
            _hips.SetPositionAndRotation(hips.Position, hips.Rotation);

        if (WorldPoses.TryGetValue(TrackerRole.Chest, out var chest))
            _chest.rotation = chest.Rotation;

        if (leftLeg)
            _leftLeg.Solve();

        if (rightLeg)
            _rightLeg.Solve();
    }

    public void Release()
    {
        if (Bodies.TryGetValue(Controller.Pointer, out var current) && current == this)
            Bodies.Remove(Controller.Pointer);

        if (_legsTaken && IsAlive)
            VrikLegs.SetEnabled(Controller, true);

        _legsTaken = false;
    }

    private TrackerPose World(TrackerRole role)
    {
        if (!_world.TryGetValue(role, out var pose))
            _world[role] = pose = new TrackerPose { Rotation = Quaternion.identity };

        return pose;
    }
}
