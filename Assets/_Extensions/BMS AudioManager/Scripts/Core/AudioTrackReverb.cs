using System;
using UnityEngine;

/// <summary>
/// Reverb for a whole track, whose tail carries on after the sound that made it stops. Use AudioEvent.TrackReverb to
/// control it.
/// </summary>
public class AudioTrackReverb : AudioTrackEffect
{
    public const float MIN_DECAY = 0.5f, MAX_DECAY = 10f, DEFAULT_DECAY = 2.5f; // seconds

    private AudioTrack.MovingValue decay = new AudioTrack.MovingValue(DEFAULT_DECAY);

    /// <summary>Seconds the tail takes to die away right now.</summary>
    public float Decay => decay.Value;

    /// <summary>Negative values are left as they are.</summary>
    internal void Set(float newMix, float newDecay, float fadeDuration)
    {
        // Not heard yet, so there is nothing to glide from
        if (newDecay >= 0f) decay.MoveTo(Mathf.Clamp(newDecay, MIN_DECAY, MAX_DECAY), InUse ? fadeDuration : 0f);
        SetMix(newMix, fadeDuration);
    }

    private protected override EffectInput CreateInput(int sampleRate) => new ReverbTank(sampleRate);

    private protected override void AdvanceSettings(float time) => decay.Advance(time);

    private protected override void ApplySettings(EffectInput input) => ((ReverbTank)input).Decay = decay.Value;

    private protected override void Connect(EffectInput input) => effects.reverb = input;
}

/// <summary>
/// The reverb itself, a stereo Freeverb: for each side, eight echo loops of different lengths run side by side to make the
/// tail, then four all-pass stages smear it so that single echoes can't be heard.
/// </summary>
internal class ReverbTank : EffectInput
{
    // Freeverb's tuning, in frames at 44.1 kHz. The right side is slightly longer, which makes the tail wide.
    private static readonly int[] COMBS = { 1423, 1553, 1657, 1783, 1907, 2039, 2179, 2311 };
    private static readonly int[] ALL_PASSES = { 556, 441, 341, 225 };
    private const int SPREAD = 23;
    private const float ALL_PASS_GAIN = 0.5f;

    private const float LOW_CUT = 150f;         // Hz. Bass in a reverb turns music to mud.
    private const float TREBLE_DECAY = 0.2f;    // the highest treble dies away this much sooner, as it does in a real room
    private const float CROSS = 0.25f;          // how much of each side is heard in the other
    private const float GAIN = 1.8f;             // makes a mix of 1 about as loud as the sound itself
    private const int CHUNK = 32;               // frames between updates while the decay changes
    private const float GLIDE = 0.05f;          // seconds to reach a new decay

    // Set by the main thread
    public volatile float Decay;

    /// <summary>One echo loop or all-pass stage.</summary>
    private class Stage
    {
        public readonly float[] loop;
        public int position;
        public float seconds;                       // length
        public float treble;                        // state of the filter that dulls each repeat
        public float feedback, dull, gain;          // in use
        public float feedbackTo, dullTo, gainTo;    // on their way to these

        public Stage(int frames, int sampleRate)
        {
            loop = new float[frames];
            seconds = frames / (float)sampleRate;
        }
    }

    private readonly Stage[][] combs = new Stage[CHANNELS][], allPasses = new Stage[CHANNELS][];
    private readonly float lowCut, glide;
    private float lowLeft, lowRight;
    private float decayUsed;

    public ReverbTank(int sampleRate) : base(sampleRate, 0f)
    {
        float scale = sampleRate / 44100f;
        for (int c = 0; c < CHANNELS; c++)
        {
            int extra = c * SPREAD;
            combs[c] = Array.ConvertAll(COMBS, n => new Stage(Mathf.RoundToInt((n + extra) * scale), sampleRate));
            allPasses[c] = Array.ConvertAll(ALL_PASSES, n => new Stage(Mathf.RoundToInt((n + extra) * scale), sampleRate));
        }
        lowCut = 1f - Mathf.Exp(-2f * Mathf.PI * LOW_CUT / sampleRate);
        glide = 1f - Mathf.Exp(-CHUNK / (sampleRate * GLIDE));
    }

