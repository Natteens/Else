using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Else.Editor;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args) =>
        AppBuilder.Configure<EditorApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}

internal sealed class EditorApp : Avalonia.Application
{
    public override void Initialize() => EditorTheme.Apply(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string? project = null, assembly = null;
            var args = desktop.Args ?? [];
            for (int i = 0; i < args.Length; i++)
                if (args[i] == "--assembly" && i + 1 < args.Length) assembly = args[++i];
                else if (!args[i].StartsWith('-')) project = args[i];
            desktop.MainWindow = new EditorWindow(project, assembly);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
