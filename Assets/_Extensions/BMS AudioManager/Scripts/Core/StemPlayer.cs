using System;
using UnityEngine;

/// <summary>
/// Plays the stems of a Stem Set in time with each other. The longest stem's source takes a place in the
/// AudioTrack (main / cue / outgoing) as if it were the whole set; the volume, pitch, position and pause
/// state the track gives it are applied to every stem.
///
/// Stems only stay together if they start together, so every start is scheduled ahead on the audio clock:
/// at the beginning, at each loop, and when resuming, which restarts them all from one position.
/// </summary>
internal class StemPlayer
{
    // Starts are scheduled this far ahead. Less than about 0.1s and some stems can miss the start.
    private const double LEAD = 0.2;
    // Scheduling is done again if the game stalled for this long part way through it.
    private const double MAX_STALL = 0.1;
    // How far ahead the next loop is created and scheduled.
    private const double LOOKAHEAD = 1.5;
    // Only move an already scheduled loop when it is out by more than this (seconds).
    private const double RESCHEDULE_THRESHOLD = 0.004;
    // Leave it alone once it is this close - too late to move it reliably.
    private const double RESCHEDULE_CUTOFF = 0.1;
    // A bigger difference than this between where the stems are and should be is a seek (seconds).
    private const double SEEK = 0.1;
    private const float MIN_PITCH = 0.01f;

    // A mix change waiting for a beat or bar line is timed once it is this close (seconds).
    private const double MIX_WINDOW = 0.25;
    // Finish this far ahead of the line, on top of the time a volume change takes to be heard (see TryTimeChange).
    private const double ALIGN_EARLY = 0.02;
    // A "hard" entry on a line is still a very short fade, as volumes change once per frame.
    private const float MIN_ALIGNED_FADE = 0.05f;

    /// <summary>One stem: its sources and its place in the mix.</summary>
    private class Layer
    {
        public StemSet.Stem stem;
        public int index;                       // in the set
        public AudioSource source, next, tail;  // playing, scheduled for the next loop, and ending the last one

        public float mix;                       // current volume in the mix, 0-1
        private float from, target, fade;
        private double elapsed;
        private bool fading;

        public bool Waiting { get; private set; }   // a change hasn't started yet
        private float waitingTarget, waitingFade;
        private bool timed;                         // its line is close enough to count down to
        private double startsIn;

        public void Request(float volume, float duration)
        {
            Waiting = true;
            timed = false;
            waitingTarget = volume;
            waitingFade = duration;
        }

        public void Update(double time, StemPlayer player)
        {
            if (Waiting)
            {
                if (timed) startsIn -= time;
                else timed = player.TryTimeChange(ref waitingFade, out startsIn);

                if (timed && startsIn <= 0)
                {
                    from = mix;
                    target = waitingTarget;
                    fade = waitingFade;
                    elapsed = -startsIn - time; // 'time' is added below
                    fading = true;
                    Waiting = false;
                }
            }

            if (!fading) return;
            elapsed += time;
            fading = elapsed < fade;
            mix = fading ? Mathf.Lerp(from, target, (float)(elapsed / fade)) : target;
        }
    }

    private readonly AudioTrack track;
    private readonly StemSet set;
    private readonly Layer[] layers;
    private readonly Layer leader;
    private readonly double length;     // of the longest stem
    private readonly double cue;        // seconds the loops overlap
    private readonly bool fadeOverlap;
    private readonly bool wraps;        // every stem is the same length, so Unity can loop them sample-exactly

    private bool looping;
    private float volume;               // the track's volume, before the mix
    private float pitch;

    private bool begun, loading, paused;
    private double startAt;             // dsp time the last start was scheduled for
    private double startPosition;       // and the position it starts from
    private double origin;              // dsp time of position 0 in this loop
    private bool exact;                 // whether 'origin' holds. Not from a pitch change until it has been measured again.
    private bool nextReady;
    private double nextStart, nextOrigin;
    private double lastTime = -1;
    private readonly PlaybackClock clock = new PlaybackClock();
    private StemAligner aligner, tailAligner;   // keep the stems together through speed changes

