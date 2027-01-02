using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using Random = UnityEngine.Random;

public enum AudioTrackType
{
    BGM,
    Ambient,
    Dialogue,
    Aux1,
    Aux2
}

/// <summary>
/// The AudioManager class is responsible for managing background music and sound effects in the game.
/// It handles loading audio resources and routing events to appropriate track components.
/// This class uses the singleton pattern to ensure only one instance is active at any time.
/// The methods of this class are called via events defined in the AudioEventManager.
/// </summary>

public class AudioManager : MonoBehaviour
{

    [Header("DEBUG SETTINGS")]
    [SerializeField] private bool enableDebugLogging = true;
    [Tooltip("Enable/disable all debug logging for the audio system")]
    public bool EnableDebugLogging 
    { 
        get => enableDebugLogging; 
        set => enableDebugLogging = value; 
    }
    
    public static AudioManager Instance { get; private set; }

    // Track Components (these handle everything)
    [Header("Audio Tracks")]
    [HideInInspector] private AudioTrack bgmTrack;
    [HideInInspector] private AudioTrack ambientTrack;
    [HideInInspector] private AudioTrack dialogueTrack;
    [HideInInspector] private AudioTrack aux1Track;
    [HideInInspector] private AudioTrack aux2Track;
    
    // Sound Banks (SoundDefinition-based loading - Stage 1/2)
    [Header("Startup Sound Banks")]
    [Tooltip("Banks loaded into the registry on Awake - always-available sounds (e.g. UI, music). Scene-specific banks are loaded via SceneAudioBank components instead.")]
    [SerializeField] private List<SoundBank> startupBanks = new List<SoundBank>();

    // Runtime catalogue of currently-loaded SoundDefinitions (ref-counted bank loading).
    public AudioRegistry Registry { get; } = new AudioRegistry();

    // Prefab References (KEEP - tracks will use these)
    [Header("Audio Prefabs")]
    [SerializeField] private GameObject audioTrackPrefab; // Generic prefab for audio tracks
    [SerializeField] private GameObject soundEffectPrefab;

    [Header("Mixer Groups")]
    [Tooltip("Assign each mixer group to route tracks to the correct channel")]
    [SerializeField] private AudioMixerGroup bgmMixerGroup;
    [SerializeField] private AudioMixerGroup ambientMixerGroup;
    [SerializeField] private AudioMixerGroup dialogueMixerGroup;
    [SerializeField] private AudioMixerGroup aux1MixerGroup;
    [SerializeField] private AudioMixerGroup aux2MixerGroup;
    [SerializeField] private AudioMixerGroup sfxMixerGroup;
    
    [Header("SFX Settings & State")]
    [SerializeField] [Range(0f, 1f)] private float globalSFXAttenuation = 1f;
    public float GlobalSFXAttenuation 
    { 
        get => globalSFXAttenuation; 
        set => globalSFXAttenuation = Mathf.Clamp01(value); 
    }
    private bool allSFXPaused = false;

    // getter for external access
    public bool AllSFXPaused => allSFXPaused;

    // Parameter and Property References for tracks - these are for checking and reference
    // Parameters for audio - used for getting current state info
    private AudioTrackParamters bgmTrackParameters;
    private AudioTrackParamters ambientTrackParameters;
    private AudioTrackParamters dialogueTrackParameters;
    private AudioTrackParamters aux1TrackParameters;
    private AudioTrackParamters aux2TrackParameters;

    // public readonly getters -- optional, but useful for other scripts to access track parameters
    public AudioTrackParamters BGMParameters => bgmTrackParameters;
    public AudioTrackParamters AmbientParameters => ambientTrackParameters;
    public AudioTrackParamters DialogueParameters => dialogueTrackParameters;
    public AudioTrackParamters Aux1Parameters => aux1TrackParameters;
    public AudioTrackParamters Aux2Parameters => aux2TrackParameters;
    
    
    /// <summary>
    /// METHODS START HERE ------------------------------------------------------
    /// </summary>
    
    // Singleton Pattern
    #region Initialise Singleton & Audio Tracks
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        
            // Initialize track types, then load the SoundDefinition banks (the single clip source).
            InitializeTrackTypes();
            LoadStartupBanks();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    // ---- Sound Bank loading (Stage 1/2) ----------------------------------------------------

    private void LoadStartupBanks()
    {
        if (startupBanks == null || startupBanks.Count == 0)
        {
            AudioDebug.Log("[AudioManager] No startup banks assigned.");
            return;
        }

        foreach (var bank in startupBanks)
            Registry.LoadBank(bank);

        AudioDebug.Log($"[AudioManager] Loaded {startupBanks.Count} startup bank(s). Registry holds {Registry.Count} definitions.");
    }

    /// <summary>Load a bank's SoundDefinitions into the registry (ref-counted). Called by SceneAudioBank.</summary>
    public void LoadBank(SoundBank bank) => Registry.LoadBank(bank);

    /// <summary>Unload a bank's SoundDefinitions from the registry (ref-counted). Called by SceneAudioBank.</summary>
    public void UnloadBank(SoundBank bank) => Registry.UnloadBank(bank);

