using UnityEngine;

/// <summary>
/// How a track source loops, its filter fade, and the stems it stands in for if it is a Stem Set. Built by AudioTrack
/// from the SoundDefinition or Stem Set, and carried with the request so a queued play keeps its own.
/// </summary>
public readonly struct LoopSettings
{
    public readonly bool loop;
    public readonly float cueSeconds;   // seconds before the end of the clip; 0 = Unity's normal loop
    public readonly bool fadeOverlap;   // crossfade the two copies while they overlap
    public readonly StemSet stems;      // null for a single clip
    public readonly float[] stemMix;    // starting volume per stem
    public readonly FilterFade filterFade;
    public readonly float filterCutoff; // Hz a filter fade closes to; 0 = automatic

    public LoopSettings(bool loop, float cueSeconds = 0f, bool fadeOverlap = false)
    {
        this.loop = loop;
        this.cueSeconds = Mathf.Max(0f, cueSeconds);
        this.fadeOverlap = fadeOverlap;
        stems = null;
        stemMix = null;
        filterFade = FilterFade.None;
        filterCutoff = 0f;
    }

    public LoopSettings(StemSet stems, float[] stemMix) : this(stems.loop, stems.loopCue, stems.loopCueFade)
    {
        this.stems = stems;
        this.stemMix = stemMix;
        filterFade = stems.startFilterFade;
        filterCutoff = stems.startFilterCutoff;
    }

    private LoopSettings(LoopSettings other, FilterFade filterFade, float filterCutoff)
    {
        this = other;
        this.filterFade = filterFade;
        this.filterCutoff = filterCutoff;
    }

    public LoopSettings WithFilterFade(FilterFade type, float cutoff) => new LoopSettings(this, type, cutoff);

    public bool UsesCue => cueSeconds > 0f;
}

/// <summary>
/// Loops a track source by starting a second copy of its clip a set time before the end, so the two
/// overlap. Added by AudioTrack to sources with a loop cue; sources without one loop as normal.
///
/// At the cue the new copy takes over the old copy's place in the AudioTrack (main / cue / outgoing)
/// and the old copy becomes this component's "tail". The tail copies the volume, pitch, position and
/// pause state of the source it belongs to and is destroyed with it, so every AudioTrack transition
/// (crossfade, fade, stop, pause, adjust) applies to it without handling it separately.
/// </summary>
[RequireComponent(typeof(AudioSource))]
public class AudioLoopCue : MonoBehaviour
{
    // How far ahead the next copy is created and scheduled. Gives streamed clips time to load and
    // keeps the loop on time through a frame hitch.
    private const double LOOKAHEAD = 1.5;
    // Only move an already scheduled start when it is out by more than this (seconds).
    private const double RESCHEDULE_THRESHOLD = 0.004;
    // Leave the start alone once it is this close - too late to move it reliably.
    private const double RESCHEDULE_CUTOFF = 0.1;
    // Below this pitch the clip is effectively not advancing (e.g. the start of a pitch fade).
    private const float MIN_PITCH = 0.01f;

    private AudioTrack track;
    private AudioSource source;
    private float cueSeconds;
    private bool fadeOverlap;

    private AudioSource next;       // next copy, scheduled but not yet at its start time
    private double nextStart;       // dsp time 'next' starts
    private readonly PlaybackClock clock = new PlaybackClock();
    private AudioSource tail;       // previous copy, playing out its ending
    private float tailOverlap;      // clip seconds the tail had left when this copy took over
    private float gain = 1f;        // overlap fade-in applied on top of the track's volume
    private float volume;           // the track's volume, before 'gain'
    private bool paused;
    private bool hasPlayed;         // false for a source created ahead of time and still waiting to start

    // Exact dsp time this copy started. Known for scheduled copies until a pause, seek or pitch change.
    private double startTime = -1;
    private float startPitch;

    /// <summary>Whether this source loops. Replaces AudioSource.loop, which stays off when a cue is used.</summary>
    public bool Looping { get; set; }

    /// <summary>The previous copy still playing out its ending, or null.</summary>
    public AudioSource Tail => tail;

    /// <summary>The next copy, scheduled but not heard yet, or null.</summary>
    internal AudioSource Next => next;

    /// <summary>Clip time (seconds) at which the next copy starts.</summary>
    public float CueTime => source != null && source.clip != null ? source.clip.length - EffectiveCue : 0f;

    /// <summary>Capped at half the clip so there are never more than two copies playing.</summary>
    private float EffectiveCue => Mathf.Min(cueSeconds, source.clip.length * 0.5f);

    /// <summary>The volume set by the track, without the overlap fade.</summary>
    public float Volume
    {
        get => gain < 1f ? volume : source.volume;
        set
        {
            volume = value;
            source.volume = value * gain;
        }
    }

    public void Initialise(AudioTrack owner, LoopSettings settings)
    {
        track = owner;
        source = GetComponent<AudioSource>();
        source.loop = false;
        cueSeconds = settings.cueSeconds;
        fadeOverlap = settings.fadeOverlap;
        Looping = settings.loop;
        volume = source.volume;
    }

    // LateUpdate so this frame's fades and pauses have already been applied to the source.
    private void LateUpdate()
    {
        if (source == null || source.clip == null) return;

        // The whole audio system is paused: its clock and every source are frozen together.
        if (AudioListener.pause) return;

        paused = track.IsPaused;
        if (paused) startTime = -1;
        if (source.isPlaying) hasPlayed = true;
        clock.Sample(source);
        UpdateTail();

        if (paused || !Looping || !hasPlayed)
        {
            // Scheduled starts run on the audio clock and ignore pauses, so drop it and reschedule later.
            CancelNext();
            return;
        }

        UpdateNext();
    }