    /// <param name="source">The source the track created for the set's longest stem.</param>
    /// <param name="mix">Starting volume of each stem in the set.</param>
    public StemPlayer(AudioTrack track, AudioSource source, StemSet set, bool looping, float[] mix)
    {
        this.track = track;
        this.set = set;
        this.looping = looping;
        volume = source.volume;
        pitch = source.pitch;

        int longest = set.LongestStem;
        layers = new Layer[Array.FindAll(set.stems, s => s.clip != null).Length];
        wraps = set.loopCue <= 0f;
        for (int i = 0, n = 0; i < set.StemCount; i++)
        {
            StemSet.Stem stem = set.stems[i];
            if (stem.clip == null) continue;
            Layer layer = layers[n++] = new Layer { stem = stem, index = i, mix = mix[i] };
            if (i == longest) leader = layer;
            wraps &= stem.clip.samples == set.stems[longest].clip.samples && stem.clip.frequency == set.stems[longest].clip.frequency;
        }

        length = Length(leader.stem.clip);
        cue = Math.Min(set.loopCue, length * 0.5); // never more than two loops at once
        fadeOverlap = set.loopCueFade && cue > 0;
        aligner = CreateAligner();
        tailAligner = CreateAligner();

        foreach (Layer layer in layers)
        {
            layer.source = layer == leader ? source : track.CreateAudioSource(AudioFollow.TargetOf(source), layer.stem.clip);
            SetUp(layer, layer.source);
        }
        source.gameObject.AddComponent<AudioStems>().Player = this;
        Load();
        Apply();
    }

    private StemAligner CreateAligner() => new StemAligner(layers.Length, Array.IndexOf(layers, leader), wraps ? length : 0);

    private static double Length(AudioClip clip) => (double)clip.samples / clip.frequency;

    // ---- What the track controls ------------------------------------------------------------

    /// <summary>The track's volume for the whole set.</summary>
    public float Volume
    {
        get => volume;
        set
        {
            volume = value;
            ApplyVolumes();
        }
    }

    /// <summary>The set being played.</summary>
    public StemSet Set => set;

    public bool Looping
    {
        get => looping;
        set
        {
            looping = value;
            foreach (Layer layer in layers) layer.source.loop = wraps && looping;
        }
    }

    /// <summary>Changes the speed of every stem, then has them checked as one can end up slightly behind.</summary>
    public void SetPitch(float value)
    {
        if (value == pitch && value == leader.source.pitch) return;
        if (nextReady && AudioSettings.dspTime >= nextStart) HandOver();

        pitch = value;
        exact = false;
        clock.Reset();
        foreach (Layer layer in layers)
        {
            layer.source.pitch = value;
            if (layer.next != null) layer.next.pitch = value;
            if (layer.tail != null) layer.tail.pitch = value;
        }
        aligner.Check(Array.ConvertAll(layers, l => l.source), value);
        if (leader.tail != null) tailAligner.Check(Array.ConvertAll(layers, l => l.tail), value);
    }

    /// <summary>Filters every stem and feeds it to the track's effects, along with the next loop and the ending of the last one.</summary>
    internal void SetFilter(float lowPass, float highPass, bool silent, TrackEffects effects)
    {
        silent |= IsStarting;
        foreach (Layer layer in layers)
        {
            AudioTrackFilter.Set(layer.source, lowPass, highPass, silent, effects);
            AudioTrackFilter.Set(layer.tail, lowPass, highPass, silent, effects);
            AudioTrackFilter.Set(layer.next, lowPass, highPass, true, effects);
        }
    }

    /// <summary>Starts the stems from the beginning, once they have all loaded.</summary>
    public void Begin()
    {
        begun = true;
        startPosition = 0;
        loading = !Load();
        if (!loading) StartFrom(0);
    }