    private void InitializeTrackTypes()
    {
        AudioDebug.Log("[AudioManager] Dynamically initializing track types from child transforms...");
        
        // Find AudioTrack components in child transforms by name
        bgmTrack = FindChildAudioTrack("BGM");
        ambientTrack = FindChildAudioTrack("Ambient");
        dialogueTrack = FindChildAudioTrack("Dialogue");
        
        // Set track types and validate
        if (bgmTrack != null)
        {
            bgmTrack.SetTrackType(AudioTrackType.BGM);
            AudioDebug.Log($"[AudioManager] BGM track found and initialized: {bgmTrack.name}");
        }
        else
        {
            AudioDebug.LogError("[AudioManager] BGM track not found! Please ensure there's a child GameObject named 'BGM' with an AudioTrack component.");
        }
        
        if (ambientTrack != null)
        {
            ambientTrack.SetTrackType(AudioTrackType.Ambient);
            AudioDebug.Log($"[AudioManager] Ambient track found and initialized: {ambientTrack.name}");
        }
        else
        {
            AudioDebug.LogError("[AudioManager] Ambient track not found! Please ensure there's a child GameObject named 'Ambient' with an AudioTrack component.");
        }
        
        if (dialogueTrack != null)
        {
            dialogueTrack.SetTrackType(AudioTrackType.Dialogue);
            AudioDebug.Log($"[AudioManager] Dialogue track found and initialized: {dialogueTrack.name}");
        }
        else
        {
            AudioDebug.LogError("[AudioManager] Dialogue track not found! Please ensure there's a child GameObject named 'Dialogue' with an AudioTrack component.");
        }

        aux1Track = FindChildAudioTrack("Aux1");
        if (aux1Track != null)
        {
            aux1Track.SetTrackType(AudioTrackType.Aux1);
            AudioDebug.Log($"[AudioManager] Aux1 track found and initialized: {aux1Track.name}");
        }
        else
        {
            AudioDebug.LogError("[AudioManager] Aux1 track not found! Please ensure there's a child GameObject named 'Aux1' with an AudioTrack component.");
        }

        aux2Track = FindChildAudioTrack("Aux2");
        if (aux2Track != null)
        {
            aux2Track.SetTrackType(AudioTrackType.Aux2);
            AudioDebug.Log($"[AudioManager] Aux2 track found and initialized: {aux2Track.name}");
        }
        else
        {
            AudioDebug.LogError("[AudioManager] Aux2 track not found! Please ensure there's a child GameObject named 'Aux2' with an AudioTrack component.");
        }

        // Summary
        int foundTracks = (bgmTrack != null ? 1 : 0) + (ambientTrack != null ? 1 : 0) + (dialogueTrack != null ? 1 : 0)
                        + (aux1Track != null ? 1 : 0) + (aux2Track != null ? 1 : 0);
        AudioDebug.Log($"[AudioManager] Track initialization complete: {foundTracks}/5 tracks found");
    }

    // helper method:
    private AudioTrack FindChildAudioTrack(string childName)
    {
        // Find child transform by name
        Transform childTransform = transform.Find(childName);
        if (childTransform == null)
        {
            AudioDebug.LogWarning($"[AudioManager] Child GameObject '{childName}' not found");
            return null;
        }
        
        // Get AudioTrack component from the child
        AudioTrack audioTrack = childTransform.GetComponent<AudioTrack>();
        if (audioTrack == null)
        {
            AudioDebug.LogWarning($"[AudioManager] AudioTrack component not found on child '{childName}'");
            return null;
        }
        
        return audioTrack;
    }

    // ValidateAudioTrackSetup method to show the found tracks:
    [ContextMenu("Validate Audio Track Setup")]
    public void ValidateAudioTrackSetup()
    {
        AudioDebug.Log("=== AudioManager Track Validation ===");
        
        if (bgmTrack == null)
            AudioDebug.LogError("[AudioManager] BGM Track reference is NULL!");
        else
            AudioDebug.Log($"[AudioManager] BGM Track: {bgmTrack.name} (Type: {bgmTrack.TrackType}) on GameObject: {bgmTrack.gameObject.name}");
            
        if (ambientTrack == null)
            AudioDebug.LogError("[AudioManager] Ambient Track reference is NULL!");
        else
            AudioDebug.Log($"[AudioManager] Ambient Track: {ambientTrack.name} (Type: {ambientTrack.TrackType}) on GameObject: {ambientTrack.gameObject.name}");
            
        if (dialogueTrack == null)
            AudioDebug.LogError("[AudioManager] Dialogue Track reference is NULL!");
        else
            AudioDebug.Log($"[AudioManager] Dialogue Track: {dialogueTrack.name} (Type: {dialogueTrack.TrackType}) on GameObject: {dialogueTrack.gameObject.name}");

        if (aux1Track == null)
            AudioDebug.LogError("[AudioManager] Aux1 Track reference is NULL!");
        else
            AudioDebug.Log($"[AudioManager] Aux1 Track: {aux1Track.name} (Type: {aux1Track.TrackType}) on GameObject: {aux1Track.gameObject.name}");

        if (aux2Track == null)
            AudioDebug.LogError("[AudioManager] Aux2 Track reference is NULL!");
        else
            AudioDebug.Log($"[AudioManager] Aux2 Track: {aux2Track.name} (Type: {aux2Track.TrackType}) on GameObject: {aux2Track.gameObject.name}");

        AudioDebug.Log("=== Audio Registry ===");
        AudioDebug.Log($"SoundDefinitions currently loaded: {Registry.Count}");
    }
    
    #endregion

    // Event Subscriptions
    #region Event Subscriptions
    private void OnEnable()
    {
        // A duplicate manager (e.g. the prefab placed in every scene) destroys itself in Awake, but
        // destruction is deferred to end of frame - don't let it receive events in the meantime.
        if (Instance != this) return;

        AudioEventManager.PlayTrack += PlayTrack;
        AudioEventManager.StopTrack += StopTrack;
        AudioEventManager.PauseTrack += PauseTrack;
        AudioEventManager.AdjustTrack += AdjustTrack;
        AudioEventManager.PlayIntensity += PlayIntensity;
        AudioEventManager.SetIntensity += SetIntensity;
        AudioEventManager.PlayStems += PlayStems;
        AudioEventManager.SetStem += SetStem;
        AudioEventManager.FilterTrack += FilterTrack;
        AudioEventManager.TrackDelay += TrackDelay;
        AudioEventManager.TrackReverb += TrackReverb;
        AudioEventManager.TrackDistortion += TrackDistortion;
        
        AudioEventManager.PlaySFX += PlaySoundEffect;
    }

    private void OnDisable()
    {
        AudioEventManager.PlayTrack -= PlayTrack;
        AudioEventManager.StopTrack -= StopTrack;
        AudioEventManager.PauseTrack -= PauseTrack;
        AudioEventManager.AdjustTrack -= AdjustTrack;
        AudioEventManager.PlayIntensity -= PlayIntensity;
        AudioEventManager.SetIntensity -= SetIntensity;
        AudioEventManager.PlayStems -= PlayStems;
        AudioEventManager.SetStem -= SetStem;
        AudioEventManager.FilterTrack -= FilterTrack;
        AudioEventManager.TrackDelay -= TrackDelay;
        AudioEventManager.TrackReverb -= TrackReverb;
        AudioEventManager.TrackDistortion -= TrackDistortion;
        
        AudioEventManager.PlaySFX -= PlaySoundEffect;
    }
    #endregion

