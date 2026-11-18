using System.Numerics;

namespace Else;

/// <summary>Owns a window and samples physical input on the application thread.</summary>
public interface IRuntimeHost : IPhysicalInput
{
    bool ShouldClose { get; }
    Vector2 LogicalSize { get; }
    void Open(ApplicationSettings settings);
    void PumpEvents() { }
    void Close();
}

/// <summary>Owns the current presentation target. A missing frame leaves simulation running.</summary>
public interface IRenderSurface
{
    Vector2 DrawableSize { get; }
    Vector2 DrawingSize { get; }
    void Attach();
    bool TryBeginFrame();
    void Present();
    void Detach();
}

/// <summary>Implements the resources and draw operations used by Graphics2D.</summary>
public interface IGraphicsDevice
{
    void Open();
    void Close();
    GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling);
    void ReleaseTexture(GraphicsTextureHandle resource);
    void Clear(Color32 color);
    void DrawSprite(GraphicsTextureHandle resource, in SpriteQuad quad, Color32 tint);
    void FillRectangle(Vector2 position, Vector2 size, Color32 color);
}

/// <summary>A backend texture value qualified by the device that created it.</summary>
public readonly struct GraphicsTextureHandle(IGraphicsDevice owner, nint value)
{
    public bool IsValid => owner is not null && value != 0;

    /// <summary>Accesses the backend value after validating its device.</summary>
    public nint GetValueFor(IGraphicsDevice device) =>
        IsValid && ReferenceEquals(owner, device) ? value :
        throw new InvalidOperationException("This texture handle does not belong to the requested graphics device.");
}

/// <summary>Run-owned implementations. Close and Detach must accept partial initialization.</summary>
public sealed class RuntimeBackend(IRuntimeHost host, IGraphicsDevice device, IRenderSurface surface)
{
    private int _running;
    public IRuntimeHost Host { get; } = host ?? throw new ArgumentNullException(nameof(host));
    public IGraphicsDevice Device { get; } = device ?? throw new ArgumentNullException(nameof(device));
    public IRenderSurface Surface { get; } = surface ?? throw new ArgumentNullException(nameof(surface));

    internal RunLease Enter()
    {
        if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            throw new InvalidOperationException("This runtime backend is already in use.");
        return new(this);
    }

    internal readonly struct RunLease(RuntimeBackend owner) : IDisposable
    {
        public void Dispose() => Volatile.Write(ref owner._running, 0);
    }
}
