using System;
using System.Collections;
using UnityEngine;


public enum AudioTrackState
{
    Stopped,        // No audio playing
    Playing,        // Main source playing normally
    Paused,         // Main source paused
    FadingIn,       // Main or cue source fading in
    FadingOut,      // Outgoing source fading out  
    Crossfading,    // Cue fading in, outgoing fading out
    AdjustingParameters,       // Updating parameters (volume/pitch) during Playing or FadingIn
    FadeToPause,    // Fading out to pause
    FadeFromPause   // Fading in from pause
}

public class AudioTrack : MonoBehaviour
{
    // Add this property to AudioTrack class for debugging:
    public AudioTrackType TrackType => trackType;


    
    [Header("Track Configuration")]
    [SerializeField] public AudioTrackType trackType;
    
    [Header("Audio Sources (3-Source System)")]
    [HideInInspector] public AudioSource mainSource;      // Currently playing at target volume
    [HideInInspector] public AudioSource cueSource;       // Incoming audio (fading in)
    [HideInInspector] public AudioSource outgoingSource;  // Audio being faded out
    
    private Coroutine mainCoroutine;  // Add this field at the top
    

    #region Editor Stuff
    // properties for editor debugging
    #if UNITY_EDITOR
        public AudioSource MainSource => mainSource != null && mainSource ? mainSource : null;
        public AudioSource CueSource => cueSource != null && cueSource ? cueSource : null;
        public AudioSource OutgoingSource => outgoingSource != null && outgoingSource ? outgoingSource : null;
        // The main source's loop cue, or null when it loops normally
        public AudioLoopCue MainLoopCue => mainSource != null ? mainSource.GetComponent<AudioLoopCue>() : null;
        // Clip time the main source loops from when it has a loop cue, or -1
        public float MainLoopPoint => mainSource == null ? -1f
            : StemsOf(mainSource) is StemPlayer stems ? (stems.Looping && stemSet != null && stemSet.loopCue > 0f ? (float)stems.LoopPoint : -1f)
            : MainLoopCue != null && MainLoopCue.Looping ? MainLoopCue.CueTime : -1f;
    #endif
    #endregion
    
    [Header("State")]
    [HideInInspector] public AudioTrackState currentState = AudioTrackState.Stopped;
    
    // Track settings (preserved for pause/resume)
    private float targetVolume = 1f;
    private float targetPitch = 1f;
    private float currentSpatialBlend = 0f;
    private bool isLooping = true;

    // 3D rolloff distances, applied to any source created at spatialBlend > 0 (set in Play).
    private float currentMinDistance = 1f;
    private float currentMaxDistance = 500f;

    /// <summary>
    /// Sets spatial blend on a source and, when it's 3D (blend > 0), applies the track's rolloff
    /// distances. Centralises 3D config so every source (main/cue/outgoing) is consistent.
    /// </summary>
    private void ApplyRolloff(AudioSource source, float spatialBlend)
    {
        if (source == null) return;
        source.spatialBlend = spatialBlend;
        if (spatialBlend > 0f) AudioRolloff.Apply(source, currentMinDistance, currentMaxDistance);
    }
    
    // Active coroutines
    private Coroutine cueCoroutine;      // Handles cue fade in
    private Coroutine outgoingCoroutine; // Handles outgoing fade out

    // Queued play request - fires after the current crossfade completes rather than interrupting it
    private System.Action pendingPlayAction = null;
    private float pendingVolume, pendingPitch;

    // What the running fades are heading for. AdjustTrack can move these part way through a transition.
    private MovingValue cueVolume, cuePitch;            // full level of the incoming source
    private MovingValue outgoingVolume, outgoingPitch;  // level the outgoing source is fading out from

    /// <summary>A value that glides to a new target over time.</summary>
    internal struct MovingValue
    {
        private float from, elapsed, duration;

        public float Target { get; private set; }
        public bool Changed { get; private set; }
        public float Remaining => Mathf.Max(0f, duration - elapsed);
        public float Value => elapsed >= duration ? Target : Mathf.Lerp(from, Target, elapsed / duration);

        public MovingValue(float value)
        {
            from = Target = value;
            elapsed = duration = 0f;
            Changed = false;
        }

        public void MoveTo(float target, float time)
        {
            from = Value;
            Target = target;
            elapsed = 0f;
            duration = Mathf.Max(0f, time);
            Changed = true;
        }

        public void Advance(float time) => elapsed += time;
    }

    // Fades run in real time, so they still work when the game is paused with Time.timeScale = 0. They hold
    // while the whole audio system is paused, and a long hitch (e.g. a scene load) can't skip through one.
    private static float FadeDeltaTime
        => AudioListener.pause ? 0f : Mathf.Min(Time.unscaledDeltaTime, Time.maximumDeltaTime);

    // Stop() with a fade runs as the main coroutine; the fade out of a FadeInOut doesn't.
    private bool IsFadingToStop => currentState == AudioTrackState.FadingOut && mainCoroutine != null;

    // Reference to AudioManager for resources
    private AudioManager audioManager;
    
    
    private void Awake()
    {
        // Try to get AudioManager from the same GameObject first
        audioManager = GetComponent<AudioManager>();
    
        // If not found, try to get from parent
        if (audioManager == null)
        {
            audioManager = GetComponentInParent<AudioManager>();
        }
    
        // If still not found, try to find it in the scene
        if (audioManager == null)
        {
            audioManager = FindAnyObjectByType<AudioManager>();
        }
    
        if (audioManager == null)
        {
            AudioDebug.LogError($"[AudioTrack] Cannot find AudioManager! Make sure AudioTrack is on the same GameObject as AudioManager or is a child of it.");
        }
        else
        {
            AudioDebug.Log($"[AudioTrack] Found AudioManager: {audioManager.name}");
        }
    }
    // set by AudioManager during its Awake
    public void SetTrackType(AudioTrackType type)
    {
        trackType = type;
        AudioDebug.Log($"[AudioTrack] Track type set to: {trackType}");
    }


    // ==================== PUBLIC CALL METHODS ====================
    #region PUBLIC METHODS

