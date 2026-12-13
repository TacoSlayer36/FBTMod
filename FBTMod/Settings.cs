using FBTMod.Services;
using MelonLoader;
using UIFramework;

namespace FBTMod;

internal sealed class Settings
{
    private const string UserDataPath = "UserData/FullBodyTracking";
    private const string ConfigFileName = "config.cfg";

    private readonly MelonPreferences_Entry<string> _newMoveName;

    public Settings(CalibrationService calibration, FootPoseService footPoses, BodyTrackingService bodyTracking)
    {
        // Doesn't create it if it already exists
        Directory.CreateDirectory(UserDataPath);

        Category = MelonPreferences.CreateCategory("FBTMod_Settings", "Full-Body Tracking");
        Category.SetFilePath(Path.Combine(UserDataPath, ConfigFileName));

        UI.CreateButtonEntry(Category, "Calibrate", "Calibrate",
            "Starts FBT Calibration. Line yourself up with the shown pose, then pres both triggers to confirm.",
            calibration.StartCalibration);

        UI.CreateButtonEntry(Category, "Clear Calibration", "Clear Calibration",
            "Forgets the FBT calibration and gives your legs back to the game.",
            calibration.Reset);

        ShowTrackingMarkers = Category.CreateEntry("FBT_ShowTrackingMarkers", false, "Show Tracking Markers",
            "Show spheres at the location of each body tracker.");
        bodyTracking.ShowDebug = ShowTrackingMarkers.Value;
        ShowTrackingMarkers.OnEntryValueChanged.Subscribe((_, shown) => bodyTracking.ShowDebug = shown);

        FBTReplayExtension.RecordFBT = Category.CreateEntry("FBT_RecordFBT", true, "Record FBT", "Record full body tracking in ReplayMod");

        _newMoveName = Category.CreateEntry("FBT_NewMoveName", "Straight", "New Move Name", "An existing rumble move name for your sequence to activate.");

        UI.CreateButtonEntry(Category, "Add Current Pose", "Add Current Pose",
            "Adds the current pose of your feet to the sequence.",
            footPoses.AddCurrentPose);

        UI.CreateButtonEntry(Category, "Save Current Sequence", "Save Current Sequence",
            "Saves the current sequence of poses to allow you to hit the custom sequence. Clears stored sequence.",
            () => footPoses.SaveCurrentSequence(() => _newMoveName.EditedValue));

        UI.CreateButtonEntry(Category, "Clear Poses", "Clear Poses",
            "Clears all custom poses.",
            footPoses.ClearPoses);

        RelayEnabled = Category.CreateEntry("FBT_RelayEnabled", true, "Share FBT With Others",
            "Requires Restart.");
        RelayHost = Category.CreateEntry("FBT_RelayHost", "145.241.205.4", "Relay Host",
            "FBT relay server IP. Requires restart.");
        RelayPort = Category.CreateEntry("FBT_RelayPort", 7777, "Relay Port",
            "FBT relay server UDP Port. Requires restart.");
        PhotonEventCode = Category.CreateEntry("FBT_PhotonEventCode", 177, "Photon Event Code",
            "Photon event code. Requires restart.");

        EyeCategory = MelonPreferences.CreateCategory("FBTMod_EyeSettings", "Eye Tracking");
        EyeCategory.SetFilePath(Path.Combine(UserDataPath, ConfigFileName));

        EnableEyeTracking = EyeCategory.CreateEntry("FBT_EnableEyeTracking", true, "Enable Eye Tracking",
            "Use eye tracking if your hardware supports it.");
        ShowGazeVisualizer = EyeCategory.CreateEntry("FBT_ShowGazeVisualizer", true, "Show Gaze Visualizer",
            "Show an indicator of where you are looking on the Legacy Camera.");
        ETReplayExtension.RecordET = EyeCategory.CreateEntry("FBT_RecordET", true, "Record ET", "Record eye tracking in ReplayMod");
        EyeSeparationOffset = EyeCategory.CreateEntry("FBT_EyeSeparationOffset", -15f, "Eye Separation",
            "Offset how far apart your eyes are looking");
    }

    public MelonPreferences_Entry<bool> ShowTrackingMarkers { get; }

    public MelonPreferences_Entry<bool> EnableEyeTracking { get; }

    public MelonPreferences_Entry<bool> ShowGazeVisualizer { get; }

    public MelonPreferences_Entry<float> EyeSeparationOffset { get; }

    public MelonPreferences_Category EyeCategory { get; }

    public MelonPreferences_Entry<bool> RelayEnabled { get; }

    public MelonPreferences_Entry<string> RelayHost { get; }

    public MelonPreferences_Entry<int> RelayPort { get; }

    public MelonPreferences_Entry<int> PhotonEventCode { get; }

    public MelonPreferences_Category Category { get; }
}
