using Il2CppRUMBLE.Players;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FBTMod.Services;

internal sealed class SkeletonService
{
    private Transform? _referenceSkeleton;

    public void EnsureReferenceSkeleton()
    {
        if (_referenceSkeleton != null)
            return;

        var templateController = Resources
            .FindObjectsOfTypeAll<PlayerController>()
            .First(p => !p.gameObject.scene.IsValid());

        var visuals = templateController.PlayerVisuals.transform;

        _referenceSkeleton = Object.Instantiate(visuals.GetChild(1).gameObject).transform;
        _referenceSkeleton.name = "FBT_ReferenceSkeleton";
        _referenceSkeleton.gameObject.SetActive(false);
        Object.DontDestroyOnLoad(_referenceSkeleton.gameObject);
    }

    // T-Pose
    public void ToggleTPose(PlayerController target, bool toggle)
    {
        target.PlayerIK.enabled = !toggle;
        target.PlayerIK.VrIK.enabled = !toggle;

        var animator = target.PlayerAnimator.animator;
        animator.enabled = !toggle;

        if (toggle && _referenceSkeleton != null)
        {
            var playerSkeleton = animator.transform.GetChild(1);
            CopySkeleton(playerSkeleton, _referenceSkeleton);
        }
    }

    private static void CopySkeleton(Transform target, Transform source)
    {
        target.localRotation = source.localRotation;

        for (var i = 0; i < target.childCount; i++)
        {
            var targetChild = target.GetChild(i);
            var sourceChild = source.Find(targetChild.name);

            if (sourceChild != null)
                CopySkeleton(targetChild, sourceChild);
        }
    }
}
