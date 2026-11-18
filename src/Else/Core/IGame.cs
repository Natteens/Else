namespace Else;

public interface IGame
{
    void Initialize() { }

    /// <summary>Sets up gameplay in the world and input context owned by this run.</summary>
    void Initialize(World world, InputContext input) => Initialize();

    void Update(FrameTime time);
    /// <summary>Releases game-owned resources before world and window teardown.</summary>
    /// <remarks>Called if initialization was attempted, including when it throws.</remarks>
    void Shutdown();
}
