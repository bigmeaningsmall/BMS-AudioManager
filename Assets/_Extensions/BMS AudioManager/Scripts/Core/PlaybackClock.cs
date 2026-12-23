using UnityEngine;

/// <summary>
/// Works out exactly where a playing source is, against the audio clock. AudioSource.timeSamples can't be
/// trusted on its own: for streamed clips it is often one audio buffer (about 20ms) behind, which is enough
/// to hear when two copies should be in time. This combines the readings from recent buffers and ignores
/// the late ones. Call Sample once per frame.
/// </summary>
public class PlaybackClock
{
    private const int CAPACITY = 16;        // audio buffers remembered (about a third of a second)
    private const int MIN_READINGS = 8;
    private const double JUMP = 0.1;        // seconds; a bigger change is a seek, pause or loop

    // Each reading is (clip position - audio time * pitch), which stays constant while playing steadily
    private readonly double[] readings = new double[CAPACITY];
    private readonly double[] sorted = new double[CAPACITY];
    private int count, newest;
    private double lastDspTime = -1;
    private AudioSource source;
    private float pitch;

    /// <summary>True once there are enough readings to rely on.</summary>
    public bool Ready => count >= MIN_READINGS;

    public void Reset()
    {
        count = 0;
        lastDspTime = -1;
        source = null;
    }

    public void Sample(AudioSource playing)
    {
        if (playing == null || playing.clip == null || !playing.isPlaying)
        {
            Reset();
            return;
        }
        if (playing != source || !Mathf.Approximately(playing.pitch, pitch))
        {
            Reset();
            source = playing;
            pitch = playing.pitch;
        }

        double now = AudioSettings.dspTime;
        double reading = (double)playing.timeSamples / playing.clip.frequency - now * pitch;
        if (count > 0 && System.Math.Abs(reading - Offset()) > JUMP) count = 0;

        if (count > 0 && now == lastDspTime)
        {
            // Same buffer as last frame: the later of the two readings is the up to date one
            readings[newest] = System.Math.Max(readings[newest], reading);
        }
        else
        {
            newest = count == 0 ? 0 : (newest + 1) % CAPACITY;
            readings[newest] = reading;
            if (count < CAPACITY) count++;
        }
        lastDspTime = now;
    }

    /// <summary>Clip position in seconds at the current audio time. Needs at least one Sample.</summary>
    public double Position => Offset() + AudioSettings.dspTime * pitch;

    // Late readings are too low, so take one near the top - but not the very top, in case of a stray.
    private double Offset()
    {
        System.Array.Copy(readings, sorted, count);
        System.Array.Sort(sorted, 0, count);
        return sorted[count - 1 - count / 5];
    }
}