     /// <summary>
    /// Play method with 3-source safety system - STATE BASED -
    /// </summary>
    public void Play(int trackNumber, string trackName, float volume, float pitch, float spatialBlend,
                     FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, SoundPlace attachTo, AudioClip directClip = null,
                     float minDistance = 1f, float maxDistance = 500f, float loopCue = 0f, bool loopCueFade = false,
                     FilterFade filterFade = FilterFade.None, float filterFadeCutoff = 0f)
    {
        AudioDebug.Log($"[Track] Play called - Current State: {currentState}, FadeType: {fadeType}");

        if (attachTo.IsMissing)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] {trackType} track not played: the object to attach it to is missing or was destroyed.");
            return;
        }

        // Get the audio clip
        AudioClip clip = ResolveAudioClip(trackNumber, trackName, directClip);
        if (clip == null)
        {
            AudioDebug.LogError($"AudioTrack: Could not find clip for track {trackNumber}/{trackName}");
            return;
        }

        LoopSettings loopSettings = SupportsLoopCue
            ? new LoopSettings(loop, loopCue, loopCueFade)
            : new LoopSettings(loop);
        loopSettings = loopSettings.WithFilterFade(filterFade, filterFadeCutoff);
        PlayClip(clip, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loopSettings, attachTo, minDistance, maxDistance);
    }

    private void PlayClip(AudioClip clip, float volume, float pitch, float spatialBlend, FadeType fadeType, float fadeDuration,
        FadeTarget fadeTarget, LoopSettings loopSettings, SoundPlace attachTo, float minDistance, float maxDistance)
    {
        // Store target settings
        targetVolume = volume;
        targetPitch = pitch;
        currentSpatialBlend = spatialBlend;
        currentMinDistance = minDistance;
        currentMaxDistance = maxDistance;
        isLooping = loopSettings.loop;

        // With nothing to play from, a 3D sound's offset is from the AudioManager
        if (attachTo.IsNone && attachTo.IsMoved && spatialBlend > 0f) attachTo = attachTo.From(audioManager.transform);
        
        // This replaces any intensity or stem set (PlayIntensity and PlayStems set their own again afterwards)
        ClearIntensity();
        ClearStems();

        // Handle based on current state
        switch (currentState)
        {
            case AudioTrackState.Stopped:
                // Simple case - just start playing
                StartFromStopped(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loopSettings, attachTo);
                break;
                
            case AudioTrackState.Playing:
                // Need to transition - check fade type
                if (fadeType == FadeType.Crossfade)
                {
                    StartCrossfade(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loopSettings, attachTo);
                }
                else
                {
                    StartFadeOutIn(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loopSettings, attachTo);
                }
                break;
                
            case AudioTrackState.Crossfading:
            {
                // Let the current crossfade finish cleanly - queue the new request instead of
                // interrupting and causing jarring cue replacements. The pending slot holds only
                // the latest request; rapid zone changes just overwrite it.
                QueuePlay(clip, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loopSettings, attachTo);
                AudioDebug.Log("[Track] Crossfade in progress - queuing play request for after transition completes");
                break;
            }
                
            case AudioTrackState.FadingIn:
                // ALWAYS use 3-source safety when transitioning during any fade
                if (fadeType == FadeType.Crossfade)
                {
                    HandlePlayDuringCrossfade(clip, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loopSettings, attachTo);
                }
                else
                {
                    StartFadeOutIn(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loopSettings, attachTo);
                }
                break;
                
            case AudioTrackState.Paused:
                // The paused source is silent - discard it and start the new clip fresh
                // (e.g. pause menu paused the music, then "Main Menu" plays new music).
                InstantStop();
                StartFromStopped(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loopSettings, attachTo);
                break;

            case AudioTrackState.AdjustingParameters:
            case AudioTrackState.FadeToPause:
            case AudioTrackState.FadeFromPause:
                // A volume/pitch fade (ducking) or a pause fade is running on the main source.
                // Cancel it and transition from the current level exactly as if it were Playing.
                if (mainCoroutine != null)
                {
                    StopCoroutine(mainCoroutine);
                    mainCoroutine = null;
                }
                if (mainSource != null) ResumeSource(mainSource);
                currentState = AudioTrackState.Playing;
                goto case AudioTrackState.Playing;

            case AudioTrackState.FadingOut:
                // Interrupt fade-out and crossfade to new track
                HandlePlayDuringFadeOut(clip, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loopSettings, attachTo);
                break;
        }
    }

    /// <summary>
    /// Toggle pause/unpause. Can be safely spammed - will toggle between pause/resume states
    /// </summary>
    public void PauseToggle(float fadeDuration = 0f, FadeTarget fadeTarget = FadeTarget.FadeVolume)
    {
        if (currentState == AudioTrackState.Paused)
        {
            Resume(fadeDuration, fadeTarget);
        }
        else if (currentState == AudioTrackState.FadeToPause && mainCoroutine != null)
        {
            // Interrupt fade-to-pause and reverse to fade-from-pause
            StopCoroutine(mainCoroutine);
            mainCoroutine = null;
        
            if (mainSource != null)
            {
                ResumeSource(mainSource); // Make sure it's unpaused
                OpenFilterFade(mainSource, fadeDuration);
                currentState = AudioTrackState.FadeFromPause;
                mainCoroutine = StartCoroutine(FadeFromPause(fadeDuration, fadeTarget));
            }
        }
        else if (currentState == AudioTrackState.FadeFromPause && mainCoroutine != null)
        {
            // Interrupt fade-from-pause and reverse to fade-to-pause
            StopCoroutine(mainCoroutine);
            mainCoroutine = null;
        
            currentState = AudioTrackState.FadeToPause;
            mainCoroutine = StartCoroutine(FadeToPause(fadeDuration, fadeTarget));
        }
        else
        {
            Pause(fadeDuration, fadeTarget);
        }
    }

    /// <summary>
    /// Pause the current audio with optional fade - Called by TogglePause
    /// </summary>
    private void Pause(float fadeDuration = 0f, FadeTarget fadeTarget = FadeTarget.FadeVolume)
    {
        AudioDebug.Log($"[Track] Pause called - Current State: {currentState}");

        // Can only pause if we're in a playing state
        if (currentState == AudioTrackState.Stopped || currentState == AudioTrackState.Paused)
        {
            AudioDebug.LogWarning($"[Track] Cannot pause from state: {currentState}");
            return;
        }

        // Stop any active main coroutine (fade interruption)
        if (mainCoroutine != null)
        {
            StopCoroutine(mainCoroutine);
            mainCoroutine = null;
        }

        // Stop any active fade coroutines but keep sources
        if (cueCoroutine != null)
        {
            StopCoroutine(cueCoroutine);
            cueCoroutine = null;
        }

        if (outgoingCoroutine != null)
        {
            StopCoroutine(outgoingCoroutine);
            outgoingCoroutine = null;
        }

        // Clean up outgoing source since it was fading out anyway
        if (outgoingSource != null)
        {
            RemoveSource(ref outgoingSource);
        }

        // If we have a cue that was fading in, promote it to main first
        if (cueSource != null)
        {
            if (mainSource != null) RemoveSource(ref mainSource);
            mainSource = cueSource;
            cueSource = null;

            // A FadeInOut cue waits unplayed until the fade out ends. Start it so there is something to resume.
            if (currentState == AudioTrackState.FadingOut && !mainSource.isPlaying)
                PlaySource(mainSource);
        }

        // Now pause the main source
        if (mainSource != null)
        {
            if (fadeDuration <= 0f)
            {
                // Instant pause
                PauseSource(mainSource);
                currentState = AudioTrackState.Paused;
            }
            else
            {
                // Fade to pause - starts from CURRENT values
                currentState = AudioTrackState.FadeToPause;
                mainCoroutine = StartCoroutine(FadeToPause(fadeDuration, fadeTarget));
            }
        }
    }

    /// <summary>
    /// Resume from pause with optional fade - Called by TogglePause
    /// </summary>
    private void Resume(float fadeDuration = 0f, FadeTarget fadeTarget = FadeTarget.FadeVolume)
    {
        AudioDebug.Log($"[Track] Resume called - Current State: {currentState}");

        if (currentState != AudioTrackState.Paused)
        {
            AudioDebug.LogWarning($"[Track] Cannot resume from state: {currentState}");
            return;
        }

        if (mainSource == null)
        {
            AudioDebug.LogWarning("[Track] No paused source to resume");
            currentState = AudioTrackState.Stopped;
            return;
        }

        // It may have been paused part way through a fade to stop
        OpenFilterFade(mainSource, fadeDuration);

        if (fadeDuration <= 0f)
        {
            // Instant resume
            ResumeSource(mainSource);
            SetVolume(mainSource, targetVolume);
            SetPitch(mainSource, targetPitch);
            currentState = AudioTrackState.Playing;
        }
        else
        {
            // Fade from pause - starts from CURRENT values
            ResumeSource(mainSource);
            currentState = AudioTrackState.FadeFromPause;
            mainCoroutine = StartCoroutine(FadeFromPause(fadeDuration, fadeTarget));
        }
    }
     
    /// <summary>
    /// Stop all audio immediately or with fade. Overrides everything and cleans up all sources.
    /// </summary>
    private bool stopRequested = false;

    public void Stop(float fadeDuration = 0f, FadeTarget fadeTarget = FadeTarget.FadeVolume)
    {
        AudioDebug.Log($"[Track] Stop called - Current State: {currentState}");
        
        ClearIntensity();
        ClearStems();

        // Set the stop flag FIRST - this prevents any fade coroutines from continuing
        stopRequested = true;
        
        // Stop all active coroutines
        if (mainCoroutine != null)
        {
            StopCoroutine(mainCoroutine);
            mainCoroutine = null;
        }
        
        if (cueCoroutine != null)
        {
            StopCoroutine(cueCoroutine);
            cueCoroutine = null;
        }
        
        if (outgoingCoroutine != null)
        {
            StopCoroutine(outgoingCoroutine);
            outgoingCoroutine = null;
        }
        
        if (fadeDuration <= 0f)
        {
            InstantStop();
        }
        else
        {
            currentState = AudioTrackState.FadingOut;
            mainCoroutine = StartCoroutine(FadeAllToStop(fadeDuration, fadeTarget));
        }
    }
    
    /// <summary>
    /// Instantly stop and destroy all sources
    /// </summary>
    private void InstantStop()
    {
        // Clean up main source
        if (mainSource != null)
        {
            RemoveSource(ref mainSource);
        }

        // Clean up cue source
        if (cueSource != null)
        {
            RemoveSource(ref cueSource);
        }

        // Clean up outgoing source
        if (outgoingSource != null)
        {
            RemoveSource(ref outgoingSource);
        }

        ClearIntensity();
        ClearStems();
        pendingPlayAction = null;
        currentState = AudioTrackState.Stopped;
        // Stop() already halted every coroutine, so there is nothing left to interrupt. Clear the flag
        // (as FadeAllToStop does) - otherwise the next faded Play's fade-in would abort at volume 0.
        stopRequested = false;
        AudioDebug.Log("[Track] Instant stop complete");
    }
    

    /// <summary>
    /// Update the parameters of the playing sound, with optional fading. During a transition this applies to
    /// the incoming sound, and the outgoing one is turned up or down with it. While paused it takes effect on resume.
    /// </summary>
    public void UpdateParameters(SoundPlace newAttachTo, float newVolume, float newPitch, 
        float newSpatialBlend, float fadeDuration, FadeTarget fadeTarget, bool newLoop, string eventName)
    {
        AudioDebug.Log($"[Track] UpdateParameters called - Current State: {currentState}");
        
        AudioSource source = cueSource != null ? cueSource : mainSource;
        if (source == null || currentState == AudioTrackState.Stopped || IsFadingToStop)
        {
            AudioDebug.LogWarning($"[Track] Nothing to update parameters for. State: {currentState}");
            return;
        }
        
        AudioDebug.Log($"[Track] Updating parameters - Volume: {newVolume}, Pitch: {newPitch}, SpatialBlend: {newSpatialBlend}, FadeTarget: {fadeTarget}");
        
        currentSpatialBlend = newSpatialBlend;
        isLooping = newLoop;
        
        // These change straight away
        if (!newAttachTo.IsNone && !newAttachTo.IsSameSpot(AudioFollow.PlaceOf(source))) AudioFollow.Attach(source, newAttachTo);
        SetLooping(source, newLoop);
        ApplyRolloff(source, newSpatialBlend);
        
        bool setVolume = fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth;
        bool setPitch = fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth;
        if (!setVolume && !setPitch) return; // FadeTarget.Ignore leaves volume and pitch alone
        
        if (setVolume) targetVolume = newVolume;
        if (setPitch) targetPitch = newPitch;
        
        switch (currentState)
        {
            case AudioTrackState.Crossfading:
            case AudioTrackState.FadingOut:
                AdjustTransition(setVolume, newVolume, setPitch, newPitch, fadeDuration);
                break;
                
            case AudioTrackState.FadeToPause:
                break; // resuming fades back up to the new targets
                
            case AudioTrackState.Paused:
                // Set now unless it was faded out, in which case resuming fades up to the new targets
                if (setVolume && GetVolume(source) > 0f) SetVolume(source, newVolume);
                if (setPitch && source.pitch > 0f) SetPitch(source, newPitch);
                break;
                
            default:
                // Interrupt a fade that is still running, and finish whatever this call doesn't change too
                if (currentState != AudioTrackState.Playing)
                {
                    if (mainCoroutine != null) StopCoroutine(mainCoroutine);
                    mainCoroutine = null;
                    fadeTarget = FadeTarget.FadeBoth;
                }
                
                if (fadeDuration > 0f)
                {
                    currentState = AudioTrackState.AdjustingParameters;
                    mainCoroutine = StartCoroutine(FadeParametersToTarget(fadeDuration, fadeTarget, targetVolume, targetPitch));
                    break;
                }
                
                if (setVolume || fadeTarget == FadeTarget.FadeBoth) SetVolume(source, targetVolume);
                if (setPitch || fadeTarget == FadeTarget.FadeBoth) SetPitch(source, targetPitch);
                currentState = AudioTrackState.Playing;
                break;
        }
    }
    
    /// <summary>
    /// Adjust a track while it is moving from one sound to another, without disturbing the transition. The
    /// outgoing sound changes by the same proportion, so ducking takes effect straight away.
    /// </summary>
    private void AdjustTransition(bool setVolume, float newVolume, bool setPitch, float newPitch, float duration)
    {
        // The incoming half of a FadeInOut hasn't started, so there is nothing to glide
        float cueDuration = currentState == AudioTrackState.FadingOut ? 0f : duration;
        
        if (setVolume)
        {
            if (cueVolume.Target > 0f)
            {
                float level = outgoingVolume.Target * newVolume / cueVolume.Target;
                outgoingVolume.MoveTo(Mathf.Min(level, Mathf.Max(outgoingVolume.Target, newVolume)), duration);
            }
            cueVolume.MoveTo(newVolume, cueDuration);
            pendingVolume = newVolume;
        }
        
        if (setPitch)
        {
            if (cuePitch.Target > 0f)
                outgoingPitch.MoveTo(outgoingPitch.Target * newPitch / cuePitch.Target, duration);
            cuePitch.MoveTo(newPitch, cueDuration);
            pendingPitch = newPitch;
        }
    }
    
    #endregion

    
    // ==================== 3-SOURCE SAFETY METHODS ====================
    
    /// <summary>Holds a play request until the running crossfade finishes. Only the latest one is kept.</summary>
    private void QueuePlay(AudioClip clip, float volume, float pitch, float spatialBlend,
        FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        // Fields, so adjusting the track in the meantime applies to the queued sound too
        pendingVolume = volume;
        pendingPitch = pitch;
        pendingPlayAction = () =>
        {
            if (attachTo.IsMissing)
            {
                AudioDebug.LogUsageWarning($"[AudioTrack] Queued {trackType} track not played: the object to attach it to was destroyed.");
                return;
            }

            if (fadeType == FadeType.Crossfade)
                StartCrossfade(clip, pendingVolume, pendingPitch, spatialBlend, fadeDuration, fadeTarget, loop, attachTo);
            else
                StartFadeOutIn(clip, pendingVolume, pendingPitch, spatialBlend, fadeDuration, fadeTarget, loop, attachTo);
        };
    }

    private void HandlePlayDuringCrossfade(AudioClip clip, float volume, float pitch, float spatialBlend,
        FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        AudioDebug.Log("[Track] Handling Play during crossfade - 3-source safety engaged");

        // Main is about to be demoted, so its fade in must not carry on with whatever replaces it
        if (mainCoroutine != null) { StopCoroutine(mainCoroutine); mainCoroutine = null; }

        // Discard the existing outgoing source — it was nearly silent anyway
        if (outgoingSource != null)
        {
            if (outgoingCoroutine != null) { StopCoroutine(outgoingCoroutine); outgoingCoroutine = null; }
            RemoveSource(ref outgoingSource);
        }

        // Stop the current cue fade
        if (cueCoroutine != null) { StopCoroutine(cueCoroutine); cueCoroutine = null; }

        // Demote cue to outgoing — fade from its own current volume at the original rate (no pop)
        if (cueSource != null)
        {
            outgoingSource = cueSource;
            cueSource = null;
            float remainingDuration = RemainingFadeDuration(outgoingSource, fadeDuration);
            outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(remainingDuration, fadeTarget, loop));
        }
        else if (mainSource != null)
        {
            outgoingSource = mainSource;
            mainSource = null;
            float remainingDuration = RemainingFadeDuration(outgoingSource, fadeDuration);
            outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(remainingDuration, fadeTarget, loop));
        }

        // Create new cue source for the new track
        cueSource = CreateAudioSource(attachTo, clip);
        if (cueSource == null) return;

        cueSource.clip = clip;
        ApplyLoop(cueSource, loop);
        ApplyRolloff(cueSource, spatialBlend);
        SetVolume(cueSource, (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth) ? 0f : volume);
        SetPitch(cueSource, (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth) ? 0f : pitch);
        StartFilterFade(cueSource, loop, fadeDuration);
        PlaySource(cueSource);

        // Start fade in on new cue
        currentState = AudioTrackState.Crossfading;
        cueCoroutine = StartCoroutine(FadeInCue(fadeDuration, fadeTarget, volume, pitch));
    }
    
    private void HandlePlayDuringFadeOut(AudioClip clip, float volume, float pitch, float spatialBlend,
        FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        // Stop all active coroutines - sources freeze at current volumes
        if (mainCoroutine != null) { StopCoroutine(mainCoroutine); mainCoroutine = null; }
        if (outgoingCoroutine != null) { StopCoroutine(outgoingCoroutine); outgoingCoroutine = null; }
        if (cueCoroutine != null) { StopCoroutine(cueCoroutine); cueCoroutine = null; }

        // If mainSource exists (Stop() hit a Playing/FadingIn track), move it to outgoing
        if (mainSource != null)
        {
            if (outgoingSource != null) RemoveSource(ref outgoingSource);
            outgoingSource = mainSource;
            mainSource = null;
        }

        if (fadeType == FadeType.Crossfade && cueSource != null)
        {
            // Stop() was called while a crossfade was in progress - cueSource is audibly fading in.
            // Resume both fades from their current frozen volumes and queue the new request.
            // This preserves the 3-source system rather than discarding the in-progress cue.
            AudioDebug.Log("[Track] Resuming interrupted crossfade - queuing new request as pending");

            if (outgoingSource != null)
            {
                float remainingOut = RemainingFadeDuration(outgoingSource, fadeDuration);
                outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(remainingOut, fadeTarget));
            }

            // Resume cue fade from its current volume toward its target at the original rate
            float remainingIn = fadeDuration * (1f - Mathf.Clamp01(GetVolume(cueSource) / Mathf.Max(targetVolume, 0.001f)));
            remainingIn = Mathf.Max(remainingIn, 0.05f);
            OpenFilterFade(cueSource, remainingIn);
            currentState = AudioTrackState.Crossfading;
            cueCoroutine = StartCoroutine(FadeInCue(remainingIn, fadeTarget, targetVolume, targetPitch));

            // Queue the new clip - fires as a clean transition once cue promotes to main
            QueuePlay(clip, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, attachTo);
        }
        else
        {
            // No active crossfade cue - destroy any silent waiting cue (FadeInOut pre-created cue)
            if (cueSource != null)
            {
                RemoveSource(ref cueSource);
            }

            if (fadeType == FadeType.Crossfade)
            {
                // Fresh crossfade: outgoing continues fading at original rate, new clip fades in as cue
                AudioDebug.Log("[Track] Handling Play during FadeOut - starting fresh crossfade");

                if (outgoingSource != null)
                {
                    float remainingFadeOut = RemainingFadeDuration(outgoingSource, fadeDuration);
                    outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(remainingFadeOut, fadeTarget, loop));
                }

                cueSource = CreateAudioSource(attachTo, clip);
                if (cueSource == null) return;

                cueSource.clip = clip;
                ApplyLoop(cueSource, loop);
                ApplyRolloff(cueSource, spatialBlend);
                SetVolume(cueSource, (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth) ? 0f : volume);
                SetPitch(cueSource, (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth) ? 0f : pitch);
                StartFilterFade(cueSource, loop, fadeDuration);
                PlaySource(cueSource);

                currentState = AudioTrackState.Crossfading;
                cueCoroutine = StartCoroutine(FadeInCue(fadeDuration, fadeTarget, volume, pitch));
            }
            else
            {
                // FadeInOut: wait for outgoing to finish, then fade in new track at original rate
                AudioDebug.Log("[Track] Handling Play during FadeOut - continuing FadeInOut sequence");

                if (outgoingSource != null)
                {
                    float remainingFadeOut = RemainingFadeDuration(outgoingSource, fadeDuration);
                    currentState = AudioTrackState.FadingOut;
                    outgoingCoroutine = StartCoroutine(FadeOutThenFadeIn(clip, volume, pitch,
                        spatialBlend, remainingFadeOut, fadeDuration, fadeTarget, loop, attachTo));
                }
                else
                {
                    StartFromStopped(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, attachTo);
                }
            }
        }
    }

    /// <summary>
    /// Returns the proportional remaining fade duration for a source, preserving the original
    /// fade rate rather than resetting to full duration on each interruption.
    /// e.g. if source is at 30% of targetVolume with a 3s fade, returns 0.9s.
    /// </summary>
    private float RemainingFadeDuration(AudioSource source, float fadeDuration)
    {
        if (source == null || targetVolume <= 0f) return fadeDuration;
        float fraction = Mathf.Clamp01(GetVolume(source) / targetVolume);
        return Mathf.Max(fadeDuration * fraction, 0.05f);
    }

    // ==================== STATE TRANSITION METHODS ====================

    private void StartFromStopped(AudioClip clip, float volume, float pitch, float spatialBlend,
        float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        AudioDebug.Log($"[DEBUG] StartFromStopped called - fadeTarget: {fadeTarget}, fadeDuration: {fadeDuration}");
    
        mainSource = CreateAudioSource(attachTo, clip);
        if (mainSource == null) return;
    
        mainSource.clip = clip;
        ApplyLoop(mainSource, loop);
        ApplyRolloff(mainSource, spatialBlend);
        StartFilterFade(mainSource, loop, fadeDuration);
    
        if ((fadeTarget == FadeTarget.Ignore && loop.filterFade == FilterFade.None) || fadeDuration <= 0)
        {
            AudioDebug.Log("[DEBUG] Taking INSTANT play path");
            // Instant play
            SetVolume(mainSource, volume);
            SetPitch(mainSource, pitch);
            PlaySource(mainSource);
            currentState = AudioTrackState.Playing;
        }
        else
        {
            AudioDebug.Log($"[DEBUG] Taking FADE play path - setting initial volume to: {(fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth ? 0f : volume)}");
        
            // Fade in
            SetVolume(mainSource, (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth) ? 0f : volume);
            SetPitch(mainSource, (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth) ? 0f : pitch);
            PlaySource(mainSource);
        
            AudioDebug.Log($"[DEBUG] Audio source playing: {mainSource.isPlaying}, volume: {GetVolume(mainSource)}");
        
            currentState = AudioTrackState.FadingIn;
            mainCoroutine = StartCoroutine(FadeInMain(fadeDuration, fadeTarget, volume, pitch));
        
            AudioDebug.Log("[DEBUG] Started FadeInMain coroutine");
        }
    }
    
    private void StartCrossfade(AudioClip clip, float volume, float pitch, float spatialBlend,
        float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        AudioDebug.Log("[Track] Starting crossfade - enforcing 3-source limit");

        // CRITICAL: Clean up any existing outgoing source first
        if (outgoingSource != null)
        {
            if (outgoingCoroutine != null)
            {
                StopCoroutine(outgoingCoroutine);
                outgoingCoroutine = null;
            }
            RemoveSource(ref outgoingSource);
        }

        // CRITICAL: Stop and clean up any existing cue source
        if (cueSource != null)
        {
            if (cueCoroutine != null)
            {
                StopCoroutine(cueCoroutine);
                cueCoroutine = null;
            }
            RemoveSource(ref cueSource);
        }

        // Move main to outgoing (if exists)
        if (mainSource != null)
        {
            outgoingSource = mainSource;
            mainSource = null;
            // Start fade out on the outgoing source
            outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(fadeDuration, fadeTarget, loop));
        }

        // Create new cue source
        cueSource = CreateAudioSource(attachTo, clip);
        if (cueSource == null) return;

        cueSource.clip = clip;
        ApplyLoop(cueSource, loop);
        ApplyRolloff(cueSource, spatialBlend);

        // Set initial fade values
        SetVolume(cueSource, (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth) ? 0f : volume);
        SetPitch(cueSource, (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth) ? 0f : pitch);
        StartFilterFade(cueSource, loop, fadeDuration);
        PlaySource(cueSource);

        currentState = AudioTrackState.Crossfading;

        // Start fade in on new cue
        cueCoroutine = StartCoroutine(FadeInCue(fadeDuration, fadeTarget, volume, pitch));
    }
    
    private void StartFadeOutIn(AudioClip clip, float volume, float pitch, float spatialBlend,
        float fadeDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        AudioDebug.Log("[Track] Starting Fade Out/In transition");

        // IMMEDIATE cleanup of any existing sources (safety)
        if (mainCoroutine != null)
        {
            StopCoroutine(mainCoroutine);
            mainCoroutine = null;
        }

        if (outgoingCoroutine != null)
        {
            StopCoroutine(outgoingCoroutine);
            outgoingCoroutine = null;
        }
    
        if (outgoingSource != null)
        {
            RemoveSource(ref outgoingSource);
        }

        if (cueCoroutine != null)
        {
            StopCoroutine(cueCoroutine);
            cueCoroutine = null;
        }
    
        if (cueSource != null)
        {
            RemoveSource(ref cueSource);
        }

        // Move current main to outgoing for fade out
        if (mainSource != null)
        {
            outgoingSource = mainSource;
            mainSource = null;

            // Start fade out, then fade in when complete
            currentState = AudioTrackState.FadingOut;
            outgoingCoroutine = StartCoroutine(FadeOutThenFadeIn(clip, volume, pitch,
                spatialBlend, fadeDuration, fadeDuration, fadeTarget, loop, attachTo));
        }
        else
        {
            // No main source, just start from stopped
            StartFromStopped(clip, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, attachTo);
        }
    }
    // ==================== FADE COROUTINES ====================
    
    private IEnumerator FadeInMain(float duration, FadeTarget fadeTarget, float targetVol, float targetPit)
    {
        float elapsed = 0f;
        float startVol = GetVolume(mainSource);
        float startPit = mainSource.pitch;

        while (elapsed < duration && mainSource != null)
        {
            // Check for stop interruption only - mainCoroutine assignment happens after StartCoroutine
            if (stopRequested) 
            {
                AudioDebug.Log("[Track] FadeInMain interrupted by stop - exiting cleanly");
                yield break;
            }

            if (!IsStarting(mainSource)) elapsed += FadeDeltaTime;
            float t = elapsed / duration;

            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, Mathf.Lerp(startVol, targetVol, t));

            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, Mathf.Lerp(startPit, targetPit, t));

            yield return null;
        }

        // Only finish if not interrupted - check AGAIN before setting final values
        if (!stopRequested && mainSource != null && mainCoroutine != null)
        {
            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, targetVol);
            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, targetPit);

            currentState = AudioTrackState.Playing;
            AudioDebug.Log("[Track] FadeInMain completed successfully");
        }
        else
        {
            AudioDebug.Log("[Track] FadeInMain was interrupted - skipping final state change");
        }
    }
    
    private IEnumerator FadeInCue(float duration, FadeTarget fadeTarget, float targetVol, float targetPit)
    {
        bool fadeVolume = fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth;
        bool fadePitch = fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth;
        float elapsed = 0f;
        float startVol = GetVolume(cueSource);
        float startPit = cueSource.pitch;
        cueVolume = new MovingValue(targetVol);
        cuePitch = new MovingValue(targetPit);
        
        while (elapsed < duration && cueSource != null)
        {
            if (!IsStarting(cueSource)) elapsed += FadeDeltaTime;
            cueVolume.Advance(FadeDeltaTime);
            cuePitch.Advance(FadeDeltaTime);
            float t = elapsed / duration;
            
            if (fadeVolume) SetVolume(cueSource, Mathf.Lerp(startVol, cueVolume.Value, t));
            else if (cueVolume.Changed) SetVolume(cueSource, cueVolume.Value);
                
            if (fadePitch) SetPitch(cueSource, Mathf.Lerp(startPit, cuePitch.Value, t));
            else if (cuePitch.Changed) SetPitch(cueSource, cuePitch.Value);
                
            yield return null;
        }
        
        // Ensure final values and promote cue to main
        if (cueSource != null)
        {
            if (fadeVolume || cueVolume.Changed) SetVolume(cueSource, cueVolume.Value);
            if (fadePitch || cuePitch.Changed) SetPitch(cueSource, cuePitch.Value);
                
            // Promote cue to main
            mainSource = cueSource;
            cueSource = null;
            currentState = AudioTrackState.Playing;

            // Cleared before firing: the queued play may start a new cue coroutine of its own
            cueCoroutine = null;

            // Fire any queued play request now that the transition is complete
            if (pendingPlayAction != null)
            {
                var pending = pendingPlayAction;
                pendingPlayAction = null;
                AudioDebug.Log("[Track] Crossfade complete - firing queued play request");
                pending.Invoke();
            }

            // An adjustment made during the crossfade can outlast it
            float remaining = Mathf.Max(cueVolume.Remaining, cuePitch.Remaining);
            if (currentState == AudioTrackState.Playing && remaining > 0f)
            {
                currentState = AudioTrackState.AdjustingParameters;
                mainCoroutine = StartCoroutine(FadeParametersToTarget(remaining, FadeTarget.FadeBoth, cueVolume.Target, cuePitch.Target));
            }
        }
        else
        {
            cueCoroutine = null;
        }
    }
    
    // Works on outgoingSource rather than a captured source: a loop cue can swap in the next copy mid-fade.
    private IEnumerator FadeOutAndDestroy(float duration, FadeTarget fadeTarget, LoopSettings incoming = default)
    {
        if (outgoingSource == null) yield break;
        
        float elapsed = 0f;
        StartOutgoingFade();
        CloseFilterFade(outgoingSource, incoming, duration);
        
        while (elapsed < duration && outgoingSource != null)
        {
            if (!IsStarting(cueSource)) elapsed += FadeDeltaTime; // hold until the incoming sound starts
            StepOutgoingFade(elapsed / duration, fadeTarget);
            yield return null;
        }
        
        // Destroy the source
        if (outgoingSource != null)
        {
            RemoveSource(ref outgoingSource);
        }
        outgoingCoroutine = null;
    }
    
    private void StartOutgoingFade()
    {
        outgoingVolume = new MovingValue(GetVolume(outgoingSource));
        outgoingPitch = new MovingValue(outgoingSource.pitch);
    }

    /// <summary>Applies one frame of the outgoing source's fade. t runs from 0 to 1.</summary>
    private void StepOutgoingFade(float t, FadeTarget fadeTarget)
    {
        outgoingVolume.Advance(FadeDeltaTime);
        outgoingPitch.Advance(FadeDeltaTime);

        if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
            SetVolume(outgoingSource, Mathf.Lerp(outgoingVolume.Value, 0f, t));
        else if (outgoingVolume.Changed)
            SetVolume(outgoingSource, outgoingVolume.Value);

        if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
            SetPitch(outgoingSource, Mathf.Lerp(outgoingPitch.Value, 0f, t));
        else if (outgoingPitch.Changed)
            SetPitch(outgoingSource, outgoingPitch.Value);
    }

    private IEnumerator FadeOutThenFadeIn(AudioClip newClip, float volume,
        float pitch, float spatialBlend, float fadeOutDuration, float fadeInDuration, FadeTarget fadeTarget, LoopSettings loop, SoundPlace attachTo)
    {
        // Pre-create the incoming source as cue (but don't play yet)
        cueSource = CreateAudioSource(attachTo, newClip);
        if (cueSource == null) yield break;

        cueSource.clip = newClip;
        ApplyLoop(cueSource, loop);
        ApplyRolloff(cueSource, spatialBlend);
        SetVolume(cueSource, (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth) ? 0f : volume);
        SetPitch(cueSource, (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth) ? 0f : pitch);
        // Don't play yet - it's waiting as cue
        cueVolume = new MovingValue(volume);
        cuePitch = new MovingValue(pitch);

        // Phase 1: Fade out the current source
        if (outgoingSource != null)
        {
            float elapsed = 0f;
            StartOutgoingFade();
            CloseFilterFade(outgoingSource, loop, fadeOutDuration);

            while (elapsed < fadeOutDuration && outgoingSource != null)
            {
                elapsed += FadeDeltaTime;
                StepOutgoingFade(elapsed / fadeOutDuration, fadeTarget);
                yield return null;
            }

            // Clean up the faded out source
            if (outgoingSource != null)
            {
                RemoveSource(ref outgoingSource);
            }
        }

        // Phase 2: Promote cue to main IMMEDIATELY when it starts playing
        if (cueSource != null)
        {
            // The track may have been adjusted while the old sound faded out
            volume = cueVolume.Target;
            pitch = cuePitch.Target;
            if (fadeTarget != FadeTarget.FadeVolume && fadeTarget != FadeTarget.FadeBoth) SetVolume(cueSource, volume);
            if (fadeTarget != FadeTarget.FadePitch && fadeTarget != FadeTarget.FadeBoth) SetPitch(cueSource, pitch);
            StartFilterFade(cueSource, loop, fadeInDuration);
            PlaySource(cueSource);

            // PROMOTE CUE TO MAIN RIGHT AWAY - prevents bypass issues
            mainSource = cueSource;
            cueSource = null;

            currentState = AudioTrackState.FadingIn;

            // The rest is an ordinary fade in, so run it as the main coroutine. Anything that interrupts
            // the main source (play, adjust, pause, stop) then stops it properly.
            outgoingCoroutine = null;
            if (fadeInDuration > 0f)
            {
                mainCoroutine = StartCoroutine(FadeInMain(fadeInDuration, fadeTarget, volume, pitch));
                yield break;
            }

            SetVolume(mainSource, volume);
            SetPitch(mainSource, pitch);
        }

        currentState = AudioTrackState.Playing;
        outgoingCoroutine = null;
    }
    
    //Pause
    private IEnumerator FadeToPause(float duration, FadeTarget fadeTarget)
    {
        if (mainSource == null) yield break;

        float elapsed = 0f;
        float startVol = GetVolume(mainSource);
        float startPit = mainSource.pitch;

        while (elapsed < duration && mainSource != null)
        {
            elapsed += FadeDeltaTime;
            float t = elapsed / duration;

            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, Mathf.Lerp(startVol, 0f, t));

            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, Mathf.Lerp(startPit, 0f, t));

            yield return null;
        }

        // Pause at the end of fade
        if (mainSource != null)
        {
            PauseSource(mainSource);
            currentState = AudioTrackState.Paused;
        }

        mainCoroutine = null;
    }

    private IEnumerator FadeFromPause(float duration, FadeTarget fadeTarget)
    {
        if (mainSource == null) yield break;

        float elapsed = 0f;
        float startVol = GetVolume(mainSource);
        float startPit = mainSource.pitch;

        while (elapsed < duration && mainSource != null)
        {
            elapsed += FadeDeltaTime;
            float t = elapsed / duration;

            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, Mathf.Lerp(startVol, targetVolume, t));

            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, Mathf.Lerp(startPit, targetPitch, t));

            yield return null;
        }

        // Ensure final values
        if (mainSource != null)
        {
            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, targetVolume);
            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, targetPitch);

            currentState = AudioTrackState.Playing;
        }

        mainCoroutine = null;
    }
    
        
     private IEnumerator FadeAllToStop(float duration, FadeTarget fadeTarget)
    {
        stopRequested = false; // Reset flag for this fade operation
        
        if (mainSource == null && cueSource == null && outgoingSource == null)
        {
            currentState = AudioTrackState.Stopped;
            mainCoroutine = null;
            yield break;
        }

        // Capture the CURRENT values, then fade whatever is in each slot - a loop cue can swap in the
        // next copy of a clip mid-fade.
        float mainVol = 0f, mainPit = 0f, cueVol = 0f, cuePit = 0f, outVol = 0f, outPit = 0f;
        if (mainSource != null) { mainVol = GetVolume(mainSource); mainPit = mainSource.pitch; }
        if (cueSource != null) { cueVol = GetVolume(cueSource); cuePit = cueSource.pitch; }
        if (outgoingSource != null) { outVol = GetVolume(outgoingSource); outPit = outgoingSource.pitch; }

        CloseFilterFade(mainSource, playingSettings, duration);
        CloseFilterFade(cueSource, playingSettings, duration);
        CloseFilterFade(outgoingSource, playingSettings, duration);

        AudioDebug.Log($"[Track] Fading all sources to stop over {duration}s");

        float elapsed = 0f;
        while (elapsed < duration && (mainSource != null || cueSource != null || outgoingSource != null))
        {
            elapsed += FadeDeltaTime;
            float t = elapsed / duration;

            FadeTowardsZero(mainSource, mainVol, mainPit, t, fadeTarget);
            FadeTowardsZero(cueSource, cueVol, cuePit, t, fadeTarget);
            FadeTowardsZero(outgoingSource, outVol, outPit, t, fadeTarget);

            yield return null;
        }

        InstantStop();
        AudioDebug.Log("[Track] Fade stop complete");
        mainCoroutine = null;
    }
    
    private static void FadeTowardsZero(AudioSource source, float startVol, float startPit, float t, FadeTarget fadeTarget)
    {
        if (source == null) return;

        if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
            SetVolume(source, Mathf.Lerp(startVol, 0f, t));

        if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
            SetPitch(source, Mathf.Lerp(startPit, 0f, t));
    }

    /// <summary>
    /// Fade current main source parameters to new target values
    /// Similar to FadeInMain but starts from current values instead of 0
    /// </summary>
    private IEnumerator FadeParametersToTarget(float duration, FadeTarget fadeTarget, float targetVol, float targetPit)
    {
        if (mainSource == null) yield break;
    
        float elapsed = 0f;
        float startVol = GetVolume(mainSource);
        float startPit = mainSource.pitch;
    
        AudioDebug.Log($"[Track] Parameter fade starting - From Vol:{startVol:F2}/Pitch:{startPit:F2} To Vol:{targetVol:F2}/Pitch:{targetPit:F2}");

        while (elapsed < duration && mainSource != null)
        {
            // Check for stop interruption only (removed mainCoroutine check)
            if (stopRequested) 
            {
                AudioDebug.Log("[Track] Parameter fade interrupted by stop - exiting cleanly");
                yield break;
            }

            elapsed += FadeDeltaTime;
            float t = elapsed / duration;

            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, Mathf.Lerp(startVol, targetVol, t));

            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, Mathf.Lerp(startPit, targetPit, t));

            yield return null;
        }

        // Only finish if not interrupted
        if (!stopRequested && mainSource != null)
        {
            if (fadeTarget == FadeTarget.FadeVolume || fadeTarget == FadeTarget.FadeBoth)
                SetVolume(mainSource, targetVol);
            if (fadeTarget == FadeTarget.FadePitch || fadeTarget == FadeTarget.FadeBoth)
                SetPitch(mainSource, targetPit);

            currentState = AudioTrackState.Playing; // Return to stable playing state
            AudioDebug.Log("[Track] Parameter fade completed successfully");
        }
        else
        {
            AudioDebug.Log("[Track] Parameter fade was interrupted - skipping final state change");
        }
    
        mainCoroutine = null;
    }
     
    // ==================== LOOP CUE ====================
    #region LOOP CUE

    // Every music track. Dialogue is one-shot speech, so it always loops the normal way (if at all).
    private bool SupportsLoopCue => trackType != AudioTrackType.Dialogue;

    private void ApplyLoop(AudioSource source, LoopSettings settings)
    {
        if (settings.stems != null)
            new StemPlayer(this, source, settings.stems, settings.loop, settings.stemMix); // attaches itself to the source
        else if (settings.UsesCue)
            source.gameObject.AddComponent<AudioLoopCue>().Initialise(this, settings);
        else
            source.loop = settings.loop;
    }

    private static void SetLooping(AudioSource source, bool loop)
    {
        if (StemsOf(source) is StemPlayer stems) stems.Looping = loop;
        else if (source.TryGetComponent(out AudioLoopCue cue)) cue.Looping = loop;
        else source.loop = loop;
    }

    /// <summary>
    /// Whether a source is meant to loop. Use instead of AudioSource.loop, which is off for sources
    /// that loop from a cue.
    /// </summary>
    public static bool IsSourceLooping(AudioSource source)
        => StemsOf(source) is StemPlayer stems ? stems.Looping
            : source.TryGetComponent(out AudioLoopCue cue) ? cue.Looping : source.loop;

    /// <summary>The volume the track has set on a source, without any loop overlap fade or stem mix.</summary>
    public static float GetVolume(AudioSource source)
        => StemsOf(source) is StemPlayer stems ? stems.Volume
            : source.TryGetComponent(out AudioLoopCue cue) ? cue.Volume : source.volume;

    private static void SetVolume(AudioSource source, float volume)
    {
        if (StemsOf(source) is StemPlayer stems) stems.Volume = volume;
        else if (source.TryGetComponent(out AudioLoopCue cue)) cue.Volume = volume;
        else source.volume = volume;
    }

    // ---- A source on a slot can stand in for a whole Stem Set, so the track controls them through these ----

    private static StemPlayer StemsOf(AudioSource source)
        => source != null && source.TryGetComponent(out AudioStems stems) ? stems.Player : null;

    /// <summary>True for stems that have been told to play but are still loading or about to start.</summary>
    private static bool IsStarting(AudioSource source) => StemsOf(source) is StemPlayer stems && stems.IsStarting;

    private static void SetPitch(AudioSource source, float pitch)
    {
        if (StemsOf(source) is StemPlayer stems) stems.SetPitch(pitch);
        else source.pitch = pitch;
    }

    private static void PlaySource(AudioSource source)
    {
        if (StemsOf(source) is StemPlayer stems) stems.Begin();
        else source.Play();
    }

    private static void PauseSource(AudioSource source)
    {
        if (StemsOf(source) is StemPlayer stems) stems.Pause();
        else source.Pause();
    }

    private static void ResumeSource(AudioSource source)
    {
        if (StemsOf(source) is StemPlayer stems) stems.Resume();
        else source.UnPause();
    }

    private static void RemoveSource(ref AudioSource source)
    {
        StemsOf(source)?.Dispose();
        source.Stop();
        Destroy(source.gameObject);
        source = null;
    }

    /// <summary>Creates another source for the clip a source is playing. Called by AudioLoopCue.</summary>
    internal AudioSource CreateLoopCopy(AudioSource source)
    {
        if (AudioFollow.HasLostTarget(source)) return null; // about to be stopped
        AudioSource copy = CreateAudioSource(AudioFollow.PlaceOf(source), source.clip);
        if (copy == null) return null;

        copy.clip = source.clip;
        copy.loop = false;
        copy.pitch = source.pitch;
        AudioTrackFilter.CopyFade(source, copy);
        UpdateFilter(copy, 0f, true);
        return copy;
    }

    /// <summary>Puts the next loop copy in whichever slot the old one held. Called by AudioLoopCue and StemPlayer.</summary>
    internal void ReplaceSource(AudioSource oldSource, AudioSource newSource)
    {
        if (mainSource == oldSource) mainSource = newSource;
        else if (cueSource == oldSource) cueSource = newSource;
        else if (outgoingSource == oldSource) outgoingSource = newSource;
        AudioTrackFilter.CopyFade(oldSource, newSource);
        AudioDebug.Log($"[Track] Loop cue - next copy of {newSource.clip.name} started");
    }

    #endregion

    // ==================== INTENSITY ====================
    #region INTENSITY

    // The next level is scheduled this far ahead so it can load and start exactly in time.
    private const double SWITCH_LEAD = 0.2;
    // Too close to the loop point to start a switch - let it loop first (seconds, on top of the lead).
    private const double SWITCH_LOOP_MARGIN = 0.3;
    // A level that started later than this (plus one audio buffer) is out of time, so it is scheduled again.
    private const double SWITCH_TOLERANCE = 0.01;
    private const int MAX_SWITCH_ATTEMPTS = 3;
    // A switch waiting for a beat or bar line is scheduled once it is this close (seconds).
    private const double SWITCH_WINDOW = 1.0;
    // Fades are volume steps per frame, so anything shorter can't reliably finish on a line.
    private const float MIN_ALIGNED_FADE = 0.1f;
    // Finish just ahead of the line, so its downbeat is at full volume even when a frame runs late.
    private const float ALIGN_EARLY = 0.02f;

    private IntensitySet intensitySet;
    private SoundPlace intensityAttachTo;
    private int playingLevel = -1;      // level in the main/cue source
    private int targetLevel = -1;       // level last asked for
    private float switchFade;

    private AudioSource readySource;    // target level, scheduled silently until it is in time
    private AudioSource readyFrom;      // the main source it was lined up with
    private int readyLevel;
    private double readyStart;          // dsp time it starts
    private double readyPosition;       // clip time (seconds) it starts from
    private float readyFade;            // its crossfade
    private float readyRequest;         // the fade asked for when it was scheduled
    private int switchAttempts;
    private readonly PlaybackClock mainClock = new PlaybackClock();

    /// <summary>The intensity set playing on this track, or null.</summary>
    public IntensitySet IntensitySet => intensitySet;

    /// <summary>The intensity or stem level playing or being switched to, or -1 when no set is playing.</summary>
    public int IntensityLevel => stemSet != null ? stemLevel : targetLevel;

    /// <summary>True while a level change is waiting to start, e.g. for the next bar.</summary>
    public bool IntensityWaiting => stemSet != null ? ActiveStems != null && ActiveStems.Waiting : targetLevel != playingLevel;

    /// <summary>
    /// Start an intensity set at a level, using that level's own fade settings. If the set is already
    /// playing this only changes the level.
    /// </summary>
    public void PlayIntensity(IntensitySet set, int level, SoundPlace attachTo)
    {
        if (set == null || set.LevelCount == 0)
        {
            AudioDebug.LogUsageWarning("[AudioTrack] PlayIntensity needs an Intensity Set with at least one level.");
            return;
        }
        if (attachTo.IsMissing)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] Intensity Set '{set.name}' not played: the object to attach it to is missing or was destroyed.");
            return;
        }

        bool paused = currentState == AudioTrackState.Paused || currentState == AudioTrackState.FadeToPause;
        if (set == intensitySet && attachTo.IsSameSpot(intensityAttachTo) && !paused)
        {
            SetIntensity(level);
            return;
        }

        level = Mathf.Clamp(level, 0, set.LevelCount - 1);
        SoundDefinition def = set.GetLevel(level);
        if (def == null)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] Intensity Set '{set.name}' has no sound for level {level}.");
            return;
        }

        float spatialBlend = !attachTo.IsNone ? 1f : def.spatialBlend;
        Play(-1, "", def.volume, def.pitch, spatialBlend, def.fadeType, def.fadeDuration, def.fadeTarget, def.loop,
            attachTo.Moved(def), def.GetClip(), def.minDistance, def.maxDistance, def.loopCue, def.loopCueFade, def.filterFade, def.filterFadeCutoff);

        intensitySet = set;
        intensityAttachTo = attachTo;
        playingLevel = targetLevel = level;
    }

    /// <summary>
    /// Crossfade to another level of the playing set, at the same position in the music. If the track is
    /// busy (fading, crossfading, paused) it switches as soon as it is free; the latest request wins.
    /// The set's switchOn can make it wait for a beat or bar line.
    /// </summary>
    /// <param name="level">Clamped to the levels in the set.</param>
    /// <param name="fadeDuration">Seconds, or negative to use the set's own.</param>
    public void SetIntensity(int level, float fadeDuration = -1f)
    {
        if (stemSet != null)
        {
            SetStemLevel(level, fadeDuration);
            return;
        }

        if (intensitySet == null)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] SetIntensity: no Intensity Set or Stem Set is playing on {trackType}. Start one with PlayIntensity or PlayStems.");
            return;
        }

        level = Mathf.Clamp(level, 0, intensitySet.LevelCount - 1);
        if (intensitySet.GetLevel(level) == null)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] Intensity Set '{intensitySet.name}' has no sound for level {level}.");
            return;
        }

        if (level != targetLevel) switchAttempts = 0;
        targetLevel = level;
        switchFade = fadeDuration >= 0f ? fadeDuration : intensitySet.fadeDuration;
    }

    private void ClearIntensity()
    {
        CancelReady();
        intensitySet = null;
        intensityAttachTo = default;
        playingLevel = targetLevel = -1;
    }

    private void UpdateIntensitySwitch()
    {
        if (intensitySet == null || AudioListener.pause) return; // the audio clock is frozen too
        mainClock.Sample(mainSource);

        // Only switch from a settled track. Anything else (a fade, a crossfade, a pause) finishes first.
        bool canSwitch = targetLevel != playingLevel && currentState == AudioTrackState.Playing &&
                         mainSource != null && mainSource.isPlaying && outgoingSource == null;
        if (!canSwitch)
        {
            CancelReady();
            return;
        }

        if (readySource == null)
        {
            PrepareSwitch();
            return;
        }

        // The track looped, changed speed, or something different was asked for: line up again
        if (readyFrom != mainSource || readyLevel != targetLevel || readyRequest != switchFade ||
            !Mathf.Approximately(readySource.pitch, mainSource.pitch))
        {
            CancelReady();
            return;
        }

        double sinceStart = AudioSettings.dspTime - readyStart;
        if (sinceStart < 0) return;

        double position = (double)readySource.timeSamples / readySource.clip.frequency;
        double error = position - (readyPosition + sinceStart * readySource.pitch);
        AudioSettings.GetDSPBufferSize(out int bufferSize, out _);
        double tolerance = SWITCH_TOLERANCE + (double)bufferSize / AudioSettings.outputSampleRate * readySource.pitch;
        if (System.Math.Abs(error) > tolerance && ++switchAttempts < MAX_SWITCH_ATTEMPTS)
        {
            CancelReady();
            return;
        }

        CommitSwitch((float)sinceStart);
    }

    /// <summary>Schedules the target level, silent, to start in time with the main source.</summary>
    private void PrepareSwitch()
    {
        SoundDefinition def = intensitySet.GetLevel(targetLevel);
        float pitch = mainSource.pitch;
        if (def == null || pitch < 0.01f || !mainClock.Ready) return;

        AudioClip clip = def.GetClip();
        if (clip.loadState == AudioDataLoadState.Unloaded) clip.LoadAudioData();
        if (clip.loadState == AudioDataLoadState.Loading) return;

        bool looping = IsSourceLooping(mainSource);
        double now = AudioSettings.dspTime;
        double position = mainClock.Position;
        double loopPoint = looping && mainSource.TryGetComponent(out AudioLoopCue cue) ? cue.CueTime : mainSource.clip.length;
        double start = position + SWITCH_LEAD * pitch;
        float fade = switchFade;

        double grid = intensitySet.SwitchGrid;
        if (grid > 0)
        {
            // Count back from the line the crossfade should finish on
            fade = Mathf.Max(fade, MIN_ALIGNED_FADE);
            if (loopPoint < grid * 2) fade = Mathf.Min(fade, (float)(grid * 0.5 / pitch)); // one-bar loops: stay clear of the loop point
            start = intensitySet.NextSwitchPoint(start + fade * pitch, loopPoint) - fade * pitch;
        }

        if (start > loopPoint - SWITCH_LOOP_MARGIN * pitch) return;
        double wait = (start - position) / pitch;
        if (wait > SWITCH_WINDOW) return;

        // Levels should match in length; when one is shorter, use the same point in its own loop
        LoopSettings loop = IntensityLoop(def, looping);
        double period = clip.length - (looping ? Mathf.Min(loop.cueSeconds, clip.length * 0.5f) : 0f);
        readyPosition = start % period;
        readyStart = now + wait;

        AudioSource source = CreateAudioSource(AudioFollow.PlaceOf(mainSource), clip);
        if (source == null) return;

        source.clip = clip;
        source.loop = false;
        source.volume = 0f;
        source.pitch = pitch;
        source.spatialBlend = mainSource.spatialBlend;
        AudioRolloff.Copy(mainSource, source);
        source.timeSamples = Mathf.Clamp((int)(readyPosition * clip.frequency), 0, clip.samples - 1);
        source.PlayScheduled(readyStart);

        readySource = source;
        readyFrom = mainSource;
        readyLevel = targetLevel;
        readyFade = fade;
        readyRequest = switchFade;
    }

    /// <summary>The target level is playing in time: crossfade to it like any other track.</summary>
    private void CommitSwitch(float sinceStart)
    {
        SoundDefinition from = intensitySet.GetLevel(playingLevel);
        SoundDefinition to = intensitySet.GetLevel(readyLevel);

        // Keep any volume change made with AdjustTrack (e.g. ducked under dialogue)
        float adjusted = from != null && from.volume > 0f ? targetVolume / from.volume : 1f;
        targetVolume = Mathf.Clamp01(to.volume * adjusted);

        LoopSettings loop = IntensityLoop(to, IsSourceLooping(mainSource));
        float pitch = mainSource.pitch;

        outgoingSource = mainSource;
        mainSource = null;
        cueSource = readySource;
        readySource = null;
        readyFrom = null;
        playingLevel = readyLevel;

        ApplyLoop(cueSource, loop);
        currentState = AudioTrackState.Crossfading;

        // This frame is a little after the scheduled start. Take that off the fade so it still ends in time.
        float fade = intensitySet.SwitchGrid > 0 ? Mathf.Max(readyFade - ALIGN_EARLY - sinceStart, 0f) : readyFade;
        outgoingCoroutine = StartCoroutine(FadeOutAndDestroy(fade, FadeTarget.FadeVolume));
        cueCoroutine = StartCoroutine(FadeInCue(fade, FadeTarget.FadeVolume, targetVolume, pitch));
        AudioDebug.Log($"[Track] Intensity level {playingLevel} started in time");
    }

    private LoopSettings IntensityLoop(SoundDefinition def, bool looping)
        => SupportsLoopCue ? new LoopSettings(looping, def.loopCue, def.loopCueFade) : new LoopSettings(looping);

    private void CancelReady()
    {
        if (readySource != null)
        {
            readySource.Stop();
            Destroy(readySource.gameObject);
        }
        readySource = null;
        readyFrom = null;
    }

    #endregion

    // ==================== STEMS ====================
    #region STEMS

    private StemSet stemSet;
    private SoundPlace stemsAttachTo;
    private int stemLevel = -1;     // level last asked for
    private float[] stemMix;        // volume last asked for, per stem. A queued set starts from this.

    /// <summary>The stem set playing on this track, or null.</summary>
    public StemSet StemSet => stemSet;

    // The incoming one while crossfading. The set can still be queued, in which case this is the one before it.
    private StemPlayer ActiveStems => StemsOf(cueSource != null ? cueSource : mainSource);

    /// <summary>
    /// Start a stem set at a level. If the set is already playing this only changes the level. All its stems
    /// play as one sound on this track, so stop, pause, adjust and other plays treat it like any other.
    /// </summary>
    public void PlayStems(StemSet set, int level, SoundPlace attachTo)
    {
        int longest = set != null ? set.LongestStem : -1;
        if (longest < 0)
        {
            AudioDebug.LogUsageWarning("[AudioTrack] PlayStems needs a Stem Set with at least one clip.");
            return;
        }
        if (attachTo.IsMissing)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] Stem Set '{set.name}' not played: the object to attach it to is missing or was destroyed.");
            return;
        }

        bool paused = currentState == AudioTrackState.Paused || currentState == AudioTrackState.FadeToPause;
        if (set == stemSet && attachTo.IsSameSpot(stemsAttachTo) && !paused)
        {
            if (set.LevelCount > 0) SetStemLevel(level, -1f);
            return;
        }

        level = Mathf.Clamp(level, 0, Mathf.Max(set.LevelCount - 1, 0));
        float[] mix = new float[set.StemCount];
        for (int i = 0; i < mix.Length; i++) mix[i] = set.GetLevelVolume(level, i);

        PlayClip(set.stems[longest].clip, set.volume, 1f, !attachTo.IsNone ? 1f : set.spatialBlend, set.startFadeType, set.startFade,
            FadeTarget.FadeVolume, new LoopSettings(set, mix), attachTo.Moved(set.positionOffset), set.minDistance, set.maxDistance);

        stemSet = set;
        stemsAttachTo = attachTo;
        stemLevel = level;
        stemMix = mix;
    }

    private void SetStemLevel(int level, float fadeDuration)
    {
        if (stemSet.LevelCount == 0)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] Stem Set '{stemSet.name}' has no levels. Add some, or use SetStem.");
            return;
        }

        level = Mathf.Clamp(level, 0, stemSet.LevelCount - 1);
        if (level == stemLevel) return;
        stemLevel = level;
        for (int i = 0; i < stemMix.Length; i++) ChangeStem(i, stemSet.GetLevelVolume(level, i), fadeDuration);
    }

    /// <summary>
    /// Fade one stem of the playing set. It stays there until the level changes. The set's switchOn can make
    /// it wait for a beat or bar line.
    /// </summary>
    /// <param name="stemName">As named in the Stem Set, ignoring case.</param>
    /// <param name="volume">0 to 1. The stem's own volume still applies on top.</param>
    /// <param name="fadeDuration">Seconds, or negative to use the set's own.</param>
    public void SetStem(string stemName, float volume, float fadeDuration = -1f)
    {
        if (stemSet == null)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] SetStem: no Stem Set is playing on {trackType}. Start one with PlayStems.");
            return;
        }
        int index = stemSet.IndexOf(stemName);
        if (index < 0)
        {
            AudioDebug.LogUsageWarning($"[AudioTrack] SetStem: Stem Set '{stemSet.name}' has no stem called '{stemName}'.");
            return;
        }

        volume = Mathf.Clamp01(volume);
        if (!Mathf.Approximately(volume, stemMix[index])) ChangeStem(index, volume, fadeDuration);
    }

    /// <summary>The volume a stem is at or fading to (0 to 1), or -1 when it isn't in the playing set.</summary>
    public float GetStem(string stemName)
    {
        int index = stemSet != null ? stemSet.IndexOf(stemName) : -1;
        return index >= 0 ? stemMix[index] : -1f;
    }

    /// <summary>The volume a stem is playing at right now, part way through any fade.</summary>
    public float GetStemNow(string stemName)
        => ActiveStems is StemPlayer stems && stems.Set == stemSet ? stems.GetStem(stemSet.IndexOf(stemName)) : 0f;

    private void ChangeStem(int index, float volume, float fadeDuration)
    {
        stemMix[index] = volume;
        if (ActiveStems is StemPlayer stems && stems.Set == stemSet)
            stems.SetStem(index, volume, fadeDuration >= 0f ? fadeDuration : stemSet.fadeDuration);
    }

    private void ClearStems()
    {
        stemSet = null;
        stemsAttachTo = default;
        stemLevel = -1;
        stemMix = null;
    }

    #endregion

    // ==================== FILTER ====================
    #region FILTER

    // The track's own filter, in octaves. It stays on whatever plays here until it is cleared.
    private MovingValue filterLow = new MovingValue(AudioTrackFilter.ToOctaves(AudioTrackFilter.OPEN_LOW_PASS));
    private MovingValue filterHigh = new MovingValue(AudioTrackFilter.ToOctaves(AudioTrackFilter.OPEN_HIGH_PASS));

    private LoopSettings playingSettings;   // of the sound last started, for its filter fade when it stops

    /// <summary>The track's low pass cutoff right now, in Hz. 22000 is fully open.</summary>
    public float LowPass => AudioTrackFilter.ToHz(filterLow.Value);

    /// <summary>The track's high pass cutoff right now, in Hz. 10 is fully open.</summary>
    public float HighPass => AudioTrackFilter.ToHz(filterHigh.Value);

    /// <summary>
    /// Filter everything on this track, now and later, until it is changed or cleared. Separate from volume and
    /// pitch, so it carries on through fades, ducking, loops and new sounds.
    /// </summary>
    /// <param name="lowPass">Cutoff in Hz: lower is more muffled. 22000 is off, negative leaves it as it is.</param>
    /// <param name="highPass">Cutoff in Hz: higher is thinner. 10 is off, negative leaves it as it is.</param>
    /// <param name="fadeDuration">Seconds to sweep there.</param>
    public void SetFilter(float lowPass, float highPass, float fadeDuration = 0f)
    {
        if (lowPass >= 0f) filterLow.MoveTo(AudioTrackFilter.ToOctaves(lowPass), fadeDuration);
        if (highPass >= 0f) filterHigh.MoveTo(AudioTrackFilter.ToOctaves(highPass), fadeDuration);
    }

    // LateUpdate so this frame's fades have already started
    private void LateUpdate()
    {
        float time = FadeDeltaTime;
        filterLow.Advance(time);
        filterHigh.Advance(time);
        AdvanceDistortion(time);
        if (delay != null) delay.Advance(time, audioManager.GetMixerGroup(trackType));
        if (reverb != null) reverb.Advance(time, audioManager.GetMixerGroup(trackType));

        // Filter fades hold while stems are about to start, as volume fades do
        UpdateFilter(mainSource, IsStarting(mainSource) ? 0f : time);
        float transition = IsStarting(cueSource) ? 0f : time;
        UpdateFilter(cueSource, transition);
        UpdateFilter(outgoingSource, transition);
        UpdateFilter(readySource, 0f, true);
    }

    /// <summary>
    /// Applies the track's filter and the source's own filter fade to a source and its loop copies or stems, and
    /// connects them to the track's distortion, delay and reverb.
    /// </summary>
    /// <param name="silent">The source hasn't been heard yet, so it can start filtered rather than glide there.</param>
    private void UpdateFilter(AudioSource source, float time, bool silent = false)
    {
        if (source == null) return;

        float low = LowPass, high = HighPass;
        if (source.TryGetComponent(out AudioTrackFilter filter))
        {
            filter.AdvanceFade(time);
            low = Mathf.Min(low, filter.FadeLowPass);
            high = Mathf.Max(high, filter.FadeHighPass);
        }
        else if (AudioTrackFilter.IsOpen(low, high) && (effects == null || !effects.InUse)) return; // never used

        if (StemsOf(source) is StemPlayer stems)
        {
            stems.SetFilter(low, high, silent, effects);
            return;
        }

        AudioTrackFilter.Set(source, low, high, silent, effects);
        if (!source.TryGetComponent(out AudioLoopCue cue)) return;
        AudioTrackFilter.Set(cue.Tail, low, high, false, effects);
        AudioTrackFilter.Set(cue.Next, low, high, true, effects);
    }

    /// <summary>Starts a new sound filtered and opens it up, if it has a filter fade. Call before playing it.</summary>
    private void StartFilterFade(AudioSource source, LoopSettings settings, float duration)
    {
        playingSettings = settings;
        if (settings.filterFade == FilterFade.None || duration <= 0f) return;

        AudioTrackFilter filter = AudioTrackFilter.Of(source);
        filter.FadeClosed(settings.filterFade, settings.filterCutoff, 0f);
        filter.FadeOpen(duration);
        UpdateFilter(source, 0f, true);
    }

    /// <summary>Closes the filter on a sound that is fading out, if the settings have a filter fade.</summary>
    private static void CloseFilterFade(AudioSource source, LoopSettings settings, float duration)
    {
        if (source != null && settings.filterFade != FilterFade.None)
            AudioTrackFilter.Of(source).FadeClosed(settings.filterFade, settings.filterCutoff, duration);
    }

    /// <summary>Opens a sound's filter again after its fade out was interrupted.</summary>
    private static void OpenFilterFade(AudioSource source, float duration)
    {
        if (source != null && source.TryGetComponent(out AudioTrackFilter filter)) filter.FadeOpen(duration);
    }

    #endregion

    // ==================== DISTORTION, DELAY AND REVERB ====================
    #region DISTORTION, DELAY AND REVERB

    private MovingValue distortionMix = new MovingValue(0f);
    private MovingValue distortionDrive = new MovingValue(AudioTrackDistortion.DEFAULT_DRIVE);

    // Made the first time they are used
    private TrackEffects effects;
    private AudioTrackDelay delay;
    private AudioTrackReverb reverb;

    private T CreateEffect<T>(string effectName) where T : AudioTrackEffect
        => AudioTrackEffect.Create<T>($"{effectName} ({trackType})", audioManager.transform, effects ??= new TrackEffects());

    /// <summary>How much of the track is distorted right now, 0 to 1.</summary>
    public float DistortionMix => distortionMix.Value;

    /// <summary>How hard the track is distorted right now, 0 to 1.</summary>
    public float DistortionDrive => distortionDrive.Value;

    /// <summary>
    /// Distort everything on this track, now and later, until it is changed or the mix is 0. It comes before the filter,
    /// delay and reverb. Negative values are left as they are.
    /// </summary>
    /// <param name="mix">How much of the sound is replaced by the distorted one: 1 is all of it, 0 is off.</param>
    /// <param name="drive">How hard it is distorted, 0 (barely) to 1 (fuzz). Loudness stays about the same.</param>
    /// <param name="fadeDuration">Seconds to move there.</param>
    public void SetDistortion(float mix, float drive = -1f, float fadeDuration = 0f)
    {
        // Not heard yet, so there is nothing to glide from
        bool off = distortionMix.Value <= 0f && distortionMix.Target <= 0f;
        if (drive >= 0f) distortionDrive.MoveTo(Mathf.Clamp01(drive), off ? 0f : fadeDuration);
        if (mix >= 0f) distortionMix.MoveTo(Mathf.Clamp01(mix), fadeDuration);
        if (distortionMix.Target > 0f) effects ??= new TrackEffects();
    }

    private void AdvanceDistortion(float time)
    {
        distortionMix.Advance(time);
        distortionDrive.Advance(time);
        if (effects == null) return;
        effects.DistortionGain = AudioTrackDistortion.ToGain(distortionDrive.Value);
        effects.DistortionMix = distortionMix.Value;
    }

    /// <summary>How loud the track's echoes start right now, 0 to 1.</summary>
    public float DelayMix => delay != null ? delay.Mix : 0f;

    /// <summary>Seconds between echoes.</summary>
    public float DelayTime => delay != null ? delay.EchoTime : AudioTrackDelay.DEFAULT_TIME;

    /// <summary>How much of each echo comes back in the next right now, 0 to 0.9.</summary>
    public float DelayFeedback => delay != null ? delay.Feedback : AudioTrackDelay.DEFAULT_FEEDBACK;

    /// <summary>
    /// Add echoes to everything on this track, now and later, until it is changed or the mix is 0. Echoes already
    /// playing ring out. Negative values are left as they are.
    /// </summary>
    /// <param name="mix">How loud the first echo is: 1 is as loud as the sound itself, 0 is off.</param>
    /// <param name="time">Seconds between echoes, 0.05 to 2. Changes at once.</param>
    /// <param name="feedback">How much of each echo comes back in the next, 0 (one echo) to 0.9 (a long trail).</param>
    /// <param name="fadeDuration">Seconds to move the mix and feedback there.</param>
    /// <param name="cutEchoes">Also fade out the echoes already playing.</param>
    public void SetDelay(float mix, float time = -1f, float feedback = -1f, float fadeDuration = 0f, bool cutEchoes = false)
    {
        if (delay == null)
        {
            if (mix <= 0f && time < 0f && feedback < 0f) return;
            delay = CreateEffect<AudioTrackDelay>("Delay");
        }
        delay.Set(mix, time, feedback, fadeDuration);
        if (cutEchoes) delay.Cut(fadeDuration);
    }

    /// <summary>How loud the track's reverb is right now, 0 to 1.</summary>
    public float ReverbMix => reverb != null ? reverb.Mix : 0f;

    /// <summary>Seconds the reverb takes to die away right now.</summary>
    public float ReverbDecay => reverb != null ? reverb.Decay : AudioTrackReverb.DEFAULT_DECAY;

    /// <summary>
    /// Add reverb to everything on this track, now and later, until it is changed or the mix is 0. The tail already
    /// playing dies away naturally. Negative values are left as they are.
    /// </summary>
    /// <param name="mix">How loud it is: 1 is about as loud as the sound itself, 0 is off.</param>
    /// <param name="decay">Seconds the tail takes to die away, 0.5 (a room) to 10 (vast).</param>
    /// <param name="fadeDuration">Seconds to move there.</param>
    /// <param name="cutTail">Also fade out the tail already playing.</param>
    public void SetReverb(float mix, float decay = -1f, float fadeDuration = 0f, bool cutTail = false)
    {
        if (reverb == null)
        {
            if (mix <= 0f && decay < 0f) return;
            reverb = CreateEffect<AudioTrackReverb>("Reverb");
        }
        reverb.Set(mix, decay, fadeDuration);
        if (cutTail) reverb.Cut(fadeDuration);
    }

    #endregion

    // ==================== HELPER METHODS ====================
    #region HELPER METHODS

    // Resolve the audio clip. Clips now come exclusively from SoundDefinitions (directClip);
    // the legacy name/index lookup into Resources has been removed. trackNumber/trackName remain
    // in the signature only for delegate-chain compatibility and are no longer used to find clips.
    private AudioClip ResolveAudioClip(int trackNumber, string trackName, AudioClip directClip = null)
    {
        if (directClip != null) return directClip;

        AudioDebug.LogError("[AudioTrack] No clip supplied. Play tracks via a SoundDefinition or SoundId " +
                            "(string/index lookup was removed in the bank-only workflow).");
        return null;
    }
    
    internal AudioSource CreateAudioSource(SoundPlace attachTo = default, AudioClip clip = null)
    {
        GameObject prefab = trackType switch
        {
            AudioTrackType.BGM => audioManager.GetBGMPrefab(),
            AudioTrackType.Ambient => audioManager.GetAmbientPrefab(),
            AudioTrackType.Dialogue => audioManager.GetDialoguePrefab(),
            AudioTrackType.Aux1 => audioManager.GetAux1Prefab(),
            AudioTrackType.Aux2 => audioManager.GetAux2Prefab(),
            _ => null
        };

        if (prefab == null)
        {
            AudioDebug.LogError("No audio prefab set in AudioManager!");
            return null;
        }

        // Attached sounds follow their target rather than being its child, so they outlive it
        Transform parent = audioManager.transform;
        GameObject audioObj = Instantiate(prefab, parent.position, Quaternion.identity, parent);

        // Route to the correct mixer group for this track type
        AudioSource createdSource = audioObj.GetComponent<AudioSource>();
        if (createdSource != null)
        {
            AudioFollow.Attach(createdSource, attachTo);

            var mixerGroup = audioManager.GetMixerGroup(trackType);
            if (mixerGroup != null)
                createdSource.outputAudioMixerGroup = mixerGroup;
        }

        // Set the AUDIO TYPE
        AudioSourceType audioSourceType = audioObj.GetComponent<AudioSourceType>();
        if (audioSourceType != null)
        {
            // Get track type name
            AudioType audioType = trackType switch
            {
                AudioTrackType.BGM => AudioType.BGM,
                AudioTrackType.Ambient => AudioType.Ambient,
                AudioTrackType.Dialogue => AudioType.Dialogue,
                AudioTrackType.Aux1 => AudioType.Aux1,
                AudioTrackType.Aux2 => AudioType.Aux2,
                _ => AudioType.Null
            };
        
            audioSourceType.AudioType = audioType;
            AudioDebug.Log($"[AudioTrack] Set AudioType to {audioType} for {trackType} track");
        }
        else
        {
            AudioDebug.LogWarning($"[AudioTrack] No AudioSourceType component found on {trackType} track prefab");
        }
        
        // Get track type name
        string trackTypeName = trackType switch
        {
            AudioTrackType.BGM => "BGM",
            AudioTrackType.Ambient => "Ambient",
            AudioTrackType.Dialogue => "Dialogue",
            AudioTrackType.Aux1 => "Aux1",
            AudioTrackType.Aux2 => "Aux2",
            _ => "Audio"
        };
    
        // Get clip name (clean it up)
        string clipName = "Unknown";
        if (clip != null)
        {
            clipName = clip.name;
            // Remove "(Clone)" if it exists
            if (clipName.Contains("(Clone)"))
            {
                clipName = clipName.Replace("(Clone)", "").Trim();
            }
        }
    
        // Simple naming: ClipName (Type)
        audioObj.name = $"{clipName} ({trackTypeName})";

        if (createdSource != null) UpdateFilter(createdSource, 0f, true);
        return createdSource;
    }

    /// <summary>
    /// Ends looping sounds whose target has been destroyed or deactivated, and tidies up when nothing is left
    /// to play. One-shots (e.g. dialogue) finish where the target last was, and a fade to stop carries on.
    /// </summary>
    private void StopLostSources()
    {
        if (currentState == AudioTrackState.Stopped || IsFadingToStop) return;

        if (AudioFollow.HasLostTarget(mainSource) && IsSourceLooping(mainSource))
        {
            RemoveSource(ref mainSource);
        }
        if (AudioFollow.HasLostTarget(cueSource) && IsSourceLooping(cueSource))
        {
            RemoveSource(ref cueSource);
        }
        if (mainSource != null || cueSource != null || outgoingSource != null) return;

        if (mainCoroutine != null) { StopCoroutine(mainCoroutine); mainCoroutine = null; }
        if (cueCoroutine != null) { StopCoroutine(cueCoroutine); cueCoroutine = null; }
        if (outgoingCoroutine != null) { StopCoroutine(outgoingCoroutine); outgoingCoroutine = null; }

        System.Action pending = pendingPlayAction;
        InstantStop();
        pending?.Invoke();
    }

    private void Update()
    {
        StopLostSources();
        UpdateIntensitySwitch();

        // Only check when we have a main source that's supposed to be playing
        // (isPlaying is false while the whole audio system is paused, so nothing has finished then)
        if (mainSource != null && currentState == AudioTrackState.Playing && !AudioListener.pause &&
            mainSource.clip != null && !IsSourceLooping(mainSource))
        {
            // Check if non-looped audio has finished
            if (!IsStarting(mainSource) && (!mainSource.isPlaying || mainSource.time >= mainSource.clip.length - 0.01f))
            {
                AudioDebug.Log($"[AudioTrack] Non-looped audio finished: {mainSource.clip.name}");
                InstantStop();
            }
        }
    }

    #endregion
    
    
    // ==================== PUBLIC PROPERTIES ====================
    #region PUBLIC PROPERTIES

    public AudioTrackState CurrentState => currentState;
    public bool IsPlaying => mainSource != null && mainSource.isPlaying;
    public bool IsPaused => currentState == AudioTrackState.Paused;
    public bool IsCrossfading => currentState == AudioTrackState.Crossfading;

    #endregion
    

    
    // Debug helpers---------------------------------------------------------
    public string DebugInfo => $"Type: {trackType}, State: {currentState}, Main: {(mainSource != null)}, Cue: {(cueSource != null)}, Outgoing: {(outgoingSource != null)}";
    
    
}