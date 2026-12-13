using FBTMod.Models;
using Il2CppRUMBLE.Players;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FBTMod.IK;

internal sealed class DrivenBody
{
    private const float ChestGoalDistance = 0.5f;

    private static readonly Dictionary<IntPtr, DrivenBody> Bodies = [];
    private static readonly Dictionary<IntPtr, DrivenBody> ByVrik = [];

    private readonly bool _rootRelative;
    private readonly float _smoothing;
    private readonly Transform _hips;
    private readonly Transform? _chest;
    private readonly LegIKSolver _leftLeg;
    private readonly LegIKSolver _rightLeg;
    private readonly IntPtr _vrik;
    private readonly Transform? _root;
    private readonly Vector3 _hipsForwardLocal;
    private readonly Vector3 _chestForwardLocal;

    private readonly Dictionary<TrackerRole, TrackerPose> _target = [];
    private readonly Dictionary<TrackerRole, TrackerPose> _shown = [];
    private readonly Dictionary<TrackerRole, TrackerPose> _world = [];
    private readonly HashSet<TrackerRole> _present = [];

    private GameObject? _pelvisTarget;
    private GameObject? _chestGoal;
    private bool _hasPelvisTarget;
    private bool _hasChestGoal;
    private bool _leftTaken;
    private bool _rightTaken;
    private bool _leftLegPresent;
    private bool _rightLegPresent;
    private int _vrikFrame = -10;

    private DrivenBody(PlayerController controller, bool rootRelative, float smoothing)
    {
        Controller = controller;
        _rootRelative = rootRelative;
        _smoothing = smoothing;

        var animator = controller.PlayerAnimator.animator;
        _hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        _chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (_chest == null)
            _chest = animator.GetBoneTransform(HumanBodyBones.Spine);

        // The sender's hips and chest rotations are bone rotations, so the avatar's own bones say which way is forward.
        var forward = animator.transform.forward;
        _hipsForwardLocal = Quaternion.Inverse(_hips.rotation) * forward;
        _chestForwardLocal = _chest != null ? Quaternion.Inverse(_chest.rotation) * forward : Vector3.forward;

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

        var vrik = controller.PlayerIK?.VrIK;
        if (vrik != null)
        {
            _vrik = vrik.Pointer;
            _root = FollowableRoot(controller, vrik.references.root);
        }
    }

    public PlayerController Controller { get; }

    public float LastReceived { get; private set; }

    public bool IsAlive => Controller != null && !Controller.WasCollected && (!_rootRelative || Controller.PlayerVR != null);

    public Dictionary<TrackerRole, TrackerPose> WorldPoses { get; } = [];

    private bool VrikRunning => Time.frameCount - _vrikFrame <= 1;

    public static DrivenBody? TryCreate(PlayerController? controller, bool rootRelative, float smoothing)
    {
        if (controller == null || controller.PlayerAnimator?.animator == null)
            return null;

        if (Bodies.Remove(controller.Pointer, out var previous))
            previous.Release();

        var body = new DrivenBody(controller, rootRelative, smoothing);
        Bodies[controller.Pointer] = body;
        if (body._vrik != IntPtr.Zero)
            ByVrik[body._vrik] = body;
        return body;
    }

    public static bool TryGet(PlayerController controller, out DrivenBody body) =>
        Bodies.TryGetValue(controller.Pointer, out body!) && body.IsAlive;

    public static void OnVrikSolving(IntPtr vrik)
    {
        if (ByVrik.TryGetValue(vrik, out var body) && body.IsAlive)
            body.BeforeVrik();
    }

    public static void OnVrikSolved(IntPtr vrik)
    {
        if (ByVrik.TryGetValue(vrik, out var body) && body.IsAlive)
            body.SolveLegs();
    }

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

        _leftLegPresent = _present.Contains(TrackerRole.LeftFoot) && _present.Contains(TrackerRole.LeftKnee);
        _rightLegPresent = _present.Contains(TrackerRole.RightFoot) && _present.Contains(TrackerRole.RightKnee);

