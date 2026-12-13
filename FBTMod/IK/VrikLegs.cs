using Il2CppRUMBLE.Players;
using UnityEngine;

namespace FBTMod.IK;

internal static class VrikLegs
{
    public static void SetEnabled(PlayerController controller, bool enabled) =>
        SetEnabled(controller, enabled, enabled);

    public static void SetEnabled(PlayerController controller, bool leftEnabled, bool rightEnabled)
    {
        var solver = controller.PlayerIK.VrIK.solver;
        var left = leftEnabled ? 1f : 0f;
        var right = rightEnabled ? 1f : 0f;

        solver.hasLegs = leftEnabled || rightEnabled;

        solver.leftLeg.positionWeight = left;
        solver.rightLeg.positionWeight = right;

        solver.leftLeg.rotationWeight = left;
        solver.rightLeg.rotationWeight = right;

        solver.leftLeg.bendGoalWeight = left;
        solver.rightLeg.bendGoalWeight = right;
    }

    public static void SetBodyTargets(PlayerController controller, Transform? pelvis, Transform? chestGoal)
    {
        var spine = controller.PlayerIK.VrIK.solver.spine;

        spine.pelvisTarget = pelvis;
        spine.pelvisPositionWeight = pelvis != null ? 1f : 0f;
        spine.pelvisRotationWeight = pelvis != null ? 1f : 0f;

        spine.chestGoal = chestGoal;
        spine.chestGoalWeight = chestGoal != null ? 1f : 0f;
    }
}