    #region Public Accessors (prefabs + mixer groups)
    // Clip lookup is gone - clips come from SoundDefinitions via the registry (directClip).
    // These prefab/mixer accessors are still used by AudioTrack when spawning sources.
    //-----------------------------------------------------------
    public GameObject GetBGMPrefab() => audioTrackPrefab;
    public GameObject GetAmbientPrefab() => audioTrackPrefab;
    public GameObject GetDialoguePrefab() => audioTrackPrefab;
    public GameObject GetAux1Prefab() => audioTrackPrefab;
    public GameObject GetAux2Prefab() => audioTrackPrefab;
    //-----------------------------------------------------------

    public AudioMixerGroup GetMixerGroup(AudioTrackType trackType)
    {
        return trackType switch
        {
            AudioTrackType.BGM      => bgmMixerGroup,
            AudioTrackType.Ambient  => ambientMixerGroup,
            AudioTrackType.Dialogue => dialogueMixerGroup,
            AudioTrackType.Aux1     => aux1MixerGroup,
            AudioTrackType.Aux2     => aux2MixerGroup,
            _                       => null
        };
    }

    public AudioMixerGroup GetSFXMixerGroup() => sfxMixerGroup;
    //-----------------------------------------------------------
    #endregion

    
    //----------------------------------------------------------
    // AUDIO TRACK MANAGEMENT
    
    #region Public Event Methods - Audio Tracks
    
    // field to track delayed coroutines
    private Dictionary<AudioTrackType, Coroutine> delayedCoroutines = new Dictionary<AudioTrackType, Coroutine>();
    
    // PLAY TRACK METHODS---------------------------------------------------------------------------------------
    
    // Audio Event Methods (just passing properties and commands to audio tracks)
    private void PlayTrack(
        AudioTrackType trackType, 
        int trackNumber = -1, 
        string trackName = "", 
        float volume = 1.0f, 
        float pitch = 1.0f, 
        float spatialBlend = 0.0f, 
        FadeType fadeType = FadeType.FadeInOut, 
        float fadeDuration = 0.5f, 
        FadeTarget fadeTarget = FadeTarget.FadeVolume, 
        bool loop = true,
        float delay = 0f,
        Transform attachTo = null,
        string eventName = "",
        AudioClip directClip = null,
        float minDistance = 1f,
        float maxDistance = 500f,
        float loopCue = 0f,
        bool loopCueFade = false,
        FilterFade filterFade = FilterFade.None,
        float filterFadeCutoff = 0f)
        => PlayTrackAt(trackType, trackNumber, trackName, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, delay, attachTo, eventName, directClip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);

