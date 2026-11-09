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
    }

    public MelonPreferences_Category Category { get; }
}
