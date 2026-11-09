using UnityEngine;

namespace FBTMod.Models;

internal struct TrackerState
{
    public uint DeviceIndex { get; set; }
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; }
    public bool IsConnected { get; set; }
}

internal enum TrackerRole
{
    Unassigned,
    Chest,
    Hips,
    LeftKnee,
    RightKnee,
    LeftFoot,
    RightFoot
}

// Offsets
internal struct TrackerCalibration
{
    public uint DeviceIndex { get; set; }
    public TrackerPose Offset { get; set; }
}

internal sealed class TrackerPose
{
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; }
}
