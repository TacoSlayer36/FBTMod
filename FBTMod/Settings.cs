using FBTMod.Services;
using MelonLoader;
using UIFramework;

namespace FBTMod;

internal sealed class Settings
{
    private const string UserDataPath = "UserData/FullBodyTracking";
    private const string ConfigFileName = "config.cfg";

    private readonly MelonPreferences_Entry<string> _newMoveName;

    public Settings(CalibrationService calibration, FootPoseService footPoses)
    {
        // Doesn't create it if it already exists
        Directory.CreateDirectory(UserDataPath);

        Category = MelonPreferences.CreateCategory("FBTMod_Settings", "Full-Body Tracking");
        Category.SetFilePath(Path.Combine(UserDataPath, ConfigFileName));

        UI.CreateButtonEntry(Category, "Calibrate", "Calibrate",
            "Starts FBT Calibration. Line yourself up with the shown pose, then pres both triggers to confirm.",
            calibration.StartCalibration);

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
    }

    public MelonPreferences_Entry<bool> RelayEnabled { get; }

    public MelonPreferences_Entry<string> RelayHost { get; }

    public MelonPreferences_Entry<int> RelayPort { get; }

    public MelonPreferences_Entry<int> PhotonEventCode { get; }

    public MelonPreferences_Category Category { get; }
}
