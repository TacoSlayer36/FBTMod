using System.Collections;
using FBTMod.Calibration;
using FBTMod.IK;
using FBTMod.Models;
using Il2CppRUMBLE.Players;
using MelonLoader;
using RumbleModdingAPI.RMAPI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FBTMod.Services;

internal readonly record struct SyntheticKnee(TrackerRole Knee, TrackerRole Foot, Vector3 FootForwardLocal, Quaternion KneeFromFoot);

internal sealed class CalibrationService(OpenVrService openVr, SkeletonService skeleton)
{
    private const float TriggerThreshold = 0.75f;

    private const float SampleSeconds = 0.6f;

    private const float MaxStillDeviation = 0.03f;

    private const float HeadToEyesForward = 0.08f;

    private const float KneeTrackerForward = 0.08f;
    private const float FootTrackerForward = 0.05f;

    private const float KneeHintForward = 0.15f;

    private const float AlignmentMinimumDegrees = 2f;
    private const float AlignmentMinimumOffset = 0.01f;

    private const float HeightMismatchWarning = 0.12f;

    private const float MinimumArmSpan = 0.8f;
    private const float MaxHandHeadingDifference = 45f;

    private static readonly (TrackerRole Foot, TrackerRole Knee)[] Legs =
    [
        (TrackerRole.LeftFoot, TrackerRole.LeftKnee),
        (TrackerRole.RightFoot, TrackerRole.RightKnee)
    ];

    private readonly OpenVrService _openVr = openVr;
    private readonly SkeletonService _skeleton = skeleton;
    private readonly PoseSampler _sampler = new();
    private readonly Dictionary<TrackerRole, Vector3> _forwardLocal = [];
    private readonly Dictionary<TrackerRole, Quaternion> _kneeFromFoot = [];
    private readonly List<SyntheticKnee> _syntheticKnees = [];

    private PlayerController? _attachedController;
    private GameObject? _pelvisTarget;
    private GameObject? _chestGoal;
    private Quaternion _alignmentRotation = Quaternion.identity;
    private Vector3 _alignmentOffset;
    private bool _cancelRequested;

    public bool IsCalibrated { get; private set; }

    public bool IsCalibrating { get; private set; }

    public Dictionary<TrackerRole, TrackerCalibration> TrackerOffsets { get; } = [];
    public Dictionary<TrackerRole, TrackerPose> RuntimeTrackerTransforms { get; private set; } = [];
    public IReadOnlyList<SyntheticKnee> SyntheticKnees => _syntheticKnees;

    public Transform? PelvisTarget { get; private set; }

    public Transform? ChestGoal { get; private set; }

    public Vector3 ChestForwardLocal { get; private set; } = Vector3.forward;

    public Transform? VrikRoot { get; private set; }

    public Vector3 HipsForwardLocal { get; private set; } = Vector3.forward;

    public IntPtr AttachedVrik { get; private set; }

    public LegIKSolver? LeftLegSolver { get; private set; }
    public LegIKSolver? RightLegSolver { get; private set; }

    public void Reset()
    {
        _cancelRequested = IsCalibrating;

        TrackerOffsets.Clear();
        _forwardLocal.Clear();
        _kneeFromFoot.Clear();
        _alignmentRotation = Quaternion.identity;
        _alignmentOffset = Vector3.zero;
        _openVr.ResetAlignment();
        Detach();
    }

    public void OnMapChanged()
    {
        _cancelRequested = IsCalibrating;
        Detach();
    }

    public void StartCalibration()
    {
        if (IsCalibrating)
        {
            _cancelRequested = true;
            Logger.Info("Calibration cancelled.");
            return;
        }

        if (!_openVr.IsInitialized)
        {
            Logger.Error("Cannot calibrate: OpenVR isn't running, so no trackers can be read. Check SteamVR is running and see the log from startup.");
            return;
        }

        MelonCoroutines.Start(Calibration());
    }

    public void EnsureAttached()
    {
        if (IsCalibrating || TrackerOffsets.Count == 0)
            return;

        var controller = FbtMod.LocalPlayer?.Controller;

        if (controller == null)
        {
            Detach();
            return;
        }

        if (IsCalibrated && _attachedController != null && _attachedController.Pointer == controller.Pointer)
            return;

        Attach(controller);
    }

