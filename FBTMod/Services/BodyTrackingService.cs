using FBTMod.Models;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FBTMod.Services;

internal sealed class BodyTrackingService(OpenVrService openVr, CalibrationService calibration)
{
    private const float HipPositionWeight = 1f;
    private const float HipRotationWeight = 1f;
    private const float ChestRotationWeight = 1f;

    private readonly OpenVrService _openVr = openVr;
    private readonly CalibrationService _calibration = calibration;
    private readonly GameObject[] _debugSpheres = new GameObject[64];
    private bool _showDebug;

    public bool ShowDebug
    {
        get => _showDebug;
        set
        {
            _showDebug = value;

            foreach (var sphere in _debugSpheres)
            {
                if (sphere != null)
                    sphere.SetActive(value);
            }
        }
    }

    public void CreateDebugSpheres()
    {
        for (var i = 0; i < _debugSpheres.Length; i++)
        {
            var trackerSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            trackerSphere.GetComponent<Renderer>().material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Object.Destroy(trackerSphere.GetComponent<Collider>());
            trackerSphere.transform.localScale = Vector3.one * 0.2f;
            trackerSphere.SetActive(_showDebug);
            _debugSpheres[i] = trackerSphere;
        }
    }

    public void UpdateRuntimeTrackers()
    {
        var root = FbtMod.LocalPlayer.Controller.PlayerVR.transform;

        for (var i = 0; i < _calibration.TrackerOffsets.Count; i++)
        {
            var (role, trackerCalibration) = _calibration.TrackerOffsets.ElementAt(i);

            if (!_calibration.RuntimeTrackerTransforms.TryGetValue(role, out var transform))
                continue;

            if (!_openVr.Trackers.TryGetValue(trackerCalibration.DeviceIndex, out var state))
                continue;

            var localTrackerPos = root.InverseTransformPoint(state.Position);
            var correctedLocalPos = localTrackerPos + trackerCalibration.Offset.Position;

            transform.Position = root.TransformPoint(correctedLocalPos);

            var localTrackerRot = RotationHelpers.ToLocalRotation(root, state.Rotation);
            var correctedLocalRot = localTrackerRot * trackerCalibration.Offset.Rotation;

            transform.Rotation = RotationHelpers.ToWorldRotation(root, correctedLocalRot);

            _debugSpheres[i].transform.position = transform.Position;
            _debugSpheres[i].transform.rotation = transform.Rotation;
        }
    }

    public void ApplyHipAndChestTracking()
    {
        if (!_calibration.IsCalibrated || _calibration.IsCalibrating)
            return;

        var animator = FbtMod.LocalPlayer.Controller.PlayerAnimator.animator;

        if (_calibration.RuntimeTrackerTransforms.TryGetValue(TrackerRole.Hips, out var transform))
        {
            var hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
            hipsBone.position = Vector3.Lerp(hipsBone.position, transform.Position, HipPositionWeight);
            hipsBone.rotation = Quaternion.Slerp(hipsBone.rotation, transform.Rotation, HipRotationWeight);
        }

        if (_calibration.RuntimeTrackerTransforms.TryGetValue(TrackerRole.Chest, out transform))
        {
            var chestBone = animator.GetBoneTransform(HumanBodyBones.Chest);
            chestBone.rotation = Quaternion.Slerp(chestBone.rotation, transform.Rotation, ChestRotationWeight);
        }
    }

    public void SolveLegs()
    {
        _calibration.LeftLegSolver?.Solve();
        _calibration.RightLegSolver?.Solve();
    }
}
