using FBTMod.IK;
using FBTMod.Networking;
using FBTMod.Replay;
using FBTMod.Services;
using Il2CppRUMBLE.Managers;
using Il2CppRUMBLE.Players;
using MelonLoader;
using RumbleModdingAPI.RMAPI;
using UIFramework;
using UnityEngine;
using FbtMod = FBTMod.FbtMod;

[assembly: MelonInfo(typeof(FbtMod), "FBTMod", "1.0.0", "ERROR")]
[assembly: MelonGame("Buckethead Entertainment", "RUMBLE")]
[assembly: MelonAdditionalDependencies("UIFramework")]
[assembly: MelonOptionalDependencies("ReplayMod")]
[assembly: MelonColor(255, 255, 0, 0), MelonAuthorColor(255, 255, 0, 0)]

namespace FBTMod;

public class FbtMod : MelonMod
{
    private readonly OpenVrService _openVr = new();
    private readonly SkeletonService _skeleton = new();
    private readonly CalibrationService _calibration;
    private readonly FootPoseService _footPoses;
    private readonly BodyTrackingService _bodyTracking;
    private readonly INetworkingService _networking;
    private readonly EyeTrackingService _eyeTracking = new();

    private int _legsSolvedFrame = -1;

    public FbtMod()
    {
        _calibration = new CalibrationService(_openVr, _skeleton);
        _footPoses = new FootPoseService(_calibration);
        _bodyTracking = new BodyTrackingService(_openVr, _calibration);
        _networking = new NetworkingService(_calibration, _eyeTracking);
    }

    public static Player LocalPlayer => PlayerManager.instance.LocalPlayer;

    public override void OnInitializeMelon()
    {
        Logger.Melon = LoggerInstance;

        var settings = new Settings(_calibration, _footPoses, _bodyTracking);
        UI.RegisterMelon(this, settings.Category, settings.EyeCategory);

        _eyeTracking.Bind(settings, this);

        VrikSolverPatch.Solving += OnVrikSolving;
        VrikSolverPatch.Solved += OnVrikSolved;
        VrikSolverPatch.Solving += DrivenBody.OnVrikSolving;
        VrikSolverPatch.Solved += DrivenBody.OnVrikSolved;

        _openVr.Initialize();
        _networking.Start(settings);
    }

    public override void OnEarlyInitializeMelon() => ReplaySupport.TryRegister(_calibration, _eyeTracking);

    public override void OnLateInitializeMelon() =>
        Actions.onMapInitialized += _ => OnMapInitialized();

    public override void OnApplicationQuit()
    {
        _networking.Shutdown();
        _eyeTracking.StopEyeTracking();
        _openVr.Shutdown();
    }

    private void OnMapInitialized()
    {
        _skeleton.EnsureReferenceSkeleton();
        _calibration.OnMapChanged();
        _bodyTracking.CreateDebugSpheres();
        _networking.OnMapInitialized();
        _eyeTracking.OnMapInitialized();
        ReplaySupport.ReleaseAll();
    }

    public override void OnUpdate()
    {
        _networking.Update();
        _eyeTracking.Update();

        if (!_openVr.IsInitialized || LocalPlayer?.Controller == null)
            return;

        _openVr.UpdateTrackers(TrackingOrigin(LocalPlayer.Controller));
        _bodyTracking.UpdateRuntimeTrackers();
    }

    public override void OnLateUpdate()
    {
        _calibration.EnsureAttached();

        if (_calibration.IsCalibrated && !_calibration.IsCalibrating)
        {
            _footPoses.UpdateSequences();

            if (_legsSolvedFrame != Time.frameCount)
                _bodyTracking.SolveLegs();
        }

        _networking.LateUpdate();
        _eyeTracking.LateUpdate();
        ReplaySupport.LateUpdate();
    }

    internal static Transform TrackingOrigin(PlayerController controller)
    {
        var origin = controller.PlayerVR.Origin;
        return origin != null ? origin : controller.PlayerVR.transform;
    }

    // The rig has moved since OnUpdate; re-read the trackers so the body doesn't trail behind it.
    private void OnVrikSolving(IntPtr vrik)
    {
        if (!_calibration.IsCalibrated || _calibration.IsCalibrating || vrik != _calibration.AttachedVrik || LocalPlayer?.Controller == null)
            return;

        _openVr.UpdateTrackers(TrackingOrigin(LocalPlayer.Controller));
        _bodyTracking.UpdateRuntimeTrackers();
    }

    private void OnVrikSolved(IntPtr vrik)
    {
        if (!_calibration.IsCalibrated || _calibration.IsCalibrating || vrik != _calibration.AttachedVrik)
            return;

        _bodyTracking.SolveLegs();
        _legsSolvedFrame = Time.frameCount;
    }
}
