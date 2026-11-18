using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL3;

internal static unsafe class Program
{
    private const SDL_GPUTextureFormat ColorFormat = SDL_GPUTextureFormat.SDL_GPU_TEXTUREFORMAT_R8G8B8A8_UNORM;
    private static readonly SDL_FColor Background = new() { r = 0.0625f, g = 0.125f, b = 0.25f, a = 1 };

    private static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux())
        {
            Console.Error.WriteLine("This experiment requires Windows or Linux. The Metal shader build is outside its scope.");
            return 1;
        }
        var driver = args.FirstOrDefault(arg => arg != "--verify") ?? (OperatingSystem.IsWindows() ? "direct3d12" : "vulkan");
        if (driver is not ("direct3d12" or "vulkan") || driver == "direct3d12" && !OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine("Usage: Else.SdlGpu [direct3d12|vulkan] [--verify]. This experiment builds DXIL and SPIR-V.");
            return 1;
        }
        try
        {
            Run(driver, args.Contains("--verify"));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static void Run(string driver, bool verify)
    {
        Require(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO), "SDL_Init");
        SDL_Window* window = null;
        SDL_GPUDevice* device = null;
        SDL_GPUShader* vertex = null;
        SDL_GPUShader* fragment = null;
        SDL_GPUGraphicsPipeline* pipeline = null;
        SDL_GPUBuffer* vertices = null;
        SDL_GPUBuffer* indices = null;
        SDL_GPUTexture* texture = null;
        SDL_GPUTexture* offscreen = null;
        SDL_GPUSampler* sampler = null;
        bool claimed = false;
        bool idle = false;
        try
        {
            window = Require(SDL_CreateWindow("Else SDL_GPU — " + driver, 768, 512,
                SDL_WindowFlags.SDL_WINDOW_RESIZABLE | SDL_WindowFlags.SDL_WINDOW_HIGH_PIXEL_DENSITY), "SDL_CreateWindow");
            var format = driver == "vulkan" ? SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV : SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_DXIL;
            device = Require(SDL_CreateGPUDevice(format, true, driver), "SDL_CreateGPUDevice");
            Require(SDL_ClaimWindowForGPUDevice(device, window), "SDL_ClaimWindowForGPUDevice");
            claimed = true;
            int version = SDL_GetVersion();
            var properties = SDL_GetGPUDeviceProperties(device);
            var adapter = SDL_GetStringProperty(properties, SDL_PROP_GPU_DEVICE_NAME_STRING, "unknown");
            Console.WriteLine($"SDL {version / 1000000}.{version / 1000 % 1000}.{version % 1000}; video={SDL_GetCurrentVideoDriver()}; GPU={SDL_GetGPUDeviceDriver(device)}; adapter={adapter}; swapchain={SDL_GetGPUSwapchainTextureFormat(device, window)}");

            vertex = Shader(device, format, true);
            fragment = Shader(device, format, false);
            pipeline = Pipeline(device, vertex, fragment);
            vertices = Buffer(device, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_VERTEX, 64);
            indices = Buffer(device, SDL_GPUBufferUsageFlags.SDL_GPU_BUFFERUSAGE_INDEX, 12);
            texture = Texture(device, 2, 2, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER);
            var samplerInfo = new SDL_GPUSamplerCreateInfo();
            sampler = Require(SDL_CreateGPUSampler(device, &samplerInfo), "SDL_CreateGPUSampler");
            Upload(device, vertices, indices, texture);

            uint width = 0, height = 0;
            uint initialWidth = 0, initialHeight = 0;
            int frames = 0;
            bool done = false;
            long deadline = Environment.TickCount64 + 8000;
            while (!done)
            {
                SDL_Event input;
                while (SDL_PollEvent(&input))
                    if (input.type == (uint)SDL_EventType.SDL_EVENT_QUIT)
                        done = true;
                if (done) break;
                if (verify && Environment.TickCount64 >= deadline)
                    throw new InvalidOperationException("Timed out verifying the initial and resized frames.");

                var commands = Require(SDL_AcquireGPUCommandBuffer(device), "SDL_AcquireGPUCommandBuffer");
                SDL_GPUTexture* surface;
                uint nextWidth, nextHeight;
                if (!SDL_WaitAndAcquireGPUSwapchainTexture(commands, window, &surface, &nextWidth, &nextHeight))
                {
                    SDL_CancelGPUCommandBuffer(commands);
                    throw Error("SDL_WaitAndAcquireGPUSwapchainTexture");
                }
                if (surface == null)
                {
                    Require(SDL_SubmitGPUCommandBuffer(commands), "Submit empty frame");
                    SDL_Delay(16);
                    continue;
                }

                if (width != nextWidth || height != nextHeight)
                {
                    if (offscreen != null) SDL_ReleaseGPUTexture(device, offscreen);
                    offscreen = null;
                    // An acquired swapchain command buffer must be submitted even if resize allocation fails.
                    offscreen = TryCreateTarget(nextWidth, nextHeight);
                    width = nextWidth;
                    height = nextHeight;
                    Console.WriteLine($"Surface and offscreen: {width}x{height}");
                }
                Render(commands, pipeline, vertices, indices, texture, sampler, offscreen, surface, width, height);
                Require(SDL_SubmitGPUCommandBuffer(commands), "Submit frame");
                frames++;

                if (!verify) continue;
                if (frames == 1)
                {
                    VerifyPixels(device, offscreen, width, height);
                    (initialWidth, initialHeight) = (width, height);
                    Require(SDL_SetWindowSize(window, 640, 400), "SDL_SetWindowSize");
                }
                else if (width != initialWidth || height != initialHeight)
                {
                    VerifyPixels(device, offscreen, width, height);
                    break;
                }

                SDL_GPUTexture* TryCreateTarget(uint w, uint h)
                {
                    try { return Texture(device, w, h, SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_COLOR_TARGET |
                            SDL_GPUTextureUsageFlags.SDL_GPU_TEXTUREUSAGE_SAMPLER); }
                    catch
                    {
                        SDL_SubmitGPUCommandBuffer(commands);
                        throw;
                    }
                }
            }
            if (verify && done) throw new InvalidOperationException("Verification window closed before the resized frame.");
            Console.WriteLine($"Submitted {frames} frame(s).");
        }
        finally
        {
            if (device != null)
            {
                idle = SDL_WaitForGPUIdle(device);
                if (offscreen != null) SDL_ReleaseGPUTexture(device, offscreen);
                if (sampler != null) SDL_ReleaseGPUSampler(device, sampler);
                if (texture != null) SDL_ReleaseGPUTexture(device, texture);
                if (indices != null) SDL_ReleaseGPUBuffer(device, indices);
                if (vertices != null) SDL_ReleaseGPUBuffer(device, vertices);
                if (pipeline != null) SDL_ReleaseGPUGraphicsPipeline(device, pipeline);
                if (fragment != null) SDL_ReleaseGPUShader(device, fragment);
                if (vertex != null) SDL_ReleaseGPUShader(device, vertex);
                if (claimed) SDL_ReleaseWindowFromGPUDevice(device, window);
                SDL_DestroyGPUDevice(device);
            }
            if (window != null) SDL_DestroyWindow(window);
            SDL_Quit();
            Console.WriteLine($"Released resources and window; SDL_WaitForGPUIdle={idle}.");
        }
        if (!idle) throw new InvalidOperationException("GPU did not reach idle during shutdown.");
    }

    private static SDL_GPUShader* Shader(SDL_GPUDevice* device, SDL_GPUShaderFormat format, bool vertex)
    {
        var suffix = format == SDL_GPUShaderFormat.SDL_GPU_SHADERFORMAT_SPIRV ? "spv" : "dxil";
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, $"Quad.{(vertex ? "vs" : "ps")}.{suffix}"));
        fixed (byte* code = bytes, entry = vertex ? "VSMain\0"u8 : "PSMain\0"u8)
        {
            var info = new SDL_GPUShaderCreateInfo
            {
                code = code, code_size = (nuint)bytes.Length, entrypoint = entry, format = format,
                stage = vertex ? SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_VERTEX : SDL_GPUShaderStage.SDL_GPU_SHADERSTAGE_FRAGMENT,
                num_samplers = vertex ? 0u : 1u
            };
            return Require(SDL_CreateGPUShader(device, &info), "SDL_CreateGPUShader");
        }
    }

    private static SDL_GPUGraphicsPipeline* Pipeline(SDL_GPUDevice* device, SDL_GPUShader* vertex, SDL_GPUShader* fragment)
    {
        var binding = new SDL_GPUVertexBufferDescription { pitch = 16 };
        var attributes = stackalloc SDL_GPUVertexAttribute[2];
        attributes[0] = new() { format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2 };
        attributes[1] = new() { location = 1, offset = 8, format = SDL_GPUVertexElementFormat.SDL_GPU_VERTEXELEMENTFORMAT_FLOAT2 };
        var target = new SDL_GPUColorTargetDescription { format = ColorFormat };
        var info = new SDL_GPUGraphicsPipelineCreateInfo
        {
            vertex_shader = vertex, fragment_shader = fragment,
            primitive_type = SDL_GPUPrimitiveType.SDL_GPU_PRIMITIVETYPE_TRIANGLELIST,
            vertex_input_state = new()
            {
                vertex_buffer_descriptions = &binding, num_vertex_buffers = 1,
                vertex_attributes = attributes, num_vertex_attributes = 2
            },
            target_info = new() { color_target_descriptions = &target, num_color_targets = 1 }
        };
        return Require(SDL_CreateGPUGraphicsPipeline(device, &info), "SDL_CreateGPUGraphicsPipeline");
    }

    private static SDL_GPUBuffer* Buffer(SDL_GPUDevice* device, SDL_GPUBufferUsageFlags usage, uint size)
    {
        var info = new SDL_GPUBufferCreateInfo { usage = usage, size = size };
        return Require(SDL_CreateGPUBuffer(device, &info), "SDL_CreateGPUBuffer");
    }

    private static SDL_GPUTexture* Texture(SDL_GPUDevice* device, uint width, uint height, SDL_GPUTextureUsageFlags usage)
    {
        var info = new SDL_GPUTextureCreateInfo
        {
            format = ColorFormat, width = width, height = height, usage = usage, layer_count_or_depth = 1, num_levels = 1
        };
        return Require(SDL_CreateGPUTexture(device, &info), "SDL_CreateGPUTexture");
    }

    private static void Upload(SDL_GPUDevice* device, SDL_GPUBuffer* vertices, SDL_GPUBuffer* indices, SDL_GPUTexture* texture)
    {
        const uint pixelOffset = 512;
        var info = new SDL_GPUTransferBufferCreateInfo { size = pixelOffset + 512 };
        var upload = Require(SDL_CreateGPUTransferBuffer(device, &info), "Create upload buffer");
        try
        {
            ReadOnlySpan<float> xyuv = [-.6f, .6f, 0, 0, .6f, .6f, 1, 0, -.6f, -.6f, 0, 1, .6f, -.6f, 1, 1];
            ReadOnlySpan<ushort> triangles = [0, 1, 2, 2, 1, 3];
            var mapped = (byte*)SDL_MapGPUTransferBuffer(device, upload, false);
            Require(mapped, "Map upload buffer");
            MemoryMarshal.AsBytes(xyuv).CopyTo(new Span<byte>(mapped, 64));
            MemoryMarshal.AsBytes(triangles).CopyTo(new Span<byte>(mapped + 64, 12));
            new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 }.CopyTo(new Span<byte>(mapped + pixelOffset, 8));
            new byte[] { 0, 0, 255, 255, 255, 255, 0, 255 }.CopyTo(new Span<byte>(mapped + pixelOffset + 256, 8));
            SDL_UnmapGPUTransferBuffer(device, upload);
            var commands = Require(SDL_AcquireGPUCommandBuffer(device), "Acquire upload commands");
            var copy = SDL_BeginGPUCopyPass(commands);
            var vertexSource = new SDL_GPUTransferBufferLocation { transfer_buffer = upload };
            var indexSource = new SDL_GPUTransferBufferLocation { transfer_buffer = upload, offset = 64 };
            var vertexTarget = new SDL_GPUBufferRegion { buffer = vertices, size = 64 };
            var indexTarget = new SDL_GPUBufferRegion { buffer = indices, size = 12 };
            SDL_UploadToGPUBuffer(copy, &vertexSource, &vertexTarget, false);
            SDL_UploadToGPUBuffer(copy, &indexSource, &indexTarget, false);
            var pixels = new SDL_GPUTextureTransferInfo { transfer_buffer = upload, offset = pixelOffset, pixels_per_row = 64, rows_per_layer = 2 };
            var target = new SDL_GPUTextureRegion { texture = texture, w = 2, h = 2, d = 1 };
            SDL_UploadToGPUTexture(copy, &pixels, &target, false);
            SDL_EndGPUCopyPass(copy);
            Require(SDL_SubmitGPUCommandBuffer(commands), "Submit upload");
        }
        finally { SDL_ReleaseGPUTransferBuffer(device, upload); }
    }

    private static void Render(SDL_GPUCommandBuffer* commands, SDL_GPUGraphicsPipeline* pipeline,
        SDL_GPUBuffer* vertices, SDL_GPUBuffer* indices, SDL_GPUTexture* texture, SDL_GPUSampler* sampler,
        SDL_GPUTexture* offscreen, SDL_GPUTexture* surface, uint width, uint height)
    {
        var target = new SDL_GPUColorTargetInfo
        {
            texture = offscreen, clear_color = Background, cycle = true,
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_CLEAR, store_op = SDL_GPUStoreOp.SDL_GPU_STOREOP_STORE
        };
        var pass = SDL_BeginGPURenderPass(commands, &target, 1, null);
        SDL_BindGPUGraphicsPipeline(pass, pipeline);
        var vertex = new SDL_GPUBufferBinding { buffer = vertices };
        var index = new SDL_GPUBufferBinding { buffer = indices };
        var image = new SDL_GPUTextureSamplerBinding { texture = texture, sampler = sampler };
        SDL_BindGPUVertexBuffers(pass, 0, &vertex, 1);
        SDL_BindGPUIndexBuffer(pass, &index, SDL_GPUIndexElementSize.SDL_GPU_INDEXELEMENTSIZE_16BIT);
        SDL_BindGPUFragmentSamplers(pass, 0, &image, 1);
        SDL_DrawGPUIndexedPrimitives(pass, 6, 1, 0, 0, 0);
        SDL_EndGPURenderPass(pass);
        var blit = new SDL_GPUBlitInfo
        {
            source = new() { texture = offscreen, w = width, h = height },
            destination = new() { texture = surface, w = width, h = height },
            load_op = SDL_GPULoadOp.SDL_GPU_LOADOP_DONT_CARE
        };
        SDL_BlitGPUTexture(commands, &blit);
    }

    private static void VerifyPixels(SDL_GPUDevice* device, SDL_GPUTexture* texture, uint width, uint height)
    {
        var info = new SDL_GPUTransferBufferCreateInfo
        {
            usage = SDL_GPUTransferBufferUsage.SDL_GPU_TRANSFERBUFFERUSAGE_DOWNLOAD, size = 1024
        };
        var readback = Require(SDL_CreateGPUTransferBuffer(device, &info), "Create readback buffer");
        try
        {
            var commands = Require(SDL_AcquireGPUCommandBuffer(device), "Acquire readback commands");
            var copy = SDL_BeginGPUCopyPass(commands);
            var sample = new SDL_GPUTextureRegion { texture = texture, x = width / 3, y = height / 3, w = 1, h = 1, d = 1 };
            var result = new SDL_GPUTextureTransferInfo { transfer_buffer = readback, pixels_per_row = 64, rows_per_layer = 1 };
            SDL_DownloadFromGPUTexture(copy, &sample, &result);
            sample.x = sample.y = 0;
            result.offset = 512;
            SDL_DownloadFromGPUTexture(copy, &sample, &result);
            SDL_EndGPUCopyPass(copy);
            var fence = Require(SDL_SubmitGPUCommandBufferAndAcquireFence(commands), "Submit readback");
            try { Require(SDL_WaitForGPUFences(device, true, &fence, 1), "Wait readback"); }
            finally { SDL_ReleaseGPUFence(device, fence); }
            var pixels = Require((byte*)SDL_MapGPUTransferBuffer(device, readback, false), "Map readback");
            try
            {
                var interior = Convert.ToHexString(new ReadOnlySpan<byte>(pixels, 4));
                var border = Convert.ToHexString(new ReadOnlySpan<byte>(pixels + 512, 4));
                if (interior != "0000FFFF" || border != "102040FF")
                    throw new InvalidOperationException($"Unexpected {width}x{height} pixels: quad={interior}, clear={border}.");
                Console.WriteLine($"Verified {width}x{height}: textured quad={interior}, clear={border}.");
            }
            finally { SDL_UnmapGPUTransferBuffer(device, readback); }
        }
        finally { SDL_ReleaseGPUTransferBuffer(device, readback); }
    }

    private static T* Require<T>(T* value, string operation) where T : unmanaged =>
        value != null ? value : throw Error(operation);
    private static void Require(bool success, string operation)
    {
        if (!success) throw Error(operation);
    }
    private static InvalidOperationException Error(string operation) => new($"{operation}: {SDL_GetError()}");
}
