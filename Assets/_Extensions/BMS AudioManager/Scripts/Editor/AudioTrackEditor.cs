#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(AudioTrack))]
public class AudioTrackEditor : Editor
{
    private Texture2D waveformTexture;
    private bool showWaveform = true;
    private const int WAVEFORM_WIDTH = 400;
    private const int WAVEFORM_HEIGHT = 100;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        AudioTrack track = (AudioTrack)target;

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("DEBUG INFO", EditorStyles.boldLabel);

        // Static source info (always visible)
        DrawSourceInfo(track);

        if (!Application.isPlaying) 
        {
            EditorGUILayout.HelpBox("Live visualization available during play mode", MessageType.Info);
            return;
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("LIVE AUDIO VISUALIZATION", EditorStyles.boldLabel);

        DrawIntensity(track);
        DrawStems(track);
        DrawDistortion(track);
        DrawFilter(track);
        DrawDelay(track);
        DrawReverb(track);

        // Dynamic progress and volume displays
        DrawLiveAudioInfo(track);

        // Waveform display
        DrawWaveformSection(track);

        // Keep updating during play
        if (Application.isPlaying)
        {
            Repaint();
        }
    }

    // The playing intensity set, with a button per level for trying them out
    private void DrawIntensity(AudioTrack track)
    {
        IntensitySet set = track.IntensitySet;
        if (set == null) return;

        EditorGUILayout.LabelField($"Intensity: {set.name}", EditorStyles.boldLabel);
        for (int i = 0; i < set.LevelCount; i++)
        {
            SoundDefinition def = set.GetLevel(i);
            if (def == null) continue;
            GUI.color = i == track.IntensityLevel ? Color.green : Color.white;
            if (GUILayout.Button($"{i}: {def.name}")) track.SetIntensity(i);
        }
        GUI.color = Color.white;
        EditorGUILayout.Space(5);
    }

    // The playing stem set, with a button per level and a slider per stem for trying mixes out
    private void DrawStems(AudioTrack track)
    {
        StemSet set = track.StemSet;
        if (set == null) return;

        EditorGUILayout.LabelField($"Stems: {set.name}", EditorStyles.boldLabel);
        for (int i = 0; i < set.LevelCount; i++)
        {
            GUI.color = i == track.IntensityLevel ? Color.green : Color.white;
            if (GUILayout.Button($"{i}: {set.levels[i]}")) track.SetIntensity(i);
        }
        GUI.color = Color.white;

        for (int i = 0; i < set.StemCount; i++)
        {
            if (set.stems[i].clip == null) continue;
            string stem = set.stems[i].name;
            float wanted = track.GetStem(stem);
            float changed = EditorGUILayout.Slider($"{stem}  (now {track.GetStemNow(stem):F2})", wanted, 0f, 1f);
            if (!Mathf.Approximately(changed, wanted)) track.SetStem(stem, changed, 0f);
        }
        EditorGUILayout.Space(5);
    }

    // The track's filter, for finding cutoffs by ear. The sliders move in octaves, as the sweeps do.
    private void DrawFilter(AudioTrack track)
    {
        EditorGUILayout.LabelField("Filter", EditorStyles.boldLabel);
        float low = CutoffSlider("Low Pass", track.LowPass);
        float high = CutoffSlider("High Pass", track.HighPass);
        if (low >= 0f || high >= 0f) track.SetFilter(low, high);
        if (GUILayout.Button("Clear Filter")) track.SetFilter(AudioTrackFilter.OPEN_LOW_PASS, AudioTrackFilter.OPEN_HIGH_PASS, 0.5f);
        EditorGUILayout.Space(5);
    }

