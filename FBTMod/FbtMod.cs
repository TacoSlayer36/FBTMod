using FBTMod.Networking;
using FBTMod.Services;
using Il2CppRUMBLE.Managers;
using Il2CppRUMBLE.Players;
using MelonLoader;
using RumbleModdingAPI.RMAPI;
using UIFramework;
using FbtMod = FBTMod.FbtMod;

[assembly: MelonInfo(typeof(FbtMod), "FBTMod", "1.0.0", "ERROR")]
[assembly: MelonGame("Buckethead Entertainment", "RUMBLE")]
[assembly: MelonAdditionalDependencies("UIFramework")]

namespace FBTMod;

public class FbtMod : MelonMod
{
    private readonly OpenVrService _openVr = new();
    private readonly SkeletonService _skeleton = new();
    private readonly CalibrationService _calibration;
    private readonly FootPoseService _footPoses;
    private readonly BodyTrackingService _bodyTracking;
    private readonly INetworkingService _networking;

    public FbtMod()
    {
        _calibration = new CalibrationService(_openVr, _skeleton);
        _footPoses = new FootPoseService(_calibration);
        _bodyTracking = new BodyTrackingService(_openVr, _calibration);
        _networking = new NetworkingService(_calibration);
    }

    public static Player LocalPlayer => PlayerManager.instance.LocalPlayer;

    public override void OnInitializeMelon()
    {
        Logger.Melon = LoggerInstance;

        var settings = new Settings(_calibration, _footPoses);
        UI.RegisterMelon(this, settings.Category);

        _openVr.Initialize();
        _networking.Start(settings);
    }

    public override void OnLateInitializeMelon() =>
        Actions.onMapInitialized += _ => OnMapInitialized();

    public override void OnApplicationQuit()
    {
        _networking.Shutdown();
        _openVr.Shutdown();
    }

    private void OnMapInitialized()
    {
        _skeleton.EnsureReferenceSkeleton();
        _calibration.Reset();
        _bodyTracking.CreateDebugSpheres();
        _networking.OnMapInitialized();
    }

    public override void OnUpdate()
    {
        _networking.Update();

        if (!_openVr.IsInitialized || LocalPlayer?.Controller == null)
            return;

        _openVr.UpdateTrackers(LocalPlayer.Controller.PlayerVR.transform);
        _bodyTracking.UpdateRuntimeTrackers();
    }

    public override void OnLateUpdate()
    {
        if (_calibration.IsCalibrated && !_calibration.IsCalibrating)
        {
            _bodyTracking.UpdateRuntimeTrackers();
            _bodyTracking.ApplyHipAndChestTracking();
            _footPoses.UpdateSequences();
            _bodyTracking.SolveLegs();
        }

        _networking.LateUpdate();
    }
}
