using FBTMod.Models;
using RumbleRelay.Protocol;
using UnityVector3 = UnityEngine.Vector3;
using UnityQuaternion = UnityEngine.Quaternion;
using System.Numerics;

namespace FBTMod.Networking;

internal static class PoseMapping
{
    public static readonly (TrackerRole Role, TrackerSlot Slot)[] Roles =
    [
        (TrackerRole.Chest, TrackerSlot.Chest),
        (TrackerRole.Hips, TrackerSlot.Hips),
        (TrackerRole.LeftKnee, TrackerSlot.LeftKnee),
        (TrackerRole.RightKnee, TrackerSlot.RightKnee),
        (TrackerRole.LeftFoot, TrackerSlot.LeftFoot),
        (TrackerRole.RightFoot, TrackerSlot.RightFoot),
    ];

    public static Vector3 ToNumerics(this UnityVector3 v) => new(v.x, v.y, v.z);

    public static Quaternion ToNumerics(this UnityQuaternion q) => new (q.x, q.y, q.z, q.w);

    public static UnityVector3 ToUnity(this Vector3 v) => new(v.X, v.Y, v.Z);

    public static UnityQuaternion ToUnity(this Quaternion q) => new(q.X, q.Y, q.Z, q.W);
}
