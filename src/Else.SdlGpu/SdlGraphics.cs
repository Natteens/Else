using System.Diagnostics;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

using static SDL3.SDL;
using static Else.SdlGpu.SdlCall;

namespace Else.SdlGpu;

internal sealed unsafe partial class SdlGraphics(SdlHost host, string driver, SdlGpuCapture? capture) : IGraphicsDevice, IRenderSurface, ISpriteMaterialDevice, IDebugDrawDevice
{
    private readonly Dictionary<nint, TextureSampling> _textures = [];
    private readonly List<Vertex> _vertices = [];
    private static readonly Lazy<SpriteShader> BuiltIn = new(() =>
        SpriteShader.FromEmbeddedResources(typeof(SdlGraphics).Assembly, "Sprite"));
    private readonly List<SpriteDraw> _draws = [];
    private readonly List<SpriteBatchKey> _batchKeys = [];
    private readonly List<Vector4> _parameters = [];
    private readonly Dictionary<SpriteShader, (nint Vertex, nint Fragment)> _programs = [];
    private readonly Dictionary<(SpriteShader Shader, GPUTextureFormat Format, SpriteBlendMode Blend), nint> _pipelines = [];
    private GPUTextureFormat _surfaceFormat;
    private long _textureUploads, _drawCount, _presentCount;
    private long _logicalDraws, _bufferUploads, _bufferUploadBytes;
    private nint _device;
    private nint _nearest;
    private nint _linear;
    private nint _indices;
    private nint _vertexBuffer;
    private nint _vertexTransfer;
    private nint _target;
    private nint _frame;
    private GraphicsTextureHandle _white;
    private uint _vertexCapacity;
    private int _debugVertexStart = -1;
    private long _debugDraws, _debugVertices;
    private Color32 _clear;
    private bool _attached;
    private bool _drained;
    internal SdlGpuStatistics Statistics =>
        new(_programs.Count, _pipelines.Count, _textureUploads, _drawCount, _presentCount)
        {
            LogicalDraws = _logicalDraws,
            DebugDraws = _debugDraws,
            DebugVertices = _debugVertices,
            BufferUploads = _bufferUploads,
            BufferUploadBytes = _bufferUploadBytes,
            VertexCapacityBytes = _vertexCapacity
        };

    public Vector2 DrawableSize { get; private set; }
    public Vector2 DrawingSize { get; private set; }

    public void Open()
    {
        var format = ShaderFormat;
        _drained = false;
        _textureUploads = _drawCount = _presentCount = 0;
        _logicalDraws = _bufferUploads = _bufferUploadBytes = _debugDraws = _debugVertices = 0;
        _device = Check(CreateGPUDevice(format, true, driver),
            $"create a '{driver}' GPU device (check the driver and shader format {format})");
        var actual = GetGPUDeviceDriver(_device);
        if (actual != driver)
            throw new InvalidOperationException($"Requested SDL GPU driver '{driver}', got '{actual}'.");
        var name = GetStringProperty(GetGPUDeviceProperties(_device), "SDL.gpu.device.name", "unknown");
        Console.WriteLine($"SDL {GetRevision()}; video={GetCurrentVideoDriver()}; GPU={actual}; adapter={name}");
        _nearest = CreateSampler(GPUFilter.Nearest);
        _linear = CreateSampler(GPUFilter.Linear);
        _white = UploadTexture(1, 1, [255, 255, 255, 255], TextureSampling.Nearest);
        var indices = MemoryMarshal.AsBytes(SpriteBatching.CreateIndices().AsSpan());
        _indices = CreateBuffer(GPUBufferUsageFlags.Index, (uint)indices.Length);
        UploadIndices(indices);
    }

    public void Attach()
    {
        Check(ClaimWindowForGPUDevice(_device, host.Window), $"claim the window for {driver}");
        _attached = true;
        // Raylib's frame cap is independent of vsync. Prefer the same pacing when the SDL surface allows it.
        var mode = GPUPresentMode.Immediate;
        if (!WindowSupportsGPUPresentMode(_device, host.Window, mode))
            mode = GPUPresentMode.Mailbox;
        if (WindowSupportsGPUPresentMode(_device, host.Window, mode))
            Check(SetGPUSwapchainParameters(_device, host.Window, GPUSwapchainComposition.SDR,
                mode), $"set {mode} presentation");
        _surfaceFormat = GetGPUSwapchainTextureFormat(_device, host.Window);
        GetPipeline(BuiltIn.Value, _surfaceFormat, SpriteBlendMode.Alpha);
    }

