using System.Numerics;
using System.Runtime.InteropServices;

namespace Else;

/// <summary>A thread-affine simulation. Instances created manually are stepped by their caller.</summary>
public sealed partial class PhysicsWorld2D : IDisposable
{
    private readonly Thread _owner = Thread.CurrentThread;
    private readonly IPhysicsSolver2D _solver;
    private readonly bool _automaticallyStepped;
    private readonly int _substeps;
    private readonly Dictionary<ulong, PhysicsBody2D> _bodies = [];
    private readonly Dictionary<ulong, PhysicsShape2D> _shapes = [];
    private readonly Dictionary<ulong, PhysicsShape2D> _retired = [];
    private readonly HashSet<PhysicsShape2D> _sensors = [];
    private readonly List<PhysicsEvent2D> _events = [];
    private bool _disposed;
    private bool _stepping;

    public PhysicsWorld2D(PhysicsSettings2D? settings = null) : this(settings ?? new(), false, null) { }

    internal PhysicsWorld2D(PhysicsSettings2D settings, bool automaticallyStepped, Func<PhysicsSettings2D, IPhysicsSolver2D>? factory)
    {
        PhysicsValidation.Finite(settings.Gravity);
        if (settings.Substeps is < 1 or > 64) throw new ArgumentOutOfRangeException(nameof(settings), "Use 1–64 substeps.");
        _substeps = settings.Substeps;
        _automaticallyStepped = automaticallyStepped;
        LastEvents = _events.AsReadOnly();
        _solver = factory is null ? new Box2DSolver2D(settings) : factory(settings);
    }

    public Vector2 Gravity
    {
        get { CheckAccess(); return _solver.Gravity; }
        set { CheckAccess(); PhysicsValidation.Finite(value); _solver.Gravity = value; }
    }
    public int Substeps => _substeps;
    public int BodyCount { get { CheckAccess(); return _bodies.Count; } }
    public int ShapeCount { get { CheckAccess(); return _shapes.Count; } }
    public ulong StepCount { get; private set; }
    public bool DebugEnabled { get; set; }
    public bool DebugBounds { get; set; }
    public IReadOnlyList<PhysicsEvent2D> LastEvents { get; }

    /// <summary>Reports each native shape pair after stepping and pose synchronization.</summary>
    public event Action<PhysicsEvent2D>? Event;

    public PhysicsBody2D CreateBody(BodyDefinition2D definition) => CreateBody(definition, null);

    internal PhysicsBody2D CreateBody(BodyDefinition2D definition, GameObject? gameObject)
    {
        CheckAccess();
        definition.Validate();
        ulong key = _solver.CreateBody(definition);
        try
        {
            var body = new PhysicsBody2D(this, key, definition, gameObject);
            _bodies.Add(key, body);
            return body;
        }
        catch { _solver.DestroyBody(key); throw; }
    }

    public void DestroyBody(PhysicsBody2D body)
    {
        CheckBody(body);
        _solver.DestroyBody(body.Key);
        _bodies.Remove(body.Key);
        foreach (var shape in body.MutableShapes) Invalidate(shape);
        body.MutableShapes.Clear();
        body.Detach();
    }

    internal PhysicsShape2D AddShape(PhysicsBody2D body, ShapeGeometry2D geometry, ShapeSettings2D settings, Collider2D? collider)
    {
        CheckBody(body);
        geometry.Validate();
        settings.Validate();
        if (body.Type == BodyType2D.Dynamic && geometry.Kind == ShapeKind2D.Segment)
            throw new ArgumentException("Segments require a static or kinematic body.", nameof(geometry));
        if (!geometry.Points.IsEmpty) geometry = geometry with { Points = geometry.Points.ToArray() };

        ulong key = _solver.CreateShape(body.Key, geometry, settings);
        try
        {
            if (_retired.ContainsKey(key))
                throw new InvalidOperationException("A solver shape identifier was recycled before pending events could be captured. Step the simulation before creating more shapes.");
            var shape = new PhysicsShape2D(body, key, geometry, settings, collider);
            _shapes.Add(key, shape);
            try
            {
                body.MutableShapes.Add(shape);
                if (settings.IsSensor) _sensors.Add(shape);
            }
            catch { body.MutableShapes.Remove(shape); _shapes.Remove(key); throw; }
            return shape;
        }
        catch { _solver.DestroyShape(key); throw; }
    }

    public void DestroyShape(PhysicsShape2D shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        CheckBody(shape.Body);
        if (!shape.IsAlive) throw new InvalidOperationException("The physics shape has been destroyed.");
        _solver.DestroyShape(shape.Key);
        shape.Body.MutableShapes.Remove(shape);
        Invalidate(shape);
    }

    private void Invalidate(PhysicsShape2D shape)
    {
        _shapes.Remove(shape.Key);
        _retired[shape.Key] = shape;
        if (shape.Settings.IsSensor) _sensors.Remove(shape);
        shape.Detach();
    }

    internal IPhysicsSolver2D Access(PhysicsBody2D body)
    {
        CheckBody(body);
        return _solver;
    }

    private void CheckBody(PhysicsBody2D body)
    {
        ArgumentNullException.ThrowIfNull(body);
        CheckAccess();
        if (!ReferenceEquals(body.World, this)) throw new ArgumentException("The body belongs to another physics world.", nameof(body));
        if (!body.IsAlive) throw new InvalidOperationException("The physics body has been destroyed.");
    }

