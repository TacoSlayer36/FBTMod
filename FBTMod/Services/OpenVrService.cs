using FBTMod.Models;
using UnityEngine;
using Valve.VR;

namespace FBTMod.Services;

internal sealed class OpenVrService
{
    // OpenVR device indexes are in a fixed range of 64
    private readonly TrackedDevicePose_t[] _poses = new TrackedDevicePose_t[64];
    private CVRSystem? _vrSystem;

    public Dictionary<uint, TrackerState> Trackers { get; } = [];

    public bool IsInitialized => _vrSystem != null;

    public void Initialize()
    {
        var error = EVRInitError.None;
        _vrSystem = OpenVR.Init(ref error, EVRApplicationType.VRApplication_Other);

        if (error != EVRInitError.None)
        {
            Logger.Error($"[FBT] OpenVR initialization failed: {error}");
            _vrSystem = null;
            return;
        }

        Logger.Info("[FBT] OpenVR initialized.");
    }

    public void Shutdown()
    {
        if (_vrSystem != null)
        {
            OpenVR.Shutdown();
            _vrSystem = null;
        }
    }

    public void UpdateTrackers(Transform root)
    {
        if (_vrSystem == null)
            return;

        _vrSystem.GetDeviceToAbsoluteTrackingPose(
            ETrackingUniverseOrigin.TrackingUniverseStanding,
            0,
            _poses
        );

        for (uint i = 0; i < _poses.Length; i++)
        {
            var connected = _vrSystem.IsTrackedDeviceConnected(i);

            // Avoids the HMD/Controllers
            if (_vrSystem.GetTrackedDeviceClass(i) != ETrackedDeviceClass.GenericTracker)
                continue;

            var pose = _poses[i];
            var matrix = pose.mDeviceToAbsoluteTracking;

            // Flipped on the local Z-axis
            var position = new Vector3(
                matrix.m3,
                matrix.m7,
                -matrix.m11
            );

            var forward = new Vector3(
                -matrix.m2,
                -matrix.m6,
                matrix.m10
            );

            var up = new Vector3(
                matrix.m1,
                matrix.m5,
                -matrix.m9
            );

            var rotation = Quaternion.LookRotation(forward, up);

            position = root.TransformPoint(position);
            rotation = root.rotation * rotation;

            Trackers[i] = new TrackerState
            {
                DeviceIndex = i,
                Position = position,
                Rotation = rotation,
                IsConnected = connected
            };
        }
    }
}