    public void Pause()
    {
        if (paused) return;
        if (nextReady && AudioSettings.dspTime >= nextStart) HandOver();
        startPosition = Position;
        paused = true;
        CancelNext();
        foreach (Layer layer in layers)
        {
            layer.source.Pause();
            if (layer.tail != null) layer.tail.Pause();
        }
    }

    public void Resume()
    {
        if (!paused) return;
        paused = false;
        if (begun && !loading) StartFrom(startPosition);
    }

    /// <summary>True between being told to play and the first sound: the stems are loading or about to start.</summary>
    public bool IsStarting => begun && !paused && (loading || AudioSettings.dspTime < startAt);

    /// <summary>Position in the current loop, in seconds.</summary>
    public double Position
    {
        get
        {
            if (!begun || loading || paused || AudioSettings.dspTime < startAt) return startPosition;
            if (!exact) return Measured;
            double position = (AudioSettings.dspTime - origin) * pitch;
            return wraps && looping ? position % length : position;
        }
    }

    /// <summary>Clip time at which the next loop starts.</summary>
    public double LoopPoint => length - cue;

    // Good to about 20ms, as it can be one audio buffer behind.
    private double Measured => (double)leader.source.timeSamples / leader.stem.clip.frequency;

    // ---- The mix ----------------------------------------------------------------------------

    /// <summary>Fades one stem to a volume in the mix, on the next beat or bar if the set says so.</summary>
    public void SetStem(int index, float mixVolume, float fade)
    {
        foreach (Layer layer in layers)
            if (layer.index == index) layer.Request(mixVolume, fade);
    }

    /// <summary>A stem's volume in the mix right now, part way through any fade.</summary>
    public float GetStem(int index)
    {
        foreach (Layer layer in layers)
            if (layer.index == index) return layer.mix;
        return 0f;
    }

    /// <summary>True while any mix change is waiting to start.</summary>
    public bool Waiting => Array.Exists(layers, l => l.Waiting);

    /// <summary>
    /// Works out how long to wait before starting a fade so it finishes on the next beat or bar line. False
    /// while the line is too far off to time yet.
    /// </summary>
    private bool TryTimeChange(ref float fade, out double wait)
    {
        wait = 0;
        double grid = set.SwitchGrid;
        if (grid <= 0) return true;
        if (pitch < MIN_PITCH) return false;

        // Volumes change once per frame and are heard from the next audio buffer, so allow for both. Otherwise the
        // start of a drum hit on the line would be quiet.
        AudioSettings.GetDSPBufferSize(out int bufferSize, out _);
        double early = ALIGN_EARLY + (double)bufferSize / AudioSettings.outputSampleRate + Math.Min(Time.unscaledDeltaTime, 0.05f);

        float aligned = Mathf.Max(fade, MIN_ALIGNED_FADE);
        double position = Position, ahead = (aligned + early) * pitch;
        double line = MusicTiming.NextLine(position + ahead, looping ? LoopPoint : double.MaxValue, grid, set.firstBeat);
        wait = (line - ahead - position) / pitch;
        if (wait > MIX_WINDOW) return false;

        fade = aligned;
        return true;
    }

    // ---- Every frame ------------------------------------------------------------------------

    public void Tick()
    {
        // The whole audio system is paused: its clock and every source are frozen together.
        if (AudioListener.pause || leader.source == null) return;

        // Changed directly rather than through the track (e.g. from a script or the inspector)
        if (leader.source.pitch != pitch) SetPitch(leader.source.pitch);

        double now = AudioSettings.dspTime;
        double time = lastTime < 0 ? 0 : now - lastTime;
        lastTime = now;

        if (loading && !paused && Load())
        {
            loading = false;
            StartFrom(startPosition);
        }

        if (begun && !loading && !paused && now >= startAt)
        {
            if (nextReady && now >= nextStart) HandOver();
            FollowPosition(now);
            if (exact && now >= startAt)
            {
                aligner.Tick(now);
                tailAligner.Tick(now);
            }
            foreach (Layer layer in layers) layer.Update(time, this);
            UpdateTails();
            UpdateLoop(now);
        }
        Apply();
    }

