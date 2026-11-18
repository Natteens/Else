namespace Else.Aseprite;

/// <summary>Composites Aseprite frames with normal blending, straight alpha and layer and cel opacity.</summary>
public static class AsepriteCompositor
{
    /// <summary>Composites one frame into RGBA pixels. Hidden layers are skipped, as in Aseprite's default export.</summary>
    public static byte[] ComposeFrame(AsepriteDocument document, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(document);
        if ((uint)frameIndex >= (uint)document.Frames.Count)
            throw new ArgumentOutOfRangeException(nameof(frameIndex));
        var canvas = new byte[document.Width * document.Height * 4];
        for (int layer = 0; layer < document.Layers.Count; layer++)
        {
            var info = document.Layers[layer];
            if (!info.Visible)
                continue;
            var cel = ResolveCel(document, frameIndex, layer);
            if (cel is null)
                continue;
            Blend(canvas, document.Width, document.Height, cel, info.Opacity * cel.Opacity / 255);
        }
        return canvas;
    }

    /// <summary>Returns the cel of a layer in a frame, following a link to the cel of its target frame.</summary>
    public static AsepriteCel? ResolveCel(AsepriteDocument document, int frameIndex, int layer)
    {
        var cel = document.Frames[frameIndex].Cels.LastOrDefault(item => item.Layer == layer);
        if (cel is null || cel.Pixels is not null)
            return cel;
        if ((uint)cel.LinkedFrame >= (uint)document.Frames.Count)
            throw new InvalidDataException($"Aseprite file: a cel in frame {frameIndex} links to frame {cel.LinkedFrame}, which does not exist.");
        var target = document.Frames[cel.LinkedFrame].Cels.LastOrDefault(item => item.Layer == layer);
        if (target is null || target.Pixels is null)
            throw new InvalidDataException($"Aseprite file: a cel in frame {frameIndex} links to a frame without raw or compressed pixels for the same layer.");
        return target with { X = cel.X, Y = cel.Y, Opacity = cel.Opacity };
    }

    /// <summary>Composites every frame into one horizontal strip, with frame i starting at x = i * width.</summary>
    public static byte[] ComposeStrip(AsepriteDocument document)
    {
        int frameWidth = document.Width * 4;
        var strip = new byte[frameWidth * document.Frames.Count * document.Height];
        for (int frame = 0; frame < document.Frames.Count; frame++)
        {
            var pixels = ComposeFrame(document, frame);
            for (int y = 0; y < document.Height; y++)
                Array.Copy(pixels, y * frameWidth, strip, y * frameWidth * document.Frames.Count + frame * frameWidth, frameWidth);
        }
        return strip;
    }

    private static void Blend(byte[] canvas, int width, int height, AsepriteCel cel, int opacity)
    {
        var source = cel.Pixels!;
        float layerAlpha = opacity / 255f;
        for (int y = 0; y < cel.Height; y++)
        {
            int canvasY = cel.Y + y;
            if (canvasY < 0 || canvasY >= height)
                continue;
            for (int x = 0; x < cel.Width; x++)
            {
                int canvasX = cel.X + x;
                if (canvasX < 0 || canvasX >= width)
                    continue;
                int s = (y * cel.Width + x) * 4;
                float sourceAlpha = source[s + 3] / 255f * cel.Opacity / 255f * layerAlpha;
                if (sourceAlpha <= 0)
                    continue;
                int d = (canvasY * width + canvasX) * 4;
                float destinationAlpha = canvas[d + 3] / 255f;
                float outputAlpha = sourceAlpha + destinationAlpha * (1 - sourceAlpha);
                for (int channel = 0; channel < 3; channel++)
                {
                    float blended = (source[s + channel] * sourceAlpha + canvas[d + channel] * destinationAlpha * (1 - sourceAlpha)) / outputAlpha;
                    canvas[d + channel] = (byte)Math.Clamp(MathF.Round(blended), 0f, 255f);
                }
                canvas[d + 3] = (byte)Math.Clamp(MathF.Round(outputAlpha * 255f), 0f, 255f);
            }
        }
    }
}