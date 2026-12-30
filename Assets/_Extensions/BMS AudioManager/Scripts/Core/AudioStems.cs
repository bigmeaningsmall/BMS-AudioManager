using UnityEngine;

/// <summary>
/// Added by AudioTrack to the source that stands in for a playing Stem Set. The track controls that one
/// source as usual, and the StemPlayer behind it applies the same to every stem.
/// </summary>
public class AudioStems : MonoBehaviour
{
    internal StemPlayer Player { get; set; }

    // LateUpdate so this frame's fades have already been applied.
    private void LateUpdate() => Player?.Tick();

    // Null after a loop, when the player has moved on to the next copy.
    private void OnDestroy() => Player?.Dispose();
}
