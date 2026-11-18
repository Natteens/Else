using System.Numerics;

namespace Else;

internal sealed class SceneRenderer
{
    private readonly SpriteRenderQueue _sprites = new();

    public void Draw(World world, IGraphicsDevice device, IRenderSurface surface)
    {
        if (!surface.TryBeginFrame()) return;
        var errors = new CleanupErrors();
        try
        {
            device.Clear(new(19, 24, 34));
            world.Render(this, device, surface.DrawingSize);
        }
        catch (Exception error) { errors.Add(error); }
        try { surface.Present(); }
        catch (Exception error) { errors.Add(error); }
        errors.Throw();
    }

    internal void RenderCallbacks(World world, IGraphicsDevice device, Vector2 viewport)
    {
        var previous = Graphics2D.Current;
        var previousView = Graphics2D.View;
        var previousSprites = Graphics2D.Sprites;
        var previousViewport = Graphics2D.Viewport;
        Graphics2D.Current = device;
        Graphics2D.Sprites = _sprites;
        Graphics2D.Viewport = viewport;
        try
        {
            Graphics2D.View = world.FindView(viewport);
            var errors = new CleanupErrors();
            try { world.Tick(World.Phase.Render); }
            catch (Exception error) { errors.Add(error); }
            try { _sprites.Flush(device); }
            catch (Exception error) { errors.Add(error); }
            errors.Throw();
            if (Graphics2D.View is { } view && device is IDebugDrawDevice debug)
            {
                world.DrawPhysicsDiagnostics();
                var vertices = world.Debug.Prepare(view);
                if (!vertices.IsEmpty) debug.DrawDebugTriangles(vertices);
            }
        }
        finally
        {
            Graphics2D.Current = previous;
            Graphics2D.View = previousView;
            Graphics2D.Sprites = previousSprites;
            Graphics2D.Viewport = previousViewport;
        }
    }
}