    private void Detach()
    {
        if (IsCalibrated && _attachedController != null && !_attachedController.WasCollected)
        {
            VrikLegs.SetEnabled(_attachedController, true);
            VrikLegs.SetBodyTargets(_attachedController, null, null);
        }

        IsCalibrated = false;
        AttachedVrik = IntPtr.Zero;
        PelvisTarget = null;
        ChestGoal = null;
        VrikRoot = null;
        LeftLegSolver = null;
        RightLegSolver = null;
        _attachedController = null;
        _syntheticKnees.Clear();
        RuntimeTrackerTransforms = [];
    }

    private static bool AreBothTriggersPressed() =>
        Calls.ControllerMap.LeftController.GetTrigger() > TriggerThreshold &&
        Calls.ControllerMap.RightController.GetTrigger() > TriggerThreshold;

    private IEnumerator Calibration()
    {
        var controller = FbtMod.LocalPlayer?.Controller;

        if (controller == null)
            yield break;

        IsCalibrating = true;
        _cancelRequested = false;

        Detach();
        _openVr.ResetAlignment();

        _skeleton.EnsureReferenceSkeleton();
        _skeleton.ToggleTPose(controller, true);

        Logger.Info("Calibration: stand in T-pose, hold both triggers until it finishes. Press Calibrate again to cancel.");

        yield return null;

        var succeeded = false;

        while (!succeeded && !_cancelRequested && controller != null)
        {
            while (AreBothTriggersPressed() && !_cancelRequested)
                yield return null;

            while (!AreBothTriggersPressed() && !_cancelRequested)
                yield return null;

            if (_cancelRequested || controller == null)
                break;

            var origin = FbtMod.TrackingOrigin(controller);
            var gameHeadset = controller.PlayerVR.Headset;
            var start = Time.time;
            _sampler.Clear();

            while (AreBothTriggersPressed() && !_cancelRequested && Time.time - start < SampleSeconds)
            {
                if (_openVr.Hmd is { } hmd)
                    _sampler.Add(origin, _openVr.Trackers, hmd, gameHeadset?.Transform);

                yield return null;
            }

            if (_cancelRequested || controller == null)
                break;

            if (Time.time - start >= SampleSeconds && _sampler.SampleCount == 0)
            {
                Logger.Warning("Calibration: SteamVR gave no valid headset pose while measuring. Check the headset is tracking in SteamVR.");
                continue;
            }

            if (Time.time - start < SampleSeconds)
            {
                Logger.Warning("Calibration: triggers released too early. Hold them until calibration finishes.");
                continue;
            }

            var deviation = _sampler.MaxTrackerDeviation();

            if (deviation > MaxStillDeviation)
            {
                Logger.Warning($"Calibration: you moved {deviation * 100f:F0} cm while it was measuring. Hold still and try again.");
                continue;
            }

            succeeded = TryCalibrate(controller);

            if (!succeeded)
                Logger.Warning("Calibration: try again, or press Calibrate to cancel.");
        }

        if (controller != null)
            _skeleton.ToggleTPose(controller, false);

        IsCalibrating = false;

        EnsureAttached();
    }

