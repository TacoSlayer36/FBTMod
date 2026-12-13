using FBTMod.IK;
using FBTMod.Services;
using Il2CppExitGames.Client.Photon;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppRUMBLE.Managers;
using Il2CppPhoton.Pun;
using Il2CppPhoton.Realtime;
using RumbleRelay.Client;
using RumbleRelay.Protocol;
using System.Text.RegularExpressions;
using UnityEngine;

namespace FBTMod.Networking;

internal interface INetworkingService
{
    void LateUpdate();
    void OnMapInitialized();
    void OnPhotonEvent(EventData photonEvent);
    void Shutdown();
    void Start(Settings settings);
    void Update();
}

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Lives as long as the mod; the relay client is disposed in Shutdown (OnApplicationQuit).")]
internal sealed class NetworkingService(CalibrationService calibration, EyeTrackingService eyeTracking) : INetworkingService
{
    private const float SendInterval = 1f / 30f;
    private const float PruneInterval = 1f;
    private const float StaleSeconds = 1f;
    private const float Smoothing = 20f;

    private static readonly Regex RichText = new("<[^>]*>", RegexOptions.Compiled);

    private readonly CalibrationService _calibration = calibration;
    private readonly EyeTrackingService _eyeTracking = eyeTracking;
    private readonly Dictionary<int, DrivenBody> _bodies = [];
    private readonly HashSet<int> _boundActors = [];
    private readonly List<int> _scratch = [];
    private readonly PoseFrame _outgoing = new();

    private RelayClient? _relay;
    private FbtClient? _fbt;
    private byte _eventCode;
    private string? _photonRoom;
    private float _nextSend;
    private float _nextPrune;
    private bool _connectRequested;

    public static NetworkingService? Instance { get; private set; } // For harmony to bind PhotonCachedEvent

    public void Start(Settings settings)
    {
        if (!settings.RelayEnabled.Value)
        {
            Logger.Info("FBT networking is turned off in settings.");
            return;
        }

        _eventCode = (byte)Math.Clamp(settings.PhotonEventCode.Value, 1, 199);
        _relay = new RelayClient(new RelayClientOptions
        {
            Host = settings.RelayHost.Value,
            Port = settings.RelayPort.Value,
            ClientInfo = "FBTMod/" + typeof(NetworkingService).Assembly.GetName().Version,
            GetCredential = () => Task.FromResult(RelayCredential.Anonymous(LocalName())),
            Log = message => Logger.Debug("[relay] " + message),
        });
        _fbt = _relay.Register(new FbtClient());
        _fbt.LocalBindingReady += _ => PublishRemoteIdentifier();
        _fbt.BoundPoseReceived += OnBoundPose;

        Instance = this;
        Logger.Info($"FBT sharing on: relay {settings.RelayHost.Value}:{settings.RelayPort.Value}, Photon event {_eventCode}.");
    }

    public void Update()
    {
        if (_relay == null || _fbt == null)
            return;

        if (!_connectRequested)
        {
            // Wait for the username before logging in.
            if (LocalName().Length == 0 && !PhotonNetwork.InRoom)
                return;
            _connectRequested = true;
            _relay.Connect();
        }

        _relay.Poll();
        FollowPhotonRoom();

        if (Time.time >= _nextPrune)
        {
            _nextPrune = Time.time + PruneInterval;
            ForgetDepartedActors();
        }
    }

    public void LateUpdate()
    {
        if (_fbt == null)
            return;

        SendLocalPose();

        _scratch.Clear();
        foreach (var (actor, body) in _bodies)
        {
            if (!body.IsAlive || Time.time - body.LastReceived > StaleSeconds)
            {
                _scratch.Add(actor);
                continue;
            }

            body.Apply(Time.deltaTime);
        }

        foreach (var actor in _scratch)
        {
            if (_bodies.Remove(actor, out var body))
                Release(body);
        }
    }

    public void OnMapInitialized() => ReleaseBodies();

    public void OnPhotonEvent(EventData photonEvent)
    {
        if (_fbt == null || photonEvent.Code != _eventCode)
            return;

        var sender = photonEvent.Sender; // set by the Photon server, can't be faked by the sender
        if (sender <= 0 || sender == PhotonNetwork.LocalPlayer?.ActorNumber)
            return;

        var payload = ReadPhotonByteArray(photonEvent.CustomData);
        if (payload != null && _fbt.OnPhotonBinding(sender, payload))
        {
            _boundActors.Add(sender);
            Logger.Debug($"FBT: Photon actor {sender} linked to their relay stream");
        }
    }

    public void Shutdown()
    {
        ReleaseBodies();
        _relay?.Dispose();
        _relay = null;
        _fbt = null;
        Instance = null;
    }

    private void FollowPhotonRoom()
    {
        var room = PhotonNetwork.InRoom ? PhotonNetwork.CurrentRoom?.Name : null;
        if (room == _photonRoom)
            return;

        _photonRoom = room;
        ReleaseBodies();
        _boundActors.Clear();

        if (room == null)
        {
            _fbt!.Leave();
            _fbt.ClearPhotonBindings();
            return;
        }

        _fbt!.JoinPhotonRoom(room); // also clears old bindings
        PublishRemoteIdentifier();
    }

