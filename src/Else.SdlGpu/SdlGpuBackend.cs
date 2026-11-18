using static SDL3.SDL;

namespace Else.SdlGpu;

public static class SdlGpuBackend
{
    /// <summary>Creates an experimental standalone backend. Explicit GPU driver requests never fall back.</summary>
    public static RuntimeBackend Create(string? driver = null, SdlGpuCapture? capture = null)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Else GPU currently builds DXIL and SPIR-V. Metal is not implemented.");
        driver ??= OperatingSystem.IsWindows() ? "direct3d12" : "vulkan";
        if (driver is not ("direct3d12" or "vulkan") || driver == "direct3d12" && !OperatingSystem.IsWindows())
            throw new ArgumentException("Use 'vulkan', or 'direct3d12' on Windows.", nameof(driver));
        var host = new SdlHost();
        var graphics = new SdlGraphics(host, driver, capture);
        return new(host, graphics, graphics);
    }
    public static SdlGpuStatistics GetStatistics(RuntimeBackend backend) =>
        backend.Device is SdlGraphics graphics ? graphics.Statistics :
        throw new ArgumentException("Expected an SDL_GPU backend.", nameof(backend));

}

/// <summary>Explicit, one-frame readback for diagnostics. Ordinary frames render directly to the swapchain.</summary>
public sealed class SdlGpuCapture
{
    private Action<SdlGpuFrame>? _pending;

    public void Request(Action<SdlGpuFrame> receive)
    {
        ArgumentNullException.ThrowIfNull(receive);
        if (Interlocked.CompareExchange(ref _pending, receive, null) is not null)
            throw new InvalidOperationException("A GPU capture is already pending.");
    }

    internal Action<SdlGpuFrame>? Take() => Interlocked.Exchange(ref _pending, null);
}

/// <summary>Top-down, tightly packed RGBA pixels, returned on the application thread.</summary>
public readonly record struct SdlGpuFrame(int Width, int Height, byte[] Rgba);

/// <summary>Current device cache sizes and runtime submission counters.</summary>
public readonly record struct SdlGpuStatistics(int ShaderPrograms, int Pipelines, long TextureUploads, long Draws, long Presents)
{
    public long LogicalDraws { get; init; }
    public long DebugDraws { get; init; }
    public long DebugVertices { get; init; }
    public long BufferUploads { get; init; }
    public long BufferUploadBytes { get; init; }
    public uint VertexCapacityBytes { get; init; }
}

internal static unsafe class SdlCall
{
    public static nint Check(nint result, string action) =>
        result != 0 ? result : throw Error(action);

    public static byte* Check(byte* result, string action) =>
        result != null ? result : throw Error(action);

    public static void Check(bool result, string action)
    {
        if (!result) throw Error(action);
    }

    public static InvalidOperationException Error(string action) => new($"SDL could not {action}: {GetError()}");
}
