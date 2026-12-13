using FBTMod.Models;
using UnityEngine;

namespace FBTMod.Calibration;

internal sealed class PoseSampler
{
    private const float MinimumPresence = 0.8f;

    private readonly Dictionary<uint, List<TrackerPose>> _trackers = [];
    private readonly List<TrackerPose> _hmd = [];
    private readonly List<TrackerPose> _gameHeadset = [];

    public int SampleCount => _hmd.Count;

    public void Clear()
    {
        _trackers.Clear();
        _hmd.Clear();
        _gameHeadset.Clear();
    }

    public void Add(Transform root, IReadOnlyDictionary<uint, TrackerState> trackers, TrackerState hmd, Transform? gameHeadset)
    {
        if (!hmd.IsValid)
            return;

        _hmd.Add(ToLocal(root, hmd));

        if (gameHeadset != null)
        {
            _gameHeadset.Add(ToLocal(root, new TrackerState { Position = gameHeadset.position, Rotation = gameHeadset.rotation }));
        }

        foreach (var (index, state) in trackers)
        {
            if (!state.IsValid)
                continue;

            if (!_trackers.TryGetValue(index, out var samples))
                _trackers[index] = samples = [];

            samples.Add(ToLocal(root, state));
        }
    }

    public TrackerPose AverageHmdLocal() => Average(_hmd);

    public TrackerPose? AverageGameHeadsetLocal() => _gameHeadset.Count > 0 ? Average(_gameHeadset) : null;

    public Dictionary<uint, TrackerPose> AverageTrackersLocal()
    {
        var result = new Dictionary<uint, TrackerPose>();

        foreach (var (index, samples) in _trackers)
        {
            if (samples.Count >= SampleCount * MinimumPresence)
                result[index] = Average(samples);
        }

        return result;
    }

    public float MaxTrackerDeviation()
    {
        var worst = 0f;

        foreach (var samples in _trackers.Values)
        {
            if (samples.Count < SampleCount * MinimumPresence)
                continue;

            var mean = Average(samples).Position;

            foreach (var sample in samples)
                worst = Mathf.Max(worst, Vector3.Distance(sample.Position, mean));
        }

        return worst;
    }

    private static TrackerPose Average(List<TrackerPose> samples)
    {
        var position = Vector3.zero;
        var reference = samples[0].Rotation;
        var sum = Vector4.zero;

        foreach (var sample in samples)
        {
            position += sample.Position;

            // q and -q are the same rotation; flip to one hemisphere before summing.
            var q = sample.Rotation;
            var sign = Quaternion.Dot(q, reference) < 0f ? -1f : 1f;
            sum += new Vector4(q.x, q.y, q.z, q.w) * sign;
        }

        sum.Normalize();

        return new TrackerPose
        {
            Position = position / samples.Count,
            Rotation = new Quaternion(sum.x, sum.y, sum.z, sum.w)
        };
    }

    private static TrackerPose ToLocal(Transform root, TrackerState state) => new()
    {
        Position = root.InverseTransformPoint(state.Position),
        Rotation = RotationHelpers.ToLocalRotation(root, state.Rotation)
    };
}
