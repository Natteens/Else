using Else;
using Else.GraphicsSample;
using Else.SdlGpu;

try
{
    if (args.FirstOrDefault() == "debug")
    {
        DebugDemo.Run(args[1..]);
        return 0;
    }

    if (args.Length > 4) throw new ArgumentException("Usage: Else.GraphicsSample [direct3d12|vulkan] [sprite-count] [capture-directory] [materials|shared|grouped|mixed-texture|overlap|sheet]");
    int count = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 3;
    if (count is < 3 or > 10000) throw new ArgumentOutOfRangeException(nameof(count), "Use 3 through 10000 sprites.");
    var scenario = args.ElementAtOrDefault(3) ?? "materials";
    if (scenario is not ("materials" or "shared" or "grouped" or "mixed-texture" or "overlap" or "sheet"))
        throw new ArgumentException($"Unknown graphics scenario: {scenario}.");
    if (scenario == "overlap" && count != 3)
        throw new ArgumentException("The overlap scenario uses exactly three sprites.");
    MaterialDemo.Scenario = scenario;
    var app = new Application();
    var capture = args.Length >= 3 ? new SdlGpuCapture() : null;
    var backend = SdlGpuBackend.Create(args.FirstOrDefault(), capture);
    MaterialDemo.SpriteCount = count;
    if (capture is not null)
        MaterialDemo.Measure = new(app, backend, capture, args[2]);
    app.RunProject("ElseContent/Project.runtime.json", backend, typeof(MaterialDemo).Assembly);
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
