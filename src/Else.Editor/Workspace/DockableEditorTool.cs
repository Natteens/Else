using Avalonia.Controls;

namespace Else.Editor;

/// <summary>Creates a retained Avalonia view for one dockable editor tool.</summary>
public abstract class DockableEditorTool
{
    public abstract string Id { get; }
    public abstract string Title { get; }
    public abstract Control Build();
}
