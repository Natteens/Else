namespace Else;

public sealed class Texture2D
{
    internal Texture2D(GraphicsResources owner, AssetDatabase source, AssetId id, TextureDescriptor descriptor, GraphicsTextureHandle handle)
    {
        Owner = owner;
        Source = source;
        Id = id;
        Width = descriptor.Width;
        Height = descriptor.Height;
        Sampling = descriptor.Settings.Sampling;
        Handle = handle;
    }

    public AssetId Id { get; }
    public int Width { get; }
    public int Height { get; }
    public TextureSampling Sampling { get; }
    public bool IsValid => Handle.IsValid;
    internal GraphicsResources Owner { get; }
    internal AssetDatabase Source { get; }
    internal GraphicsTextureHandle Handle { get; set; }
}
