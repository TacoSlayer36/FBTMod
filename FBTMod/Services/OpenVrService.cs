using FBTMod.Models;
using UnityEngine;
using Valve.VR;

namespace FBTMod.Services;

internal sealed class OpenVrService
{
    // OpenVR device indexes are in a fixed range of 64
    private readonly TrackedDevicePose_t[] _poses = new TrackedDevicePose_t[64];
    private const float MaxPredictionSeconds = 0.1f;

    private CVRSystem? _vrSystem;
    private float _displayFrequency;
    private float _vsyncToPhotons;

    public Dictionary<uint, TrackerState> Trackers { get; } = [];

    public TrackerState? Hmd { get; private set; }

    public bool IsInitialized => _vrSystem != null;

    public Quaternion AlignmentRotation { get; set; } = Quaternion.identity;

    public Vector3 AlignmentOffset { get; set; }

    public void ResetAlignment()
    {
        AlignmentRotation = Quaternion.identity;
        AlignmentOffset = Vector3.zero;
    }

    public void Initialize()
    {
        OpenVrNativeLoader.Register();

        var error = EVRInitError.None;

        try
        {
            _vrSystem = OpenVR.Init(ref error, EVRApplicationType.VRApplication_Other);
        }
        catch (DllNotFoundException e)
        {
            Logger.Error($"[FBT] OpenVR unavailable, full-body tracking is off: {e.Message}");
            _vrSystem = null;
            return;
        }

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

    public void UpdateTrackers(Transform origin)
    {
        if (_vrSystem == null)
            return;

        _vrSystem.GetDeviceToAbsoluteTrackingPose(
            ETrackingUniverseOrigin.TrackingUniverseStanding,
            PredictedSeconds(),
            _poses
        );

        for (uint i = 0; i < _poses.Length; i++)
        {
            var deviceClass = _vrSystem.GetTrackedDeviceClass(i);

            // Avoids the Controllers
            if (deviceClass is not (ETrackedDeviceClass.GenericTracker or ETrackedDeviceClass.HMD))
                continue;

            var state = ToState(i, _poses[i], _vrSystem.IsTrackedDeviceConnected(i), origin);

            if (deviceClass == ETrackedDeviceClass.HMD)
                Hmd = state;
            else
                Trackers[i] = state;
        }
    }

    // Predict to when the frame reaches the display, like the game's own headset and hands.
    private float PredictedSeconds()
    {
        if (_displayFrequency <= 0f)
        {
            var error = ETrackedPropertyError.TrackedProp_Success;
            _displayFrequency = _vrSystem!.GetFloatTrackedDeviceProperty(OpenVR.k_unTrackedDeviceIndex_Hmd, ETrackedDeviceProperty.Prop_DisplayFrequency_Float, ref error);
            if (error != ETrackedPropertyError.TrackedProp_Success || _displayFrequency <= 0f)
            {
                _displayFrequency = 0f;
                return 0f;
            }

            _vsyncToPhotons = _vrSystem.GetFloatTrackedDeviceProperty(OpenVR.k_unTrackedDeviceIndex_Hmd, ETrackedDeviceProperty.Prop_SecondsFromVsyncToPhotons_Float, ref error);
            if (error != ETrackedPropertyError.TrackedProp_Success)
                _vsyncToPhotons = 0f;
        }

        var sinceVsync = 0f;
        ulong frame = 0;
        if (!_vrSystem!.GetTimeSinceLastVsync(ref sinceVsync, ref frame))
            return 0f;

        return Mathf.Clamp((1f / _displayFrequency) - sinceVsync + _vsyncToPhotons, 0f, MaxPredictionSeconds);
    }

    private TrackerState ToState(uint index, TrackedDevicePose_t pose, bool connected, Transform origin)
    {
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

        var rotation = forward.sqrMagnitude > 0f && up.sqrMagnitude > 0f
            ? Quaternion.LookRotation(forward, up)
            : Quaternion.identity;

        position = (AlignmentRotation * position) + AlignmentOffset;
        rotation = AlignmentRotation * rotation;

        return new TrackerState
        {
            DeviceIndex = index,
            Position = origin.TransformPoint(position),
            Rotation = origin.rotation * rotation,
            IsConnected = connected,
            IsValid = connected && pose.bPoseIsValid
        };
    }
}
