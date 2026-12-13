using FBTMod.Models;
using UnityEngine;

namespace FBTMod.Calibration;

internal static class TrackerAssigner
{
    public const float MaxDistance = 0.45f;

    private const float SideTolerance = 0.03f;

    private const int MaxCandidates = 10;

    public static Dictionary<TrackerRole, uint> Assign(
        IReadOnlyDictionary<TrackerRole, Vector3> expected,
        IReadOnlyDictionary<uint, TrackerPose> trackers,
        BodyFrame body)
    {
        var roles = expected.Keys.ToArray();

        var candidates = trackers
            .OrderBy(t => expected.Values.Min(e => Vector3.Distance(e, t.Value.Position)))
            .Take(MaxCandidates)
            .ToArray();

        var cost = new float[roles.Length][];

        for (var r = 0; r < roles.Length; r++)
        {
            cost[r] = new float[candidates.Length];

            for (var c = 0; c < candidates.Length; c++)
                cost[r][c] = Cost(roles[r], expected[roles[r]], candidates[c].Value.Position, body);
        }

        var search = new Search(cost);
        search.Run(0, 0, 0f);

        var result = new Dictionary<TrackerRole, uint>();

        for (var r = 0; r < roles.Length; r++)
        {
            if (search.Best[r] >= 0)
                result[roles[r]] = candidates[search.Best[r]].Key;
        }

        return result;
    }

    private static float Cost(TrackerRole role, Vector3 expected, Vector3 tracker, BodyFrame body)
    {
        var distance = Vector3.Distance(expected, tracker);

        if (distance > MaxDistance)
            return float.PositiveInfinity;

        var side = body.ToLocal(tracker).x;

        if (IsLeft(role) && side > SideTolerance)
            return float.PositiveInfinity;

        if (IsRight(role) && side < -SideTolerance)
            return float.PositiveInfinity;

        return distance;
    }

    private static bool IsLeft(TrackerRole role) => role is TrackerRole.LeftFoot or TrackerRole.LeftKnee;

    private static bool IsRight(TrackerRole role) => role is TrackerRole.RightFoot or TrackerRole.RightKnee;

    private sealed class Search(float[][] cost)
    {
        private readonly float[][] _cost = cost;
        private readonly int[] _current = Enumerable.Repeat(-1, cost.Length).ToArray();
        private float _bestCost = float.PositiveInfinity;

        public int[] Best { get; } = Enumerable.Repeat(-1, cost.Length).ToArray();

        public void Run(int role, int usedMask, float total)
        {
            if (total >= _bestCost)
                return;

            if (role == _cost.Length)
            {
                _bestCost = total;
                Array.Copy(_current, Best, _current.Length);
                return;
            }

            for (var c = 0; c < _cost[role].Length; c++)
            {
                if ((usedMask & (1 << c)) != 0 || float.IsPositiveInfinity(_cost[role][c]))
                    continue;

                _current[role] = c;
                Run(role + 1, usedMask | (1 << c), total + _cost[role][c]);
            }

            _current[role] = -1;
            Run(role + 1, usedMask, total + MaxDistance);
        }
    }
}
