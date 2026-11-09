using UnityEngine;

namespace FBTMod;

internal static class RotationHelpers
{
    public static Quaternion ToLocalRotation(Transform root, Quaternion worldRot) => Quaternion.Inverse(root.rotation) * worldRot;

    public static Quaternion ToWorldRotation(Transform root, Quaternion localRot) => root.rotation * localRot;
}