    private void CheckAccess()
    {
        if (!ReferenceEquals(_owner, Thread.CurrentThread))
            throw new InvalidOperationException("Use physics on the simulation's owning thread.");
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Step(float seconds)
    {
        if (_automaticallyStepped) throw new InvalidOperationException("The owning World steps this simulation.");
        Advance(seconds, null);
    }

    internal void Advance(float seconds, Action? synchronize)
    {
        CheckAccess();
        PhysicsValidation.Nonnegative(seconds);
        if (seconds / _substeps <= 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (_stepping) throw new InvalidOperationException("Physics steps cannot be nested.");
        _stepping = true;
        try
        {
            _solver.Step(seconds, _substeps);
            StepCount++;
            _events.Clear();
            foreach (var item in _solver.Events)
            {
                if (Resolve(item.A) is { } a && Resolve(item.B) is { } b)
                    _events.Add(new(item.Kind, a, b, item.Point, item.Normal, item.Speed));
            }
            _retired.Clear();
            synchronize?.Invoke();
            foreach (var item in _events) Event?.Invoke(item);
        }
        finally { _stepping = false; }

        PhysicsShape2D? Resolve(ulong key) => _shapes.GetValueOrDefault(key) ?? _retired.GetValueOrDefault(key);
    }

    public bool RaycastClosest(Vector2 start, Vector2 end, out PhysicsHit2D hit, QueryFilter2D? filter = null)
    {
        PhysicsHit2D first = default;
        var result = Raycast(start, end, new Span<PhysicsHit2D>(ref first), filter);
        hit = first;
        return result.Count != 0;
    }

    public PhysicsQueryResult2D Raycast(Vector2 start, Vector2 end, Span<PhysicsHit2D> hits, QueryFilter2D? filter = null)
    {
        PhysicsValidation.Finite(start);
        PhysicsValidation.Finite(end);
        var translation = end - start;
        PhysicsValidation.Finite(translation);
        if (translation == Vector2.Zero) throw new ArgumentException("A ray must have nonzero length.");
        return CastQuery(new(SolverQueryKind.Ray, start, translation, filter ?? new()), hits);
    }

    public PhysicsQueryResult2D ShapeCast(ShapeDefinition2D shape, Vector2 position, float rotation,
        Vector2 translation, Span<PhysicsHit2D> hits, QueryFilter2D? filter = null)
    {
        var geometry = QueryShape(shape, position, rotation);
        PhysicsValidation.Finite(translation);
        if (translation == Vector2.Zero) throw new ArgumentException("A cast must have nonzero translation.");
        return CastQuery(new(SolverQueryKind.Cast, position, translation, filter ?? new(), geometry, rotation), hits);
    }

    public PhysicsQueryResult2D OverlapBounds(Bounds2D bounds, Span<PhysicsShape2D> shapes, QueryFilter2D? filter = null)
    {
        PhysicsValidation.Finite(bounds.Min);
        PhysicsValidation.Finite(bounds.Max);
        if (bounds.Min.X > bounds.Max.X || bounds.Min.Y > bounds.Max.Y) throw new ArgumentException("Bounds are inverted.");
        return OverlapQuery(new(SolverQueryKind.Bounds, bounds.Min, bounds.Max, filter ?? new()), shapes);
    }

    public PhysicsQueryResult2D OverlapShape(ShapeDefinition2D shape, Vector2 position, float rotation,
        Span<PhysicsShape2D> shapes, QueryFilter2D? filter = null) =>
        OverlapQuery(new(SolverQueryKind.Overlap, position, default, filter ?? new(), QueryShape(shape, position, rotation), rotation), shapes);

    private static ShapeGeometry2D QueryShape(ShapeDefinition2D shape, Vector2 position, float rotation)
    {
        ArgumentNullException.ThrowIfNull(shape);
        PhysicsValidation.Finite(position);
        PhysicsValidation.Finite(rotation);
        var geometry = shape.Geometry;
        geometry.Validate();
        if (geometry.Kind == ShapeKind2D.Segment) throw new NotSupportedException("Shape queries require a solid convex shape.");
        return geometry;
    }

    private PhysicsQueryResult2D CastQuery(SolverQuery query, Span<PhysicsHit2D> destination)
    {
        CheckAccess();
        int count = 0;
        foreach (var hit in _solver.Query(query))
        {
            if (!TryQueryShape(hit.Shape, query.Filter, out var shape)) continue;
            if (count >= destination.Length) return new(count, true);
            destination[count++] = new(shape, hit.Point, hit.Normal, hit.Fraction);
        }
        return new(count, false);
    }

    private PhysicsQueryResult2D OverlapQuery(SolverQuery query, Span<PhysicsShape2D> destination)
    {
        CheckAccess();
        int count = 0;
        foreach (var hit in _solver.Query(query))
        {
            if (!TryQueryShape(hit.Shape, query.Filter, out var shape)) continue;
            if (count >= destination.Length) return new(count, true);
            destination[count++] = shape;
        }
        return new(count, false);
    }

    private bool TryQueryShape(ulong key, QueryFilter2D filter, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PhysicsShape2D? shape) =>
        _shapes.TryGetValue(key, out shape) && (filter.IncludeSensors || !shape.Settings.IsSensor);

    public void Dispose()
    {
        if (_automaticallyStepped) throw new InvalidOperationException("Dispose the owning World.");
        Close();
    }

    internal void Close()
    {
        if (_disposed) return;
        CheckAccess();
        if (_stepping) throw new InvalidOperationException("Cannot dispose during a physics step or event.");
        _disposed = true;
        _solver.Dispose();
        foreach (var shape in _shapes.Values) shape.Detach();
        foreach (var body in _bodies.Values)
        {
            body.MutableShapes.Clear();
            body.Detach();
        }
        _shapes.Clear();
        _sensors.Clear();
        _bodies.Clear();
        _retired.Clear();
        _events.Clear();
        Event = null;
    }
}
