using FBTMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FBTMod.Services;

internal sealed class BodyTrackingService(OpenVrService openVr, CalibrationService calibration)
{
    private const float DebugSphereSize = 0.06f;

    private const float SyntheticKneeForward = 0.5f;
    private const float SyntheticKneeUp = 0.4f;

    private const float ChestGoalDistance = 0.5f;

    private readonly OpenVrService _openVr = openVr;
    private readonly CalibrationService _calibration = calibration;
    private readonly GameObject?[] _debugSpheres = new GameObject?[16];
    private int _debugSpheresShown;

    public bool ShowDebug { get; set; }

    public void CreateDebugSpheres()
    {
        for (var i = 0; i < _debugSpheres.Length; i++)
        {
            if (_debugSpheres[i] != null)
                continue;

            var trackerSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            trackerSphere.name = "FBT_DebugTarget";
            trackerSphere.GetComponent<Renderer>().material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Object.Destroy(trackerSphere.GetComponent<Collider>());
            trackerSphere.transform.localScale = Vector3.one * DebugSphereSize;
            trackerSphere.SetActive(false);
            _debugSpheres[i] = trackerSphere;
        }

        _debugSpheresShown = 0;
    }

    public void UpdateRuntimeTrackers()
    {
        var sphere = 0;

        foreach (var (role, trackerCalibration) in _calibration.TrackerOffsets)
        {
            if (!_calibration.RuntimeTrackerTransforms.TryGetValue(role, out var transform))
                continue;

            if (!_openVr.Trackers.TryGetValue(trackerCalibration.DeviceIndex, out var state) || !state.IsValid)
                continue;

            transform.Position = state.Position + (state.Rotation * trackerCalibration.Offset.Position);
            transform.Rotation = state.Rotation * trackerCalibration.Offset.Rotation;

            ShowDebugSphere(sphere++, transform);
        }

        foreach (var knee in _calibration.SyntheticKnees)
        {
            if (!_calibration.RuntimeTrackerTransforms.TryGetValue(knee.Foot, out var foot) ||
                !_calibration.RuntimeTrackerTransforms.TryGetValue(knee.Knee, out var hint))
                continue;

            hint.Position = foot.Position + (foot.Rotation * knee.FootForwardLocal * SyntheticKneeForward) + (Vector3.up * SyntheticKneeUp);
            hint.Rotation = foot.Rotation * knee.KneeFromFoot;

            ShowDebugSphere(sphere++, hint);
        }

        HideDebugSpheresFrom(sphere);
        UpdateVrikTargets();
    }

    private void UpdateVrikTargets()
    {
        var runtime = _calibration.RuntimeTrackerTransforms;

        if (_calibration.PelvisTarget != null && runtime.TryGetValue(TrackerRole.Hips, out var hips))
        {
            _calibration.PelvisTarget.SetPositionAndRotation(hips.Position, hips.Rotation);
            FollowHips(hips);
        }

        if (_calibration.ChestGoal != null && runtime.TryGetValue(TrackerRole.Chest, out var chest))
            _calibration.ChestGoal.position = chest.Position + (chest.Rotation * _calibration.ChestForwardLocal * ChestGoalDistance);
    }

    private void FollowHips(TrackerPose hips)
    {
        var root = _calibration.VrikRoot;
        if (root == null)
            return;

        var forward = hips.Rotation * _calibration.HipsForwardLocal;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f)
            return; // lying down: keep the last heading

        root.SetPositionAndRotation(
            new Vector3(hips.Position.x, root.position.y, hips.Position.z),
            Quaternion.LookRotation(forward, Vector3.up));
    }

    public void SolveLegs()
    {
        _calibration.LeftLegSolver?.Solve();
        _calibration.RightLegSolver?.Solve();
    }

    private void ShowDebugSphere(int index, TrackerPose pose)
    {
        if (!ShowDebug || index >= _debugSpheres.Length || _debugSpheres[index] is not { } sphere || sphere == null)
            return;

        if (index >= _debugSpheresShown)
        {
            sphere.SetActive(true);
            _debugSpheresShown = index + 1;
        }

        sphere.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
    }

    private void HideDebugSpheresFrom(int index)
    {
        var from = ShowDebug ? index : 0;

        for (var i = from; i < _debugSpheresShown; i++)
        {
            if (_debugSpheres[i] is { } sphere && sphere != null)
                sphere.SetActive(false);
        }

        _debugSpheresShown = Math.Min(_debugSpheresShown, from);
    }
}