    // Long enough that a gap between two reflections can't be taken for the end of the tail
    protected override int Longest => SampleRate / 5;

    public override void Reset()
    {
        base.Reset();
        for (int c = 0; c < CHANNELS; c++)
        {
            foreach (Stage comb in combs[c]) Clear(comb);
            foreach (Stage allPass in allPasses[c]) Clear(allPass);
        }
        lowLeft = lowRight = 0f;
        decayUsed = 0f;
    }

    private static void Clear(Stage stage)
    {
        Array.Clear(stage.loop, 0, stage.loop.Length);
        stage.treble = 0f;
    }

    private void SetDecay(float decay)
    {
        bool first = decayUsed == 0f;
        decayUsed = decay;
        for (int c = 0; c < CHANNELS; c++)
        {
            foreach (Stage comb in combs[c])
            {
                // Quiet by 60 dB after the decay time, whatever the loop's length
                float repeats = comb.seconds / decay;
                comb.feedbackTo = (float)Math.Pow(10, -3f * repeats);
                // The top treble gets there sooner
                float top = (float)Math.Pow(10, -3f * repeats * (1f / TREBLE_DECAY - 1f));
                comb.dullTo = (1f - top) / (1f + top);
                // A longer decay builds up more, so feed it less to keep the loudness the same
                comb.gainTo = GAIN * (float)Math.Sqrt((1f - comb.feedbackTo * comb.feedbackTo) / COMBS.Length);
                if (!first) continue;
                comb.feedback = comb.feedbackTo;
                comb.dull = comb.dullTo;
                comb.gain = comb.gainTo;
            }
        }
    }

    protected override float Render(float[] data, int channels, int frames, long start, float levelStep)
    {
        if (Decay != decayUsed) SetDecay(Decay);

        float peak = 0f;
        for (int f = 0, d = 0; f < frames; f++, d += channels)
        {
            if (f % CHUNK == 0) Glide();

            // One buffer ago, as sources may not have finished writing this one
            int from = (int)((start + f - frames) & mask) * CHANNELS;
            float left = loop[from], right = loop[from + 1];
            lowLeft += (left - lowLeft) * lowCut;
            lowRight += (right - lowRight) * lowCut;
            left -= lowLeft;
            right -= lowRight;

            float across = (right - left) * CROSS;
            left = Tail(0, left + across);
            right = Tail(1, right - across);

            levelNow += levelStep;
            peak = Math.Max(peak, Math.Max(Math.Abs(left), Math.Abs(right)));
            Output(data, d, channels, left * levelNow, right * levelNow);
        }
        if (Math.Abs(lowLeft) < SILENCE) lowLeft = 0f;
        if (Math.Abs(lowRight) < SILENCE) lowRight = 0f;
        return peak;
    }

    private void Glide()
    {
        for (int c = 0; c < CHANNELS; c++)
        {
            foreach (Stage comb in combs[c])
            {
                comb.feedback += (comb.feedbackTo - comb.feedback) * glide;
                comb.dull += (comb.dullTo - comb.dull) * glide;
                comb.gain += (comb.gainTo - comb.gain) * glide;
            }
        }
    }

    private float Tail(int channel, float sound)
    {
        float sum = 0f;
        Stage[] stages = combs[channel];
        for (int i = 0; i < stages.Length; i++)
        {
            Stage s = stages[i];
            float echo = s.loop[s.position];
            s.treble = echo + (s.treble - echo) * s.dull;
            float back = s.treble * s.feedback;
            if (Math.Abs(back) < SILENCE) s.treble = back = 0f;
            s.loop[s.position] = sound * s.gain + back;
            if (++s.position == s.loop.Length) s.position = 0;
            sum += echo;
        }

        stages = allPasses[channel];
        for (int i = 0; i < stages.Length; i++)
        {
            Stage s = stages[i];
            float old = s.loop[s.position];
            float into = sum + old * ALL_PASS_GAIN;
            if (Math.Abs(into) < SILENCE) into = 0f;
            s.loop[s.position] = into;
            if (++s.position == s.loop.Length) s.position = 0;
            sum = old - into * ALL_PASS_GAIN;
        }
        return sum;
    }
}
