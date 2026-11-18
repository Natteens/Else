using System.Numerics;

namespace Else;

public sealed class Transform
{
    private readonly GameObject _owner;
    private readonly List<Transform> _children = [];
    private Transform? _parent;
    private Vector3 _position;
    private Quaternion _rotation = Quaternion.Identity;
    private Vector3 _scale = Vector3.One;

    internal Transform(GameObject owner)
    {
        _owner = owner;
        Children = _children.AsReadOnly();
    }

    public Vector3 Position
    {
        get { _owner.CheckAlive(); return _position; }
        set { _owner.CheckAlive(); _position = value; }
    }

    public Quaternion Rotation
    {
        get { _owner.CheckAlive(); return _rotation; }
        set
        {
            _owner.CheckAlive();
            float length = value.LengthSquared();
            if (!float.IsFinite(length) || length <= 0)
                throw new ArgumentOutOfRangeException(nameof(value));
            _rotation = Quaternion.Normalize(value);
        }
    }

    public Vector3 Scale
    {
        get { _owner.CheckAlive(); return _scale; }
        set { _owner.CheckAlive(); _scale = value; }
    }

    public IReadOnlyList<Transform> Children { get; }

    /// <summary>Changes parent while preserving this transform's local coordinates.</summary>
    public Transform? Parent
    {
        get { _owner.CheckAlive(); return _parent; }
        set
        {
            _owner.CheckAlive();
            value?._owner.CheckAlive();
            if (value is not null && value._owner.World != _owner.World)
                throw new InvalidOperationException("A parent must belong to the same world.");
            ThrowIfCycle(value);
            _owner.World.Change(() =>
            {
                if (_owner.IsDestroyed || value?._owner.IsDestroyed == true || _parent == value)
                    return;
                for (var ancestor = value; ancestor is not null; ancestor = ancestor._parent)
                    if (ancestor == this)
                        throw new InvalidOperationException("Parenting would create a transform cycle.");
                SetParent(value);
                _owner.World.RefreshActivation(_owner);
            });
        }
    }

    public Matrix4x4 LocalMatrix => ComposeLocal(Position, Rotation, Scale);

    internal static Matrix4x4 ComposeLocal(Vector3 position, Quaternion rotation, Vector3 scale) =>
        Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(position);

    internal static Quaternion NormalizeRestoredRotation(Quaternion rotation) =>
        MathF.Abs(rotation.LengthSquared() - 1) <= 1e-6f ? rotation : Quaternion.Normalize(rotation);

    public Matrix4x4 WorldMatrix
    {
        get
        {
            var matrix = LocalMatrix;
            for (var ancestor = _parent; ancestor is not null; ancestor = ancestor._parent)
                matrix *= ancestor.LocalMatrix;
            return matrix;
        }
    }

    public Vector3 WorldPosition => WorldMatrix.Translation;
    public Vector3 ToWorldPoint(Vector3 point) => Vector3.Transform(point, WorldMatrix);

    /// <summary>Converts a world-space point to local coordinates.</summary>
    /// <exception cref="InvalidOperationException">The world transform is singular.</exception>
    public Vector3 ToLocalPoint(Vector3 point)
    {
        if (!Matrix4x4.Invert(WorldMatrix, out var inverse))
            throw new InvalidOperationException("The world transform is singular.");
        return Vector3.Transform(point, inverse);
    }

    internal GameObject Owner => _owner;

    /// <summary>Rejects a parent chain that already contains this transform, before the change is queued.</summary>
    private void ThrowIfCycle(Transform? parent)
    {
        for (var ancestor = parent; ancestor is not null; ancestor = ancestor._parent)
            if (ancestor == this)
                throw new InvalidOperationException("Parenting would create a transform cycle.");
    }

    internal void SetParent(Transform? parent)
    {
        if (_parent == parent)
            return;
        _parent?._children.Remove(this);
        _parent = parent;
        _parent?._children.Add(this);
    }

    internal void RestoreLocal(Vector3 position, Quaternion rotation, Vector3 scale)
    {
        _position = position;
        _rotation = NormalizeRestoredRotation(rotation);
        _scale = scale;
    }

    internal void DetachHierarchy()
    {
        if (_parent is { } parent)
        {
            var siblings = parent._children;
            if (siblings.Count > 0 && siblings[^1] == this)
                siblings.RemoveAt(siblings.Count - 1);
            else
                siblings.Remove(this);
        }
        _parent = null;
        foreach (var child in _children)
            child._parent = null;
        _children.Clear();
    }
}
