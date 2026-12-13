using FBTMod.Models;
using UnityEngine;

namespace FBTMod.IK;

internal sealed class LegIKSolver
{
    private readonly Transform _upperLeg;
    private readonly Transform _lowerLeg;
    private readonly Transform _foot;

    private readonly TrackerPose _footTarget;
    private readonly TrackerPose _kneeHint;

    public float Weight { get; set; } = 1f;

    public float LegTwistWeight { get; set; } = 0.3f;

    private readonly float _upperLen;
    private readonly float _lowerLen;

    private Vector3 _lastGoodBendDir;

    public LegIKSolver(
        Transform upperLeg,
        Transform lowerLeg,
        Transform foot,
        TrackerPose footTarget,
        TrackerPose kneeHint,
        Vector3 defaultBendDir
    )
    {
        _upperLeg = upperLeg;
        _lowerLeg = lowerLeg;
        _foot = foot;

        _footTarget = footTarget;
        _kneeHint = kneeHint;

        _upperLen = Vector3.Distance(_upperLeg.position, _lowerLeg.position);
        _lowerLen = Vector3.Distance(_lowerLeg.position, foot.position);

        _lastGoodBendDir = defaultBendDir.sqrMagnitude > 0.0001f
            ? defaultBendDir.normalized
            : Vector3.forward;
    }

    public void Solve()
    {
        if (_upperLeg == null || _lowerLeg == null || _foot == null)
            return;

        var hipPos = _upperLeg.position;
        var targetFootPos = _footTarget.Position;

        var hipToFoot = targetFootPos - hipPos;

        if (hipToFoot.sqrMagnitude < 0.0001f)
            return;

        var maxReach = _upperLen + _lowerLen - 0.001f;
        var minReach = Mathf.Abs(_upperLen - _lowerLen) + 0.001f;

        var rawDist = hipToFoot.magnitude;
        var dist = Mathf.Clamp(rawDist, minReach, maxReach);

        // Direction from the hip to the foot with distance removed.
        var legForward = hipToFoot.normalized;
        // Clamped foot tracker position based off avatar leg length
        var solvedFootPos = hipPos + (legForward * dist);

        var hipToKneeHint = _kneeHint.Position - hipPos;
        // Flattens the vector to only tell which side of the hip-to-foot line it's on rather than the distance along it.
        var bendDir = Vector3.ProjectOnPlane(hipToKneeHint, legForward);

        // Corrections in case of odd positioning
        if (bendDir.sqrMagnitude < 0.0001f)
            bendDir = Vector3.ProjectOnPlane(_lastGoodBendDir, legForward);

        if (bendDir.sqrMagnitude < 0.0001f)
            bendDir = Vector3.ProjectOnPlane(_upperLeg.forward, legForward);

        if (bendDir.sqrMagnitude < 0.0001f)
            return;

        bendDir.Normalize();

        // Sudden flip correction
        if (Vector3.Dot(bendDir, _lastGoodBendDir) < -0.25f)
            bendDir = _lastGoodBendDir;
        else
            _lastGoodBendDir = bendDir;

        // Knee Position calculation
        var x = ((dist * dist) + (_upperLen * _upperLen) - (_lowerLen * _lowerLen)) / (2f * dist);
        var ySquared = (_upperLen * _upperLen) - (x * x);
        var y = Mathf.Sqrt(Mathf.Max(0f, ySquared));

        var solvedKneePos = hipPos + (legForward * x) + (bendDir * y);

        // The knee is a position with distance upper leg length from the hip, and lower leg length from the foot.
        // To solve for that, we find how far along the hip-to-foot line we have to go before the knee is perpendicular to this point.
        // Then, to solve for the y position, we have x^2 + y^2 = _upperLen^2. We can solve for y to see how far the knee sticks out.

        // To find the position of the knee that fits within the length of the avatar's leg:
        // We start at the hip, and then move x along the hip-to-foot line. This puts us so the knee is perpendicular to this point.
        // Then, we move y in the knee bend direction, which is the distance perpendicular to the hip-to-foot line. This gives us the final
        // solved knee position.

        // Start with the knee roughly well oriented. this is for the thigh's inline rotation
        _upperLeg.rotation = Quaternion.Slerp(_upperLeg.rotation, _kneeHint.Rotation, LegTwistWeight);
        // Rotates the upper leg transform so the child joint, the knee, points toward the solved position
        RotateBoneToPoint(_upperLeg, _lowerLeg.position, solvedKneePos, Weight);
        // Simply rotates the lower leg's end point to match the (clamped) foot tracker position.
        RotateBoneToPoint(_lowerLeg, _foot.position, solvedFootPos, Weight);

        _foot.rotation = _footTarget.Rotation;
    }

    private static void RotateBoneToPoint(Transform bone, Vector3 currentEndPos, Vector3 desiredEndPos, float weight)
    {
        var currentDir = currentEndPos - bone.position;
        var desiredDir = desiredEndPos - bone.position;

        if (currentDir.sqrMagnitude < 0.0001f || desiredDir.sqrMagnitude < 0.0001f)
            return;

        var delta = Quaternion.FromToRotation(currentDir, desiredDir);
        var targetRotation = delta * bone.rotation;

        bone.rotation = Quaternion.Slerp(bone.rotation, targetRotation, Mathf.Clamp01(weight));
    }
}