    // ---- Next copy --------------------------------------------------------------------------

    private void UpdateNext()
    {
        if (next != null && AudioSettings.dspTime >= nextStart)
        {
            HandOver();
            return;
        }

        if (!source.isPlaying)
        {
            // Finished without handing over (e.g. a very long hitch). Restart now rather than go silent.
            if (next == null && !CreateNext()) return;
            nextStart = AudioSettings.dspTime;
            next.Stop();
            next.Play();
            HandOver();
            return;
        }

        if (source.pitch < MIN_PITCH)
        {
            CancelNext();
            return;
        }

        double cueAt = PredictCueTime();
        double wait = cueAt - AudioSettings.dspTime;

        if (next == null)
        {
            if (wait > LOOKAHEAD || !CreateNext()) return;
            nextStart = System.Math.Max(cueAt, AudioSettings.dspTime);
            next.PlayScheduled(nextStart);
        }
        else if (wait > LOOKAHEAD * 2)
        {
            // Playback was moved back, or slowed right down - too early to hold a copy.
            CancelNext();
            return;
        }
        else if (System.Math.Abs(cueAt - nextStart) > RESCHEDULE_THRESHOLD && nextStart - AudioSettings.dspTime > RESCHEDULE_CUTOFF)
        {
            nextStart = System.Math.Max(cueAt, AudioSettings.dspTime);
            next.SetScheduledStartTime(nextStart);
        }

        Match(next, fadeOverlap ? 0f : 1f);
    }

    /// <summary>The dsp time at which this copy reaches its cue point.</summary>
    private double PredictCueTime()
    {
        AudioClip clip = source.clip;
        double now = AudioSettings.dspTime;
        double cuePosition = (double)clip.samples / clip.frequency - EffectiveCue;
        double measured = now + (cuePosition - clock.Position) / source.pitch;

        // When the exact start is known, use it so repeated loops can't drift. It stops matching after a
        // pause, seek or pitch change.
        if (startTime >= 0)
        {
            double exact = startTime + cuePosition / startPitch;
            if (Mathf.Approximately(source.pitch, startPitch) && System.Math.Abs(exact - measured) < 0.1)
                return exact;
            startTime = -1;
        }
        return measured;
    }

    private bool CreateNext()
    {
        next = track.CreateLoopCopy(source);
        return next != null;
    }

    private void CancelNext()
    {
        if (next == null) return;
        next.Stop();
        Destroy(next.gameObject);
        next = null;
    }

    /// <summary>The next copy has started: give it this source's place in the track and become its tail.</summary>
    private void HandOver()
    {
        AudioSource copy = next;
        next = null;

        // A previous tail can only still be here at the half-clip cap, in its last moments.
        DestroyTail();

        AudioLoopCue cue = copy.gameObject.AddComponent<AudioLoopCue>();
        cue.track = track;
        cue.source = copy;
        cue.cueSeconds = cueSeconds;
        cue.fadeOverlap = fadeOverlap;
        cue.Looping = true;
        cue.hasPlayed = true;
        cue.volume = Volume;
        cue.startTime = nextStart;
        cue.startPitch = source.pitch;

        if (source.isPlaying)
        {
            cue.tail = source;
            cue.tailOverlap = Mathf.Max(source.clip.length - source.time, 0.01f);
            cue.gain = fadeOverlap ? 0f : 1f;
        }

        track.ReplaceSource(source, copy);
        cue.UpdateTail();

        // The new copy owns everything from here; the old one is just a playing source.
        if (cue.tail == null) Destroy(gameObject);
        else Destroy(this);
        source = null;
    }

    // ---- Tail -------------------------------------------------------------------------------

    private void UpdateTail()
    {
        if (tail == null)
        {
            if (gain < 1f) EndOverlapFade();
            return;
        }

        if (paused)
        {
            tail.Pause();
            return;
        }
        tail.UnPause();

        if (!tail.isPlaying)
        {
            DestroyTail();
            EndOverlapFade();
            return;
        }

        float tailGain = 1f;
        if (fadeOverlap)
        {
            // Equal-power, driven by the tail's own position so it holds still when paused.
            float current = Volume;
            float t = 1f - Mathf.Clamp01((tail.clip.length - tail.time) / tailOverlap);
            gain = Mathf.Sin(t * Mathf.PI * 0.5f);
            tailGain = Mathf.Cos(t * Mathf.PI * 0.5f);
            Volume = current;
        }
        Match(tail, tailGain);
    }

    private void EndOverlapFade()
    {
        float current = Volume;
        gain = 1f;
        Volume = current;
    }

    private void DestroyTail()
    {
        if (tail == null) return;
        tail.Stop();
        Destroy(tail.gameObject);
        tail = null;
    }

    /// <summary>Copies this source's live settings onto its tail or next copy.</summary>
    private void Match(AudioSource other, float otherGain)
    {
        other.volume = Volume * otherGain;
        other.pitch = source.pitch;
        other.spatialBlend = source.spatialBlend;
        other.rolloffMode = source.rolloffMode;
        other.minDistance = source.minDistance;
        other.maxDistance = source.maxDistance;
        AudioFollow.Attach(other, AudioFollow.TargetOf(source));
        other.transform.position = transform.position;
    }

    private void OnDestroy()
    {
        // After a hand over both are already null - they belong to the new copy.
        CancelNext();
        DestroyTail();
    }
}
