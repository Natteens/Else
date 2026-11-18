using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;

namespace Else.Editor;

internal sealed class SceneViewport : Control, IDisposable
{
    private static readonly Pen GridPen = new(EditorTheme.Grid);
    private static readonly Pen AxisPen = new(EditorTheme.Axis);
    private static readonly Pen SelectionPen = new(EditorTheme.Accent, 1.5);
    private readonly Dictionary<(PreviewImage, Color32), WriteableBitmap> _bitmaps = [];
    private readonly EditorCamera _camera = new();
    private IReadOnlyList<PreviewSprite> _sprites = [];
    private Point? _drag;
    private Guid? _selection;

    public SceneViewport()
    {
        Focusable = true;
        ClipToBounds = true;
        Avalonia.Automation.AutomationProperties.SetName(this, "Scene viewport");
    }

    public event Action<Guid>? Picked;
    public event Action? ViewChanged;
    public double LastDrawMilliseconds { get; private set; }
    public long LastDrawAllocatedBytes { get; private set; }
    public int BitmapCount => _bitmaps.Count;
    public double Zoom => _camera.Zoom;
    public int DrawCount { get; private set; }

    public Guid? Selection
    {
        get => _selection;
        set { _selection = value; InvalidateVisual(); }
    }

    public void SetScene(EditorProject project, bool reset = true)
    {
        var next = new Dictionary<(PreviewImage, Color32), WriteableBitmap>();
        try
        {
            foreach (var (key, raster) in project.Rasters)
                if (!_bitmaps.ContainsKey(key)) next.Add(key, BuildBitmap(key.Item1.Image, raster));
        }
        catch
        {
            foreach (var bitmap in next.Values) bitmap.Dispose();
            throw;
        }

        foreach (var key in _bitmaps.Keys.Where(key => !project.Rasters.ContainsKey(key)).ToArray())
        {
            _bitmaps[key].Dispose();
            _bitmaps.Remove(key);
        }
        foreach (var pair in next) _bitmaps.Add(pair.Key, pair.Value);
        _sprites = project.Sprites.ToArray();
        if (reset) ResetView();
        else Refresh();
    }

    public void ResetView()
    {
        _camera.Reset();
        Refresh();
    }

    public void FrameSelection()
    {
        foreach (var sprite in _sprites)
            if (sprite.ObjectId == Selection)
            {
                var p = sprite.Matrix.Translation;
                _camera.Frame(new(p.X, p.Y));
                Refresh();
                break;
            }
    }

