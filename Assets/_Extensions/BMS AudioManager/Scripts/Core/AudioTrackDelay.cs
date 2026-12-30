using System;
using UnityEngine;

/// <summary>
/// Echoes for a whole track, which carry on after the sound that made them stops. Use AudioEvent.TrackDelay to control it.
/// The echoes also go through the track's reverb, if that is in use.
/// </summary>
public class AudioTrackDelay : AudioTrackEffect
{
    public const float MIN_TIME = 0.05f, MAX_TIME = 2f;     // seconds
    public const float MAX_FEEDBACK = 0.9f;                 // any more and echoes barely fade
    public const float DEFAULT_TIME = 0.35f, DEFAULT_FEEDBACK = 0.45f;

    private AudioTrack.MovingValue feedback = new AudioTrack.MovingValue(DEFAULT_FEEDBACK);

    public float Feedback => feedback.Value;
    public float EchoTime { get; private set; } = DEFAULT_TIME;

    /// <summary>Negative values are left as they are.</summary>
    internal void Set(float newMix, float newTime, float newFeedback, float fadeDuration)
    {
        if (newTime >= 0f) EchoTime = Mathf.Clamp(newTime, MIN_TIME, MAX_TIME);

        // Not heard yet, so there is nothing to glide from
        if (newFeedback >= 0f) feedback.MoveTo(Mathf.Clamp(newFeedback, 0f, MAX_FEEDBACK), InUse ? fadeDuration : 0f);
        SetMix(newMix, fadeDuration);
    }

    private protected override EffectInput CreateInput(int sampleRate) => new DelayLine(sampleRate);

    private protected override void AdvanceSettings(float time) => feedback.Advance(time);

    private protected override void ApplySettings(EffectInput input)
    {
        var line = (DelayLine)input;
        line.Feedback = feedback.Value;
        line.EchoTime = EchoTime;
    }

    private protected override void Connect(EffectInput input) => effects.delay = input;

    private protected override void AfterPlay(float[] data, int channels) => effects?.reverb?.Record(data, channels);
}

/// <summary>The delay itself.</summary>
internal class DelayLine : EffectInput
{
    private const float TIME_BLEND = 0.03f;     // seconds to crossfade to a new echo time, which avoids bending the pitch
    private const float DARKEN = 0.76f;         // each repeat loses a little treble, like tape. 1 = none

    // Set by the main thread
    public volatile float Feedback, EchoTime;

    private float feedbackNow;
    private int echo, nextEcho;                 // frames
    private float blend = -1f;                  // progress to nextEcho, or -1
    private readonly float[] darkened = new float[CHANNELS];

    public DelayLine(int sampleRate) : base(sampleRate, AudioTrackDelay.MAX_TIME) { }

    protected override int Longest => echo;

    public override void Reset()
    {
        base.Reset();
        echo = 0;
        blend = -1f;
        darkened[0] = darkened[1] = 0f;
    }

    // Plays the echoes, and feeds them back in
    protected override float Render(float[] data, int channels, int frames, long start, float levelStep)
    {
        // At least one buffer long, so that every source has finished writing what is read here
        int wanted = Math.Max((int)Math.Round(EchoTime * SampleRate), frames);
        if (echo == 0)
        {
            echo = wanted;
            feedbackNow = Feedback;
        }
        if (blend < 0f && wanted != echo)
        {
            nextEcho = wanted;
            blend = 0f;
        }

        float blendStep = 1f / (TIME_BLEND * SampleRate);
        float feedbackStep = (Feedback - feedbackNow) / frames;
        float peak = 0f;

        for (int f = 0, d = 0; f < frames; f++, d += channels)
        {
            feedbackNow += feedbackStep;
            levelNow += levelStep;
            int from = (int)((start + f - echo) & mask) * CHANNELS;
            int to = (int)((start + f) & mask) * CHANNELS;
            float left = loop[from], right = loop[from + 1];
            if (blend >= 0f)
            {
                int next = (int)((start + f - nextEcho) & mask) * CHANNELS;
                blend = Math.Min(1f, blend + blendStep);
                left += (loop[next] - left) * blend;
                right += (loop[next + 1] - right) * blend;
            }

            loop[to] += Darken(0, left) * feedbackNow;
            loop[to + 1] += Darken(1, right) * feedbackNow;
            peak = Math.Max(peak, Math.Max(Math.Abs(left), Math.Abs(right)));
            Output(data, d, channels, left * levelNow, right * levelNow);

            if (blend >= 1f)
            {
                echo = nextEcho;
                blend = -1f;
                quietFrames = 0;
            }
        }
        feedbackNow = Feedback;
        if (blend >= 0f) quietFrames = 0;
        return peak;
    }

    private float Darken(int channel, float sound)
    {
        float dark = darkened[channel] + (sound - darkened[channel]) * DARKEN;
        if (Math.Abs(dark) < SILENCE) dark = 0f;
        return darkened[channel] = dark;
    }
}
