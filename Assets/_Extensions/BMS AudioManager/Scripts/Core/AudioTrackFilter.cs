using System;
using UnityEngine;

/// <summary>Filtering to add to a sound's fade in, and to the fade out of the sound it replaces.</summary>
public enum FilterFade
{
    None,
    LowPass,    // opens up from muffled; the old sound closes down
    HighPass    // fills in from thin; the old sound thins out
}

/// <summary>
/// A simple low pass and high pass filter on one of a track's audio sources (12 dB per octave, no resonance).
/// AudioTrack adds it the first time a source is filtered and controls it from then on. Use
/// AudioEvent.FilterTrack to filter a track. It also distorts the sound before filtering it, and feeds the result to the
/// track's delay and reverb.
///
/// Used instead of Unity's filters because their cutoff can't be swept smoothly (the high pass crackles) or
/// switched on during a sound without a click. When fully open it leaves the audio untouched.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class AudioTrackFilter : MonoBehaviour
{
    /// <summary>Cutoffs (Hz) that let everything through.</summary>
    public const float OPEN_LOW_PASS = 22000f, OPEN_HIGH_PASS = 10f;

    // Beyond these a filter can't be heard, so it counts as open.
    private const float OPEN_ABOVE = 20000f, OPEN_BELOW = 12f;
    // How far a filter fade closes when the sound doesn't say.
    private const float FADE_LOW_PASS = 200f, FADE_HIGH_PASS = 3000f;

    public static bool IsOpen(float lowPass, float highPass) => lowPass >= OPEN_ABOVE && highPass <= OPEN_BELOW;

    // Cutoffs move in octaves, which is how they are heard. In Hz a sweep would seem to do nothing until its end.
    internal static float ToOctaves(float hz) => Mathf.Log(Mathf.Clamp(hz, OPEN_HIGH_PASS, OPEN_LOW_PASS), 2f);
    internal static float ToHz(float octaves) => Mathf.Pow(2f, octaves);

    // ---- Filter fade: this source's own part, on top of the track's filter ---------------------

    private AudioTrack.MovingValue fadeLow = new AudioTrack.MovingValue(ToOctaves(OPEN_LOW_PASS));
    private AudioTrack.MovingValue fadeHigh = new AudioTrack.MovingValue(ToOctaves(OPEN_HIGH_PASS));

    internal float FadeLowPass => ToHz(fadeLow.Value);
    internal float FadeHighPass => ToHz(fadeHigh.Value);

    /// <summary>Closes the filter over time, or at once.</summary>
    /// <param name="cutoff">Hz, or 0 for a cutoff that suits the type.</param>
    internal void FadeClosed(FilterFade type, float cutoff, float duration)
    {
        if (type == FilterFade.LowPass) fadeLow.MoveTo(ToOctaves(cutoff > 0f ? cutoff : FADE_LOW_PASS), duration);
        if (type == FilterFade.HighPass) fadeHigh.MoveTo(ToOctaves(cutoff > 0f ? cutoff : FADE_HIGH_PASS), duration);
    }

    internal void FadeOpen(float duration)
    {
        fadeLow.MoveTo(ToOctaves(OPEN_LOW_PASS), duration);
        fadeHigh.MoveTo(ToOctaves(OPEN_HIGH_PASS), duration);
    }

    internal void AdvanceFade(float time)
    {
        fadeLow.Advance(time);
        fadeHigh.Advance(time);
    }

    /// <summary>Carries a fade over to the next copy of a looping sound.</summary>
    internal static void CopyFade(AudioSource from, AudioSource to)
    {
        if (!from.TryGetComponent(out AudioTrackFilter old)) return;
        AudioTrackFilter filter = Of(to);
        filter.fadeLow = old.fadeLow;
        filter.fadeHigh = old.fadeHigh;
    }

    // ---- Setting the cutoffs -------------------------------------------------------------------

    internal static AudioTrackFilter Of(AudioSource source)
        => source.TryGetComponent(out AudioTrackFilter filter) ? filter : source.gameObject.AddComponent<AudioTrackFilter>();

    /// <param name="silent">The source hasn't been heard yet, so jump straight to the cutoffs instead of gliding.</param>
    /// <param name="effects">The track's distortion, delay and reverb, or null if it has never used any.</param>
    internal static void Set(AudioSource source, float lowPass, float highPass, bool silent, TrackEffects effects)
    {
        if (source == null) return;
        AudioTrackFilter filter = Of(source);
        filter.lowPass = lowPass;
        filter.highPass = highPass;
        filter.volume = source.volume;
        filter.effects = effects;
        if (silent) filter.jump = true;
    }

    // ---- Audio thread --------------------------------------------------------------------------

    private const int CHUNK = 16;               // samples between cutoff updates
    private const float GLIDE = 0.015f;         // seconds. Turns the steps between frames into a smooth sweep.
    private const float BLEND = 0.01f;          // seconds to bring the filter in or out
    private const int MAX_CHANNELS = 8;
    private const float DAMPING = 1.41421356f;  // no resonance
    private const float SILENCE = 1e-15f;       // smaller values are very slow to calculate with

    private volatile float lowPass = OPEN_LOW_PASS, highPass = OPEN_HIGH_PASS;
    private volatile float volume = 1f;
    private volatile bool jump;
    private volatile TrackEffects effects;

    private float sampleRate;
    private float glide, blendStep;
    // Cutoffs in use, in octaves, on their way to those asked for
    private double low = Math.Log(OPEN_LOW_PASS, 2), high = Math.Log(OPEN_HIGH_PASS, 2);
    private float blend;    // 0 = untouched, 1 = filtered
    private readonly AudioTrackDistortion distortion = new AudioTrackDistortion();
    private readonly float[] state = new float[MAX_CHANNELS * 4];

    private void Awake()
    {
        sampleRate = AudioSettings.outputSampleRate;
        glide = 1f - Mathf.Exp(-CHUNK / (sampleRate * GLIDE));
        blendStep = 1f / (sampleRate * BLEND);
    }

    // Runs on the audio thread: no Unity calls and no allocation.
    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (sampleRate <= 0f) return;
        bool start = jump;
        jump = false;

        TrackEffects used = effects;
        if (used != null) distortion.Process(data, channels, used.DistortionMix, used.DistortionGain, volume, start);
        Filter(data, channels, start);
        used?.Record(data, channels);
    }

    private void Filter(float[] data, int channels, bool start)
    {
        bool open = IsOpen(lowPass, highPass);
        double lowTarget = Math.Log(lowPass, 2), highTarget = Math.Log(highPass, 2);
        if (start)
        {
            low = lowTarget;
            high = highTarget;
            if (!open) blend = 1f;
        }

        if (open && blend <= 0f)
        {
            // Untouched. It starts from here when it is next used.
            low = Math.Log(OPEN_LOW_PASS, 2);
            high = Math.Log(OPEN_HIGH_PASS, 2);
            return;
        }

        int filtered = Math.Min(channels, MAX_CHANNELS);
        for (int chunk = 0; chunk < data.Length; chunk += CHUNK * channels)
        {
            low += (lowTarget - low) * glide;
            high += (highTarget - high) * glide;
            // Take the filter out only once it has glided open
            float lowHz = (float)Math.Pow(2, low), highHz = (float)Math.Pow(2, high);
            float step = open && IsOpen(lowHz, highHz) ? -blendStep : blendStep;

            float g = Coefficient(lowHz), a1 = 1f / (1f + g * (g + DAMPING)), a2 = g * a1, a3 = g * a2;
            float h = Coefficient(highHz), b1 = 1f / (1f + h * (h + DAMPING)), b2 = h * b1, b3 = h * b2;

            int end = Math.Min(chunk + CHUNK * channels, data.Length);
            for (int frame = chunk; frame < end; frame += channels)
            {
                blend = Math.Min(1f, Math.Max(0f, blend + step));
                for (int c = 0; c < filtered; c++)
                {
                    int s = c * 4;
                    float dry = data[frame + c];

                    // Low pass, then high pass (trapezoidal state variable filters: stable while the cutoff moves)
                    float v3 = dry - state[s + 1];
                    float v1 = a1 * state[s] + a2 * v3;
                    float v2 = state[s + 1] + a2 * state[s] + a3 * v3;
                    state[s] = 2f * v1 - state[s];
                    state[s + 1] = 2f * v2 - state[s + 1];

                    float mid = v2;
                    v3 = mid - state[s + 3];
                    v1 = b1 * state[s + 2] + b2 * v3;
                    v2 = state[s + 3] + b2 * state[s + 2] + b3 * v3;
                    state[s + 2] = 2f * v1 - state[s + 2];
                    state[s + 3] = 2f * v2 - state[s + 3];

                    float wet = mid - DAMPING * v1 - v2;
                    data[frame + c] = dry + (wet - dry) * blend;
                }
            }
        }

        bool finished = open && blend <= 0f;
        for (int i = 0; i < state.Length; i++)
            if (finished || Math.Abs(state[i]) < SILENCE) state[i] = 0f;
    }

    private float Coefficient(float cutoff)
        => (float)Math.Tan(Math.PI * Math.Min(cutoff, sampleRate * 0.45f) / sampleRate);
}
