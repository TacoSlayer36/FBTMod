using FBTMod.Services;
using Il2CppRUMBLE.Players;
using Il2CppRUMBLE.Players.Scaling;
using Il2CppRUMBLE.Utilities;
using UnityEngine;

namespace FBTMod;

internal enum FBTType
{
    Tracked,
    Networked,
    Animated,
    None
}

internal sealed class EyeTracking(PlayerController owner, EyeTrackingService service)
{
    private readonly EyeTrackingService _service = service;

    public PlayerController Owner { get; } = owner;

    public float LeftPitch { get; set; }
    public float RightPitch { get; set; }
    public float LeftYaw { get; set; }
    public float RightYaw { get; set; }
    public float CloseAmount { get; set; }

    public FBTType Type { get; set; } = FBTType.None;

    public bool Disabled { get; set; } = true;

    public void Update()
    {
        if (!_service.GlobalInit) return;
        if (Disabled) return;

        if (Type is FBTType.Tracked)
        {
            LeftPitch = _service.LocalLeftPitch;
            LeftYaw = _service.LocalLeftYaw;
            RightPitch = _service.LocalRightPitch;
            RightYaw = _service.LocalRightYaw;
            CloseAmount = _service.LocalCloseAmount;
        }

        var head = Owner.PlayerVR.headset.Transform;

        var avgPitch = (LeftPitch + RightPitch) / 2f;
        var avgYaw = (LeftYaw + RightYaw) / 2f;
        var lookDir = head.rotation * Quaternion.Euler(avgPitch, avgYaw * 1.2f, 0.0f) * Vector3.forward;

        Vector3 lookTarget;
        if (Physics.Raycast(head.position + (lookDir * 0.4f), lookDir, out var hit, 100f))
        {
            lookTarget = hit.point + (lookDir * -0.3f);
        }
        else
        {
            lookTarget = head.transform.position + (lookDir * 100f);
        }

        Vector2 screenPoint = RecordingCamera.Instance.LegacyCamera.WorldToScreenPoint(lookTarget);

        var dist = Vector3.Distance(head.transform.position, lookTarget);

        if (Type is FBTType.Tracked && _service.GazeVisualizerMat != null)
        {
            _service.GazeVisualizerMat.SetFloat("_Darkness", 0.7f);
            _service.GazeVisualizerMat.SetFloat("_Proportional", 1f - CloseAmount);
            _service.GazeVisualizerMat.SetFloat("_Radius", 1f / Mathf.Clamp(dist, 2.25f, 60f) / 7.5f);
            _service.GazeVisualizerMat.SetVector("_Center", new Vector4(screenPoint.x / Screen.width, screenPoint.y / Screen.height, 0f, 0f));
        }
    }

    public void LateUpdate()
    {
        if (Disabled) return;

        if (Type is FBTType.Tracked && _service.EnableEyeTracking)
        {
            UpdateBones();
        }
        if (Type is FBTType.Networked)
        {
            UpdateBones();
        }
        if (Type is FBTType.Animated)
        {
            // Animation is applied by ETReplayExtension
            UpdateBones();
        }
    }

    public Quaternion GetLeftEyeRot() => Quaternion.Euler((RightPitch + LeftPitch) / 2f, LeftYaw, 0.0f);

    public Quaternion GetRightEyeRot() => Quaternion.Euler((RightPitch + LeftPitch) / 2f, RightYaw, 0.0f);

    public float GetCloseAmount() => CloseAmount;

    public void SetLeftEyeRot(Quaternion rot)
    {
        LeftPitch = Mathf.DeltaAngle(0f, rot.eulerAngles.x);
        LeftYaw = Mathf.DeltaAngle(0f, rot.eulerAngles.y);
    }

    public void SetRightEyeRot(Quaternion rot)
    {
        RightPitch = Mathf.DeltaAngle(0f, rot.eulerAngles.x);
        RightYaw = Mathf.DeltaAngle(0f, rot.eulerAngles.y);
    }

    public void SetCloseAmount(float closeAmount) => CloseAmount = closeAmount;

    private void UpdateBones()
    {
        if (Owner == null) return;

        var boneDefinitions = Owner.PlayerVisuals.GetComponent<RigDefinition>().boneDefinitions;

        var leftEyeBone = boneDefinitions[32].Transform;
        leftEyeBone.transform.localRotation = GetLeftEyeRot() * Quaternion.Euler(90f, 0f, 0f);

        var rightEyeBone = boneDefinitions[33].Transform;
        rightEyeBone.transform.localRotation = GetRightEyeRot() * Quaternion.Euler(90f, 0f, 0f);


        {
            var leftEyelidBone = boneDefinitions[27].Transform;
            var closedRot = Quaternion.Euler(-110f, leftEyelidBone.localEulerAngles.y, leftEyelidBone.localEulerAngles.z);
            var openRot = Quaternion.Euler(-65f, leftEyelidBone.localEulerAngles.y, leftEyelidBone.localEulerAngles.z);
            leftEyelidBone.localRotation = Quaternion.Slerp(openRot, closedRot, CloseAmount);
        }

        {
            var rightEyelidBone = boneDefinitions[28].Transform;
            var closedRot = Quaternion.Euler(-110f, rightEyelidBone.localEulerAngles.y, rightEyelidBone.localEulerAngles.z);
            var openRot = Quaternion.Euler(-65f, rightEyelidBone.localEulerAngles.y, rightEyelidBone.localEulerAngles.z);
            rightEyelidBone.localRotation = Quaternion.Slerp(openRot, closedRot, CloseAmount);
        }

        /*
         * Lower L: 21
         * Lower R: 22
         * Upper L: 27
         * Upper R: 28
         */
    }
}