    // The track's distortion, for finding settings by ear
    private void DrawDistortion(AudioTrack track)
    {
        EditorGUILayout.LabelField("Distortion", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float mix = EditorGUILayout.Slider("Mix", track.DistortionMix, 0f, 1f);
        float drive = EditorGUILayout.Slider("Drive", track.DistortionDrive, 0f, 1f);
        if (EditorGUI.EndChangeCheck()) track.SetDistortion(mix, drive);
        if (GUILayout.Button("Clear Distortion")) track.SetDistortion(0f, fadeDuration: 0.5f);
        EditorGUILayout.Space(5);
    }

    // The track's delay, for finding settings by ear
    private void DrawDelay(AudioTrack track)
    {
        EditorGUILayout.LabelField("Delay", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float mix = EditorGUILayout.Slider("Mix", track.DelayMix, 0f, 1f);
        float time = EditorGUILayout.Slider("Time (seconds)", track.DelayTime, AudioTrackDelay.MIN_TIME, AudioTrackDelay.MAX_TIME);
        float feedback = EditorGUILayout.Slider("Feedback", track.DelayFeedback, 0f, AudioTrackDelay.MAX_FEEDBACK);
        if (EditorGUI.EndChangeCheck()) track.SetDelay(mix, time, feedback);
        if (GUILayout.Button("Clear Delay")) track.SetDelay(0f, fadeDuration: 0.5f);
        EditorGUILayout.Space(5);
    }

    // The track's reverb, for finding settings by ear
    private void DrawReverb(AudioTrack track)
    {
        EditorGUILayout.LabelField("Reverb", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float mix = EditorGUILayout.Slider("Mix", track.ReverbMix, 0f, 1f);
        float decay = EditorGUILayout.Slider("Decay (seconds)", track.ReverbDecay, AudioTrackReverb.MIN_DECAY, AudioTrackReverb.MAX_DECAY);
        if (EditorGUI.EndChangeCheck()) track.SetReverb(mix, decay);
        if (GUILayout.Button("Clear Reverb")) track.SetReverb(0f, fadeDuration: 0.5f);
        EditorGUILayout.Space(5);
    }

    // The new cutoff, or -1 when it wasn't moved
    private static float CutoffSlider(string label, float cutoff)
    {
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.PrefixLabel($"{label}  {cutoff:F0} Hz");
        float octaves = GUILayout.HorizontalSlider(Mathf.Log(cutoff, 2f), Mathf.Log(AudioTrackFilter.OPEN_HIGH_PASS, 2f), Mathf.Log(AudioTrackFilter.OPEN_LOW_PASS, 2f));
        EditorGUILayout.EndHorizontal();
        return EditorGUI.EndChangeCheck() ? Mathf.Pow(2f, octaves) : -1f;
    }

    private void DrawSourceInfo(AudioTrack track)
    {
        GUI.color = Color.white;
        EditorGUILayout.LabelField($"Current State: {track.CurrentState}");
        
        // Main Source
        GUI.color = track.MainSource != null ? Color.green : Color.red;
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Main Source:", EditorStyles.boldLabel);
        if (track.MainSource != null)
        {
            EditorGUILayout.LabelField($"Vol: {track.MainSource.volume:F2} | Pitch: {track.MainSource.pitch:F2} | Playing: {track.MainSource.isPlaying}");
        }
        else
        {
            EditorGUILayout.LabelField("NULL");
        }
        EditorGUILayout.EndHorizontal();

        // Cue Source
        GUI.color = track.CueSource != null ? Color.yellow : Color.red;
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Cue Source:", EditorStyles.boldLabel);
        if (track.CueSource != null)
        {
            EditorGUILayout.LabelField($"Vol: {track.CueSource.volume:F2} | Pitch: {track.CueSource.pitch:F2} | Playing: {track.CueSource.isPlaying}");
        }
        else
        {
            EditorGUILayout.LabelField("NULL");
        }
        EditorGUILayout.EndHorizontal();

        // Outgoing Source
        GUI.color = track.OutgoingSource != null ? Color.cyan : Color.red;
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Outgoing Source:", EditorStyles.boldLabel);
        if (track.OutgoingSource != null)
        {
            EditorGUILayout.LabelField($"Vol: {track.OutgoingSource.volume:F2} | Pitch: {track.OutgoingSource.pitch:F2} | Playing: {track.OutgoingSource.isPlaying}");
        }
        else
        {
            EditorGUILayout.LabelField("NULL");
        }
        EditorGUILayout.EndHorizontal();

        // Loop tail - the previous copy of a cued loop, playing out its ending
        AudioLoopCue loopCue = track.MainLoopCue;
        if (loopCue != null)
        {
            AudioSource tail = loopCue.Tail;
            GUI.color = tail != null ? Color.magenta : Color.gray;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Loop Tail:", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(tail != null
                ? $"Vol: {tail.volume:F2} | {tail.clip.length - tail.time:F1}s left"
                : "Waiting for cue");
            EditorGUILayout.EndHorizontal();
        }

        GUI.color = Color.white;

    }

    private void DrawLiveAudioInfo(AudioTrack track)
    {
        bool hasAnySources = false;

        // Volume and Pitch sliders for active sources - with null checks
        if (track.MainSource != null && track.MainSource)
        {
            hasAnySources = true;
            GUI.color = Color.green;
            EditorGUILayout.LabelField("Main Source", EditorStyles.boldLabel);
            GUI.color = Color.white;
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Volume:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.MainSource.volume, 0f, 1f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Pitch:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.MainSource.pitch, 0f, 3f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space(5);
        }

        if (track.CueSource != null && track.CueSource)
        {
            hasAnySources = true;
            GUI.color = Color.yellow;
            EditorGUILayout.LabelField("Cue Source", EditorStyles.boldLabel);
            GUI.color = Color.white;
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Volume:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.CueSource.volume, 0f, 1f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Pitch:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.CueSource.pitch, 0f, 3f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space(5);
        }

        if (track.OutgoingSource != null && track.OutgoingSource)
        {
            hasAnySources = true;
            GUI.color = Color.cyan;
            EditorGUILayout.LabelField("Outgoing Source", EditorStyles.boldLabel);
            GUI.color = Color.white;
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Volume:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.OutgoingSource.volume, 0f, 1f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Pitch:", GUILayout.Width(60));
            EditorGUILayout.Slider(track.OutgoingSource.pitch, 0f, 3f);
            EditorGUILayout.EndHorizontal();
            
            EditorGUILayout.Space(5);
        }

        if (!hasAnySources)
        {
            EditorGUILayout.HelpBox("No audio sources active", MessageType.Info);
        }

        // Progress bar for main audio
        DrawProgressBar(track);
    }

    private void DrawProgressBar(AudioTrack track)
    {
        // Find the first active source with proper null checks
        AudioSource activeSource = null;
        
        if (track.MainSource != null && track.MainSource)
            activeSource = track.MainSource;
        else if (track.CueSource != null && track.CueSource)
            activeSource = track.CueSource;
            
        if (activeSource?.clip == null) 
        {
            EditorGUILayout.LabelField("No active audio clip", EditorStyles.miniLabel);
            return;
        }

        float progress = activeSource.time / activeSource.clip.length;
        string timeText = $"{activeSource.time:F1}s / {activeSource.clip.length:F1}s";
        
        EditorGUILayout.LabelField($"Playback Progress: {timeText}");
        
        // Custom progress bar with time position
        Rect progressRect = GUILayoutUtility.GetRect(0, 20, GUILayout.ExpandWidth(true));
        EditorGUI.ProgressBar(progressRect, progress, $"{(progress * 100):F0}%");
        
        // Show clip name
        EditorGUILayout.LabelField($"Playing: {activeSource.clip.name}", EditorStyles.miniLabel);

        DrawLoopCue(track, activeSource, progressRect);
    }

    // Marks the loop cue on the progress bar, with a button to hear the loop without waiting for it
    private void DrawLoopCue(AudioTrack track, AudioSource activeSource, Rect progressRect)
    {
        float cueTime = track.MainLoopPoint;
        if (cueTime < 0f || activeSource != track.MainSource) return;

        float markerX = progressRect.x + progressRect.width * (cueTime / activeSource.clip.length);
        EditorGUI.DrawRect(new Rect(markerX - 1f, progressRect.y, 2f, progressRect.height), Color.yellow);

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField($"Loop cue at {cueTime:F1}s ({activeSource.clip.length - cueTime:F1}s before the end)", EditorStyles.miniLabel);
        if (GUILayout.Button("Skip to Loop Cue", GUILayout.Width(120)))
            activeSource.time = Mathf.Max(0f, cueTime - 3f);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawWaveformSection(AudioTrack track)
    {
        EditorGUILayout.Space();
        
        // Waveform toggle
        showWaveform = EditorGUILayout.Foldout(showWaveform, "Audio Visualization", true);
        if (!showWaveform) return;

        AudioSource activeSource = track.MainSource ?? track.CueSource;
        if (activeSource?.clip == null)
        {
            EditorGUILayout.HelpBox("No audio clip loaded", MessageType.Info);
            return;
        }

        // Check if we can access the audio data
        if (activeSource.clip.loadType != AudioClipLoadType.DecompressOnLoad)
        {
            // Show streaming-friendly visualization instead
            DrawStreamingVisualization(activeSource);
            return;
        }

        // Generate or update waveform texture for decompressed audio
        if (waveformTexture == null || waveformTexture.width != WAVEFORM_WIDTH)
        {
            GenerateWaveformTexture(activeSource.clip);
        }

        if (waveformTexture != null)
        {
            // Draw waveform
            Rect waveformRect = GUILayoutUtility.GetRect(WAVEFORM_WIDTH, WAVEFORM_HEIGHT);
            EditorGUI.DrawPreviewTexture(waveformRect, waveformTexture);
            
            // Draw playback position line
            float progress = activeSource.time / activeSource.clip.length;
            float lineX = waveformRect.x + (progress * waveformRect.width);
            
            Handles.BeginGUI();
            Handles.color = Color.red;
            Handles.DrawLine(new Vector3(lineX, waveformRect.y), new Vector3(lineX, waveformRect.y + waveformRect.height));
            Handles.EndGUI();
            
            // Show waveform info
            EditorGUILayout.LabelField($"Samples: {activeSource.clip.samples} | Frequency: {activeSource.clip.frequency}Hz", EditorStyles.miniLabel);
        }
    }

    private void DrawStreamingVisualization(AudioSource source)
    {
        EditorGUILayout.LabelField("Streaming Audio Visualization", EditorStyles.boldLabel);
        
        // Basic info
        EditorGUILayout.LabelField($"Clip: {source.clip.name}");
        EditorGUILayout.LabelField($"Length: {source.clip.length:F1}s | Channels: {source.clip.channels} | Frequency: {source.clip.frequency}Hz");
        EditorGUILayout.LabelField($"Load Type: {source.clip.loadType} (Optimized for streaming)");
        
        // Time-based progress bar
        float progress = source.time / source.clip.length;
        Rect progressRect = GUILayoutUtility.GetRect(0, 30, GUILayout.ExpandWidth(true));
        
        // Draw custom progress visualization
        EditorGUI.DrawRect(progressRect, new Color(0.2f, 0.2f, 0.2f));
        
        // Progress fill
        Rect fillRect = new Rect(progressRect.x, progressRect.y, progressRect.width * progress, progressRect.height);
        EditorGUI.DrawRect(fillRect, new Color(0.3f, 0.7f, 0.3f));
        
        // Time markers
        GUI.color = Color.white;
        GUI.Label(new Rect(progressRect.x + 5, progressRect.y + 5, 100, 20), $"{source.time:F1}s");
        GUI.Label(new Rect(progressRect.x + progressRect.width - 50, progressRect.y + 5, 50, 20), $"{source.clip.length:F1}s");
        
        // Playback status
        string status = source.isPlaying ? "▶ Playing" : "⏸ Paused";
        EditorGUILayout.LabelField($"Status: {status} | Volume: {source.volume:F2} | Pitch: {source.pitch:F2}");
        
        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "Streaming audio clips don't allow waveform generation for performance reasons.\n" +
            "This is the recommended setting for ambient audio to avoid memory issues.", 
            MessageType.Info);
    }

    private void GenerateWaveformTexture(AudioClip clip)
    {
        if (clip == null) return;

        waveformTexture = new Texture2D(WAVEFORM_WIDTH, WAVEFORM_HEIGHT, TextureFormat.RGBA32, false);
        
        // Try to get audio data with error handling
        float[] samples = null;
        try 
        {
            samples = new float[clip.samples * clip.channels];
            clip.GetData(samples, 0);
        }
        catch (System.Exception e)
        {
            AudioDebug.LogWarning($"Cannot generate waveform for {clip.name}: {e.Message}");
            
            // Create a "no data" texture
            Color[] pixels = new Color[WAVEFORM_WIDTH * WAVEFORM_HEIGHT];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = new Color(0.2f, 0.1f, 0.1f, 1f); // Dark red background
            }
            
            // Draw "NO DATA" message in the middle
            int centerX = WAVEFORM_WIDTH / 2;
            int centerY = WAVEFORM_HEIGHT / 2;
            for (int x = centerX - 30; x < centerX + 30; x++)
            {
                for (int y = centerY - 5; y < centerY + 5; y++)
                {
                    if (x >= 0 && x < WAVEFORM_WIDTH && y >= 0 && y < WAVEFORM_HEIGHT)
                    {
                        pixels[y * WAVEFORM_WIDTH + x] = Color.red;
                    }
                }
            }
            
            waveformTexture.SetPixels(pixels);
            waveformTexture.Apply();
            return;
        }

        if (samples == null || samples.Length == 0) return;
        
        // Clear texture
        Color[] wavePixels = new Color[WAVEFORM_WIDTH * WAVEFORM_HEIGHT];
        for (int i = 0; i < wavePixels.Length; i++)
        {
            wavePixels[i] = new Color(0.1f, 0.1f, 0.1f, 1f); // Dark background
        }
        
        // Draw waveform
        int samplesPerPixel = samples.Length / WAVEFORM_WIDTH;
        
        for (int x = 0; x < WAVEFORM_WIDTH; x++)
        {
            float maxSample = 0f;
            
            // Find max sample in this pixel's range
            for (int i = 0; i < samplesPerPixel && (x * samplesPerPixel + i) < samples.Length; i++)
            {
                float sample = Mathf.Abs(samples[x * samplesPerPixel + i]);
                if (sample > maxSample) maxSample = sample;
            }
            
            // Draw vertical line for this sample
            int waveHeight = Mathf.RoundToInt(maxSample * WAVEFORM_HEIGHT * 0.8f);
            int centerY = WAVEFORM_HEIGHT / 2;
            
            for (int y = centerY - waveHeight/2; y < centerY + waveHeight/2 && y >= 0 && y < WAVEFORM_HEIGHT; y++)
            {
                wavePixels[y * WAVEFORM_WIDTH + x] = Color.green;
            }
        }
        
        waveformTexture.SetPixels(wavePixels);
        waveformTexture.Apply();
    }

    private void OnSceneGUI()
    {
        AudioTrack track = (AudioTrack)target;
        
        // Use HandleUtility.GetHandleSize for proper camera-relative scaling
        float handleSize = HandleUtility.GetHandleSize(track.transform.position);
        float spacing = handleSize * 0.5f;
        
        // Scene view labels
        Vector3 labelPos = track.transform.position + Vector3.up * (handleSize * 2f);
        
        Handles.color = Color.white;
        Handles.Label(labelPos, $"Ambient Debug:\nState: {track.CurrentState}");
        labelPos += Vector3.down * (spacing * 1.5f);
        
        // Dynamic source labels
        if (track.MainSource != null)
        {
            Handles.color = Color.green;
            Handles.Label(labelPos, $"Main: Vol {track.MainSource.volume:F2} | Pitch {track.MainSource.pitch:F2}");
            labelPos += Vector3.down * spacing;
        }
        
        if (track.CueSource != null)
        {
            Handles.color = Color.yellow;
            Handles.Label(labelPos, $"Cue: Vol {track.CueSource.volume:F2} | Pitch {track.CueSource.pitch:F2}");
            labelPos += Vector3.down * spacing;
        }
        
        if (track.OutgoingSource != null)
        {
            Handles.color = Color.cyan;
            Handles.Label(labelPos, $"Out: Vol {track.OutgoingSource.volume:F2} | Pitch {track.OutgoingSource.pitch:F2}");
        }
    }

    private void OnDisable()
    {
        // Clean up texture
        if (waveformTexture != null)
        {
            DestroyImmediate(waveformTexture);
        }
    }
}
#endif