    /// <summary>PlayTrack, for any kind of place.</summary>
    internal void PlayTrackAt(AudioTrackType trackType, int trackNumber, string trackName, float volume, float pitch, float spatialBlend, FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, SoundPlace attachTo, string eventName, AudioClip directClip, float minDistance, float maxDistance, float loopCue, bool loopCueFade, FilterFade filterFade, float filterFadeCutoff)
    {
        if (attachTo.IsPoint && spatialBlend <= 0f) spatialBlend = 1f; // a position means nothing in 2D

        // Cancel any existing delayed coroutine for this track type
        CancelDelayedTrack(trackType);

        if (delay <= 0f)
        {
            PlayTrackImmediate(trackType, attachTo, trackNumber, trackName, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, eventName, directClip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);
        }
        else
        {
            // Store the coroutine reference so we can cancel it later
            Coroutine delayedCoroutine = StartCoroutine(PlayTrackDelayed(delay, trackType, attachTo, trackNumber, trackName, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, eventName, directClip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff));
            delayedCoroutines[trackType] = delayedCoroutine;
        }
    }
    // helper method to cancel delayed coroutines
    private void CancelDelayedTrack(AudioTrackType trackType)
    {
        if (delayedCoroutines.TryGetValue(trackType, out Coroutine existingCoroutine))
        {
            if (existingCoroutine != null)
            {
                AudioDebug.Log($"[AudioManager] CANCELLING delayed {trackType} event"); // Add this line
                StopCoroutine(existingCoroutine);
            }
            delayedCoroutines.Remove(trackType);
        }
        else
        {
            AudioDebug.Log($"[AudioManager] No delayed {trackType} event to cancel"); // Add this line too
        }
    }
    private void PlayTrackImmediate(AudioTrackType trackType, SoundPlace attachTo, int trackNumber, string trackName, float volume, float pitch, float spatialBlend, FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, string eventName, AudioClip directClip = null, float minDistance = 1f, float maxDistance = 500f, float loopCue = 0f, bool loopCueFade = false, FilterFade filterFade = FilterFade.None, float filterFadeCutoff = 0f)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }

        // The object can be destroyed during a delay
        if (attachTo.IsMissing)
        {
            AudioDebug.LogUsageWarning($"[AudioManager] {trackType} track not played: the object to attach it to is missing or was destroyed.");
            return;
        }

        // CALL THE TRACK METHOD
        // This will handle the actual playing of the track
        if (attachTo.IsNone) WarnIfOutOfRange(directClip != null ? directClip.name : trackName, spatialBlend, maxDistance);
        targetTrack.Play(trackNumber, trackName, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, attachTo, directClip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);
        
        // Set parameters for the track -- parameters are updated in LateUpdate when fading 
        AudioTrackParamters newParams = new AudioTrackParamters(targetTrack.currentState, attachTo.Target, trackNumber, trackName, volume, pitch, spatialBlend, loop, 0f, 0f, 0f, eventName);
        SetTrackParameters(trackType, newParams);
    }
    
    private IEnumerator PlayTrackDelayed(float delay, AudioTrackType trackType, SoundPlace attachTo, int trackNumber, string trackName, float volume, float pitch, float spatialBlend, FadeType fadeType, float fadeDuration, FadeTarget fadeTarget, bool loop, string eventName, AudioClip directClip = null, float minDistance = 1f, float maxDistance = 500f, float loopCue = 0f, bool loopCueFade = false, FilterFade filterFade = FilterFade.None, float filterFadeCutoff = 0f)
    {
        AudioDebug.Log($"[AudioManager] Delaying {trackType} track for {delay}s");
        yield return new WaitForSeconds(delay);

        // Clean up the coroutine reference since it's completing
        delayedCoroutines.Remove(trackType);

        AudioDebug.Log($"[AudioManager] Executing delayed {trackType} track");
        PlayTrackImmediate(trackType, attachTo, trackNumber, trackName, volume, pitch, spatialBlend, fadeType, fadeDuration, fadeTarget, loop, eventName, directClip, minDistance, maxDistance, loopCue, loopCueFade, filterFade, filterFadeCutoff);
    }


    // STOP TRACK METHODS---------------------------------------------------------------------------------------
    
    private void StopTrack(
        AudioTrackType trackType, 
        float fadeDuration = 0f, 
        FadeTarget fadeTarget = FadeTarget.FadeVolume, 
        float delay = 0f, 
        string eventName = "")
    {
        CancelDelayedTrack(trackType); // Cancel any pending events for this track
    
        if (delay <= 0f)
        {
            StopTrackImmediate(trackType, fadeDuration, fadeTarget);
        }
        else
        {
            Coroutine delayedCoroutine = StartCoroutine(StopTrackDelayed(delay, trackType, fadeDuration, fadeTarget));
            delayedCoroutines[trackType] = delayedCoroutine;
        }
    }

    private void StopTrackImmediate(AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.Stop(fadeDuration, fadeTarget);
    }

    private IEnumerator StopTrackDelayed(float delay, AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget)
    {
        AudioDebug.Log($"[AudioManager] Delaying {trackType} stop for {delay}s");
        yield return new WaitForSeconds(delay);
    
        // Clean up the coroutine reference since it's completing
        delayedCoroutines.Remove(trackType);
    
        AudioDebug.Log($"[AudioManager] Executing delayed {trackType} stop");
        StopTrackImmediate(trackType, fadeDuration, fadeTarget);
    }

    // PAUSE TRACK METHODS---------------------------------------------------------------------------------------
    
    private void PauseTrack(
        AudioTrackType trackType, 
        float fadeDuration = 0f, 
        FadeTarget fadeTarget = FadeTarget.FadeVolume, 
        float delay = 0f, 
        string eventName = "")
    {
        CancelDelayedTrack(trackType); // Cancel any pending events for this track
    
        if (delay <= 0f)
        {
            PauseTrackImmediate(trackType, fadeDuration, fadeTarget);
        }
        else
        {
            Coroutine delayedCoroutine = StartCoroutine(PauseTrackDelayed(delay, trackType, fadeDuration, fadeTarget));
            delayedCoroutines[trackType] = delayedCoroutine;
        }
    }

    private void PauseTrackImmediate(AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.PauseToggle(fadeDuration, fadeTarget);
    }

    private IEnumerator PauseTrackDelayed(float delay, AudioTrackType trackType, float fadeDuration, FadeTarget fadeTarget)
    {
        AudioDebug.Log($"[AudioManager] Delaying {trackType} pause for {delay}s");
        yield return new WaitForSeconds(delay);
    
        // Clean up the coroutine reference since it's completing
        delayedCoroutines.Remove(trackType);
    
        AudioDebug.Log($"[AudioManager] Executing delayed {trackType} pause");
        PauseTrackImmediate(trackType, fadeDuration, fadeTarget);
    }
    
    // UPDATE TRACK METHODS---------------------------------------------------------------------------------------
    
    //method to update parameters of audio tracks
    private void AdjustTrack(
        AudioTrackType trackType, 
        float volume = 1.0f, 
        float pitch = 1.0f, 
        float spatialBlend = 0.0f, 
        float fadeDuration = 0f, 
        FadeTarget fadeTarget = FadeTarget.FadeBoth, 
        bool loop = true, 
        float delay = 0f, 
        Transform attachTo = null, 
        string eventName = "")
        => AdjustTrackAt(trackType, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, delay, attachTo, eventName);

    /// <summary>AdjustTrack, for any kind of place. The track only moves if it isn't there already.</summary>
    internal void AdjustTrackAt(AudioTrackType trackType, float volume, float pitch, float spatialBlend, float fadeDuration, FadeTarget fadeTarget, bool loop, float delay, SoundPlace attachTo, string eventName)
    {
        if (attachTo.IsPoint && spatialBlend <= 0f) spatialBlend = 1f;

        // Cancel ANY existing delayed event for this track type
        CancelDelayedTrack(trackType);
        
        if (delay <= 0f)
        {
            AdjustTrackImmediate(trackType, attachTo, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, eventName);
        }
        else
        {
            Coroutine delayedCoroutine = StartCoroutine(AdjustTrackDelayed(delay, trackType, attachTo, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, eventName));
            delayedCoroutines[trackType] = delayedCoroutine;
        }
    }

    private void AdjustTrackImmediate(AudioTrackType trackType, SoundPlace attachTo, float volume, float pitch, float spatialBlend, float fadeDuration, FadeTarget fadeTarget, bool loop, string eventName)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        
        // CALL THE TRACK METHOD
        // This will handle the actual updating of the track parameters
        targetTrack.UpdateParameters(attachTo, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, eventName);
        
        // Get current parameters to preserve existing values
        AudioTrackParamters currentParams = GetTrackParameters(trackType);
        if (currentParams != null)
        {
            int tNum = currentParams.index; // Get the current index from the track
            string tName = currentParams.trackName;
            // if the eventname is not set, use the current event name
            if (string.IsNullOrEmpty(eventName)){
                eventName = currentParams.eventName;
            }
            
            AudioTrackParamters updatedParams = new AudioTrackParamters(targetTrack.currentState, attachTo.Target, tNum, tName, volume, pitch, spatialBlend, loop, 0f, 0f, 0f, eventName);
            SetTrackParameters(trackType, updatedParams);
        }
    }

    private IEnumerator AdjustTrackDelayed(float delay, AudioTrackType trackType, SoundPlace attachTo, float volume, float pitch, float spatialBlend, float fadeDuration, FadeTarget fadeTarget, bool loop, string eventName)
    {
        AudioDebug.Log($"[AudioManager] Delaying {trackType} update for {delay}s");
        yield return new WaitForSeconds(delay);
        
        // Clean up the coroutine reference since it's completing
        delayedCoroutines.Remove(trackType);
        
        AudioDebug.Log($"[AudioManager] Executing delayed {trackType} update");
        AdjustTrackImmediate(trackType, attachTo, volume, pitch, spatialBlend, fadeDuration, fadeTarget, loop, eventName);
    }

    // INTENSITY METHODS---------------------------------------------------------------------------------------

    private void PlayIntensity(AudioTrackType trackType, IntensitySet set, int level, Transform attachTo)
        => PlayIntensityAt(trackType, set, level, attachTo);

    internal void PlayIntensityAt(AudioTrackType trackType, IntensitySet set, int level, SoundPlace attachTo)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }

        CancelDelayedTrack(trackType);

        // Already playing: only the level changes, and the parameters follow the crossfade in LateUpdate
        bool alreadyPlaying = set != null && targetTrack.IntensitySet == set;
        targetTrack.PlayIntensity(set, level, attachTo);
        if (alreadyPlaying || set == null || targetTrack.IntensitySet != set) return;

        SoundDefinition def = set.GetLevel(targetTrack.IntensityLevel);
        float spatialBlend = !attachTo.IsNone ? 1f : def.spatialBlend;
        if (attachTo.IsNone) WarnIfOutOfRange(set.name, spatialBlend, def.maxDistance);
        SetTrackParameters(trackType, new AudioTrackParamters(targetTrack.currentState, attachTo.Target, -1, "", def.volume, def.pitch, spatialBlend, def.loop, 0f, 0f, 0f, set.name));
    }

    private void SetIntensity(AudioTrackType trackType, int level, float fadeDuration)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetIntensity(level, fadeDuration);
    }

    /// <summary>The Intensity Set or Stem Set level playing (or being switched to) on a track, or -1 when no set is playing.</summary>
    public int GetIntensity(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.IntensityLevel : -1;
    }

    /// <summary>True while a level or stem change on a track is waiting to start, e.g. for the next bar.</summary>
    public bool IsIntensityWaiting(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null && track.IntensityWaiting;
    }

    // STEM METHODS---------------------------------------------------------------------------------------

    private void PlayStems(StemSet set, int level, Transform attachTo)
        => PlayStemsAt(set, level, attachTo);

    internal void PlayStemsAt(StemSet set, int level, SoundPlace attachTo)
    {
        if (set == null)
        {
            AudioDebug.LogUsageWarning("[AudioManager] PlayStems called with no Stem Set.");
            return;
        }
        AudioTrack targetTrack = GetTrackByType(set.trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{set.trackType}Track reference is null!");
            return;
        }

        CancelDelayedTrack(set.trackType);

        bool alreadyPlaying = targetTrack.StemSet == set;
        targetTrack.PlayStems(set, level, attachTo);
        if (alreadyPlaying || targetTrack.StemSet != set) return;

        float spatialBlend = !attachTo.IsNone ? 1f : set.spatialBlend;
        if (attachTo.IsNone) WarnIfOutOfRange(set.name, spatialBlend, set.maxDistance);
        SetTrackParameters(set.trackType, new AudioTrackParamters(targetTrack.currentState, attachTo.Target, -1, "", set.volume, 1f, spatialBlend, set.loop, 0f, 0f, 0f, set.name));
    }

    private void SetStem(AudioTrackType trackType, string stemName, float volume, float fadeDuration)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetStem(stemName, volume, fadeDuration);
    }

    /// <summary>The volume a stem is at or fading to (0 to 1), or -1 when it isn't playing on a track.</summary>
    public float GetStem(AudioTrackType trackType, string stemName)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.GetStem(stemName) : -1f;
    }

    /// <summary>The volume a stem is playing at right now, part way through any fade.</summary>
    public float GetStemNow(AudioTrackType trackType, string stemName)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.GetStemNow(stemName) : 0f;
    }

    // FILTER METHODS---------------------------------------------------------------------------------------

    private void FilterTrack(AudioTrackType trackType, float lowPass, float highPass, float fadeDuration)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetFilter(lowPass, highPass, fadeDuration);
    }

    /// <summary>A track's low pass cutoff right now, in Hz. 22000 is fully open.</summary>
    public float GetLowPass(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.LowPass : AudioTrackFilter.OPEN_LOW_PASS;
    }

    /// <summary>A track's high pass cutoff right now, in Hz. 10 is fully open.</summary>
    public float GetHighPass(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.HighPass : AudioTrackFilter.OPEN_HIGH_PASS;
    }

    // DISTORTION, DELAY AND REVERB METHODS------------------------------------------------------------------

    private void TrackDelay(AudioTrackType trackType, float mix, float time, float feedback, float fadeDuration, bool cutEchoes)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetDelay(mix, time, feedback, fadeDuration, cutEchoes);
    }

    /// <summary>How loud a track's echoes start right now, 0 to 1. 0 is off.</summary>
    public float GetDelayMix(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.DelayMix : 0f;
    }

    private void TrackReverb(AudioTrackType trackType, float mix, float decay, float fadeDuration, bool cutTail)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetReverb(mix, decay, fadeDuration, cutTail);
    }

    /// <summary>How loud a track's reverb is right now, 0 to 1. 0 is off.</summary>
    public float GetReverbMix(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.ReverbMix : 0f;
    }

    private void TrackDistortion(AudioTrackType trackType, float mix, float drive, float fadeDuration)
    {
        AudioTrack targetTrack = GetTrackByType(trackType);
        if (targetTrack == null)
        {
            AudioDebug.LogError($"{trackType}Track reference is null!");
            return;
        }
        targetTrack.SetDistortion(mix, drive, fadeDuration);
    }

    /// <summary>How much of a track is distorted right now, 0 to 1. 0 is off.</summary>
    public float GetDistortionMix(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        return track != null ? track.DistortionMix : 0f;
    }

    //override UpdateTrack methods for different parameters // todo implement this in the future
    public void AdjustTrack(AudioTrackType trackType, Transform attachTo)
    {
        // Future implementation for simplified parameter updates
    }

    #endregion
    
    #region Helper Methods for Track Management

    private AudioTrack GetTrackByType(AudioTrackType trackType)
    {
        return trackType switch
        {
            AudioTrackType.BGM => bgmTrack,
            AudioTrackType.Ambient => ambientTrack,
            AudioTrackType.Dialogue => dialogueTrack,
            AudioTrackType.Aux1 => aux1Track,
            AudioTrackType.Aux2 => aux2Track,
            _ => null
        };
    }

    // Get the parameters for a specific track type - used internally but also called by AudioTrackParameterDisplay for accessing current track parameters
    public AudioTrackParamters GetTrackParameters(AudioTrackType trackType)
    {
        return trackType switch
        {
            AudioTrackType.BGM => bgmTrackParameters,
            AudioTrackType.Ambient => ambientTrackParameters,
            AudioTrackType.Dialogue => dialogueTrackParameters,
            AudioTrackType.Aux1 => aux1TrackParameters,
            AudioTrackType.Aux2 => aux2TrackParameters,
            _ => null
        };
    }

    private void SetTrackParameters(AudioTrackType trackType, AudioTrackParamters parameters)
    {
        switch (trackType)
        {
            case AudioTrackType.BGM:
                bgmTrackParameters = parameters;
                break;
            case AudioTrackType.Ambient:
                ambientTrackParameters = parameters;
                break;
            case AudioTrackType.Dialogue:
                dialogueTrackParameters = parameters;
                break;
            case AudioTrackType.Aux1:
                aux1TrackParameters = parameters;
                break;
            case AudioTrackType.Aux2:
                aux2TrackParameters = parameters;
                break;
        }
    }

    #endregion
    
    //---------------------------------------------------------- 
    
    // SFX MANAGEMENT
    
    #region Public Event Methods - Sound Effects
    
    // delayed coroutines tracking for SFX (similar to tracks but specific to SFX)
    private List<Coroutine> delayedSFXCoroutines = new List<Coroutine>();
    
    // PlaySoundEffect method with all parameters
    // Note: soundNames is an array to allow random selection from multiple options
    private void PlaySoundEffect(
        string[] soundNames, 
        float volume = 1.0f, 
        float pitch = 1.0f, 
        bool randomizePitch = false, 
        float pitchRange = 0.1f, 
        float spatialBlend = 0.0f, 
        bool loop = false, 
        float delay = 0f, 
        float percentChanceToPlay = 100f, 
        Transform attachTo = null,
        Vector3 position = default(Vector3),
        float minDist = 1f,
        float maxDist = 500f,
        string eventName = "",
        AudioClip[] directClips = null)
    {
        // Here (0, 0, 0) means no position
        SoundPlace place = attachTo != null ? SoundPlace.At(attachTo) : position != default ? SoundPlace.At(position) : default;
        PlaySoundEffectAt(volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, delay, percentChanceToPlay, place, minDist, maxDist, eventName, directClips);
    }

    /// <summary>PlaySoundEffect, for any kind of place.</summary>
    internal void PlaySoundEffectAt(float volume, float pitch, bool randomizePitch, float pitchRange, float spatialBlend, bool loop, float delay, float percentChanceToPlay, SoundPlace place, float minDist, float maxDist, string eventName, AudioClip[] directClips)
    {
        if (place.IsPoint && spatialBlend <= 0f) spatialBlend = 1f; // a position means nothing in 2D

        // Check if the sound should play based on the percentage chance
        if (percentChanceToPlay < 100f)
        {
            // Roll 0-99: 0% never plays, 100% always plays (handled by the guard above)
            int random = Random.Range(0, 100);
            if (random >= percentChanceToPlay)
            {
                AudioDebug.Log($"[AudioManager] SFX skipped due to chance ({random} >= {percentChanceToPlay})");
                return;
            }
        }

        // SFX clips come exclusively from SoundDefinitions now (directClips). The legacy string
        // lookup into Resources has been removed - play SFX via AudioEvent.PlaySFX(SoundDefinition/SoundId).
        if (directClips == null || directClips.Length == 0)
        {
            AudioDebug.LogError("[AudioManager] PlaySFX received no clips. Use a SoundDefinition / SoundId (the string lookup was removed).");
            return;
        }

        AudioClip selectedClip = directClips[Random.Range(0, directClips.Length)];
        if (selectedClip == null)
        {
            AudioDebug.LogError("[AudioManager] SoundDefinition provided a null clip for SFX!");
            return;
        }
        AudioDebug.Log($"[AudioManager] Selected SFX clip: '{selectedClip.name}' from {directClips.Length} option(s)");

        if (delay <= 0f)
        {
            PlaySoundEffectImmediate(selectedClip, volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, place, minDist, maxDist, eventName);
        }
        else
        {
            Coroutine dc = StartCoroutine(PlaySoundEffectDelayed(delay, selectedClip, volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, place, minDist, maxDist, eventName));
            delayedSFXCoroutines.Add(dc);
        }
    }

    private void PlaySoundEffectImmediate(AudioClip clip, float volume, float pitch, bool randomizePitch, float pitchRange, float spatialBlend, bool loop, SoundPlace place, float minDist, float maxDist, string eventName)
    {
        if (clip == null)
        {
            AudioDebug.LogError("[AudioManager] PlaySoundEffectImmediate received a null clip.");
            return;
        }

        string soundName = clip.name;
        AudioDebug.Log($"Playing sound effect '{soundName}' with volume {volume}, pitch {pitch}, spatial blend {spatialBlend}, loop {loop}");

        if (place.IsMissing) place = default;
        if (place.IsNone)
        {
            WarnIfOutOfRange(soundName, spatialBlend, maxDist);
            if (place.IsMoved && spatialBlend > 0f) place = place.From(transform);
        }

        Vector3 spawnPosition = place.IsNone ? transform.position : place.Position;
        GameObject sfxObject = Instantiate(soundEffectPrefab, spawnPosition, Quaternion.identity, transform);
        AudioSource sfxSource = sfxObject.GetComponent<AudioSource>();
        AudioFollow.Attach(sfxSource, place, endLoop: true);

        // Route to the SFX mixer group
        if (sfxSource != null && sfxMixerGroup != null)
            sfxSource.outputAudioMixerGroup = sfxMixerGroup;

        // SET THE AUDIO TYPE FOR SFX
        AudioSourceType audioSourceType = sfxObject.GetComponent<AudioSourceType>();
        if (audioSourceType != null)
        {
            audioSourceType.AudioType = AudioType.SFX;
            AudioDebug.Log($"[AudioManager] Set AudioType to SFX for '{soundName}'");
        }
        else
        {
            AudioDebug.LogWarning($"[AudioManager] No AudioSourceType component found on SFX prefab for '{soundName}'");
        }
        
        // Rename the GameObject to include the sound name and SFX tag
        //sfxObject.name = $"{soundName} (SFX)";
        
        // More detailed naming
        sfxObject.name = $"{soundName} (SFX) - {(loop ? "Loop" : "OneShot")}";

        // Apply basic parameters
        sfxSource.clip = clip;
        sfxSource.volume = volume * globalSFXAttenuation;
        sfxSource.pitch = randomizePitch ? Random.Range(pitch - pitchRange, pitch + pitchRange) : pitch;
        sfxSource.loop = loop;
        
        // IMPORTANT: Apply spatial blend and 3D settings BEFORE other 3D properties
        sfxSource.spatialBlend = spatialBlend;
        
        // Apply 3D audio settings if spatial
        if (spatialBlend > 0f)
        {
            // Set 3D audio properties
            AudioRolloff.Apply(sfxSource, minDist, maxDist);
            
            // Ensure other 3D settings are properly configured
            sfxSource.spread = 0f; // Directional sound
            sfxSource.dopplerLevel = 1f; // Enable doppler effect
            
            AudioDebug.Log($"[AudioManager] Applied 3D settings: minDist={minDist}, maxDist={maxDist}, rolloff={sfxSource.rolloffMode}");
        }
        else
        {
            // For 2D audio, explicitly set these to ensure no 3D processing
            sfxSource.rolloffMode = AudioRolloffMode.Logarithmic; // This still works for 2D
            sfxSource.minDistance = 1f;
            sfxSource.maxDistance = 500f;
            AudioDebug.Log("[AudioManager] 2D audio - spatial blend = 0");
        }
        
        // Start playing
        sfxSource.Play();

        // // Only auto-destroy if not looping
        // if (!loop)
        // {
        //     Destroy(sfxObject, clip.length / Mathf.Abs(sfxSource.pitch));
        // }
        
        AudioDebug.Log($"[AudioManager] SFX '{soundName}' playing at {spawnPosition} - spatialBlend={sfxSource.spatialBlend}, minDist={sfxSource.minDistance}, maxDist={sfxSource.maxDistance}");
    }

    /// <summary>
    /// A position to give AudioEventManager.PlaySFX. There (0, 0, 0) means no position, so to play exactly at the
    /// world's origin this moves it by a tenth of a millimetre.
    /// </summary>
    internal static Vector3 ExactPosition(Vector3 position)
        => position == Vector3.zero ? new Vector3(0f, 0.0001f, 0f) : position;

    /// <summary>
    /// A 3D sound that isn't attached or given a position comes from the AudioManager. If that is further from the
    /// listener than the sound's max distance nothing is heard, so say why.
    /// </summary>
    private void WarnIfOutOfRange(string soundName, float spatialBlend, float maxDistance)
    {
        if (spatialBlend < 1f) return;
        AudioListener listener = FindAnyObjectByType<AudioListener>();
        if (listener == null || Vector3.Distance(listener.transform.position, transform.position) < maxDistance) return;
        AudioDebug.LogUsageWarning($"[AudioManager] '{soundName}' can't be heard: it is 3D with nothing to play from, so it plays at the AudioManager, which is further away than its Max Distance ({maxDistance}). Attach it, give it a position, or set its Spatial Blend to 0.");
    }

    private IEnumerator PlaySoundEffectDelayed(float delay, AudioClip clip, float volume, float pitch, bool randomizePitch, float pitchRange, float spatialBlend, bool loop, SoundPlace place, float minDist, float maxDist, string eventName)
    {
        AudioDebug.Log($"[AudioManager] Delaying SFX '{(clip != null ? clip.name : "null")}' for {delay}s");

        // Count down by hand so pausing SFX holds it. One asked for while SFX are already paused (e.g. a
        // menu sound) counts down as normal, just as an undelayed one plays straight away.
        bool ignorePause = allSFXPaused;
        bool attached = place.IsObject && !place.IsMissing;
        Vector3 position = default;
        float remaining = delay;
        while (true)
        {
            if (attached && !place.IsMissing) position = place.Position;
            if (!allSFXPaused) ignorePause = false;
            if (!allSFXPaused || ignorePause)
            {
                if (remaining <= 0f) break;
                remaining -= Time.deltaTime;
            }
            yield return null;
        }

        // The object went away during the delay: a loop has nothing to belong to, a one-shot plays where it was
        if (attached && place.IsMissing)
        {
            if (loop) yield break;
            place = SoundPlace.At(position);
        }

        // Remove this coroutine from tracking list
        delayedSFXCoroutines.RemoveAll(c => c == null);

        AudioDebug.Log($"[AudioManager] Executing delayed SFX '{(clip != null ? clip.name : "null")}'");
        PlaySoundEffectImmediate(clip, volume, pitch, randomizePitch, pitchRange, spatialBlend, loop, place, minDist, maxDist, eventName);
    }

    
    // --------------------------------------------------------------
    // Additional convenience methods for SFX 
    
    // Method to cancel all delayed SFX - this is useful for cleanup or resetting
    public void CancelAllDelayedSFX()
    {
        foreach (var coroutine in delayedSFXCoroutines)
        {
            if (coroutine != null)
            {
                StopCoroutine(coroutine);
            }
        }
        delayedSFXCoroutines.Clear();
        AudioDebug.Log("[AudioManager] Cancelled all delayed SFX");
    }

    // Method to stop all looped SFX using AudioSourceType
    public void StopAllLoopedSFX()
    {
        // Find all AudioSourceType components and filter for SFX
#if UNITY_6000_4_OR_NEWER
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>();
#else
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>(FindObjectsSortMode.None);
#endif
        int stoppedCount = 0;
        
        foreach (var audioType in allAudioTypes)
        {
            // Check if it's SFX type and is looping
            if (audioType.AudioType == AudioType.SFX)
            {
                AudioSource source = audioType.GetComponent<AudioSource>();
                if (source != null && source.loop)
                {
                    AudioDebug.Log($"[AudioManager] Stopping looped SFX: {audioType.gameObject.name}");
                    Destroy(audioType.gameObject);
                    stoppedCount++;
                }
            }
        }
        
        AudioDebug.Log($"[AudioManager] Stopped {stoppedCount} looped SFX");
    }

    // Method to stop ALL SFX (looped and non-looped)
    public void StopAllSFX()
    {
#if UNITY_6000_4_OR_NEWER
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>();
#else
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>(FindObjectsSortMode.None);
#endif
        int stoppedCount = 0;
    
        foreach (var audioType in allAudioTypes)
        {
            if (audioType.AudioType == AudioType.SFX)
            {
                AudioDebug.Log($"[AudioManager] Stopping SFX: {audioType.gameObject.name}");
                Destroy(audioType.gameObject);
                stoppedCount++;
            }
        }
    
        // Reset pause state since no SFX are playing
        allSFXPaused = false;
    
        AudioDebug.Log($"[AudioManager] Stopped {stoppedCount} SFX total (reset pause state)");
    }

    // Method to pause/resume all SFX
    public void PauseAllSFX(bool pause)
    {
#if UNITY_6000_4_OR_NEWER
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>();
#else
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>(FindObjectsSortMode.None);
#endif
        int affectedCount = 0;
    
        foreach (var audioType in allAudioTypes)
        {
            if (audioType.AudioType == AudioType.SFX)
            {
                AudioSource source = audioType.GetComponent<AudioSource>();
                if (source != null)
                {
                    if (pause)
                    {
                        source.Pause();
                    }
                    else
                    {
                        // AutoDestroyAudioSource removes it when it finishes
                        source.UnPause();
                    }
                    affectedCount++;
                }
            }
        }
    
        allSFXPaused = pause;
    
        string action = pause ? "Paused" : "Resumed";
        AudioDebug.Log($"[AudioManager] {action} {affectedCount} SFX (state: {allSFXPaused})");
    }
    // toggle method for pausing/resuming all SFX
    public void TogglePauseAllSFX()
    {
        PauseAllSFX(!allSFXPaused);
    }

    // Get count of active SFX
    public int GetActiveSFXCount()
    {
#if UNITY_6000_4_OR_NEWER
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>();
#else
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>(FindObjectsSortMode.None);
#endif
        int count = 0;
        
        foreach (var audioType in allAudioTypes)
        {
            if (audioType.AudioType == AudioType.SFX)
            {
                AudioSource source = audioType.GetComponent<AudioSource>();
                if (source != null && source.isPlaying)
                {
                    count++;
                }
            }
        }
        
        return count;
    }

    // Get all active SFX names (for debugging)
    public string[] GetActiveSFXNames()
    {
#if UNITY_6000_4_OR_NEWER
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>();
#else
        AudioSourceType[] allAudioTypes = FindObjectsByType<AudioSourceType>(FindObjectsSortMode.None);
#endif
        var activeSFXNames = new System.Collections.Generic.List<string>();
        
        foreach (var audioType in allAudioTypes)
        {
            if (audioType.AudioType == AudioType.SFX)
            {
                AudioSource source = audioType.GetComponent<AudioSource>();
                if (source != null && source.isPlaying)
                {
                    activeSFXNames.Add(audioType.gameObject.name);
                }
            }
        }
        
        return activeSFXNames.ToArray();
    }
    
    
    #endregion
    
    
    
    //---------------------------------------------------------- 
    // TRACK STATE MANAGEMENT & UPDATES
    
    #region Parameter Updates and Track State Management

        private void LateUpdate()
    {
        if (Instance != this) return;

        // Update parameters for all track types during fading states
        UpdateTrackParameters(AudioTrackType.BGM);
        UpdateTrackParameters(AudioTrackType.Ambient);
        UpdateTrackParameters(AudioTrackType.Dialogue);
        UpdateTrackParameters(AudioTrackType.Aux1);
        UpdateTrackParameters(AudioTrackType.Aux2);
    }
    
    private void UpdateTrackParameters(AudioTrackType trackType)
    {
        AudioTrack track = GetTrackByType(trackType);
        AudioTrackParamters trackParams = GetTrackParameters(trackType);
    
        if (track == null || trackParams == null) return;
        
        trackParams.trackState = track.currentState;
        // trackParams.clipProgress = track.GetComponent<AudioSource>().time;
        // trackParams.clipLength = currentSource.clip != null ? currentSource.clip.length : 0f;
        // trackParams.clipPercent = trackParams.clipLength > 0f ? (trackParams.clipProgress / trackParams.clipLength) * 100f : 0f;
    
        AudioSource currentSource;
        
        // Handle fadeinout and crossfade separately - to decide between cue for crossfade or outgoing for fadein/out
        if (track.currentState == AudioTrackState.Crossfading)
        {
            currentSource = track.mainSource ? track.mainSource : track.cueSource;
        }
        else
        {
            currentSource = track.mainSource ? track.mainSource : track.outgoingSource;
        }
    
        if (currentSource == null)
        {
            // Only warn if the track is supposed to be playing
            if (track.currentState != AudioTrackState.Stopped)
            {
                AudioDebug.LogWarning($"No active audio source found for {trackType} track.");
            }
            return;
        }
        
        trackParams.clipProgress = float.Parse(currentSource.time.ToString("F3"));
        trackParams.clipLength = currentSource.clip != null ? float.Parse(currentSource.clip.length.ToString("F3")) : 0f;
        trackParams.clipPercent = trackParams.clipLength > 0f ? float.Parse(((trackParams.clipProgress / trackParams.clipLength) * 100f).ToString("F1")) : 0f;

    
        // Update the track parameters based on the current audio source when fading or crossfading
        if (track.currentState == AudioTrackState.FadingIn || 
            track.currentState == AudioTrackState.FadingOut || 
            track.currentState == AudioTrackState.Crossfading ||
            track.currentState == AudioTrackState.AdjustingParameters ||
            track.currentState == AudioTrackState.FadeToPause ||
            track.currentState == AudioTrackState.FadeFromPause)
        {
            trackParams.trackState = track.currentState;
            trackParams.attachedTo = AudioFollow.TargetOf(currentSource);
            trackParams.volume = AudioTrack.GetVolume(currentSource);
            trackParams.pitch = currentSource.pitch;
            trackParams.spatialBlend = currentSource.spatialBlend;
            trackParams.loop = AudioTrack.IsSourceLooping(currentSource);
            trackParams.trackName = currentSource.clip != null ? currentSource.clip.name : "No Clip";
        
            // Remove "(Clone)" from the track name if it exists
            if (trackParams.trackName.Contains("(Clone)"))
            {
                trackParams.trackName = trackParams.trackName.Replace("(Clone)", "").Trim();
            }
        } 
    }

    #endregion
 
}