    private bool TryCalibrate(PlayerController controller)
    {
        var origin = FbtMod.TrackingOrigin(controller);
        var rawTrackers = _sampler.AverageTrackersLocal();

        if (rawTrackers.Count == 0)
        {
            Logger.Error("Calibration failed: no trackers were found with a valid pose.");
            return false;
        }

        var rawHmd = _sampler.AverageHmdLocal();
        var (alignmentRotation, alignmentOffset) = MeasureAlignment(rawHmd, _sampler.AverageGameHeadsetLocal());

        TrackerPose ToWorld(TrackerPose raw)
        {
            return new TrackerPose
            {
                Position = origin.TransformPoint((alignmentRotation * raw.Position) + alignmentOffset),
                Rotation = origin.rotation * (alignmentRotation * raw.Rotation)
            };
        }

        var trackers = rawTrackers.ToDictionary(t => t.Key, t => ToWorld(t.Value));
        var hmd = ToWorld(rawHmd);
        var animator = controller.PlayerAnimator.animator;
        var avatarRoot = animator.transform;
        var head = animator.GetBoneTransform(HumanBodyBones.Head);

        var floorY = origin.position.y;

        var gameFloorY = GameFloorY(controller, hmd.Position, avatarRoot.position.y);
        var heading = BodyHeading(controller, hmd.Rotation);

        var user = BodyFrame.Create(hmd.Position, floorY, heading);
        var userInGame = BodyFrame.Create(hmd.Position, gameFloorY, heading);

        Logger.Info($"SteamVR floor y={floorY:F3}, game floor y={gameFloorY:F3} ({(gameFloorY - floorY) * 100f:+0;-0;0} cm).");

        var avatarForward = new Vector3(avatarRoot.forward.x, 0f, avatarRoot.forward.z).normalized;
        var avatar = BodyFrame.Create(head.position + (avatarForward * HeadToEyesForward), avatarRoot.position.y, avatarForward);

        WarnOnHeightMismatch(hmd.Position.y - floorY, head.position.y - avatarRoot.position.y);

        var bones = BodyBones(animator);

        var expected = new Dictionary<TrackerRole, Vector3>();

        foreach (var (role, bone) in bones)
        {
            var position = avatar.MapPointTo(user, bone.position);

            if (role is TrackerRole.LeftKnee or TrackerRole.RightKnee)
                position += user.Forward * KneeTrackerForward;
            else if (role is TrackerRole.LeftFoot or TrackerRole.RightFoot)
                position += user.Forward * FootTrackerForward;

            expected[role] = position;
        }

        var assignment = TrackerAssigner.Assign(expected, trackers, user);

        if (assignment.Count == 0)
        {
            Logger.Error($"Calibration failed: no tracker was within {TrackerAssigner.MaxDistance * 100f:F0} cm of where a body part should be. Stand where the avatar is and face forward.");
            return false;
        }

        var offsets = new Dictionary<TrackerRole, TrackerCalibration>();
        var forwardLocal = new Dictionary<TrackerRole, Vector3>();
        var kneeFromFoot = new Dictionary<TrackerRole, Quaternion>();

        foreach (var (role, index) in assignment)
        {
            var tracker = trackers[index];
            var target = Target(role, bones[role], tracker, avatar, userInGame);
            var inverse = Quaternion.Inverse(tracker.Rotation);

            offsets[role] = new TrackerCalibration
            {
                DeviceIndex = index,
                Offset = new TrackerPose
                {
                    Position = inverse * (target.Position - tracker.Position),
                    Rotation = inverse * target.Rotation
                }
            };

            if (role is TrackerRole.LeftFoot or TrackerRole.RightFoot or TrackerRole.Chest or TrackerRole.Hips)
                forwardLocal[role] = Quaternion.Inverse(target.Rotation) * user.Forward;

            var shin = role switch
            {
                TrackerRole.LeftFoot => TrackerRole.LeftKnee,
                TrackerRole.RightFoot => TrackerRole.RightKnee,
                _ => TrackerRole.Unassigned
            };

            if (shin != TrackerRole.Unassigned && bones.TryGetValue(shin, out var shinBone))
                kneeFromFoot[role] = Quaternion.Inverse(target.Rotation) * avatar.MapRotationTo(userInGame, shinBone.rotation);

            Logger.Info($"{role} -> tracker {index}, {Vector3.Distance(tracker.Position, expected[role]) * 100f:F0} cm from expected.");
        }

        foreach (var role in bones.Keys.Where(r => !assignment.ContainsKey(r)))
            Logger.Info($"{role}: no tracker.");

        if (trackers.Count > assignment.Count)
            Logger.Warning($"{trackers.Count - assignment.Count} tracker(s) were not near any body part and were left unused.");

        TrackerOffsets.Clear();
        foreach (var (role, calibration) in offsets)
            TrackerOffsets[role] = calibration;

        _forwardLocal.Clear();
        foreach (var (role, forward) in forwardLocal)
            _forwardLocal[role] = forward;

        _kneeFromFoot.Clear();
        foreach (var (role, rotation) in kneeFromFoot)
            _kneeFromFoot[role] = rotation;

        _alignmentRotation = alignmentRotation;
        _alignmentOffset = alignmentOffset;

        Logger.Info($"Calibration complete: {offsets.Count} of {bones.Count} body parts tracked.");
        return true;
    }

    private static TrackerPose Target(TrackerRole role, Transform bone, TrackerPose tracker, BodyFrame avatar, BodyFrame user)
    {
        var mapped = avatar.MapPointTo(user, bone.position);
        var rotation = avatar.MapRotationTo(user, bone.rotation);

        var position = role switch
        {
            TrackerRole.LeftFoot or TrackerRole.RightFoot =>
                new Vector3(tracker.Position.x, mapped.y, tracker.Position.z) - (user.Forward * FootTrackerForward),

            TrackerRole.LeftKnee or TrackerRole.RightKnee =>
                tracker.Position + (user.Forward * KneeHintForward),

            _ => mapped
        };

        return new TrackerPose { Position = position, Rotation = rotation };
    }

