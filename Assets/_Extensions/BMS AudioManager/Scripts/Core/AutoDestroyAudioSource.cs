using UnityEngine;

public class AutoDestroyAudioSource : MonoBehaviour
{
    private AudioSource audioSource;
    
    void Start()
    {
        audioSource = GetComponent<AudioSource>();
    }
    
    void Update()
    {
        // Audio is not playing, and that isn't because it is paused (all SFX, or the whole audio system -
        // isPlaying is false for both)
        if (audioSource != null && 
            !AudioListener.pause &&
            !audioSource.isPlaying && 
            AudioManager.Instance != null && 
            !AudioManager.Instance.AllSFXPaused)
        {
            Destroy(gameObject);
        }
    }
}