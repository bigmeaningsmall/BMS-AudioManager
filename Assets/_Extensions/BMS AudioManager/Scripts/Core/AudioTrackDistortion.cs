using System;
using UnityEngine;

/// <summary>
/// Distortion for one of a track's sources, run by its AudioTrackFilter. Use AudioEvent.TrackDistortion to control it.
///
/// Loudness is evened out from the drive setting alone, never by following the sound, so it can't pump. The source's
/// volume is left out of the drive, so a sound stays as distorted while it fades or is ducked.
/// </summary>
internal class AudioTrackDistortion
{
    public const float DEFAULT_DRIVE = 0.5f;

    private const float LEAST_GAIN = 0.5f, MOST_GAIN = 32f; // into the curve, at a drive of 0 and 1
    private const float REFERENCE = 0.125f;                 // the level kept the same at any drive: a typical loudness for music
    private const float QUIETEST = 1e-4f;                   // volume below which nothing is heard
    private const int MAX_CHANNELS = 8;

    // In use, on their way to those asked for
    private float mix, gain = 1f, volume = 1f;
    private readonly float[] last = new float[MAX_CHANNELS], lastRoot = new float[MAX_CHANNELS];

    /// <summary>Drive (0 to 1) as gain into the curve. Even steps of drive are even steps in decibels.</summary>
    public static float ToGain(float drive) => LEAST_GAIN * Mathf.Pow(MOST_GAIN / LEAST_GAIN, Mathf.Clamp01(drive));

    // Brings the reference level back to where it was after the curve
    private static float Makeup(float gain) => (float)Math.Sqrt(1f + REFERENCE * gain * REFERENCE * gain) / gain;

    /// <summary>Runs on the audio thread.</summary>
    /// <param name="sourceVolume">Volume that has already been applied to the sound.</param>
    /// <param name="jump">Start at these settings rather than glide to them.</param>
    public void Process(float[] data, int channels, float newMix, float newGain, float sourceVolume, bool jump)
    {
        if (newMix <= 0f && (mix <= 0f || jump))
        {
            mix = 0f;
            return;
        }

        float newVolume = Math.Max(sourceVolume, QUIETEST);
        if (mix <= 0f || jump)
        {
            // Not heard yet, so only the mix has to glide
            if (jump) mix = newMix;
            gain = newGain;
            volume = newVolume;
            Array.Clear(last, 0, MAX_CHANNELS);
            for (int c = 0; c < MAX_CHANNELS; c++) lastRoot[c] = 1f;
        }

        int frames = data.Length / channels, used = Math.Min(channels, MAX_CHANNELS);
        float mixStep = (newMix - mix) / frames, gainStep = (newGain - gain) / frames;
        float volumeStep = (newVolume - volume) / frames;
        float makeup = Makeup(gain);

        for (int f = 0, d = 0; f < frames; f++, d += channels)
        {
            mix += mixStep;
            gain += gainStep;
            if (gainStep != 0f) makeup = Makeup(gain);
            volume += volumeStep;
            float into = gain / volume, outOf = makeup * volume;

            for (int c = 0; c < used; c++)
            {
                // The curve is x / sqrt(1 + x^2), averaged between this sample and the last. That takes away most of
                // the harsh false notes (aliasing) that distorting single samples would add.
                float dry = data[d + c], x = dry * into, root = (float)Math.Sqrt(1f + x * x);
                float wet = (x + last[c]) / (root + lastRoot[c]) * outOf;
                last[c] = x;
                lastRoot[c] = root;
                data[d + c] = dry + (wet - dry) * mix;
            }
        }
        mix = newMix;
        gain = newGain;
        volume = newVolume;
    }
}
