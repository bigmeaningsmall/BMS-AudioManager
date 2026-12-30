using System;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// Shared by the track delay and reverb. Every source on the track feeds one effect, which plays from a source of its
/// own, so it rings on after the sound that made it stops, loops or crossfades. AudioTrack creates an effect the first
/// time it is used.
///
/// The music itself is never changed. Only the effect is added.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public abstract class AudioTrackEffect : MonoBehaviour
{
    private protected AudioTrack.MovingValue mix = new AudioTrack.MovingValue(0f);
    private AudioTrack.MovingValue level = new AudioTrack.MovingValue(1f);  // of what is already ringing

    private AudioSource source;
    private protected TrackEffects effects;
    private EffectInput input, spare;   // in use, and kept for next time

    /// <summary>How much new sound is fed to the effect right now, 0 to 1.</summary>
    public float Mix => mix.Value;

    private protected bool InUse => input != null;

    // The effect's source plays this, though it is never heard as the effect replaces it. Without a clip, Unity plays
    // what a script generates one audio buffer (about 20 ms) late. It isn't silent, so that silence means paused.
    private static AudioClip carrier;
    private static AudioClip Carrier
    {
        get
        {
            if (carrier == null)
            {
                var samples = new float[4800];
                Array.Fill(samples, 0.01f);
                carrier = AudioClip.Create("Effect carrier", samples.Length, 1, 48000, false);
                carrier.SetData(samples, 0);
            }
            return carrier;
        }
    }

    internal static T Create<T>(string effectName, Transform parent, TrackEffects effects) where T : AudioTrackEffect
    {
        var holder = new GameObject(effectName);
        holder.transform.SetParent(parent, false);
        AudioSource source = holder.AddComponent<AudioSource>();
        T effect = holder.AddComponent<T>();
        effect.source = source;
        effect.effects = effects;
        source.playOnAwake = false;
        source.clip = Carrier;
        source.loop = true;
        source.priority = 0;
        // Whatever feeds it has already been panned and placed in 3D
        source.spatialBlend = 0f;
        return effect;
    }

    /// <summary>Negative leaves it as it is.</summary>
    private protected void SetMix(float newMix, float fadeDuration)
    {
        if (newMix < 0f) return;
        mix.MoveTo(Mathf.Clamp01(newMix), fadeDuration);
        if (newMix > 0f) level.MoveTo(1f, 0f);
    }

    /// <summary>Fades out what is still ringing.</summary>
    internal void Cut(float fadeDuration)
    {
        if (input != null) level.MoveTo(0f, fadeDuration);
    }

    /// <summary>Called by the track every frame.</summary>
    internal void Advance(float time, AudioMixerGroup mixerGroup)
    {
        mix.Advance(time);
        level.Advance(time);
        AdvanceSettings(time);

        bool wanted = mix.Target > 0f || mix.Value > 0f;
        // The source also stops if the audio device changes
        if (input != null && !AudioListener.pause && (!source.isPlaying || (!wanted && input.IsSilent))) End();
        if (input == null)
        {
            if (!wanted) return;
            int rate = AudioSettings.outputSampleRate;
            input = spare != null && spare.SampleRate == rate ? spare : CreateInput(rate);
            input.Reset();
            source.outputAudioMixerGroup = mixerGroup;
        }

        input.Mix = mix.Value;
        input.Level = level.Value;
        ApplySettings(input);
        Connect(input);
        if (!source.isPlaying && !AudioListener.pause) source.Play();
    }

    private void End()
    {
        if (input == null) return;
        Connect(null);
        if (source != null) source.Stop();
        spare = input;
        input = null;
        level = new AudioTrack.MovingValue(1f);
    }

    private void OnDisable() => End();

    private protected abstract EffectInput CreateInput(int sampleRate);
    private protected abstract void AdvanceSettings(float time);
    private protected abstract void ApplySettings(EffectInput input);

    /// <summary>Lets the track's sources feed the effect, or stops them with null.</summary>
    private protected abstract void Connect(EffectInput input);

    // Runs on the audio thread
    private void OnAudioFilterRead(float[] data, int channels)
    {
        // While AudioListener.pause is on, Unity keeps calling this with silence and the clock stopped. Playing then
        // would feed the same moment back in again and again.
        bool playing = false;
        foreach (float sample in data)
        {
            if (sample == 0f) continue;
            playing = true;
            break;
        }
        if (!playing) return;

        Array.Clear(data, 0, data.Length);
        input?.Play(data, channels);
        AfterPlay(data, channels);
    }

    private protected virtual void AfterPlay(float[] data, int channels) { }
}

/// <summary>The effects in use on a track: distortion settings, and what its sources should feed (null while off).</summary>
internal class TrackEffects
{
    public volatile EffectInput delay, reverb;
    public volatile float DistortionMix, DistortionGain = 1f;

