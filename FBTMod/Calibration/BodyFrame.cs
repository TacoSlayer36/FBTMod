using UnityEngine;

namespace FBTMod.Calibration;

internal sealed class BodyFrame
{
    private BodyFrame(Vector3 origin, Quaternion rotation)
    {
        Origin = origin;
        Rotation = rotation;
    }

    public Vector3 Origin { get; }
    public Quaternion Rotation { get; }

    public Vector3 Forward => Rotation * Vector3.forward;
    public Vector3 Right => Rotation * Vector3.right;

    public static BodyFrame Create(Vector3 headPosition, float floorY, Vector3 forward)
    {
        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
            forward = Vector3.forward;

        return new BodyFrame(
            new Vector3(headPosition.x, floorY, headPosition.z),
            Quaternion.LookRotation(forward.normalized, Vector3.up));
    }

    public static Vector3 HeadsetHeading(Quaternion headsetRotation)
    {
        var forward = headsetRotation * Vector3.forward;
        var flat = new Vector3(forward.x, 0f, forward.z);

        if (flat.sqrMagnitude > 0.04f)
            return flat.normalized;

        var up = headsetRotation * Vector3.up;
        var flatUp = new Vector3(up.x, 0f, up.z) * (forward.y < 0f ? 1f : -1f);

        return flatUp.sqrMagnitude > 0.0001f ? flatUp.normalized : Vector3.forward;
    }

    public Vector3 ToLocal(Vector3 worldPoint) => Quaternion.Inverse(Rotation) * (worldPoint - Origin);

    public Vector3 MapPointTo(BodyFrame other, Vector3 worldPoint) => other.Origin + (other.Rotation * ToLocal(worldPoint));

    public Quaternion MapRotationTo(BodyFrame other, Quaternion worldRotation) =>
        other.Rotation * Quaternion.Inverse(Rotation) * worldRotation;
}