    private void PublishRemoteIdentifier()
    {
        var payload = _fbt?.CreatePhotonBindingPayload();
        if (payload == null || !PhotonNetwork.InRoom)
            return;

        var remove = new RaiseEventOptions { CachingOption = EventCaching.RemoveFromRoomCache };
        PhotonNetwork.RaiseEvent(_eventCode, null, remove, SendOptions.SendReliable);

        var add = new RaiseEventOptions { CachingOption = EventCaching.AddToRoomCache, Receivers = ReceiverGroup.Others };
        var array = new Il2CppStructArray<byte>(payload);
        PhotonNetwork.RaiseEvent(_eventCode, new Il2CppSystem.Object(array.Pointer), add, SendOptions.SendReliable);
    }

    private void SendLocalPose()
    {
        var sendBody = _calibration.IsCalibrated && !_calibration.IsCalibrating;
        var eyes = _eyeTracking.IsRunning ? _eyeTracking.LocalET : null;
        if ((!sendBody && eyes == null) || !_fbt!.InRoom || _fbt.Members.Count == 0)
            return;
        if (Time.time < _nextSend)
            return;
        _nextSend = Time.time + SendInterval;

        var root = FbtMod.LocalPlayer?.Controller?.PlayerVR?.transform;
        if (root == null)
            return;

        _outgoing.Mask = 0;
        foreach (var (role, slot) in PoseMapping.Roles)
        {
            if (!sendBody || !_calibration.RuntimeTrackerTransforms.TryGetValue(role, out var pose))
                continue;

            var localPosition = root.InverseTransformPoint(pose.Position);
            var localRotation = RotationHelpers.ToLocalRotation(root, pose.Rotation);
            _outgoing.Set(slot, localPosition.ToNumerics(), localRotation.ToNumerics());
        }

        if (eyes != null)
        {
            var closed = new System.Numerics.Vector3(eyes.GetCloseAmount(), 0f, 0f);
            _outgoing.Set(TrackerSlot.LeftEye, closed, eyes.GetLeftEyeRot().ToNumerics());
            _outgoing.Set(TrackerSlot.RightEye, closed, eyes.GetRightEyeRot().ToNumerics());
        }

        if (_outgoing.Mask != 0)
            _fbt.SendPose(_outgoing);
    }

    private void OnBoundPose(int actorNumber, RemoteMember member, PoseFrame frame)
    {
        if (!_bodies.TryGetValue(actorNumber, out var body) || !body.IsAlive)
        {
            var controller = PlayerManager.instance?.GetPlayerByActorNo(actorNumber)?.Controller;
            body = DrivenBody.TryCreate(controller, rootRelative: true, Smoothing);
            if (body == null)
                return; // avatar not spawned yet

            Logger.Debug($"FBT: driving body of Photon actor {actorNumber}");
            _bodies[actorNumber] = body;
        }

        body.BeginFrame(Time.time);
        foreach (var (role, slot) in PoseMapping.Roles)
        {
            if (frame.Has(slot))
                body.SetPose(role, frame.Positions[(int)slot].ToUnity(), frame.Rotations[(int)slot].ToUnity());
        }

        if (frame.Has(TrackerSlot.LeftEye) && frame.Has(TrackerSlot.RightEye))
        {
            var et = _eyeTracking.GetOrCreate(body.Controller, FBTType.Networked);
            et.SetLeftEyeRot(frame.Rotations[(int)TrackerSlot.LeftEye].ToUnity());
            et.SetRightEyeRot(frame.Rotations[(int)TrackerSlot.RightEye].ToUnity());
            et.SetCloseAmount(Mathf.Clamp01(frame.Positions[(int)TrackerSlot.LeftEye].X));
            et.Disabled = false;
        }
        else
        {
            _eyeTracking.Release(body.Controller);
        }
    }

    private void ForgetDepartedActors()
    {
        var players = PhotonNetwork.InRoom ? PhotonNetwork.CurrentRoom?.Players : null;
        if (players == null || _fbt == null)
            return;

        _scratch.Clear();
        foreach (var actor in _boundActors)
        {
            if (!players.ContainsKey(actor))
                _scratch.Add(actor);
        }

        foreach (var actor in _scratch)
        {
            _boundActors.Remove(actor);
            _fbt.ForgetPhotonActor(actor);
            if (_bodies.Remove(actor, out var body))
                Release(body);
        }
    }

    private void ReleaseBodies()
    {
        foreach (var body in _bodies.Values)
            Release(body);
        _bodies.Clear();
    }

    private void Release(DrivenBody body)
    {
        body.Release();
        if (body.IsAlive)
            _eyeTracking.Release(body.Controller);
    }

    private static byte[]? ReadPhotonByteArray(Il2CppSystem.Object? data)
    {
        if (data == null || data.GetIl2CppType().FullName != "System.Byte[]")
            return null;

        var array = new Il2CppStructArray<byte>(data.Pointer);
        return array.Length is > 0 and <= 64 ? array.ToArray() : null;
    }

    private static string LocalName()
    {
        try
        {
            var name = FbtMod.LocalPlayer?.Data?.GeneralData?.PublicUsername;
            return string.IsNullOrWhiteSpace(name) ? "" : RichText.Replace(name, "").Trim();
        }
        catch (NullReferenceException)
        {
            return "";
        }
    }
}
