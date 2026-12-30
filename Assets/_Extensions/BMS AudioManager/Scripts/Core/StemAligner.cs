using System;
using UnityEngine;

/// <summary>
/// Brings a set of stems back together after a speed change. They change speed one after another, so now and
/// then Unity mixes an audio buffer in between and some are a buffer late, leaving them a few milliseconds out
/// for good. Those play very slightly faster or slower until they are level again, as a jump would click.
/// </summary>
internal class StemAligner
{
    // Unity sometimes reports a position an audio buffer old, so positions are compared a number of times:
    // either they agree every time at first, or most of them do in the end.
    private const int UNANIMOUS = 10, COMPARISONS = 24, MUST_AGREE = 19;
    // Closer than this is together (seconds, about 2 samples).
    private const double TOGETHER = 0.00005;
    // Further than this isn't a late buffer, so it is left alone (seconds).
    private const double TOO_FAR = 0.1;
    // Most a stem changes speed by to get back, and the least time it takes over it (seconds).
    private const double MAX_NUDGE = 0.01, MIN_NUDGE_TIME = 0.25;

    private readonly int leader;        // the stem the others follow
    private readonly double wrapLength; // of the clips if Unity is looping them, or 0
    private readonly double[][] ahead;  // of the leader, in seconds, for each stem and comparison
    private readonly double[] sorted = new double[COMPARISONS];
    private readonly double[] slip;     // what the comparisons agreed on, for each stem

    private AudioSource[] sources;
    private float pitch;
    private bool checking, nudging;
    private int compared;
    private double comparedAt, nudgeUntil; // dsp times

    public StemAligner(int stems, int leader, double wrapLength)
    {
        this.leader = leader;
        this.wrapLength = wrapLength;
        slip = new double[stems];
        ahead = new double[stems][];
        for (int i = 0; i < stems; i++) ahead[i] = new double[COMPARISONS];
    }

    /// <summary>Call after the stems have been set to a new speed.</summary>
    public void Check(AudioSource[] stems, float newPitch)
    {
        sources = stems;
        pitch = newPitch;
        checking = true;
        nudging = false;
        compared = 0;
    }

    /// <summary>Stops, leaving every stem at the same speed.</summary>
    public void Stop()
    {
        EndNudge();
        checking = false;
    }

    /// <summary>Call every frame while the stems are playing at a steady speed.</summary>
    public void Tick(double now)
    {
        if (!checking) return;
        if (sources[leader] == null || !sources[leader].isPlaying)
        {
            Stop();
            return;
        }

        if (nudging)
        {
            if (now < nudgeUntil) return;
            EndNudge(); // and check again
        }
        if (now == comparedAt) return; // still the same buffer
        comparedAt = now;

        Compare();
        if (compared != UNANIMOUS && compared != COMPARISONS) return;
        if (Agree())
        {
            if (!Nudge(now)) checking = false;
            compared = 0;
        }
        else if (compared == COMPARISONS) compared = 0; // start over
    }

    private void Compare()
    {
        double position = Position(sources[leader]);
        for (int i = 0; i < sources.Length; i++)
        {
            double difference = 0;
            if (sources[i] != null && sources[i].isPlaying) // a shorter one may have ended
            {
                difference = Position(sources[i]) - position;
                if (wrapLength > 0) difference -= Math.Round(difference / wrapLength) * wrapLength;
            }
            ahead[i][compared] = difference;
        }
        compared++;
    }

    private bool Agree()
    {
        int needed = compared == UNANIMOUS ? UNANIMOUS : MUST_AGREE;
        for (int i = 0; i < ahead.Length; i++)
        {
            Array.Copy(ahead[i], sorted, compared);
            Array.Sort(sorted, 0, compared);
            slip[i] = sorted[compared / 2];

            int count = 0;
            for (int n = 0; n < compared; n++)
                if (Math.Abs(sorted[n] - slip[i]) <= TOGETHER) count++;
            if (count < needed) return false;
        }
        return true;
    }

    /// <summary>Sets the stems that are out on their way back. False if they are all together.</summary>
    private bool Nudge(double now)
    {
        double furthest = 0;
        for (int i = 0; i < slip.Length; i++)
        {
            if (Math.Abs(slip[i]) <= TOGETHER || Math.Abs(slip[i]) > TOO_FAR) slip[i] = 0;
            furthest = Math.Max(furthest, Math.Abs(slip[i]));
        }
        if (furthest == 0) return false;

        double time = Math.Max(MIN_NUDGE_TIME, furthest / (MAX_NUDGE * pitch));
        for (int i = 0; i < slip.Length; i++)
            if (slip[i] != 0) sources[i].pitch = (float)(pitch - slip[i] / time);
        nudging = true;
        nudgeUntil = now + time;
        return true;
    }

    private void EndNudge()
    {
        if (!nudging) return;
        nudging = false;
        foreach (AudioSource source in sources)
            if (source != null) source.pitch = pitch;
    }

    private static double Position(AudioSource source) => (double)source.timeSamples / source.clip.frequency;
}
