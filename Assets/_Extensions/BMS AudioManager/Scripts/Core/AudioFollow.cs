using UnityEngine;

/// <summary>
/// Keeps a sound at a target's position without making it a child, so destroying the target doesn't cut the
/// sound off. When the target is destroyed or deactivated the sound is left where it was: one-shots finish
/// there, and looping sounds end with their target. Added by AudioTrack and AudioManager to attached sounds.
/// </summary>
[DefaultExecutionOrder(1000)] // after whatever moves the target this frame
public class AudioFollow : MonoBehaviour
{
    private Transform target;
    private bool hasRigidbody;
    private bool endLoop;
    private AudioSource source;

    /// <summary>What a source is attached to, or null.</summary>
    public static Transform TargetOf(AudioSource source)
        => source != null && source.TryGetComponent(out AudioFollow follow) ? follow.target : null;

    /// <summary>True when a source was attached to something that has since been destroyed or deactivated.</summary>
    public static bool HasLostTarget(AudioSource source)
        => source != null && source.TryGetComponent(out AudioFollow follow) && follow.enabled && follow.Lost;

    /// <summary>True for a reference to an object that no longer exists. False for a plain null (not attached).</summary>
    public static bool IsMissing(Transform transform) => !ReferenceEquals(transform, null) && transform == null;

    /// <summary>Attach a source to a target, or detach it with null.</summary>
    /// <param name="endLoop">Destroy the source when it loops and the target is lost. Tracks handle this themselves.</param>
    public static void Attach(AudioSource source, Transform target, bool endLoop = false)
    {
        bool exists = source.TryGetComponent(out AudioFollow follow);
        if (target == null)
        {
            if (exists) follow.enabled = false;
            return;
        }

        if (!exists) follow = source.gameObject.AddComponent<AudioFollow>();
        else if (follow.enabled && follow.target == target) return;

        follow.source = source;
        follow.target = target;
        follow.endLoop = endLoop;
        follow.enabled = true;

        // Doppler comes from the source's speed. Physics objects move in fixed steps, so measure them there.
        follow.hasRigidbody = target.GetComponentInParent<Rigidbody>() != null;
        source.velocityUpdateMode = follow.hasRigidbody ? AudioVelocityUpdateMode.Fixed : AudioVelocityUpdateMode.Dynamic;
        follow.transform.position = target.position;
    }

    private bool Lost => target == null || !target.gameObject.activeInHierarchy;

    private void FixedUpdate()
    {
        if (hasRigidbody && target != null) transform.position = target.position;
    }

    private void LateUpdate()
    {
        if (Lost)
        {
            if (endLoop && source.loop) Destroy(gameObject);
        }
        else if (!hasRigidbody)
        {
            transform.position = target.position;
        }
    }
}
