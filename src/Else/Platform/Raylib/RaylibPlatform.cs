using System.Numerics;
using System.Runtime.InteropServices;
using Raylib_cs;

namespace Else.Platform;

internal sealed class RaylibPlatform : IRuntimeHost, IGraphicsDevice, IRenderSurface, IDebugDrawDevice
{
    private static int _windowClaimed;
    private bool _ownsClaim;
    private bool _initializationAttempted;

    public bool ShouldClose => Raylib.WindowShouldClose();
    public bool Focused => Raylib.IsWindowFocused();

    public void Open(ApplicationSettings settings)
    {
        if (OperatingSystem.IsMacOS() && IsMainThread() == 0)
            throw new InvalidOperationException("Run the application on the macOS main thread.");
        if (Interlocked.CompareExchange(ref _windowClaimed, 1, 0) != 0)
            throw new InvalidOperationException("An Else window is already running.");
        _ownsClaim = true;
        if (Raylib.IsWindowReady())
            throw new InvalidOperationException("A Raylib window is already active.");

        _initializationAttempted = true;

        Raylib.InitWindow(settings.Width, settings.Height, settings.Title);
        if (!Raylib.IsWindowReady())
            throw new InvalidOperationException("Raylib could not initialize the application window.");
        // Keep input polling nonblocking while the render surface is minimized.
        Raylib.SetWindowState(ConfigFlags.AlwaysRunWindow);
        Raylib.SetTargetFPS(settings.TargetFPS);
    }

