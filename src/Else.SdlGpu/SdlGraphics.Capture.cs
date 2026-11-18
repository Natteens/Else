
using static SDL3.SDL;
using static Else.SdlGpu.SdlCall;

namespace Else.SdlGpu;

internal sealed unsafe partial class SdlGraphics
{

    private void CaptureFrame(nint commands, nint surface, Action<SdlGpuFrame> receive)
    {
        nint offscreen = 0;
        nint download = 0;
        try
        {
            int width = (int)DrawableSize.X;
            int height = (int)DrawableSize.Y;
            int rowBytes = checked(width * 4);
            int pitch = checked((rowBytes + 255) & ~255);
            try
            {
                const GPUTextureFormat format = GPUTextureFormat.R8G8B8A8Unorm;
                var textureInfo = new GPUTextureCreateInfo
                {
                    Format = format, Width = (uint)width, Height = (uint)height, LayerCountOrDepth = 1, NumLevels = 1,
                    Usage = GPUTextureUsageFlags.ColorTarget | GPUTextureUsageFlags.Sampler
                };
                offscreen = Check(CreateGPUTexture(_device, in textureInfo), "create the capture texture");
                var transfer = new GPUTransferBufferCreateInfo
                {
                    Usage = GPUTransferBufferUsage.Download, Size = checked((uint)(pitch * height))
                };
                download = Check(CreateGPUTransferBuffer(_device, in transfer), "allocate readback staging memory");

                if (_vertices.Count != 0) RecordVertexUpload(commands);
                RecordDraws(commands, offscreen, format);
                var blit = new GPUBlitInfo
                {
                    Source = new() { Texture = offscreen, W = (uint)width, H = (uint)height },
                    Destination = new() { Texture = surface, W = (uint)width, H = (uint)height },
                    LoadOp = GPULoadOp.DontCare
                };
                BlitGPUTexture(commands, in blit);
                var copy = BeginGPUCopyPass(commands);
                var pixels = new GPUTextureRegion { Texture = offscreen, W = (uint)width, H = (uint)height, D = 1 };
                var target = new GPUTextureTransferInfo { TransferBuffer = download, PixelsPerRow = (uint)pitch / 4, RowsPerLayer = (uint)height };
                DownloadFromGPUTexture(copy, in pixels, in target);
                EndGPUCopyPass(copy);
            }
            catch (Exception error)
            {
                Submit(commands, error);
                throw;
            }

            var fence = Check(SubmitGPUCommandBufferAndAcquireFence(commands), "submit the capture frame");
            try { Check(WaitForGPUFences(_device, true, (nint)(&fence), 1), "wait for the capture"); }
            finally { ReleaseGPUFence(_device, fence); }
            var rgba = new byte[checked(rowBytes * height)];
            var mapped = Check((byte*)MapGPUTransferBuffer(_device, download, false), "map captured pixels");
            try
            {
                for (int row = 0; row < height; row++)
                    new ReadOnlySpan<byte>(mapped + row * pitch, rowBytes).CopyTo(rgba.AsSpan(row * rowBytes, rowBytes));
            }
            finally { UnmapGPUTransferBuffer(_device, download); }
            receive(new(width, height, rgba));
        }
        finally
        {
            if (download != 0) ReleaseGPUTransferBuffer(_device, download);
            if (offscreen != 0) ReleaseGPUTexture(_device, offscreen);
        }
    }
}
