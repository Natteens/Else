using System.Numerics;
using Else.SdlGpu;

namespace Else.PhysicsSample;

public sealed class PhysicsDemo : Component
{
    public Rigidbody2D Platform = null!;
    public Rigidbody2D Player = null!;

    internal static SampleCapture? Capture;
    private static readonly CircleShape2D Probe = new(.25f);
    private readonly PhysicsHit2D[] _cast = new PhysicsHit2D[1];
    private PhysicsWorld2D _physics = null!;
    private InputAction<bool> _toggle = null!;
    private InputAction<Vector2> _move = null!;
    private int _sensorOverlaps;
    private int _sensorBegins;
    private int _rayFrames, _castFrames;
    private PhysicsBody2D _ball = null!;
    private long _frame;

    private void Awake()
    {
        _physics = GameObject.World.Physics;
        _physics.DebugEnabled = true;
        _physics.Event += OnPhysics;
        var controls = InputContext.Current.CreateMap("Physics sample");
        _toggle = controls.AddButton("Debug", InputBinding.Key(Key.Space));
        _move = controls.AddVector2("Move", InputBinding.Digital2D(Key.A, Key.D, Key.W, Key.S));

        _ball = _physics.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(2.65f, 3.6f), Bullet = true });
        _ball.AddShape(new CircleShape2D(.52f), new ShapeSettings2D { Restitution = .18f, HitEvents = true });
        var filtered = _physics.CreateBody(new() { Type = BodyType2D.Dynamic, Position = new(-3.8f, 2.6f) });
        filtered.AddShape(new CircleShape2D(.4f), new ShapeSettings2D
        {
            Filter = new CollisionFilter2D { Mask = ulong.MaxValue & ~2UL }
        });
    }

    private void FixedUpdate()
    {
        if (Platform.Body is { } platform)
            platform.LinearVelocity = new(MathF.Cos((float)Time.Elapsed) * .9f, 0);
        if (Player.Body is { } player)
            player.ApplyForce(new Vector2(_move.Value.X * 45, -_move.Value.Y * 45));
    }

    private void Update()
    {
        _frame++;
        if (_toggle.WasPressed) _physics.DebugEnabled = !_physics.DebugEnabled;
        if (Capture is { } capture)
        {
            if (_frame is 39 or 170) capture.Frame(_frame);
            if (_frame == 178)
            {
                Console.WriteLine($"Physics steps={_physics.StepCount}; bodies={_physics.BodyCount}; shapes={_physics.ShapeCount}; sensor begins={_sensorBegins}; ray frames={_rayFrames}; shape cast frames={_castFrames}; procedural ball={_ball.Position}");
                if (_sensorBegins == 0 || _rayFrames == 0 || _castFrames == 0 || _ball.Position.Y > -2)
                    throw new InvalidOperationException("The sample did not exercise its scene and query contracts.");
                capture.App.RequestExit();
            }
        }
    }

    private void Render()
    {
        if (!_physics.DebugEnabled) return;
        Color32 ray = new(255, 147, 86);
        Color32 cast = new(100, 205, 255);
        Vector2 start = new(4.65f, 3.65f), end = new(4.65f, -4);
        if (_physics.RaycastClosest(start, end, out var hit))
        {
            end = hit.Point;
            _rayFrames++;
            DebugDraw.Point(end, ray, size: 8);
            DebugDraw.Arrow(end, end + hit.Normal * .85f, ray, thickness: 3);
        }
        DebugDraw.Arrow(start, end, ray);

        var origin = new Vector2(0, 2.5f);
        var travel = new Vector2(0, -6.5f);
        if (_physics.ShapeCast(Probe, origin, 0, travel, _cast).Count != 0)
        {
            var result = _cast[0];
            travel *= result.Fraction;
            _castFrames++;
            DebugDraw.Point(result.Point, cast, size: 7);
            DebugDraw.Arrow(result.Point, result.Point + result.Normal * .65f, cast);
        }
        DebugDraw.Circle(origin, Probe.Radius, cast);
        DebugDraw.Arrow(origin, origin + travel, cast);
        DebugDraw.Circle(origin + travel, Probe.Radius, cast);

        if (_sensorOverlaps != 0)
            DebugDraw.Point(new(2.65f, .65f), new(250, 211, 255), size: 14);
    }

    private void OnPhysics(PhysicsEvent2D item)
    {
        if (item.Kind == PhysicsEventKind2D.SensorBegin) { _sensorOverlaps++; _sensorBegins++; }
        if (item.Kind == PhysicsEventKind2D.SensorEnd) _sensorOverlaps = Math.Max(0, _sensorOverlaps - 1);
    }

    private void OnDestroy() => _physics.Event -= OnPhysics;
}

internal sealed record SampleCapture(Application App, SdlGpuCapture Capture, string DirectoryPath)
{
    public void Frame(long number) => Capture.Request(frame =>
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllBytes(Path.Combine(DirectoryPath, $"{number}-{frame.Width}x{frame.Height}.rgba"), frame.Rgba);
    });
}
