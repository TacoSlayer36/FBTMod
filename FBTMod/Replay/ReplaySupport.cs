extern alias ReplayModApi;

using System.Runtime.CompilerServices;
using FBTMod.IK;
using FBTMod.Models;
using FBTMod.Services;
using Il2CppRUMBLE.Players;
using UnityEngine;
using ReplayMod = ReplayModApi::ReplayMod;

namespace FBTMod.Replay;

internal static class ReplaySupport
{
    private const float StaleSeconds = 0.25f;

    private static readonly Dictionary<IntPtr, DrivenBody> Bodies = [];

    private static CalibrationService? _calibration;
    private static EyeTrackingService? _eyeTracking;

    internal static IEnumerable<EyeTracking> AnimatedETs => _eyeTracking?.Others(FBTType.Animated) ?? [];

    public static void TryRegister(CalibrationService calibration, EyeTrackingService eyeTracking)
    {
        _calibration = calibration;
        _eyeTracking = eyeTracking;

        if (!AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "ReplayMod"))
        {
            Logger.Info("ReplayMod not loaded; FBT and eye tracking won't be recorded in replays.");
            return;
        }

        Register();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Register()
    {
        ReplayMod.Replay.ReplayAPI.RegisterExtension(new FBTReplayExtension.FBTExtension());
        ReplayMod.Replay.ReplayAPI.RegisterExtension(new ETReplayExtension.ETExtension());

        ReplayMod.Replay.ReplayAPI.onReplayEnded += _ =>
        {
            FBTReplayExtension.lastState = null;
            ETReplayExtension.lastState = null;
            ReleaseAll();
        };
    }

    internal static Dictionary<TrackerRole, TrackerPose>? GetBodyPoses(PlayerController controller)
    {
        if (controller == null)
            return null;

        if (controller.controllerType == ControllerType.Local)
            return _calibration is { IsCalibrated: true, IsCalibrating: false } ? _calibration.RuntimeTrackerTransforms : null;

        return DrivenBody.TryGet(controller, out var body) ? body.WorldPoses : null;
    }

    internal static EyeTracking? GetET(PlayerController controller)
    {
        if (controller == null || _eyeTracking == null)
            return null;

        if (controller.controllerType == ControllerType.Local)
            return _eyeTracking.IsRunning ? _eyeTracking.LocalET : null;

        return _eyeTracking.Find(controller);
    }

    internal static void PlayBody(PlayerController controller, Dictionary<TrackerRole, TrackerPose> poses)
    {
        if (!Bodies.TryGetValue(controller.Pointer, out var body) || !body.IsAlive)
        {
            body = DrivenBody.TryCreate(controller, rootRelative: false, smoothing: 0f);
            if (body == null)
                return;

            Bodies[controller.Pointer] = body;
        }

        body.BeginFrame(Time.time);
        foreach (var (role, pose) in poses)
            body.SetPose(role, pose.Position, pose.Rotation);
    }

    internal static EyeTracking? GetAnimatedET(PlayerController controller)
    {
        if (controller == null || _eyeTracking == null)
            return null;

        return _eyeTracking.GetOrCreate(controller, FBTType.Animated);
    }

    public static void LateUpdate()
    {
        var now = Time.time;

        foreach (var (key, body) in Bodies.ToList())
        {
            if (!body.IsAlive || now - body.LastReceived > StaleSeconds)
            {
                body.Release();
                Bodies.Remove(key);
                continue;
            }

            body.Apply(Time.deltaTime);
        }
    }

    public static void ReleaseAll()
    {
        foreach (var body in Bodies.Values)
            body.Release();

        Bodies.Clear();
        _eyeTracking?.ReleaseAll(FBTType.Animated);
    }
}
