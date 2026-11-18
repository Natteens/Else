using System.Numerics;

namespace Else.Platformer;

public sealed class PlayerController : Component
{
    public CharacterMotor2D Motor = null!;
    public SpriteRenderer Visual = null!;
    public AnimationPlayer Animator = null!;
    public AnimationClip IdleClip = null!;
    public AnimationClip RunClip = null!;
    public AnimationClip JumpClip = null!;
    public AnimationClip FallClip = null!;
    public AnimationClip CrouchClip = null!;
    public AnimationClip CrouchWalkClip = null!;
    public AnimationClip DashClip = null!;
    public AnimationClip WallSlideClip = null!;
    public float MoveSpeed = 6;
    public float Acceleration = 44;
    public float Deceleration = 52;
    public float AirAcceleration = 23;
    public float JumpSpeed = 8.2f;
    public float Gravity = 24;
    public float CoyoteTime = .1f;
    public float JumpBuffer = .12f;
    public float CrouchHeight = 1.03f;
    public float DashSpeed = 17;
    public float DashDuration = .14f;
    public float DashCooldown = .5f;
    public float WallSlideSpeed = 2.25f;

    private Vector2 _spawn;
    private float _coyote, _jump, _dash, _cooldown;
    private float _facing = 1;
    private readonly PhysicsShape2D[] _sensors = new PhysicsShape2D[4];

    private void Awake()
    {
        _spawn = Motor.Position;
        SetClip(IdleClip);
    }

    private void FixedUpdate()
    {
        float dt = Time.DeltaTime;
        if (Input.Player.Reset.WasPressed || Motor.Position.Y < -8)
        {
            Motor.Teleport(_spawn);
            Motor.TryResize(Motor.Height);
            Motor.Velocity = Vector2.Zero;
            _coyote = _jump = _dash = _cooldown = 0;
            return;
        }

        if (Input.Player.Debug.WasPressed) Motor.DebugEnabled = !Motor.DebugEnabled;
        float move = Input.Player.Move.X;
        if (_dash <= 0 && MathF.Abs(move) > .01f) _facing = MathF.Sign(move);
        bool grounded = Motor.IsGrounded;
        _coyote = grounded ? CoyoteTime : MathF.Max(0, _coyote - dt);
        _jump = Input.Player.Jump.WasPressed ? JumpBuffer : MathF.Max(0, _jump - dt);
        _cooldown = MathF.Max(0, _cooldown - dt);

        float targetHeight = Input.Player.Crouch.IsHeld ? CrouchHeight : Motor.Height;
        if (targetHeight != Motor.CurrentHeight) Motor.TryResize(targetHeight);
        bool crouched = Motor.CurrentHeight < Motor.Height;
        if (Input.Player.Dash.WasPressed && _cooldown == 0 && !crouched)
        {
            _dash = DashDuration;
            _cooldown = DashCooldown;
        }
        else if (Motor.WallNormal.X * _facing < -.5f) _dash = 0;

        if (_dash > 0)
        {
            _dash = MathF.Max(0, _dash - dt);
            Motor.Velocity = new(_facing * DashSpeed, 0);
            return;
        }

        var motion = Motor.ResolvedVelocity;
        float speed = MoveSpeed * (crouched ? .48f : 1);
        float rate = grounded ? (move == 0 ? Deceleration : Acceleration) : AirAcceleration;
        float horizontal = grounded && Motor.WallNormal == Vector2.Zero
            ? Math.Clamp(Motor.Velocity.X, -speed, speed) : motion.X;
        motion.X = horizontal + Math.Clamp(move * speed - horizontal, -rate * dt, rate * dt);
        motion.Y = (grounded ? MathF.Min(motion.Y, 0) : motion.Y) - Gravity * dt;
        if (!grounded && move * Motor.WallNormal.X < -.2f)
            motion.Y = MathF.Max(motion.Y, -WallSlideSpeed);
        if (_jump > 0 && _coyote > 0 && !crouched)
        {
            motion.Y = JumpSpeed;
            _jump = _coyote = 0;
        }
        if (!Input.Player.Jump.IsHeld && motion.Y > JumpSpeed * .48f)
            motion.Y = JumpSpeed * .48f;
        Motor.Velocity = motion;
    }

    private void Update()
    {
        var local = Visual.Transform.Position;
        Visual.Transform.Position = local with { Y = -Motor.CurrentHeight * .5f };
        Visual.FlipX = _facing < 0;
        Visual.Tint = Motor.OverlapSensors(_sensors).Count > 0 ? new(170, 255, 227) : new(255, 255, 255);
        SetClip(ChooseClip());
    }

    /// <summary>Chooses the animation for the current gameplay state. The animation player only plays the chosen clip.</summary>
    private AnimationClip ChooseClip()
    {
        bool crouched = Motor.CurrentHeight < Motor.Height;
        bool moving = MathF.Abs(Motor.Velocity.X) > .3f;
        float move = Input.Player.Move.X;
        if (_dash > 0)
            return DashClip;
        if (!Motor.IsGrounded)
        {
            if (move * Motor.WallNormal.X < -.2f)
                return WallSlideClip;
            return Motor.Velocity.Y > 0 ? JumpClip : FallClip;
        }
        if (crouched)
            return moving ? CrouchWalkClip : CrouchClip;
        return moving ? RunClip : IdleClip;
    }

    /// <summary>Assigns a clip only when it changes, so a looping clip keeps its phase while the state holds.</summary>
    private void SetClip(AnimationClip clip)
    {
        if (Animator.Clip == clip)
            return;
        Animator.Clip = clip;
        Animator.Play();
    }
}