    /// <summary>Keeps track of the position. Restarts the stems together if the leading one was moved, or ended in a very long stall.</summary>
    private void FollowPosition(double now)
    {
        AudioSource source = leader.source;
        if (!source.isPlaying)
        {
            if (looping && !nextReady && now > startAt + LEAD) StartFrom(0);
            return;
        }

        if (!exact)
        {
            // The speed changed. Find the position again once it has settled.
            clock.Sample(source);
            if (pitch < MIN_PITCH || !clock.Ready) return;
            origin = now - clock.Position / pitch;
            exact = true;
            return;
        }

        double measured = Measured;
        double difference = Math.Abs(measured - Position);
        if (wraps && looping) difference = Math.Min(difference, length - difference);
        if (difference > SEEK && now > startAt + SEEK) StartFrom(measured);
    }

    private void UpdateTails()
    {
        foreach (Layer layer in layers)
            if (layer.tail != null && !layer.tail.isPlaying) Remove(ref layer.tail);
    }

    private void UpdateLoop(double now)
    {
        if (wraps) return;
        if (!looping || pitch < MIN_PITCH)
        {
            CancelNext();
            return;
        }

        // Also worked out while the speed is changing, so the loop follows it
        double loopAt = exact ? origin + LoopPoint / pitch : now + (LoopPoint - Position) / pitch;
        double wait = loopAt - now;
        if (!nextReady)
        {
            if (wait <= LOOKAHEAD) PrepareNext(loopAt);
        }
        else if (wait > LOOKAHEAD * 2)
        {
            CancelNext(); // slowed right down
        }
        else if (Math.Abs(loopAt - nextOrigin) > RESCHEDULE_THRESHOLD && nextStart == nextOrigin && nextStart - now > RESCHEDULE_CUTOFF && wait > RESCHEDULE_CUTOFF)
        {
            nextStart = nextOrigin = loopAt;
            foreach (Layer layer in layers) layer.next.SetScheduledStartTime(nextStart);
        }
    }

    // ---- Starting together ------------------------------------------------------------------

    private bool Load()
    {
        bool loaded = true;
        foreach (Layer layer in layers)
        {
            AudioClip clip = layer.stem.clip;
            if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
            loaded &= clip.loadState != AudioDataLoadState.Loading;
        }
        return loaded;
    }

    private void StartFrom(double position)
    {
        CancelNext();
        startPosition = position;
        clock.Reset();
        aligner.Stop();
        tailAligner.Stop();
        ScheduleTogether(at =>
        {
            startAt = at;
            foreach (Layer layer in layers)
            {
                Schedule(layer.source, position, at);
                if (layer.tail != null) Schedule(layer.tail, position + LoopPoint, at);
            }
        });
        origin = pitch >= MIN_PITCH ? startAt - position / pitch : 0;
        exact = pitch >= MIN_PITCH;
    }

    /// <summary>Creates the next loop and schedules it for a dsp time. If that is too soon it joins in part way.</summary>
    private void PrepareNext(double loopAt)
    {
        if (AudioFollow.HasLostTarget(leader.source)) return; // about to be stopped

        foreach (Layer layer in layers)
        {
            layer.next = track.CreateAudioSource(AudioFollow.TargetOf(leader.source), layer.stem.clip);
            SetUp(layer, layer.next);
            layer.next.volume = 0f; // until Apply
        }
        nextOrigin = loopAt;
        ScheduleTogether(at =>
        {
            nextStart = Math.Max(at, loopAt);
            foreach (Layer layer in layers) Schedule(layer.next, (nextStart - loopAt) * pitch, nextStart);
        });
        nextReady = true;
    }