    public bool InUse => delay != null || reverb != null || DistortionMix > 0f;

    // Runs on the audio thread
    public void Record(float[] data, int channels)
    {
        delay?.Record(data, channels);
        reverb?.Record(data, channels);
    }
}

/// <summary>
/// Collects a track's sound for an effect. It is kept in a loop laid out by audio clock time, so that every source writes
/// to the same place whichever order Unity runs them in. Apart from the settings, everything here runs on the audio thread.
/// </summary>
internal abstract class EffectInput
{
    protected const int CHANNELS = 2;
    protected const int MAX_BUFFER = 8192;      // largest audio buffer allowed for, in frames
    protected const float SILENCE = 1e-15f;     // smaller values are very slow to calculate with
    private const float AUDIBLE = 1e-4f;        // -80 dB

    // Set by the main thread
    public volatile float Mix, Level = 1f;

    /// <summary>True once nothing is left ringing.</summary>
    public bool IsSilent => silent;
    private volatile bool silent;

    public int SampleRate { get; }

    protected readonly float[] loop;            // stereo
    protected readonly int mask;                // its length in frames is a power of two, so this wraps a position
    protected float levelNow;
    protected long quietFrames;

    private long ready = long.MinValue;         // cleared for writing up to this frame
    private float mixFrom, mixTo;               // the mix glides across each buffer

    /// <param name="memory">Seconds of sound to remember.</param>
    protected EffectInput(int sampleRate, float memory)
    {
        SampleRate = sampleRate;
        int frames = Mathf.NextPowerOfTwo((int)(memory * sampleRate) + MAX_BUFFER * 2);
        mask = frames - 1;
        loop = new float[frames * CHANNELS];
    }

    /// <summary>Forgets everything. Call before use, while nothing is playing into it.</summary>
    public virtual void Reset()
    {
        ready = long.MinValue;
        mixFrom = mixTo = 0f;
        quietFrames = 0;
        silent = false;
        Array.Clear(loop, 0, loop.Length);
    }

    // The first caller in each buffer clears its part of the loop, along with any that were skipped
    private long StartBuffer(int frames)
    {
        long start = (long)Math.Round(AudioSettings.dspTime * SampleRate), end = start + frames;
        if (ready == long.MinValue)
        {
            ready = start;
            levelNow = Level;
        }
        if (end <= ready) return start;

        for (long t = Math.Max(ready, end - mask - 1); t < end; t++)
        {
            int i = (int)(t & mask) * CHANNELS;
            loop[i] = loop[i + 1] = 0f;
        }
        ready = end;
        mixFrom = mixTo;
        mixTo = Mix;
        return start;
    }

    /// <summary>Adds a source's sound.</summary>
    public void Record(float[] data, int channels)
    {
        int frames = data.Length / channels, right = channels > 1 ? 1 : 0;
        if (frames > MAX_BUFFER) return;
        long start = StartBuffer(frames);
        if (mixFrom <= 0f && mixTo <= 0f) return;

        float gain = mixFrom, step = (mixTo - mixFrom) / frames, peak = 0f;
        for (int f = 0, d = 0; f < frames; f++, d += channels)
        {
            gain += step;
            int i = (int)((start + f) & mask) * CHANNELS;
            float l = data[d] * gain, r = data[d + right] * gain;
            loop[i] += l;
            loop[i + 1] += r;
            peak = Math.Max(peak, Math.Max(Math.Abs(l), Math.Abs(r)));
        }
        if (peak > AUDIBLE) quietFrames = 0;
    }

    /// <summary>Plays the effect.</summary>
    public void Play(float[] data, int channels)
    {
        int frames = data.Length / channels;
        if (frames > MAX_BUFFER) return;
        long start = StartBuffer(frames);

        float peak = Render(data, channels, frames, start, (Level - levelNow) / frames);
        levelNow = Level;

        // Silent once everything still going round has come out quiet, or has been faded out
        quietFrames = peak > AUDIBLE ? 0 : quietFrames + frames;
        silent = quietFrames > Longest + frames || levelNow <= 0f;
    }

    /// <summary>Adds the effect to the output and returns its peak. Only sound from at least one buffer ago is complete.</summary>
    /// <param name="levelStep">Add to levelNow for each frame.</param>
    protected abstract float Render(float[] data, int channels, int frames, long start, float levelStep);

    /// <summary>The most frames sound can spend inside the effect before being heard again.</summary>
    protected abstract int Longest { get; }

    protected static void Output(float[] data, int d, int channels, float left, float right)
    {
        if (channels == 1)
        {
            data[d] += (left + right) * 0.5f;
            return;
        }
        data[d] += left;
        data[d + 1] += right;
    }
}
