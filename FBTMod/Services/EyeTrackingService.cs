using BuildSoft.OscCore;
using Il2CppRUMBLE.Managers;
using Il2CppRUMBLE.Players;
using MelonLoader;
using RumbleModdingAPI.RMAPI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FBTMod.Services;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Lives as long as the mod; StopEyeTracking() disposes the server.")]
internal sealed class EyeTrackingService
{
    private readonly Dictionary<IntPtr, EyeTracking> _others = [];

    private OscServer? _server;
    private Settings? _settings;

    public bool GlobalInit { get; private set; }

    public float LocalLeftPitch { get; private set; }
    public float LocalLeftYaw { get; private set; }
    public float LocalRightPitch { get; private set; }
    public float LocalRightYaw { get; private set; }
    public float LocalCloseAmount { get; private set; }

    public EyeTracking? LocalET { get; private set; }

    public Material? GazeVisualizerMat { get; private set; }
    public GameObject? GazeVisualizerPanel { get; private set; }

    public bool EnableEyeTracking => _settings?.EnableEyeTracking.Value ?? false;

    public bool IsRunning => _server != null;

    public void Bind(Settings settings, MelonMod mod)
    {
        _settings = settings;

        // Load gaze visualizer from asset bundle
        GazeVisualizerPanel = Object.Instantiate(AssetBundles.LoadAssetFromStream<GameObject>(mod, "FBTMod.assets.fbt", "GazeVisualizer"));
        Object.DontDestroyOnLoad(GazeVisualizerPanel);
        GazeVisualizerMat = GazeVisualizerPanel.GetComponentInChildren<Image>().material;
        GazeVisualizerPanel.SetActive(false);

        settings.EnableEyeTracking.OnEntryValueChanged.Subscribe(OnEnableEyeTrackingToggled);
        settings.ShowGazeVisualizer.OnEntryValueChanged.Subscribe(OnShowGazeVisualizerToggled);
    }

    public void OnMapInitialized()
    {
        var controller = FbtMod.LocalPlayer?.Controller;
        if (controller != null && (LocalET == null || LocalET.Owner.Pointer != controller.Pointer))
        {
            LocalET = new EyeTracking(controller, this)
            {
                Type = FBTType.Tracked,
                Disabled = false
            };
        }

        if (!GlobalInit && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Gym")
        {
            RunGlobalInit();
        }
    }

    private void RunGlobalInit()
    {
        if (_settings?.EnableEyeTracking.Value == true) StartEyeTracking();

        GlobalInit = true;
    }

    public void Update()
    {
        var head = LocalET?.Owner?.PlayerVR?.headset?.Transform;
        if (head == null) return;

        LocalET!.Update();
    }

    public void LateUpdate()
    {
        LocalET?.LateUpdate();

        foreach (var (key, et) in _others.ToList())
        {
            if (et.Owner == null || et.Owner.WasCollected)
            {
                _others.Remove(key);
                continue;
            }

            et.LateUpdate();
        }
    }

    public EyeTracking GetOrCreate(PlayerController controller, FBTType type)
    {
        if (!_others.TryGetValue(controller.Pointer, out var et) || et.Type != type)
            _others[controller.Pointer] = et = new EyeTracking(controller, this) { Type = type };

        return et;
    }

    public EyeTracking? Find(PlayerController controller) =>
        _others.TryGetValue(controller.Pointer, out var et) && !et.Disabled ? et : null;

    public IEnumerable<EyeTracking> Others(FBTType type) => _others.Values.Where(et => et.Type == type);

    public void Release(PlayerController controller) => _others.Remove(controller.Pointer);

    public void ReleaseAll(FBTType type)
    {
        foreach (var (key, _) in _others.Where(o => o.Value.Type == type).ToList())
            _others.Remove(key);
    }

    public void StartEyeTracking()
    {
        _server = new OscServer(9000);

        _server.TryAddMethod("/tracking/eye/LeftRightPitchYaw", OnPitchYaw);
        _server.TryAddMethod("/tracking/eye/EyesClosedAmount", OnEyesClosed);

        Logger.Info("Listening for eye tracking on port 9000...");
        _server.Start();

        GazeVisualizerPanel?.SetActive(_settings?.ShowGazeVisualizer.EditedValue ?? false);

        PlayerManager.Instance.LocalPlayer.Controller.PlayerEyeSystem.enabled = false;
    }

    public void StopEyeTracking()
    {
        if (_server == null) return;

        _server.Dispose();
        _server = null;
        GazeVisualizerPanel?.SetActive(false);
        PlayerManager.Instance.LocalPlayer.Controller.PlayerEyeSystem.enabled = true;
    }

    private void OnPitchYaw(OscMessageValues values)
    {
        var separation = _settings?.EyeSeparationOffset.Value ?? 0f;

        LocalLeftPitch = values.ReadFloatElement(0);
        LocalLeftYaw = values.ReadFloatElement(1) - separation;
        LocalRightPitch = values.ReadFloatElement(2);
        LocalRightYaw = values.ReadFloatElement(3) + separation;
    }

    private void OnEyesClosed(OscMessageValues values) => LocalCloseAmount = values.ReadFloatElement(0);

    private void OnEnableEyeTrackingToggled(bool _, bool newValue)
    {
        if (newValue) StartEyeTracking();
        else StopEyeTracking();
    }

    private void OnShowGazeVisualizerToggled(bool _, bool newValue) => GazeVisualizerPanel?.SetActive(newValue);
}