    public override void Render(DrawingContext context)
    {
        DrawCount++;
        var stamp = Stopwatch.GetTimestamp();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var size = Bounds.Size;
        if (size.Width <= 0 || size.Height <= 0)
            return;
        var bounds = new Rect(size);
        context.FillRectangle(EditorTheme.Canvas, bounds);
        using var clip = context.PushClip(bounds);
        var view = _camera.View(ViewportSize);
        DrawGrid(context, size, view);
        foreach (var sprite in _sprites)
        {
            var quad = sprite.Project(view);
            var sourceOrigin = sprite.FlipX
                ? sprite.FlipY ? quad.C : quad.D
                : sprite.FlipY ? quad.B : quad.A;
            var sourceRight = sprite.FlipX
                ? sprite.FlipY ? quad.B : quad.A
                : sprite.FlipY ? quad.C : quad.D;
            var sourceDown = sprite.FlipX
                ? sprite.FlipY ? quad.D : quad.C
                : sprite.FlipY ? quad.A : quad.B;
            var image = _bitmaps[(sprite.Image, sprite.Tint)];
            var rect = new Rect(image.Size);
            var x = (sourceRight.Position - sourceOrigin.Position) / (float)rect.Width;
            var y = (sourceDown.Position - sourceOrigin.Position) / (float)rect.Height;
            var transform = new Matrix(x.X, x.Y, y.X, y.Y, sourceOrigin.Position.X, sourceOrigin.Position.Y);
            var mode = sprite.Image.Settings.Sampling == TextureSampling.Nearest
                ? BitmapInterpolationMode.None : BitmapInterpolationMode.LowQuality;
            using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = mode }))
            using (context.PushTransform(transform))
                context.DrawImage(image, rect, rect);
            if (sprite.ObjectId == Selection)
            {
                context.DrawLine(SelectionPen, PointOf(quad.A.Position), PointOf(quad.B.Position));
                context.DrawLine(SelectionPen, PointOf(quad.B.Position), PointOf(quad.C.Position));
                context.DrawLine(SelectionPen, PointOf(quad.C.Position), PointOf(quad.D.Position));
                context.DrawLine(SelectionPen, PointOf(quad.D.Position), PointOf(quad.A.Position));
            }
        }
        LastDrawMilliseconds = Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
        LastDrawAllocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        Focus();
        var p = e.GetPosition(this);
        var buttons = e.GetCurrentPoint(this).Properties;
        if (buttons.IsMiddleButtonPressed || buttons.IsRightButtonPressed ||
            buttons.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            _drag = p;
            e.Pointer.Capture(this);
            e.Handled = true;
        }
        else if (buttons.IsLeftButtonPressed)
        {
            var view = _camera.View(ViewportSize);
            for (var i = _sprites.Count - 1; i >= 0; i--)
                if (Contains(_sprites[i].Project(view), new((float)p.X, (float)p.Y)))
                {
                    Picked?.Invoke(_sprites[i].ObjectId);
                    break;
                }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_drag is not { } prior) return;
        var position = e.GetPosition(this);
        _camera.Pan(new((float)(position.X - prior.X), (float)(position.Y - prior.Y)), ViewportSize);
        _drag = position;
        Refresh();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_drag is null) return;
        _drag = null;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _drag = null;

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        var p = e.GetPosition(this);
        _camera.ZoomAt((float)e.Delta.Y, new((float)p.X, (float)p.Y), ViewportSize);
        Refresh();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.F) { FrameSelection(); e.Handled = true; return; }
        if (e.Key == Avalonia.Input.Key.Home) { ResetView(); e.Handled = true; return; }
        if (e.Key is Avalonia.Input.Key.Add or Avalonia.Input.Key.Subtract or Avalonia.Input.Key.OemPlus or Avalonia.Input.Key.OemMinus)
        {
            _camera.ZoomAt(e.Key is Avalonia.Input.Key.Add or Avalonia.Input.Key.OemPlus ? 1 : -1, ViewportSize * .5f, ViewportSize);
            Refresh();
            e.Handled = true;
            return;
        }
        Vector2 delta = e.Key switch
        {
            Avalonia.Input.Key.Left => new(24, 0), Avalonia.Input.Key.Right => new(-24, 0),
            Avalonia.Input.Key.Up => new(0, 24), Avalonia.Input.Key.Down => new(0, -24), _ => Vector2.Zero
        };
        if (delta == Vector2.Zero) return;
        _camera.Pan(delta, ViewportSize);
        Refresh();
        e.Handled = true;
    }

    public void Dispose()
    {
        foreach (var bitmap in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
        _sprites = [];
        _drag = null;
    }

    private Vector2 ViewportSize => new((float)Bounds.Width, (float)Bounds.Height);

    private void Refresh()
    {
        InvalidateVisual();
        ViewChanged?.Invoke();
    }

    private static Point PointOf(Vector2 p) => new(p.X, p.Y);

    private static bool Contains(SpriteQuad quad, Vector2 point)
    {
        var origin = quad.A.Position;
        var x = quad.D.Position - origin;
        var y = quad.B.Position - origin;
        var p = point - origin;
        float determinant = x.X * y.Y - x.Y * y.X;
        if (MathF.Abs(determinant) < .001f) return false;
        float u = (p.X * y.Y - p.Y * y.X) / determinant;
        float v = (x.X * p.Y - x.Y * p.X) / determinant;
        return u is >= 0 and <= 1 && v is >= 0 and <= 1;
    }

    private static void DrawGrid(DrawingContext context, Size size, View2D view)
    {
        var origin = view.Project(Vector2.Zero);
        double spacing = view.PixelsPerUnit;
        while (spacing < 22) spacing *= 2;
        for (double x = (origin.X % spacing + spacing) % spacing; x < size.Width; x += spacing)
            context.DrawLine(GridPen, new(x, 0), new(x, size.Height));
        for (double y = (origin.Y % spacing + spacing) % spacing; y < size.Height; y += spacing)
            context.DrawLine(GridPen, new(0, y), new(size.Width, y));
        if (origin.X >= 0 && origin.X < size.Width)
            context.DrawLine(AxisPen, new(origin.X, 0), new(origin.X, size.Height));
        if (origin.Y >= 0 && origin.Y < size.Height)
            context.DrawLine(AxisPen, new(0, origin.Y), new(size.Width, origin.Y));
    }

    private static WriteableBitmap BuildBitmap(DecodedImage image, byte[] pixels)
    {
        var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Avalonia.Vector(96, 96),
            PixelFormat.Rgba8888, AlphaFormat.Premul);
        using var target = bitmap.Lock();
        int stride = image.Width * 4;
        if (target.RowBytes == stride)
            Marshal.Copy(pixels, 0, target.Address, pixels.Length);
        else
            for (var y = 0; y < image.Height; y++)
                Marshal.Copy(pixels, y * stride, target.Address + target.RowBytes * y, stride);
        return bitmap;
    }
}
