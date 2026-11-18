using System.Numerics;

namespace Else;

public sealed partial class PhysicsWorld2D
{
    public void DrawDebug(DebugDrawCommands sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        CheckAccess();
        if (!DebugEnabled || !sink.Enabled) return;

        Span<Vector2> points = stackalloc Vector2[PolygonShape2D.MaxVertices];
        foreach (var body in _bodies.Values)
        {
            if (!body.Enabled) continue;
            var pose = body.Pose;
            var bodyColor = body.Type switch
            {
                BodyType2D.Static => new Color32(150, 167, 191),
                BodyType2D.Kinematic => new Color32(250, 205, 100),
                _ when !body.IsAwake => new Color32(130, 160, 153),
                _ => new Color32(89, 221, 170)
            };
            foreach (var shape in body.MutableShapes)
            {
                var geometry = shape.Geometry;
                bool sensor = shape.Settings.IsSensor;
                var line = sensor ? new Color32(215, 140, 250) : bodyColor;
                var fill = line with { A = sensor ? (byte)25 : (byte)65 };
                int count = geometry.GetCorePoints(points);
                for (int i = 0; i < count; i++) points[i] = pose.Position + ShapeGeometry2D.Rotate(points[i], pose.Rotation);
                switch (geometry.Kind)
                {
                    case ShapeKind2D.Circle:
                        sink.Circle(points[0], geometry.Radius, fill, filled: true);
                        sink.Circle(points[0], geometry.Radius, line);
                        break;
                    case ShapeKind2D.Capsule:
                        sink.Capsule(points[0], points[1], geometry.Radius, fill, filled: true);
                        sink.Capsule(points[0], points[1], geometry.Radius, line);
                        break;
                    case ShapeKind2D.Segment:
                        sink.Line(points[0], points[1], line);
                        break;
                    default:
                        sink.Polygon(points[..count], fill, filled: true);
                        sink.Polygon(points[..count], line);
                        break;
                }
                if (DebugBounds)
                {
                    var bounds = shape.Bounds;
                    sink.Rectangle((bounds.Max + bounds.Min) * .5f, bounds.Max - bounds.Min, new(110, 145, 255, 160));
                }
            }
            sink.Point(body.CenterOfMass, bodyColor, size: 4);
        }

        foreach (var item in _events)
        {
            if (item.Kind is not (PhysicsEventKind2D.ContactBegin or PhysicsEventKind2D.Hit) ||
                !item.A.IsAlive || !item.B.IsAlive || item.Normal == Vector2.Zero) continue;
            var color = new Color32(250, 122, 112);
            sink.Point(item.Point, color);
            sink.Arrow(item.Point, item.Point + item.Normal * .45f, color);
        }
    }
}
