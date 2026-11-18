using Else;
using Else.Sandbox;
using Else.SdlGpu;

try
{
    if (args.Length > 1)
        throw new ArgumentException("Usage: Else.Sandbox.SdlGpu [direct3d12|vulkan]");
    var backend = SdlGpuBackend.Create(args.FirstOrDefault());
    new Application().RunProject("ElseContent/Project.runtime.json", backend, typeof(PlayerController).Assembly);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