    private static Dictionary<TrackerRole, Transform> BodyBones(Animator animator)
    {
        // Unity's null check, not ??, which would miss a destroyed bone.
        var chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        if (chest == null)
            chest = animator.GetBoneTransform(HumanBodyBones.Spine);

        var bones = new Dictionary<TrackerRole, Transform>
        {
            [TrackerRole.Hips] = animator.GetBoneTransform(HumanBodyBones.Hips),
            [TrackerRole.Chest] = chest,
            [TrackerRole.LeftKnee] = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg),
            [TrackerRole.RightKnee] = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg),
            [TrackerRole.LeftFoot] = animator.GetBoneTransform(HumanBodyBones.LeftFoot),
            [TrackerRole.RightFoot] = animator.GetBoneTransform(HumanBodyBones.RightFoot)
        };

        foreach (var role in bones.Where(b => b.Value == null).Select(b => b.Key).ToList())
            bones.Remove(role);

        return bones;
    }

    private static (Quaternion Rotation, Vector3 Offset) MeasureAlignment(TrackerPose steamVr, TrackerPose? game)
    {
        if (game == null)
        {
            Logger.Warning("Couldn't read the game's headset; assuming SteamVR and the game share a tracking space.");
            return (Quaternion.identity, Vector3.zero);
        }

        var angle = Vector3.SignedAngle(
            BodyFrame.HeadsetHeading(steamVr.Rotation), BodyFrame.HeadsetHeading(game.Rotation), Vector3.up);

        var rotation = Mathf.Abs(angle) < AlignmentMinimumDegrees ? Quaternion.identity : Quaternion.AngleAxis(angle, Vector3.up);
        var offset = game.Position - (rotation * steamVr.Position);

        if (offset.magnitude < AlignmentMinimumOffset)
            offset = Vector3.zero;

        Logger.Info($"SteamVR to game: {angle:F1} deg, offset ({offset.x * 100f:F1}, {offset.y * 100f:F1}, {offset.z * 100f:F1}) cm.");
        return (rotation, offset);
    }

    // In a T-pose the hands give the body's facing; the headset alone carries any head turn into the hips.
    private static Vector3 BodyHeading(PlayerController controller, Quaternion hmdRotation)
    {
        var headset = BodyFrame.HeadsetHeading(hmdRotation);
        var left = controller.PlayerVR.LeftController?.Transform;
        var right = controller.PlayerVR.RightController?.Transform;

        if (left == null || right == null)
            return headset;

        var across = right.position - left.position;
        across.y = 0f;

        if (across.magnitude < MinimumArmSpan)
        {
            Logger.Info("Hands not spread for a T-pose; using the headset for facing.");
            return headset;
        }

        var hands = Vector3.Cross(across.normalized, Vector3.up);
        var difference = Vector3.Angle(hands, headset);

        if (difference > MaxHandHeadingDifference)
        {
            Logger.Info($"Hands and headset disagree by {difference:F0} deg; using the headset for facing.");
            return headset;
        }

        Logger.Info($"Facing from hands, {Vector3.SignedAngle(headset, hands, Vector3.up):+0;-0;0} deg from the headset.");
        return hands;
    }

    private static float GameFloorY(PlayerController controller, Vector3 headPosition, float fallback)
    {
        const float minimumBelowHead = 0.5f;
        const float maxDistance = 4f;

        var best = float.NegativeInfinity;
        var hits = Physics.RaycastAll(headPosition, Vector3.down, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

        foreach (var hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(controller.transform))
                continue;

            if (hit.point.y < headPosition.y - minimumBelowHead && hit.point.y > best)
                best = hit.point.y;
        }

        if (float.IsNegativeInfinity(best))
        {
            Logger.Warning("Couldn't find the ground under you; using the avatar's feet as the floor.");
            return fallback;
        }

        return best;
    }

    private static void WarnOnHeightMismatch(float userHeadHeight, float avatarHeadHeight)
    {
        if (avatarHeadHeight <= 0f)
            return;

        var ratio = userHeadHeight / avatarHeadHeight;

        Logger.Info($"Headset height {userHeadHeight:F2} m, avatar head height {avatarHeadHeight:F2} m.");

        if (userHeadHeight < 1f)
            Logger.Warning("Your headset is under 1 m from the floor. Stand up straight, or fix the floor height in SteamVR room setup.");
        else if (Mathf.Abs(ratio - 1f) > HeightMismatchWarning)
            Logger.Warning($"The avatar is {Mathf.Abs(ratio - 1f) * 100f:F0}% {(ratio > 1f ? "shorter" : "taller")} than you. Redo RUMBLE's height measurement so the tracked body lines up.");
    }

    private void Attach(PlayerController controller)
    {
        Detach();

        _openVr.AlignmentRotation = _alignmentRotation;
        _openVr.AlignmentOffset = _alignmentOffset;

        var animator = controller.PlayerAnimator.animator;
        var runtime = new Dictionary<TrackerRole, TrackerPose>();

        foreach (var role in TrackerOffsets.Keys)
            runtime[role] = new TrackerPose { Rotation = Quaternion.identity };

        foreach (var (foot, knee) in Legs)
        {
            if (runtime.ContainsKey(foot) && !runtime.ContainsKey(knee) && _forwardLocal.TryGetValue(foot, out var forward))
            {
                runtime[knee] = new TrackerPose { Rotation = Quaternion.identity };
                var kneeRotation = _kneeFromFoot.TryGetValue(foot, out var fromFoot) ? fromFoot : Quaternion.identity;
                _syntheticKnees.Add(new SyntheticKnee(knee, foot, forward, kneeRotation));
            }
        }

        RuntimeTrackerTransforms = runtime;

        LeftLegSolver = CreateLegSolver(animator, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
            TrackerRole.LeftFoot, TrackerRole.LeftKnee);
        RightLegSolver = CreateLegSolver(animator, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot,
            TrackerRole.RightFoot, TrackerRole.RightKnee);

        VrikLegs.SetEnabled(controller, LeftLegSolver == null, RightLegSolver == null);

        PelvisTarget = runtime.ContainsKey(TrackerRole.Hips) ? VrikTarget(ref _pelvisTarget, "FBT_PelvisTarget") : null;
        ChestGoal = runtime.ContainsKey(TrackerRole.Chest) ? VrikTarget(ref _chestGoal, "FBT_ChestGoal") : null;
        ChestForwardLocal = _forwardLocal.TryGetValue(TrackerRole.Chest, out var chestForward) ? chestForward : Vector3.forward;
        VrikLegs.SetBodyTargets(controller, PelvisTarget, ChestGoal);

        HipsForwardLocal = _forwardLocal.TryGetValue(TrackerRole.Hips, out var hipsForward) ? hipsForward : Vector3.forward;
        VrikRoot = PelvisTarget != null ? FollowableRoot(controller) : null;

        _attachedController = controller;
        AttachedVrik = controller.PlayerIK.VrIK.Pointer;
        IsCalibrated = true;
    }

    // With a pelvis target and no VRIK legs, VRIK stops turning its root, so we do it (as Final IK's VRIKRootController would).
    private static Transform? FollowableRoot(PlayerController controller)
    {
        var root = controller.PlayerIK.VrIK.references.root;

        if (root == null || root == controller.transform || controller.PlayerVR.transform.IsChildOf(root))
        {
            Logger.Warning("The avatar root also carries the player or camera rig; leaving it where the game puts it.");
            return null;
        }

        return root;
    }

    private static Transform VrikTarget(ref GameObject? holder, string name)
    {
        if (holder == null)
        {
            holder = new GameObject(name);
            Object.DontDestroyOnLoad(holder);
        }

        return holder.transform;
    }

    private LegIKSolver? CreateLegSolver(Animator animator, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones foot,
        TrackerRole footRole, TrackerRole kneeRole)
    {
        if (!RuntimeTrackerTransforms.TryGetValue(footRole, out var footTarget) ||
            !RuntimeTrackerTransforms.TryGetValue(kneeRole, out var kneeHint))
            return null;

        return new LegIKSolver(
            animator.GetBoneTransform(upper),
            animator.GetBoneTransform(lower),
            animator.GetBoneTransform(foot),
            footTarget,
            kneeHint,
            animator.transform.forward)
        {
            Weight = 1f
        };
    }
}
