using UnityEngine;

/// <summary>
/// Keeps a sound in its place: following an object without being its child, so destroying the object doesn't cut the
/// sound off, or staying at a point in the world even if the AudioManager moves. When the object is destroyed or
/// deactivated the sound is left where it was: one-shots finish there, and looping sounds end with their object.
/// Added by AudioTrack and AudioManager to sounds that are attached or given a position.
/// </summary>
[DefaultExecutionOrder(1000)] // after whatever moves the target this frame
public class AudioFollow : MonoBehaviour
{
    private SoundPlace place;
    private bool hasRigidbody;
    private bool endLoop;
    private AudioSource source;

    /// <summary>Where a source is playing, to give to a copy of it.</summary>
    public static SoundPlace PlaceOf(AudioSource source)
        => source != null && source.TryGetComponent(out AudioFollow follow) ? follow.place : default;

    /// <summary>What a source is attached to, or null.</summary>
    public static Transform TargetOf(AudioSource source) => PlaceOf(source).Target;

    /// <summary>True when a source was attached to something that has since been destroyed or deactivated.</summary>
    public static bool HasLostTarget(AudioSource source)
        => source != null && source.TryGetComponent(out AudioFollow follow) && follow.enabled && follow.Lost;

    /// <summary>True for a reference to an object that no longer exists. False for a plain null (not attached).</summary>
    public static bool IsMissing(Transform transform) => !ReferenceEquals(transform, null) && transform == null;

    /// <summary>Put a source in a place, or let go of it with null.</summary>
    /// <param name="endLoop">Destroy the source when it loops and the target is lost. Tracks handle this themselves.</param>
    public static void Attach(AudioSource source, SoundPlace place, bool endLoop = false)
    {
        bool exists = source.TryGetComponent(out AudioFollow follow);
        if (place.IsNone || place.IsMissing)
        {
            if (exists)
            {
                follow.place = default;
                follow.enabled = false;
            }
            return;
        }

        if (!exists) follow = source.gameObject.AddComponent<AudioFollow>();
        else if (follow.enabled && follow.place.IsExactly(place)) return;

        follow.source = source;
        follow.place = place;
        follow.endLoop = endLoop;
        follow.enabled = true;

        // Doppler comes from the source's speed. Physics objects move in fixed steps, so measure them there.
        follow.hasRigidbody = place.IsObject && place.Target.GetComponentInParent<Rigidbody>() != null;
        source.velocityUpdateMode = follow.hasRigidbody ? AudioVelocityUpdateMode.Fixed : AudioVelocityUpdateMode.Dynamic;
        follow.transform.position = place.Position;
    }

    private bool Lost => place.IsObject && (place.IsMissing || !place.Target.gameObject.activeInHierarchy);

    private void FixedUpdate()
    {
        if (hasRigidbody && !place.IsMissing) transform.position = place.Position;
    }

    private void LateUpdate()
    {
        if (Lost)
        {
            if (endLoop && source.loop) Destroy(gameObject);
        }
        else if (!hasRigidbody)
        {
            transform.position = place.Position;
        }
    }
}
