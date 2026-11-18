using System.Reflection;

namespace Else;

public static class EngineInfo
{
    public const string Name = "Else";

    public static string Version { get; } =
        typeof(EngineInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion ?? "unknown";
}