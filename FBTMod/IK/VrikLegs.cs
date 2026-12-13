using Il2CppRUMBLE.Players;

namespace FBTMod.IK;

internal static class VrikLegs
{
    public static void SetEnabled(PlayerController controller, bool enabled)
    {
        var ik = controller.PlayerIK.VrIK;
        var value = enabled ? 1f : 0f;

        ik.solver.hasLegs = enabled;

        ik.solver.leftLeg.positionWeight = value;
        ik.solver.rightLeg.positionWeight = value;

        ik.solver.leftLeg.rotationWeight = value;
        ik.solver.rightLeg.rotationWeight = value;

        ik.solver.leftLeg.bendGoalWeight = value;
        ik.solver.rightLeg.bendGoalWeight = value;
    }
}
