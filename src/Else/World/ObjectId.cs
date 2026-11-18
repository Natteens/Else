using System.Globalization;

namespace Else;

/// <summary>An opaque process-lifetime identity for a runtime game object or component.</summary>
public readonly struct ObjectId : IEquatable<ObjectId>
{
    private static readonly Lock AllocationGate = new();
    private static ulong _last;
    private readonly ulong _value;

    private ObjectId(ulong value) => _value = value;

    public static ObjectId None => default;

    /// <summary>Whether an identity has been assigned. Query the world to check liveness.</summary>
    public bool IsValid => _value != 0;

    internal static ObjectId Allocate()
    {
        lock (AllocationGate)
        {
            if (_last == ulong.MaxValue)
                throw new OverflowException("The process has exhausted its runtime object identities.");
            return new ObjectId(++_last);
        }
    }

    public bool Equals(ObjectId other) => _value == other._value;
    public override bool Equals(object? obj) => obj is ObjectId other && Equals(other);
    public override int GetHashCode() => _value.GetHashCode();
    public static bool operator ==(ObjectId left, ObjectId right) => left.Equals(right);
    public static bool operator !=(ObjectId left, ObjectId right) => !left.Equals(right);

    /// <summary>Returns a diagnostic representation.</summary>
    public override string ToString() => _value.ToString("X16", CultureInfo.InvariantCulture);
}
