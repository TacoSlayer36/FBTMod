using System.Runtime.CompilerServices;
using FBTMod.Models;
using FBTMod.Services;
using Il2CppRUMBLE.Players;
using UnityEngine;

namespace FBTMod.Replay;

internal static class ReplaySupport
{
    private const float StaleSeconds = 0.25f;

    private static readonly Dictionary<IntPtr, ReplayBody> Bodies = [];
    private static readonly Dictionary<IntPtr, EyeTracking> AnimatedETMap = [];

    private static EyeTrackingService? _eyeTracking;

    internal static CalibrationService? Calibration { get; private set; }

    internal static EyeTracking? LocalET => _eyeTracking?.LocalET;

    internal static IEnumerable<EyeTracking> AnimatedETs => AnimatedETMap.Values;

    public static void TryRegister(CalibrationService calibration, EyeTrackingService eyeTracking)
    {
        Calibration = calibration;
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

    internal static void PlayBody(PlayerController controller, Dictionary<TrackerRole, TrackerPose> poses)
    {
        if (!Bodies.TryGetValue(controller.Pointer, out var body) || !body.IsAlive)
            Bodies[controller.Pointer] = body = new ReplayBody(controller);

        body.SetPoses(poses, Time.time);
    }

    internal static EyeTracking? GetAnimatedET(PlayerController controller)
    {
        if (controller == null || _eyeTracking == null)
            return null;

        if (!AnimatedETMap.TryGetValue(controller.Pointer, out var et))
        {
            AnimatedETMap[controller.Pointer] = et = new EyeTracking(controller, _eyeTracking)
            {
                Type = FBTType.Animated
            };
        }

        return et;
    }

    public static void LateUpdate()
    {
        var now = Time.time;

        foreach (var (key, body) in Bodies.ToList())
        {
            if (!body.IsAlive || now - body.LastFrameTime > StaleSeconds)
            {
                body.Release();
                Bodies.Remove(key);
                continue;
            }

            body.Apply();
        }

        foreach (var (key, et) in AnimatedETMap.ToList())
        {
            if (et.Owner == null || et.Owner.WasCollected)
            {
                AnimatedETMap.Remove(key);
                continue;
            }

            et.Update();
            et.LateUpdate();
        }
    }

    public static void ReleaseAll()
    {
        foreach (var body in Bodies.Values)
            body.Release();

        Bodies.Clear();
        AnimatedETMap.Clear();
    }
}
