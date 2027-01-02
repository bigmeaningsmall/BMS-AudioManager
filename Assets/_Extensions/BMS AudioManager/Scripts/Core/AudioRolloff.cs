using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How 3D sounds get quieter with distance. Full volume up to the min distance, then halving each time the distance
/// doubles, as in real life, and easing to silence at the max distance. Unity's own logarithmic rolloff never gets
/// there: past the max distance it just stops getting quieter.
/// </summary>
internal static class AudioRolloff
{
    private const int KEYS = 32;
    private const float SMALLEST = 0.01f;   // metres
    private const int MAX_CURVES = 64;

    // The shape depends only on min / max, so sounds with the same ratio share a curve
    private static readonly Dictionary<float, AnimationCurve> curves = new Dictionary<float, AnimationCurve>();

    public static void Apply(AudioSource source, float minDistance, float maxDistance)
    {
        minDistance = Mathf.Max(minDistance, SMALLEST);
        maxDistance = Mathf.Max(maxDistance, minDistance * 1.01f);
        source.minDistance = minDistance;
        source.maxDistance = maxDistance;
        source.rolloffMode = AudioRolloffMode.Custom;
        source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Curve(minDistance / maxDistance));
    }

    public static void Copy(AudioSource from, AudioSource to)
    {
        // Overlapping copies are matched every frame, and setting a curve is slow
        if (to.rolloffMode == from.rolloffMode && to.minDistance == from.minDistance && to.maxDistance == from.maxDistance) return;

        to.rolloffMode = from.rolloffMode;
        to.minDistance = from.minDistance;
        to.maxDistance = from.maxDistance;
        if (from.rolloffMode == AudioRolloffMode.Custom)
            to.SetCustomCurve(AudioSourceCurveType.CustomRolloff, Curve(from.minDistance / from.maxDistance));
    }

    /// <param name="near">Min distance as a fraction of the max distance.</param>
    /// <param name="distance">Also as a fraction of the max distance.</param>
    internal static float Volume(float near, float distance)
    {
        if (distance <= near) return 1f;
        if (distance >= 1f) return 0f;
        float t = (distance - near) / (1f - near);
        float ease = 1f - t * t * t * t;    // hardly touches the first half of the range
        return near / distance * ease * ease;
    }

    private static AnimationCurve Curve(float near)
    {
        if (curves.TryGetValue(near, out AnimationCurve curve)) return curve;

        var keys = new Keyframe[KEYS + 1];
        keys[0] = new Keyframe(0f, 1f, 0f, 0f);
        for (int i = 0; i < KEYS; i++)
        {
            // Closer together where the volume changes fastest
            float at = Mathf.Pow(near, 1f - i / (KEYS - 1f));
            float slope = Slope(near, at);
            keys[i + 1] = new Keyframe(at, Volume(near, at), i == 0 ? 0f : slope, slope);
        }
        if (curves.Count >= MAX_CURVES) curves.Clear();     // a game can pass any distances it likes
        return curves[near] = new AnimationCurve(keys);
    }

    private static float Slope(float near, float distance)
    {
        float t = (distance - near) / (1f - near), ease = 1f - t * t * t * t;
        float easeSlope = -4f * t * t * t / (1f - near);
        return near * ease * (2f * easeSlope / distance - ease / (distance * distance));
    }
}
