using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Dock.Avalonia.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;

namespace Else.Editor;

internal sealed class EditorWorkspace
{
    private readonly Dictionary<string, DockableEditorTool> _tools = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Surface> _open = new(StringComparer.Ordinal);
    private readonly Factory _factory = new();
    private readonly Dictionary<string, Control> _permanent;
    private ToolDock _center = null!;

    public EditorWorkspace(Dictionary<string, Control> permanent)
    {
        _permanent = permanent;
        Host = new DockControl { Factory = _factory };
        Host.DataTemplates.Add(new FuncDataTemplate<Surface>((surface, _) => surface?.View));
        _factory.DockableClosed += (_, e) =>
        {
            if (e.Dockable is Surface item && _open.Remove(item.Id))
                Release(item);
        };
        Reset();
    }

    public DockControl Host { get; }

    public void Register(DockableEditorTool tool) => _tools.Add(tool.Id, tool);

    public void Open(string id)
    {
        if (!_open.TryGetValue(id, out var item))
        {
            var definition = _tools[id];
            item = Pane(id, definition.Title, definition.Build(), closable: true);
            _open.Add(id, item);
            _factory.AddDockable(_center, item);
        }
        _factory.SetActiveDockable(item);
    }

    public void Reset()
    {
        Host.Layout = null;
        foreach (var item in _open.Values) Release(item);
        _open.Clear();
        var scene = Pane("scene", "Scene", _permanent["scene"]);
        var hierarchy = Pane("hierarchy", "Hierarchy", _permanent["hierarchy"]);
        var inspector = Pane("inspector", "Inspector", _permanent["inspector"]);
        var project = Pane("project", "Assets", _permanent["project"]);
        var diagnostics = Pane("diagnostics", "Console", _permanent["diagnostics"]);

        _center = Tabs(.56, Alignment.Left, scene);
        var columns = Split(Orientation.Horizontal, .72,
            Tabs(.20, Alignment.Left, hierarchy), _center, Tabs(.24, Alignment.Right, inspector));
        var body = Split(Orientation.Vertical, 1, columns, Tabs(.28, Alignment.Bottom, project, diagnostics));
        var root = _factory.CreateRootDock();
        root.Id = "else-workspace";
        root.VisibleDockables = _factory.CreateList<IDockable>(body);
        root.DefaultDockable = body;
        root.ActiveDockable = body;
        _factory.InitLayout(root);
        Host.Layout = root;
    }

    public void Close()
    {
        foreach (var item in _open.Values) Release(item);
        _open.Clear();
        Host.Layout = null;
    }

    private static void Release(Surface surface)
    {
        if (surface.View is IDisposable disposable) disposable.Dispose();
    }

    private ProportionalDock Split(Orientation orientation, double proportion, params IDockable[] docks)
    {
        var items = new List<IDockable>();
        foreach (var dock in docks)
        {
            if (items.Count > 0) items.Add(new ProportionalDockSplitter());
            items.Add(dock);
        }
        return new ProportionalDock { Orientation = orientation, Proportion = proportion,
            VisibleDockables = _factory.CreateList(items.ToArray()), IsCollapsable = false };
    }

    private ToolDock Tabs(double size, Alignment alignment, params Surface[] items) => new()
    {
        Alignment = alignment, Proportion = size, IsCollapsable = false,
        VisibleDockables = _factory.CreateList<IDockable>(items), ActiveDockable = items[0]
    };

    private static Surface Pane(string id, string title, Control view, bool closable = false) => new(view)
    {
        Id = id, Title = title, CanClose = closable, CanPin = false, CanFloat = false
    };

    private sealed class Surface(Control view) : Tool
    {
        public Control View { get; } = view;
    }
}