    public bool TryBeginFrame()
    {
        if (_frame != 0) throw new InvalidOperationException("An SDL frame is already open.");
        DrawingSize = host.LogicalSize;
        DrawableSize = host.DrawableSize;
        if (DrawingSize.X <= 0 || DrawingSize.Y <= 0 || DrawableSize.X <= 0 || DrawableSize.Y <= 0 ||
            GetWindowFlags(host.Window).HasFlag(WindowFlags.Minimized))
        {
            Delay(10);
            return false;
        }

        var commands = Check(AcquireGPUCommandBuffer(_device), "acquire frame commands");
        nint target;
        uint width, height;
        if (!WaitAndAcquireGPUSwapchainTexture(commands, host.Window, out target, out width, out height))
        {
            var failure = Error("acquire the swapchain texture");
            CancelGPUCommandBuffer(commands);
            throw failure;
        }
        if (target == 0)
        {
            Check(SubmitGPUCommandBuffer(commands), "submit an empty frame");
            Delay(10);
            return false;
        }
        DrawableSize = new(width, height);
        _target = target;
        _frame = commands;
        _vertices.Clear();
        _debugVertexStart = -1;
        _draws.Clear();
        _parameters.Clear();
        return true;
    }

    public void Clear(Color32 color) => _clear = color;

    public void FillRectangle(Vector2 position, Vector2 size, Color32 color)
    {
        var quad = new SpriteQuad(new(position, Vector2.Zero),
            new(position + new Vector2(0, size.Y), Vector2.Zero),
            new(position + size, Vector2.Zero),
            new(position + new Vector2(size.X, 0), Vector2.Zero));
        DrawSprite(_white, quad, color);
    }

