namespace Else;

internal sealed class PhysicsComponentBinding2D(World world)
{
    private readonly Dictionary<GameObject, Entry> _entries = [];
    private readonly List<GameObject> _removed = [];

    public void Reconcile(PhysicsWorld2D physics)
    {
        foreach (var obj in world.Objects)
        {
            _entries.TryGetValue(obj, out var entry);
            Rigidbody2D? rigidbody = null;
            bool anyCollider = false;
            bool activeCollider = false;
            foreach (var component in obj.Components)
            {
                if (component is Rigidbody2D found)
                {
                    if (rigidbody is not null)
                        throw new InvalidOperationException($"Physics object '{obj.Name}' has more than one Rigidbody2D.");
                    rigidbody = found;
                }
                if (component is Collider2D collider)
                {
                    anyCollider = true;
                    activeCollider |= collider.IsEffectivelyActive;
                }
            }
            if (rigidbody is null && !anyCollider) continue;
            bool active = rigidbody?.IsEffectivelyActive ?? activeCollider;
            if (!active && entry is null) continue;
            if (entry?.Body.IsAlive == false)
            {
                Forget(entry);
                _entries.Remove(obj);
                entry = null;
                if (!active) continue;
            }

            if (!active)
            {
                entry!.Seen = true;
                RemoveObsoleteShapes(entry, obj);
                entry.Body.SetEnabled(false);
                continue;
            }

            var authored = PhysicsTransform2D.Read(obj);
            var definition = rigidbody?.Definition(authored) ?? new BodyDefinition2D { Position = authored.Position, Rotation = authored.Rotation };
            definition.Validate();
            if (entry is null)
            {
                var body = physics.CreateBody(definition, obj);
                try { _entries.Add(obj, entry = new(body)); }
                catch { body.Destroy(); throw; }
            }
            entry.Seen = true;
            RemoveObsoleteShapes(entry, obj);
            entry.Body.Configure(definition);
            entry.Body.SetEnabled(true);
            if (entry.Rigidbody != rigidbody)
            {
                if (entry.Rigidbody is { } previous) previous.Body = null;
                entry.Rigidbody = rigidbody;
                if (rigidbody is not null) entry.Body.SetInitialMotion(definition);
            }
            if (rigidbody is not null) rigidbody.Body = entry.Body;
            if (entry.Body.Type == BodyType2D.Static && !SamePose(authored, entry.Body.Pose))
                entry.Body.Solver.Teleport(entry.Body.Key, authored);

            foreach (var component in obj.Components)
            {
                if (component is not Collider2D { IsEffectivelyActive: true } collider) continue;
                var geometry = collider.Geometry;
                var settings = collider.Settings;
                if (collider.Shape is { IsAlive: true } shape &&
                    shape.Geometry.Matches(geometry) && shape.Settings == settings) continue;
                var replacement = physics.AddShape(entry.Body, geometry, settings, collider);
                collider.Shape?.DestroyIfAlive();
                collider.Shape = replacement;
            }
        }

        foreach (var (obj, entry) in _entries)
        {
            if (!entry.Seen) _removed.Add(obj);
            entry.Seen = false;
        }
        foreach (var obj in _removed)
        {
            var entry = _entries[obj];
            Forget(entry);
            if (entry.Body.IsAlive) entry.Body.Destroy();
            _entries.Remove(obj);
        }
        _removed.Clear();
    }

    private static bool SamePose(SolverPose a, SolverPose b) =>
        a.Position == b.Position && MathF.Abs(MathF.IEEERemainder(a.Rotation - b.Rotation, MathF.Tau)) < 1e-6f;

    private static void RemoveObsoleteShapes(Entry entry, GameObject obj)
    {
        var body = entry.Body;
        for (int i = body.MutableShapes.Count - 1; i >= 0; i--)
        {
            var shape = body.MutableShapes[i];
            if (shape.Collider is not { } collider) continue;
            if (obj.World.TryGetComponent(collider.Id, out var live) && ReferenceEquals(live, collider) && collider.Enabled) continue;
            collider.Shape = null;
            shape.Destroy();
        }
    }

    private static void Forget(Entry entry)
    {
        if (entry.Rigidbody is { } rigidbody) rigidbody.Body = null;
        foreach (var shape in entry.Body.MutableShapes)
            if (shape.Collider is { } collider) collider.Shape = null;
    }

    public void Clear()
    {
        foreach (var entry in _entries.Values) Forget(entry);
        _entries.Clear();
        _removed.Clear();
    }

    public void Synchronize()
    {
        foreach (var (obj, entry) in _entries)
            if (entry.Body is { IsAlive: true, Enabled: true, Type: not BodyType2D.Static })
                PhysicsTransform2D.Write(obj.Transform, entry.Body.Pose);
    }

    private sealed class Entry(PhysicsBody2D body)
    {
        public PhysicsBody2D Body { get; } = body;
        public Rigidbody2D? Rigidbody;
        public bool Seen;
    }
}
