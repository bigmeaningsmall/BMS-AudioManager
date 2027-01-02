using UnityEngine;

/// <summary>
/// Where a sound plays: an object it follows, a point in the world, or the AudioManager when neither is given. Plus how
/// far from there it is moved. Every copy of a sound (loops, crossfades, stems, levels) is given the same place.
/// </summary>
public readonly struct SoundPlace
{
    private enum Kind { AudioManager, Object, Point }

    private readonly Kind kind;
    private readonly Transform target;
    private readonly Vector3 point;
    private readonly Vector3 offset;    // metres, turning with the object
    private readonly Vector3 random;    // metres, in the world's directions

    private SoundPlace(Kind kind, Transform target, Vector3 point, Vector3 offset, Vector3 random)
    {
        this.kind = kind;
        this.target = target;
        this.point = point;
        this.offset = offset;
        this.random = random;
    }

    /// <summary>At an object, following it. Null is the AudioManager.</summary>
    public static SoundPlace At(Transform target)
        => new SoundPlace(ReferenceEquals(target, null) ? Kind.AudioManager : Kind.Object, target, default, default, default);

    /// <summary>At a point in the world, staying there.</summary>
    public static SoundPlace At(Vector3 point) => new SoundPlace(Kind.Point, null, point, default, default);

    public static implicit operator SoundPlace(Transform target) => At(target);

    /// <summary>The same place, moved.</summary>
    /// <param name="offset">Metres to the right, up and forward. Turns with the object.</param>
    /// <param name="random">Metres in the world's directions, e.g. from RandomOffset.</param>
    public SoundPlace Moved(Vector3 offset, Vector3 random = default) => new SoundPlace(kind, target, point, offset, random);

    /// <summary>The same place, moved as the definition asks. Picks a new random position each time.</summary>
    internal SoundPlace Moved(SoundDefinition def)
        => Moved(def.positionOffset, def.NextRandomOffset());

    /// <summary>The same offsets, from an object.</summary>
    internal SoundPlace From(Transform target) => At(target).Moved(offset, random);

    /// <summary>Not given an object or a point, so it plays from the AudioManager.</summary>
    public bool IsNone => kind == Kind.AudioManager;
    public bool IsObject => kind == Kind.Object;
    public bool IsPoint => kind == Kind.Point;
    public bool IsMoved => offset != Vector3.zero || random != Vector3.zero;

    /// <summary>It was given an object that no longer exists.</summary>
    public bool IsMissing => kind == Kind.Object && target == null;

    /// <summary>The object it follows, or null.</summary>
    public Transform Target => target;

    /// <summary>Where that is now. Meaningless for IsNone and IsMissing.</summary>
    public Vector3 Position => kind == Kind.Object
        ? target.position + target.rotation * offset + random
        : point + offset + random;

    /// <summary>At the same object or point, however far each is moved from it.</summary>
    public bool IsSameSpot(SoundPlace other)
        => kind == other.kind && ReferenceEquals(target, other.target) && point.Equals(other.point);

    internal bool IsExactly(SoundPlace other)
        => IsSameSpot(other) && offset.Equals(other.offset) && random.Equals(other.random);

    /// <summary>A random spot within a radius, spread evenly.</summary>
    /// <param name="minRadius">No closer than this.</param>
    /// <param name="flat">Keep it level: a ring rather than a sphere.</param>
    public static Vector3 RandomOffset(float radius, float minRadius = 0f, bool flat = false)
    {
        if (radius <= 0f) return Vector3.zero;
        float inner = Mathf.Clamp01(minRadius / radius);
        if (flat)
        {
            float angle = Random.Range(0f, 2f * Mathf.PI);
            float distance = radius * Mathf.Sqrt(Mathf.Lerp(inner * inner, 1f, Random.value));
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * distance;
        }
        return Random.onUnitSphere * (radius * Mathf.Pow(Mathf.Lerp(inner * inner * inner, 1f, Random.value), 1f / 3f));
    }
}