        if ((_leftLegPresent && !_leftTaken) || (_rightLegPresent && !_rightTaken))
        {
            _leftTaken |= _leftLegPresent;
            _rightTaken |= _rightLegPresent;
            VrikLegs.SetEnabled(Controller, !_leftTaken, !_rightTaken);
        }

        if (VrikRunning)
            return;

        // VRIK isn't solving this body (e.g. a replay clone posed directly), so pose the bones ourselves.
        if (WorldPoses.TryGetValue(TrackerRole.Hips, out var hips))
            _hips.SetPositionAndRotation(hips.Position, hips.Rotation);

        if (_chest != null && WorldPoses.TryGetValue(TrackerRole.Chest, out var chest))
            _chest.rotation = chest.Rotation;

        SolveLegs();
    }

    public void Release()
    {
        if (Bodies.TryGetValue(Controller.Pointer, out var current) && current == this)
            Bodies.Remove(Controller.Pointer);
        if (_vrik != IntPtr.Zero && ByVrik.TryGetValue(_vrik, out current) && current == this)
            ByVrik.Remove(_vrik);

        if (IsAlive)
        {
            if (_leftTaken || _rightTaken)
                VrikLegs.SetEnabled(Controller, true);
            if (_hasPelvisTarget || _hasChestGoal)
                VrikLegs.SetBodyTargets(Controller, null, null);
        }

        _leftTaken = false;
        _rightTaken = false;
        _hasPelvisTarget = false;
        _hasChestGoal = false;

        if (_pelvisTarget != null)
            Object.Destroy(_pelvisTarget);
        if (_chestGoal != null)
            Object.Destroy(_chestGoal);
    }

    private void BeforeVrik()
    {
        _vrikFrame = Time.frameCount;

        var hasHips = WorldPoses.TryGetValue(TrackerRole.Hips, out var hips);
        var hasChest = _chest != null && WorldPoses.TryGetValue(TrackerRole.Chest, out _);

        if (hasHips != _hasPelvisTarget || hasChest != _hasChestGoal)
        {
            _hasPelvisTarget = hasHips;
            _hasChestGoal = hasChest;
            VrikLegs.SetBodyTargets(Controller,
                hasHips ? Target(ref _pelvisTarget, "FBT_RemotePelvisTarget") : null,
                hasChest ? Target(ref _chestGoal, "FBT_RemoteChestGoal") : null);
        }

        if (hasHips)
        {
            _pelvisTarget!.transform.SetPositionAndRotation(hips!.Position, hips.Rotation);
            FollowHips(hips);
        }

        if (hasChest)
        {
            var chest = WorldPoses[TrackerRole.Chest];
            _chestGoal!.transform.position = chest.Position + (chest.Rotation * _chestForwardLocal * ChestGoalDistance);
        }
    }

    private void FollowHips(TrackerPose hips)
    {
        if (_root == null)
            return;

        var forward = hips.Rotation * _hipsForwardLocal;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f)
            return;

        _root.SetPositionAndRotation(
            new Vector3(hips.Position.x, _root.position.y, hips.Position.z),
            Quaternion.LookRotation(forward, Vector3.up));
    }

    private void SolveLegs()
    {
        if (_leftLegPresent)
            _leftLeg.Solve();

        if (_rightLegPresent)
            _rightLeg.Solve();
    }

    private static Transform? FollowableRoot(PlayerController controller, Transform? root)
    {
        if (root == null || root == controller.transform)
            return null;

        var rig = controller.PlayerVR;
        return rig != null && rig.transform.IsChildOf(root) ? null : root;
    }

    private static Transform Target(ref GameObject? holder, string name)
    {
        if (holder == null)
            holder = new GameObject(name);

        return holder.transform;
    }

    private TrackerPose World(TrackerRole role)
    {
        if (!_world.TryGetValue(role, out var pose))
            _world[role] = pose = new TrackerPose { Rotation = Quaternion.identity };

        return pose;
    }
}
