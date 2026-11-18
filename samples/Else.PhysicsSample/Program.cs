using Else;
using Else.PhysicsSample;
using Else.SdlGpu;

try
{
    if (args is ["benchmark"])
    {
        PhysicsBenchmark.Run();
        return 0;
    }
    string driver = args.FirstOrDefault() ?? "raylib";
    if (args.Length > 2 || driver is not ("raylib" or "direct3d12" or "vulkan") || driver == "raylib" && args.Length == 2)
        throw new ArgumentException("Use [raylib|direct3d12|vulkan] [SDL-capture-directory], or benchmark.");
    var app = new Application();
    if (driver == "raylib")
        app.RunProject("ElseContent/Project.runtime.json", typeof(PhysicsDemo).Assembly);
    else
    {
        var capture = args.Length == 2 ? new SdlGpuCapture() : null;
        if (capture is not null) PhysicsDemo.Capture = new(app, capture, args[1]);
        app.RunProject("ElseContent/Project.runtime.json", SdlGpuBackend.Create(driver, capture), typeof(PhysicsDemo).Assembly);
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
