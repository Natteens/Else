using System.Numerics;

namespace Else;

/// <summary>A fixed-step geometric capsule over the owning World's physics simulation.</summary>
public sealed class CharacterMotor2D : Component
{
    public float Radius = .4f;
    public float Height = 1.6f;
    public float MaxSlopeRadians = MathF.PI / 4;
    public float GroundSnap = .12f;
    public ulong Category = 1;
    public ulong Mask = ulong.MaxValue;
    public bool DebugEnabled;

    private bool _initialized;
    private Vector2 _position, _intent, _supportPosition;
    private float _supportRotation;
    private PhysicsBody2D? _support;
    private float _height, _radius;
    private Vector2 _desiredDisplacement;
    private float? _resizePreview;
    private bool _resizeClear;

    /// <summary>Requested velocity in meters per second. It persists until gameplay changes it.</summary>
    public Vector2 Velocity
    {
        get => _intent;
        set { PhysicsValidation.Finite(value); _intent = value; }
    }

    public Vector2 ActualVelocity { get; private set; }
    public Vector2 ResolvedVelocity { get; private set; }
    public Vector2 Position => _initialized ? _position : new(Transform.Position.X, Transform.Position.Y);
    public float CurrentHeight => _initialized ? _height : Height;
    public float CurrentRadius => _initialized ? _radius : Radius;
    public bool IsGrounded => LastMove.IsGrounded;
    public Vector2 GroundNormal => LastMove.GroundNormal;
    public Vector2 WallNormal => LastMove.WallNormal;
    public Vector2 CeilingNormal => LastMove.CeilingNormal;
    public PhysicsBody2D? Support => LastMove.Support;
    public CharacterMoveResult2D LastMove { get; private set; }

    public void Teleport(Vector2 position)
    {
        PhysicsValidation.Finite(position);
        CheckAttached();
        ValidateLayout();
        _position = position;
        Transform.Position = new(position, Transform.Position.Z);
        ClearMotion();
    }

    public bool TryResize(float height)
    {
        CheckAttached();
        var settings = Settings;
        (settings with { Height = height }).Validate();
        if (!_initialized || !IsEffectivelyActive) return false;
        _resizePreview = height;
        _resizeClear = GameObject.World.Physics.TryResizeCharacter(_position, settings, height, out var next);
        if (!_resizeClear) return false;
        _height = height;
        _position = next;
        Transform.Position = new(_position, Transform.Position.Z);
        return true;
    }

    public PhysicsQueryResult2D OverlapSensors(Span<PhysicsShape2D> sensors)
    {
        CheckAttached();
        return GameObject.World.Physics.OverlapCharacterSensors(Position, sensors, Settings);
    }

    private void CheckAttached()
    {
        if (!GameObject.World.TryGetComponent(Id, out _))
            throw new InvalidOperationException("The character motor has been removed from its world.");
    }

    private CharacterMoveSettings2D Settings => new()
    {
        Radius = CurrentRadius, Height = CurrentHeight, MaxSlopeRadians = MaxSlopeRadians,
        GroundSnap = GroundSnap, Category = Category, Mask = Mask
    };

    internal void ValidateLayout()
    {
        var pose = PhysicsTransform2D.Read(GameObject);
        if (MathF.Abs(pose.Rotation) > 1e-5f)
            throw new InvalidOperationException($"Character '{GameObject.Name}' requires an upright root.");
        foreach (var component in GameObject.Components)
            if (component is Rigidbody2D or Collider2D || component is CharacterMotor2D && !ReferenceEquals(component, this))
                throw new InvalidOperationException($"Character '{GameObject.Name}' requires one motor and no Rigidbody2D or Collider2D on its root.");
        Settings.Validate();
    }

    internal void Advance(PhysicsWorld2D physics, float seconds)
    {
        if (!_initialized)
        {
            _position = new(Transform.Position.X, Transform.Position.Y);
            _height = Height;
            _radius = Radius;
            _initialized = true;
        }

        Vector2 carry = default;
        if (_intent.Y <= 0 && LastMove.GroundShape is { IsAlive: true } && _support is { IsAlive: true, Enabled: true, Type: BodyType2D.Kinematic } support &&
            MathF.Abs(MathF.IEEERemainder(support.Rotation - _supportRotation, MathF.Tau)) < 1e-5f)
            carry = support.Position - _supportPosition;

        _desiredDisplacement = _intent * seconds;
        LastMove = physics.MoveCharacter(_position, _desiredDisplacement, Settings, carry, _intent.Y <= 0);
        _position = LastMove.Position;
        ActualVelocity = LastMove.Displacement / seconds;
        ResolvedVelocity = LastMove.ClippedMotion / seconds;
        _support = LastMove.Support;
        if (_support is { IsAlive: true, Enabled: true } current)
        {
            _supportPosition = current.Position;
            _supportRotation = current.Rotation;
        }
        Transform.Position = new(_position, Transform.Position.Z);
    }

    private void OnDisable() => ClearMotion();

    private void ClearMotion()
    {
        _support = null;
        LastMove = default;
        ActualVelocity = default;
        ResolvedVelocity = default;
        _desiredDisplacement = default;
        _resizePreview = null;
    }

    internal void DrawDiagnostics(DebugDrawCommands draw)
    {
        if (!DebugEnabled || !_initialized || !draw.Enabled) return;
        var axis = new Vector2(0, CurrentHeight * .5f - CurrentRadius);
        var feet = _position - new Vector2(0, CurrentHeight * .5f);
        var origin = _position - LastMove.Displacement;
        draw.Capsule(_position - axis, _position + axis, CurrentRadius, new(111, 220, 254));
        draw.Arrow(origin, origin + _desiredDisplacement, new(255, 170, 80));
        draw.Arrow(origin, _position, new(100, 230, 140));
        draw.Line(feet, feet - new Vector2(0, GroundSnap), new(240, 220, 108));
        draw.Arrow(feet, feet + GroundNormal * .45f, new(100, 230, 140));
        draw.Arrow(_position, _position + WallNormal * .55f, new(255, 126, 100));
        draw.Arrow(_position + axis, _position + axis + CeilingNormal * .55f, new(255, 126, 100));
        if (_support is { IsAlive: true, Enabled: true, Type: BodyType2D.Kinematic } support)
            draw.Line(feet, support.Position, new(235, 190, 255));
        if (_resizePreview is { } height)
        {
            var previewCenter = feet + new Vector2(0, height * .5f);
            var previewAxis = new Vector2(0, height * .5f - CurrentRadius);
            draw.Capsule(previewCenter - previewAxis, previewCenter + previewAxis, CurrentRadius,
                _resizeClear ? new(130, 240, 165, 150) : new(255, 120, 100, 190));
            _resizePreview = null;
        }
    }
}