    public void Close()
    {
        if (!_ownsClaim)
            return;
        try
        {
            if (_initializationAttempted && Raylib.IsWindowReady())
                Raylib.CloseWindow();
        }
        finally
        {
            _initializationAttempted = false;
            _ownsClaim = false;
            Volatile.Write(ref _windowClaimed, 0);
        }
    }

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "pthread_main_np")]
    private static extern int IsMainThread();

    void IGraphicsDevice.Open() { }
    void IGraphicsDevice.Close() { }
    public void Attach() { }
    public void Detach() { }
    public bool TryBeginFrame()
    {
        if (Raylib.IsWindowMinimized())
        {
            Raylib.PollInputEvents();
            Thread.Sleep(10);
            return false;
        }
        Raylib.BeginDrawing();
        return true;
    }
    public void Present() => Raylib.EndDrawing();
    public void Clear(Color32 color) => Raylib.ClearBackground(new Color(color.R, color.G, color.B, color.A));

    public void FillRectangle(Vector2 position, Vector2 size, Color32 color) =>
        Raylib.DrawRectangleV(position, size, new Color(color.R, color.G, color.B, color.A));

    public Vector2 LogicalSize => new(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
    public Vector2 DrawableSize => new(Raylib.GetRenderWidth(), Raylib.GetRenderHeight());
    public Vector2 DrawingSize => LogicalSize;

    public unsafe GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling)
    {
        fixed (byte* pixels = rgba)
        {
            var nativeImage = new Image
            {
                Data = pixels, Width = width, Height = height,
                Mipmaps = 1, Format = PixelFormat.UncompressedR8G8B8A8
            };
            var texture = Raylib.LoadTextureFromImage(nativeImage);
            if (texture.Id != 0)
                Raylib.SetTextureFilter(texture, sampling == TextureSampling.Linear ? TextureFilter.Bilinear : TextureFilter.Point);
            return new(this, (nint)texture.Id);
        }
    }

    public void ReleaseTexture(GraphicsTextureHandle handle) => Raylib.UnloadTexture(new Raylib_cs.Texture2D { Id = (uint)handle.GetValueFor(this) });

    public void DrawDebugTriangles(ReadOnlySpan<DebugDrawVertex> vertices)
    {
        if (vertices.Length % 3 != 0) throw new ArgumentException("Expected complete debug triangles.", nameof(vertices));
        Rlgl.Begin((int)DrawMode.Triangles);
        Rlgl.SetTexture(Rlgl.GetTextureIdDefault());
        Rlgl.TexCoord2f(0, 0);
        for (int i = 0; i < vertices.Length; i += 3)
        {
            Rlgl.CheckRenderBatchLimit(3);
            foreach (var vertex in vertices.Slice(i, 3))
            {
                var color = vertex.Color;
                Rlgl.Color4ub(color.R, color.G, color.B, color.A);
                Rlgl.Vertex2f(vertex.Position.X, vertex.Position.Y);
            }
        }
        Rlgl.End();
    }

    public void DrawSprite(GraphicsTextureHandle handle, in SpriteQuad quad, Color32 tint)
    {
        Rlgl.SetTexture((uint)handle.GetValueFor(this));
        Rlgl.Begin((int)DrawMode.Quads);
        Rlgl.Color4ub(tint.R, tint.G, tint.B, tint.A);
        Emit(quad.A);
        Emit(quad.B);
        Emit(quad.C);
        Emit(quad.D);
        Rlgl.End();
        Rlgl.SetTexture(0);

        static void Emit(SpriteVertex corner)
        {
            Rlgl.TexCoord2f(corner.UV.X, corner.UV.Y);
            Rlgl.Vertex2f(corner.Position.X, corner.Position.Y);
        }
    }

    public bool IsDown(Key key) => Raylib.IsKeyDown(key switch
    {
        >= Key.A and <= Key.Z => KeyboardKey.A + (int)key,
        Key.Space => KeyboardKey.Space,
        Key.Left => KeyboardKey.Left,
        Key.Right => KeyboardKey.Right,
        Key.Up => KeyboardKey.Up,
        Key.Down => KeyboardKey.Down,
        Key.Enter => KeyboardKey.Enter,
        Key.Escape => KeyboardKey.Escape,
        _ => throw new ArgumentOutOfRangeException(nameof(key))
    });

    public bool IsDown(int pad, GamepadButton button) =>
        Raylib.IsGamepadAvailable(pad) && Raylib.IsGamepadButtonDown(pad, button switch
        {
            GamepadButton.South => Raylib_cs.GamepadButton.RightFaceDown,
            GamepadButton.East => Raylib_cs.GamepadButton.RightFaceRight,
            GamepadButton.West => Raylib_cs.GamepadButton.RightFaceLeft,
            GamepadButton.North => Raylib_cs.GamepadButton.RightFaceUp,
            GamepadButton.LeftBumper => Raylib_cs.GamepadButton.LeftTrigger1,
            GamepadButton.RightBumper => Raylib_cs.GamepadButton.RightTrigger1,
            GamepadButton.Start => Raylib_cs.GamepadButton.MiddleRight,
            GamepadButton.Select => Raylib_cs.GamepadButton.MiddleLeft,
            _ => throw new ArgumentOutOfRangeException(nameof(button))
        });

    public float ReadAxis(int pad, GamepadAxis axis)
    {
        if (!Raylib.IsGamepadAvailable(pad))
            return 0;
        var nativeAxis = axis switch
        {
            GamepadAxis.LeftX => Raylib_cs.GamepadAxis.LeftX,
            GamepadAxis.LeftY => Raylib_cs.GamepadAxis.LeftY,
            GamepadAxis.RightX => Raylib_cs.GamepadAxis.RightX,
            GamepadAxis.RightY => Raylib_cs.GamepadAxis.RightY,
            GamepadAxis.LeftTrigger => Raylib_cs.GamepadAxis.LeftTrigger,
            GamepadAxis.RightTrigger => Raylib_cs.GamepadAxis.RightTrigger,
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        };
        if ((int)nativeAxis >= Raylib.GetGamepadAxisCount(pad))
            return 0;
        float value = Raylib.GetGamepadAxisMovement(pad, nativeAxis);
        return axis is GamepadAxis.LeftTrigger or GamepadAxis.RightTrigger ? (value + 1) * .5f : value;
    }
}