    /// <summary>Runs a set of scheduled starts, again if the game stalled in the middle and some may have missed it.</summary>
    private static void ScheduleTogether(Action<double> schedule)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            double began = Time.realtimeSinceStartupAsDouble;
            schedule(AudioSettings.dspTime + LEAD);
            if (Time.realtimeSinceStartupAsDouble - began < MAX_STALL) return;
        }
    }

    private static void Schedule(AudioSource source, double position, double at)
    {
        int sample = (int)Math.Round(position * source.clip.frequency);
        source.Stop();
        if (sample >= source.clip.samples) return; // a shorter stem that has already ended
        source.timeSamples = sample;
        source.PlayScheduled(at);
    }

    /// <summary>The next loop has started: it takes over the track's place and this one plays out its ending.</summary>
    private void HandOver()
    {
        AudioSource oldLeader = leader.source;
        foreach (Layer layer in layers)
        {
            Remove(ref layer.tail);
            layer.tail = layer.source;
            layer.source = layer.next;
            layer.next = null;
        }
        // This one's stems start together, but the last one's may still be getting there
        tailAligner.Stop();
        (aligner, tailAligner) = (tailAligner, aligner);

        nextReady = false;
        startAt = nextStart;
        origin = nextOrigin;
        exact = true;
        clock.Reset();

        AudioStems component = oldLeader.GetComponent<AudioStems>();
        component.Player = null;
        UnityEngine.Object.Destroy(component);
        leader.source.gameObject.AddComponent<AudioStems>().Player = this;
        track.ReplaceSource(oldLeader, leader.source);
        ApplyVolumes();
    }

    // ---- Sources ----------------------------------------------------------------------------

    private void SetUp(Layer layer, AudioSource source)
    {
        source.clip = layer.stem.clip;
        source.loop = wraps && looping;
        source.pitch = pitch;
        if (layer.stem.mixerGroup != null) source.outputAudioMixerGroup = layer.stem.mixerGroup;
    }

    /// <summary>Copies what the track set on the leading source to the rest.</summary>
    private void Apply()
    {
        foreach (Layer layer in layers)
        {
            Match(layer.source);
            Match(layer.next);
            Match(layer.tail);
        }
        ApplyVolumes();
    }

    private void Match(AudioSource other)
    {
        AudioSource source = leader.source;
        if (other == null || other == source) return;
        other.spatialBlend = source.spatialBlend;
        other.rolloffMode = source.rolloffMode;
        other.minDistance = source.minDistance;
        other.maxDistance = source.maxDistance;
        AudioFollow.Attach(other, AudioFollow.TargetOf(source));
        other.transform.position = source.transform.position;
    }

    private void ApplyVolumes()
    {
        float gain = 1f, tailGain = 1f;
        if (fadeOverlap && leader.tail != null)
        {
            // Equal-power, driven by the position so it holds still when paused
            float t = Mathf.Clamp01((float)(Position / cue)) * Mathf.PI * 0.5f;
            gain = Mathf.Sin(t);
            tailGain = Mathf.Cos(t);
        }

        foreach (Layer layer in layers)
        {
            float level = volume * layer.stem.volume * layer.mix;
            layer.source.volume = level * gain;
            if (layer.next != null) layer.next.volume = fadeOverlap ? 0f : level;
            if (layer.tail != null) layer.tail.volume = level * tailGain;
        }
    }

    private void CancelNext()
    {
        foreach (Layer layer in layers) Remove(ref layer.next);
        nextReady = false;
    }

    private static void Remove(ref AudioSource source)
    {
        if (source != null)
        {
            source.Stop();
            UnityEngine.Object.Destroy(source.gameObject);
        }
        source = null;
    }

    public void Dispose()
    {
        foreach (Layer layer in layers)
        {
            Remove(ref layer.source);
            Remove(ref layer.next);
            Remove(ref layer.tail);
        }
    }
}
