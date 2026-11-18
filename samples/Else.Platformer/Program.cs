using Else;
using Else.Platformer;
using Else.SdlGpu;

try
{
    if (args is ["benchmark"])
    {
        MovementBenchmark.Run();
        return 0;
    }
    var app = new Application();
    var driver = args.FirstOrDefault() ?? "raylib";
    if (args.Length > 1 || driver is not ("raylib" or "direct3d12" or "vulkan"))
        throw new ArgumentException("Use [raylib|direct3d12|vulkan] or benchmark.");
    const string project = "ElseContent/Project.runtime.json";
    if (driver == "raylib") app.RunProject(project, typeof(PlayerController).Assembly);
    else app.RunProject(project, SdlGpuBackend.Create(driver), typeof(PlayerController).Assembly);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