    public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint) =>
        QueueSprite(texture, quad, tint, null, []);

    public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint, SpriteMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        QueueSprite(texture, quad, tint, material.Definition, material.ParameterValues);
    }

    public void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint,
        SpriteMaterialDefinition definition, ReadOnlySpan<Vector4> values)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (values.Length != definition.Shader.Parameters.Count)
            throw new ArgumentException("Values must match the sprite shader layout.", nameof(values));
        QueueSprite(texture, quad, tint, definition, values);
    }

    private void QueueSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint,
        SpriteMaterialDefinition? definition, ReadOnlySpan<Vector4> values)
    {
        if (_debugVertexStart >= 0)
            throw new InvalidOperationException("Ordinary quads must be submitted before the debug overlay.");
        var resource = texture.GetValueFor(this);
        if (_frame == 0 || !_textures.ContainsKey(resource))
            throw new InvalidOperationException("Drawing requires an active frame and a live texture on this SDL device.");
        if (_draws.Count == SpriteBatching.MaxSpritesPerFrame)
            throw new InvalidOperationException($"SDL GPU supports up to {SpriteBatching.MaxSpritesPerFrame} quads per frame.");
        var color = ToVector(tint);
        AddVertex(quad.A, color);
        AddVertex(quad.B, color);
        AddVertex(quad.C, color);
        AddVertex(quad.D, color);
        int parameterOffset = _parameters.Count;
        foreach (var value in values) _parameters.Add(value);
        _draws.Add(new(resource, definition?.Shader ?? BuiltIn.Value,
            definition?.Blend ?? SpriteBlendMode.Alpha, parameterOffset));
    }

    public void DrawDebugTriangles(ReadOnlySpan<DebugDrawVertex> vertices)
    {
        if (vertices.IsEmpty) return;
        if (_frame == 0) throw new InvalidOperationException("Debug drawing requires an active SDL frame.");
        int start = _debugVertexStart < 0 ? _vertices.Count : _debugVertexStart;
        if (vertices.Length % 3 != 0 || vertices.Length > DebugDrawCommands.MaxVertices - (_vertices.Count - start))
            throw new ArgumentException("Debug vertices must form complete triangles within the frame budget.", nameof(vertices));
        _debugVertexStart = start;
        foreach (var vertex in vertices)
            AddVertex(new(vertex.Position, default), ToVector(vertex.Color));
    }

    public void Present()
    {
        var commands = _frame;
        if (commands == 0) throw new InvalidOperationException("No SDL frame is open.");
        var target = _target;
        _frame = 0;
        _target = 0;
        if (capture?.Take() is { } receive)
            CaptureFrame(commands, target, receive);
        else
            SubmitFrame(commands, target);
        _presentCount++;
        _logicalDraws += _draws.Count;

        if (host.TargetFps > 0)
        {
            var remaining = 1d / host.TargetFps - Stopwatch.GetElapsedTime(host.FrameStarted).TotalSeconds;
            if (remaining > 0) DelayPrecise((ulong)(remaining * 1_000_000_000));
        }
    }

    private void SubmitFrame(nint commands, nint target)
    {
        Exception? recordingError = null;
        try
        {
            if (_vertices.Count != 0) RecordVertexUpload(commands);
            RecordDraws(commands, target, _surfaceFormat);
        }
        catch (Exception error) { recordingError = error; }
        Submit(commands, recordingError);
    }

    private static void Submit(nint commands, Exception? recordingError)
    {
        if (!SubmitGPUCommandBuffer(commands))
        {
            var submitError = Error("submit and present the frame");
            if (recordingError is not null) throw new AggregateException(recordingError, submitError);
            throw submitError;
        }
        if (recordingError is not null) ExceptionDispatchInfo.Throw(recordingError);
    }

    public GraphicsTextureHandle UploadTexture(int width, int height, ReadOnlySpan<byte> rgba, TextureSampling sampling)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        int rowBytes = checked(width * 4);
        if (rgba.Length != checked(rowBytes * height)) throw new ArgumentException("Expected tightly packed RGBA pixels.", nameof(rgba));
        // A 256-byte row pitch is also valid on D3D12.
        int pitch = checked((rowBytes + 255) & ~255);
        var info = new GPUTextureCreateInfo
        {
            Format = GPUTextureFormat.R8G8B8A8Unorm,
            Width = (uint)width, Height = (uint)height, LayerCountOrDepth = 1, NumLevels = 1,
            Usage = GPUTextureUsageFlags.Sampler
        };
        var texture = Check(CreateGPUTexture(_device, in info), "create the sprite texture");
        nint transfer = 0;
        try
        {
            transfer = CreateTransfer(checked((uint)(pitch * height)));
            var memory = Check((byte*)MapGPUTransferBuffer(_device, transfer, false), "map texture staging memory");
            for (int row = 0; row < height; row++)
                rgba.Slice(row * rowBytes, rowBytes).CopyTo(new Span<byte>(memory + row * pitch, rowBytes));
            UnmapGPUTransferBuffer(_device, transfer);
            var commands = Check(AcquireGPUCommandBuffer(_device), "acquire texture upload commands");
            var copy = BeginGPUCopyPass(commands);
            var source = new GPUTextureTransferInfo { TransferBuffer = transfer, PixelsPerRow = (uint)pitch / 4, RowsPerLayer = (uint)height };
            var destination = new GPUTextureRegion { Texture = texture, W = (uint)width, H = (uint)height, D = 1 };
            UploadToGPUTexture(copy, in source, in destination, false);
            EndGPUCopyPass(copy);
            Check(SubmitGPUCommandBuffer(commands), "submit the texture upload");
            _textures.Add(texture, sampling);
            _textureUploads++;
            return new(this, texture);
        }
        catch
        {
            ReleaseGPUTexture(_device, texture);
            throw;
        }
        finally
        {
            if (transfer != 0) ReleaseGPUTransferBuffer(_device, transfer);
        }
    }

    public void ReleaseTexture(GraphicsTextureHandle texture)
    {
        var resource = texture.GetValueFor(this);
        if (_frame != 0 && _draws.Any(draw => draw.Texture == resource))
            throw new InvalidOperationException("A texture queued in the current SDL frame cannot be released before presentation.");
        if (!_textures.Remove(resource))
            throw new InvalidOperationException("The texture does not belong to this SDL device or has already been released.");
        ReleaseGPUTexture(_device, resource);
    }

    public void Detach()
    {
        if (!_attached) return;
        try
        {
            _drained = WaitForGPUIdle(_device);
            Check(_drained, "drain GPU work before detaching the window");
        }
        finally
        {
            ReleaseWindowFromGPUDevice(_device, host.Window);
            _attached = false;
            DrawableSize = DrawingSize = Vector2.Zero;
        }
    }

    public void Close()
    {
        if (_device == 0) return;
        // Startup can submit uploads before the surface has attached.
        var drainError = !_drained && !WaitForGPUIdle(_device) ? Error("drain GPU work before closing the device") : null;
        foreach (var texture in _textures.Keys) ReleaseGPUTexture(_device, texture);
        _textures.Clear();
        if (_nearest != 0) ReleaseGPUSampler(_device, _nearest);
        if (_linear != 0) ReleaseGPUSampler(_device, _linear);
        foreach (var pipeline in _pipelines.Values) ReleaseGPUGraphicsPipeline(_device, pipeline);
        foreach (var (vertex, fragment) in _programs.Values)
        {
            ReleaseGPUShader(_device, fragment);
            ReleaseGPUShader(_device, vertex);
        }
        _pipelines.Clear();
        _programs.Clear();
        if (_indices != 0) ReleaseGPUBuffer(_device, _indices);
        if (_vertexBuffer != 0) ReleaseGPUBuffer(_device, _vertexBuffer);
        if (_vertexTransfer != 0) ReleaseGPUTransferBuffer(_device, _vertexTransfer);
        DestroyGPUDevice(_device);
        _device = 0;
        _nearest = _linear = 0;
        _indices = _vertexBuffer = 0;
        _vertexTransfer = 0;
        _vertexCapacity = 0;
        _white = default;
        _frame = 0;
        _target = 0;
        if (drainError is not null) throw drainError;
    }

    private GPUShaderFormat ShaderFormat => driver == "vulkan"
        ? GPUShaderFormat.SPIRV : GPUShaderFormat.DXIL;

    private nint CreateShader(SpriteShader shader, SpriteShaderStages stages, bool vertex)
    {
        var info = new GPUShaderCreateInfo
        {
            Format = ShaderFormat,
            Stage = vertex ? GPUShaderStage.Vertex : GPUShaderStage.Fragment,
            NumSamplers = vertex ? 0u : 1u,
            NumUniformBuffers = !vertex && shader.Parameters.Count != 0 ? 1u : 0u
        };
        return Check(CreateGPUShader(_device, in info, vertex ? stages.Vertex : stages.Fragment,
            vertex ? shader.VertexEntryPoint : shader.FragmentEntryPoint), $"create shader '{shader.Name}'");
    }

    private (nint Vertex, nint Fragment) GetProgram(SpriteShader shader)
    {
        if (_programs.TryGetValue(shader, out var program)) return program;
        var stages = shader.GetStages(driver == "vulkan" ? ShaderBinaryFormat.SpirV : ShaderBinaryFormat.Dxil);
        var vertex = CreateShader(shader, stages, true);
        nint fragment = 0;
        try
        {
            fragment = CreateShader(shader, stages, false);
            program = (vertex, fragment);
            _programs.Add(shader, program);
            return program;
        }
        catch
        {
            if (fragment != 0) ReleaseGPUShader(_device, fragment);
            ReleaseGPUShader(_device, vertex);
            throw;
        }
    }

    private nint GetPipeline(SpriteShader shader, GPUTextureFormat format, SpriteBlendMode blend)
    {
        var key = (shader, format, blend);
        if (_pipelines.TryGetValue(key, out var pipeline)) return pipeline;
        var (vertex, fragment) = GetProgram(shader);
        var binding = new GPUVertexBufferDescription { Pitch = (uint)sizeof(Vertex) };
        var fields = stackalloc GPUVertexAttribute[3];
        fields[0] = new() { Format = GPUVertexElementFormat.Float2 };
        fields[1] = new() { Location = 1, Offset = 8, Format = GPUVertexElementFormat.Float2 };
        fields[2] = new() { Location = 2, Offset = 16, Format = GPUVertexElementFormat.Float4 };
        var color = new GPUColorTargetDescription
        {
            Format = format,
            BlendState = new()
            {
                EnableBlend = blend == SpriteBlendMode.Alpha,
                SrcColorBlendFactor = GPUBlendFactor.SrcAlpha,
                DstColorBlendFactor = GPUBlendFactor.OneMinusSrcAlpha,
                ColorBlendOp = GPUBlendOp.Add,
                SrcAlphaBlendFactor = GPUBlendFactor.One,
                DstAlphaBlendFactor = GPUBlendFactor.OneMinusSrcAlpha,
                AlphaBlendOp = GPUBlendOp.Add
            }
        };
        var info = new GPUGraphicsPipelineCreateInfo
        {
            VertexShader = vertex, FragmentShader = fragment,
            PrimitiveType = GPUPrimitiveType.TriangleList,
            VertexInputState = new() { VertexBufferDescriptions = (nint)(&binding), NumVertexBuffers = 1, VertexAttributes = (nint)fields, NumVertexAttributes = 3 },
            TargetInfo = new() { ColorTargetDescriptions = (nint)(&color), NumColorTargets = 1 }
        };
        pipeline = Check(CreateGPUGraphicsPipeline(_device, in info), $"create pipeline for '{shader.Name}'");
        try { _pipelines.Add(key, pipeline); }
        catch { ReleaseGPUGraphicsPipeline(_device, pipeline); throw; }
        return pipeline;
    }

    private nint CreateSampler(GPUFilter filter)
    {
        var clamp = GPUSamplerAddressMode.ClampToEdge;
        var info = new GPUSamplerCreateInfo
        {
            MinFilter = filter, MagFilter = filter, AddressModeU = clamp, AddressModeV = clamp, AddressModeW = clamp
        };
        return Check(CreateGPUSampler(_device, in info), "create a sprite sampler");
    }

    private nint CreateTransfer(uint size)
    {
        var info = new GPUTransferBufferCreateInfo { Size = size };
        return Check(CreateGPUTransferBuffer(_device, in info), "create staging memory");
    }

    private nint CreateBuffer(GPUBufferUsageFlags usage, uint size)
    {
        var info = new GPUBufferCreateInfo { Usage = usage, Size = size };
        return Check(CreateGPUBuffer(_device, in info), "create a GPU buffer");
    }

    private void UploadIndices(ReadOnlySpan<byte> indices)
    {
        var transfer = CreateTransfer((uint)indices.Length);
        try
        {
            var memory = Check((byte*)MapGPUTransferBuffer(_device, transfer, false), "map the index staging buffer");
            indices.CopyTo(new Span<byte>(memory, indices.Length));
            UnmapGPUTransferBuffer(_device, transfer);
            var commands = Check(AcquireGPUCommandBuffer(_device), "acquire index upload commands");
            RecordBufferCopy(commands, transfer, _indices, (uint)indices.Length, false);
            Check(SubmitGPUCommandBuffer(commands), "submit the index upload");
            _bufferUploads++;
            _bufferUploadBytes += indices.Length;
        }
        finally { ReleaseGPUTransferBuffer(_device, transfer); }
    }

    private void RecordVertexUpload(nint commands)
    {
        var data = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_vertices));
        uint size = (uint)data.Length;
        if (_vertexCapacity < size)
        {
            uint maxVertices = SpriteBatching.MaxSpritesPerFrame * 4u;
            if (_debugVertexStart >= 0) maxVertices += DebugDrawCommands.MaxVertices;
            uint maxCapacity = maxVertices * (uint)sizeof(Vertex);
            uint capacity = Math.Min(maxCapacity, Math.Max(size, _vertexCapacity * 2));
            var buffer = CreateBuffer(GPUBufferUsageFlags.Vertex, capacity);
            nint transfer;
            try { transfer = CreateTransfer(capacity); }
            catch { ReleaseGPUBuffer(_device, buffer); throw; }
            if (_vertexBuffer != 0) ReleaseGPUBuffer(_device, _vertexBuffer);
            if (_vertexTransfer != 0) ReleaseGPUTransferBuffer(_device, _vertexTransfer);
            _vertexBuffer = buffer;
            _vertexTransfer = transfer;
            _vertexCapacity = capacity;
        }
        var memory = Check((byte*)MapGPUTransferBuffer(_device, _vertexTransfer, true), "map the frame vertex staging buffer");
        data.CopyTo(new Span<byte>(memory, data.Length));
        UnmapGPUTransferBuffer(_device, _vertexTransfer);
        RecordBufferCopy(commands, _vertexTransfer, _vertexBuffer, size, true);
        _bufferUploads++;
        _bufferUploadBytes += size;
    }

    private static void RecordBufferCopy(nint commands, nint transfer,
        nint buffer, uint bytes, bool cycle)
    {
        var pass = BeginGPUCopyPass(commands);
        var source = new GPUTransferBufferLocation { TransferBuffer = transfer };
        var destination = new GPUBufferRegion { Buffer = buffer, Size = bytes };
        UploadToGPUBuffer(pass, in source, in destination, cycle);
        EndGPUCopyPass(pass);
    }

    private void RecordDraws(nint commands, nint textureTarget, GPUTextureFormat format)
    {
        var target = new GPUColorTargetInfo
        {
            Texture = textureTarget,
            ClearColor = new() { R = _clear.R / 255f, G = _clear.G / 255f, B = _clear.B / 255f, A = _clear.A / 255f },
            LoadOp = GPULoadOp.Clear, StoreOp = GPUStoreOp.Store
        };
        _batchKeys.Clear();
        foreach (var draw in _draws)
        {
            _batchKeys.Add(new(GetPipeline(draw.Shader, format, draw.Blend), draw.Texture,
                _textures[draw.Texture], draw.ParameterOffset, draw.Shader.Parameters.Count));
        }
        var keys = CollectionsMarshal.AsSpan(_batchKeys);
        nint debugPipeline = _debugVertexStart < 0 ? 0 : GetPipeline(BuiltIn.Value, format, SpriteBlendMode.Alpha);
        var pass = BeginGPURenderPass(commands, new ReadOnlySpan<GPUColorTargetInfo>(in target), 1, 0);
        if (_vertices.Count != 0)
        {
            var vertices = new GPUBufferBinding { Buffer = _vertexBuffer };
            var indices = new GPUBufferBinding { Buffer = _indices };
            BindGPUVertexBuffers(pass, 0, (nint)(&vertices), 1);
            BindGPUIndexBuffer(pass, in indices, GPUIndexElementSize.IndexElementSize16Bit);
            nint bound = 0, pipeline = 0;
            var values = CollectionsMarshal.AsSpan(_parameters);
            for (int first = 0; first < keys.Length;)
            {
                int next = SpriteBatching.RunEnd(keys, values, first);
                ref readonly var draw = ref keys[first];
                if (pipeline != draw.Pipeline)
                {
                    pipeline = draw.Pipeline;
                    BindGPUGraphicsPipeline(pass, pipeline);
                }
                nint handle = draw.Texture;
                if (bound != handle)
                {
                    var texture = new GPUTextureSamplerBinding
                    {
                        Texture = handle,
                        Sampler = draw.Sampling == TextureSampling.Linear ? _linear : _nearest
                    };
                    BindGPUFragmentSamplers(pass, 0, (nint)(&texture), 1);
                    bound = handle;
                }
                if (draw.ParameterCount != 0)
                {
                    var data = MemoryMarshal.AsBytes(values.Slice(draw.ParameterOffset, draw.ParameterCount));
                    PushGPUFragmentUniformData(commands, 0, data, (uint)data.Length);
                }
                DrawGPUIndexedPrimitives(pass, (uint)((next - first) * 6), 1, 0, first * 4, 0);
                _drawCount++;
                first = next;
            }
        }
        if (debugPipeline != 0)
        {
            var white = new GPUTextureSamplerBinding { Texture = _white.GetValueFor(this), Sampler = _nearest };
            BindGPUGraphicsPipeline(pass, debugPipeline);
            BindGPUFragmentSamplers(pass, 0, (nint)(&white), 1);
            uint count = (uint)(_vertices.Count - _debugVertexStart);
            DrawGPUPrimitives(pass, count, 1, (uint)_debugVertexStart, 0);
            _debugDraws++;
            _debugVertices += count;
        }
        EndGPURenderPass(pass);
    }

    private static Vector4 ToVector(Color32 color) => new Vector4(color.R, color.G, color.B, color.A) / 255f;

    private void AddVertex(SpriteVertex vertex, Vector4 tint)
    {
        var screen = vertex.Position / DrawingSize;
        _vertices.Add(new(new(screen.X * 2 - 1, 1 - screen.Y * 2), vertex.UV, tint));
    }

    private readonly record struct SpriteDraw(nint Texture, SpriteShader Shader, SpriteBlendMode Blend, int ParameterOffset);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Vertex(Vector2 Position, Vector2 Uv, Vector4 Tint);
}
