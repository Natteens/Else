using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace Else.Editor;

internal sealed partial class EditorWindow : Window
{
    private readonly SceneViewport _viewport = new();
    private readonly ListBox _tree = new();
    private readonly StackPanel _inspect = new() { Spacing = 7, Margin = new Thickness(12, 9) };
    private readonly ListBox _assets = new();
    private readonly StackPanel _logs = new() { Spacing = 4, Margin = new Thickness(10, 8) };
    private readonly TextBlock _projectTitle = EditorUI.Label("No project open");
    private readonly TextBlock _sceneName = EditorUI.Label("Scene");
    private readonly TextBlock _status = EditorUI.Label("Open an Else project to edit its startup scene.");
    private readonly TextBlock _zoom = EditorUI.Label("100%");
    private readonly Dictionary<Guid, HierarchyRow> _items = [];
    private readonly EditorWorkspace _workspace;
    private EditorProject? _project;
    private bool _closed;
    private bool _choosing;
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private CancellationTokenSource? _loadRequest;

    public EditorWindow(string? startup, string? trustedAssembly)
    {
        Title = "Else Editor";
        Width = 1320; Height = 850;
        MinWidth = 820; MinHeight = 540;
        Background = EditorTheme.Canvas;
        FontSize = 12;

        _projectTitle.FontWeight = FontWeight.SemiBold;
        _sceneName.Foreground = EditorTheme.Muted;
        _zoom.Foreground = EditorTheme.Muted;
        _viewport.ViewChanged += () => _zoom.Text = $"{_viewport.Zoom:P0}";
        _viewport.Picked += id => { if (_items.ContainsKey(id)) SelectObject(id); };
        _tree.ItemTemplate = new FuncDataTemplate<HierarchyRow>((row, _) =>
        {
            if (row is null) return null;
            var label = EditorIcons.Label("object", row.Object.Name);
            if (!row.EffectiveActive)
            {
                label.Opacity = 0.64;
                ToolTip.SetTip(label, row.Object.Active ? "Inactive because an ancestor is inactive." : "Inactive locally.");
            }
            var branch = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4,
                Margin = new Thickness(Math.Min(row.Depth, 12) * 14, 0, 0, 0)
            };
            Control arrow = new Border { Width = 18 };
            if (row.HasChildren)
            {
                var toggle = new Button { Content = _collapsed.Contains(row.Object.Id) ? "▸" : "▾",
                    Width = 18, Height = 18, Padding = new Thickness(2, 0) };
                Avalonia.Automation.AutomationProperties.SetName(toggle, $"Toggle children of {row.Object.Name}");
                toggle.Click += (_, _) =>
                {
                    if (!_collapsed.Add(row.Object.Id)) _collapsed.Remove(row.Object.Id);
                    SyncHierarchy(Selected, refreshInspector: false);
                    toggle.Content = _collapsed.Contains(row.Object.Id) ? "▸" : "▾";
                };
                arrow = toggle;
            }
            branch.Children.Add(arrow);
            branch.Children.Add(label);
            return branch;
        });
        _tree.SelectionChanged += (_, _) => Inspect(Selected is { } id ? Document?.Data.Objects.FirstOrDefault(obj => obj.Id == id) : null);
        _assets.ItemTemplate = new FuncDataTemplate<AssetEntry>((item, _) =>
        {
            if (item is null) return null;
            var row = EditorIcons.Label(EditorIcons.Asset(item.Kind), Path.GetFileName(item.Path));
            ToolTip.SetTip(row, $"{item.Path} · {item.Kind}");
            return row;
        });
        Avalonia.Automation.AutomationProperties.SetName(_tree, "Scene hierarchy");
        Avalonia.Automation.AutomationProperties.SetName(_assets, "Project assets");

        _workspace = new EditorWorkspace(new()
        {
            ["scene"] = BuildViewport(),
            ["hierarchy"] = BuildHierarchyTools(),
            ["inspector"] = Panel(Scroll(_inspect)),
            ["project"] = BuildAssetBrowser(),
            ["diagnostics"] = Panel(Scroll(_logs))
        });
        _workspace.Register(new DialogueTool());

        var file = new MenuItem { Header = "_File", ItemsSource = new[]
        {
            Menu("_Open project…", ChooseProject, "Ctrl+O"),
            Menu("Open _scene…", ChooseScene),
            Menu("Load _gameplay metadata…", ChooseGameplay),
            _saveMenu,
            Menu("Save _as…", SaveAs)
        } };
        var tools = new MenuItem { Header = "_Tools", ItemsSource = new[] { Menu("_Experimental dialogue canvas", () => _workspace.Open("dialogue")) } };
        var workspace = new MenuItem { Header = "_Workspace", ItemsSource = new[] { Menu("_Restore default layout", _workspace.Reset) } };
        var menus = new Menu { ItemsSource = new[] { file, new MenuItem { Header = "_Edit", ItemsSource = new[] { _undoMenu, _redoMenu } }, tools, workspace }, Background = EditorTheme.Panel, Padding = new Thickness(5, 1) };

        var projectInfo = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
        var brand = EditorUI.Label("Else");
        brand.FontSize = 18; brand.FontWeight = FontWeight.SemiBold; brand.Foreground = EditorTheme.Accent;
        projectInfo.Children.Add(brand);
        projectInfo.Children.Add(new Border { Background = EditorTheme.Border, Width = 1, Height = 18 });
        _projectTitle.VerticalAlignment = VerticalAlignment.Center;
        projectInfo.Children.Add(_projectTitle);

        var toolsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right };
        toolsRow.Children.Add(EditorUI.Button("Open project…", ChooseProject, EditorUI.FolderIcon));
        toolsRow.Children.Add(EditorUI.Button("Save scene", () => SaveScene()));
        var toolbar = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        toolbar.Children.Add(projectInfo);
        Grid.SetColumn(toolsRow, 1);
        toolbar.Children.Add(toolsRow);

        var shell = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        shell.Children.Add(menus);
        Put(toolbar, 1, new Thickness(10, 5));
        Grid.SetRow(_workspace.Host, 2);
        shell.Children.Add(_workspace.Host);
        _status.Foreground = EditorTheme.Muted;
        Put(_status, 3, new Thickness(10, 5));
        Content = shell;

        ConfigureAuthoring();
        Inspect(null);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.KeyModifiers != KeyModifiers.Control) return;
            switch (e.Key)
            {
                case Avalonia.Input.Key.O: ChooseProject(); break;
                case Avalonia.Input.Key.S: SaveScene(); break;
                case Avalonia.Input.Key.Z: Run(doc => doc.Undo()); break;
                case Avalonia.Input.Key.Y: Run(doc => doc.Redo()); break;
                default: return;
            }
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened += async (_, _) => { if (startup is not null) await LoadProject(startup, trustedAssembly); };
        Closed += (_, _) =>
        {
            _closed = true;
            _loadRequest?.Cancel();
            _workspace.Close();
            _viewport.Dispose();
            _project?.Dispose();
            _project = null;
        };

        void Put(Control control, int row, Thickness padding)
        {
            var border = new Border { Child = control, Background = EditorTheme.Panel, Padding = padding,
                BorderBrush = EditorTheme.Border, BorderThickness = new Thickness(0, 1, 0, 0) };
            Grid.SetRow(border, row);
            shell.Children.Add(border);
        }
    }

    private Control BuildViewport()
    {
        var region = new DockPanel();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Margin = new Thickness(8, 4) };
        _sceneName.VerticalAlignment = VerticalAlignment.Center;
        _zoom.VerticalAlignment = VerticalAlignment.Center;
        bar.Children.Add(_sceneName);
        bar.Children.Add(_zoom);
        bar.Children.Add(EditorUI.Button("Frame selection", _viewport.FrameSelection));
        bar.Children.Add(EditorUI.Button("Reset view", _viewport.ResetView));
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        region.Children.Add(new Border { Child = bar, Background = EditorTheme.Panel,
            [DockPanel.DockProperty] = Avalonia.Controls.Dock.Top });
        var hint = EditorUI.Label("Middle-drag: pan   ·   Wheel: zoom   ·   F: frame selection");
        hint.Foreground = EditorTheme.Muted;
        hint.Margin = new Thickness(8, 4);
        DockPanel.SetDock(hint, Avalonia.Controls.Dock.Bottom);
        region.Children.Add(hint);
        region.Children.Add(_viewport);
        return Panel(region);
    }

    private async void ChooseProject()
    {
        if (_choosing || _editingLocked) return;
        _choosing = true;
        try
        {
            var results = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open Else project", AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Else project") { Patterns = ["*.elseproject"] }]
            });
            if (results.FirstOrDefault()?.TryGetLocalPath() is { } path)
            {
                if (await ConfirmDiscard()) await LoadProject(path, null);
            }
        }
        catch (Exception ex) { Log(ex.Message, true); }
        finally { _choosing = false; }
    }

    private async void ChooseGameplay()
    {
        if (_choosing || _editingLocked || _projectPath is not { } project || Document is not { } doc) return;
        _choosing = true;
        try
        {
            var results = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load metadata from a trusted gameplay assembly",
                FileTypeFilter = [new FilePickerFileType(".NET assembly") { Patterns = ["*.dll"] }]
            });
            if (results.FirstOrDefault()?.TryGetLocalPath() is { } path && await ConfirmDiscard())
                await LoadProject(project, path, doc.Asset);
        }
        catch (Exception error) { Log(error.Message, true); }
        finally { _choosing = false; }
    }

    private async Task LoadProject(string path, string? assembly, AssetId? scene = null)
    {
        _loadRequest?.Cancel();
        var request = new CancellationTokenSource();
        _loadRequest = request;
        _status.Text = "Reading project, scene and preview assets…";
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        EditorProject? next = null;
        try
        {
            await _loadGate.WaitAsync(request.Token);
            try
            {
                next = await Task.Run(() => EditorProject.Open(Path.GetFullPath(path), assembly, request.Token, scene), request.Token);
            }
            finally { _loadGate.Release(); }
            if (_closed || request.IsCancellationRequested) return;
            _viewport.SetScene(next);
            _project?.Dispose();
            _project = next;
            next = null;
            _project.Document.Changed += DocumentChanged;
            _projectPath = path;
            _assemblyPath = assembly;
            _projectTitle.Text = _project.Settings.Name;
            _sceneName.Text = _project.Document.Name;
            Title = $"{_project.Settings.Name} · Else Editor";
            BuildHierarchy(_project);
            ShowFolder("");
            _logs.Children.Clear();
            Log($"Opened {_project.Document.Name} in {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms. {_viewport.BitmapCount} preview bitmap(s).");
            foreach (var diagnostic in _project.Diagnostics) Log(diagnostic, true);
            UpdateDocumentState();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!_closed && !request.IsCancellationRequested)
            {
                _status.Text = "Could not open project. See Console for details.";
                Log(ex.Message, true);
            }
        }
        finally
        {
            next?.Dispose();
            if (ReferenceEquals(_loadRequest, request)) _loadRequest = null;
            request.Dispose();
        }
    }

    private void BuildHierarchy(EditorProject project)
    {
        _collapsed.Clear();
        _expandedComponents.Clear();
        _parentChoices = null;
        _shownData = project.Document.Data;
        _shownRevision = project.Document.Revision;
        _tree.ItemsSource = _rows;
        SyncHierarchy(project.Hierarchy.FirstOrDefault()?.Object.Id);
    }

    private string DescribeValue(System.Text.Json.JsonElement value)
    {
        if (value.ValueKind == System.Text.Json.JsonValueKind.Object &&
            value.TryGetProperty("asset", out var id) && id.ValueKind == System.Text.Json.JsonValueKind.String &&
            AssetId.TryParse(id.GetString(), out var asset))
        {
            var path = _project?.Assets.FirstOrDefault(item => item.Id == asset)?.Path ?? $"Missing asset {asset}";
            return value.TryGetProperty("subAsset", out var key) ? $"{path} · {key}" : path;
        }
        if (value.ValueKind == System.Text.Json.JsonValueKind.String &&
            value.TryGetGuid(out var objectId) && _items.TryGetValue(objectId, out var target))
            return target.Object.Name;
        return value.ToString();
    }

    private void Log(string message, bool error = false)
    {
        var line = EditorUI.Label(message);
        line.Foreground = error ? EditorTheme.Warning : EditorTheme.Muted;
        _logs.Children.Add(line);
    }

    private static Control Heading(string lead, string tail)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        grid.Children.Add(EditorUI.Label(lead));
        var text = EditorUI.Label(tail);
        text.Foreground = EditorTheme.Muted;
        text.MaxWidth = 140;
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private static Control Section(string text)
    {
        var name = EditorUI.Label(text);
        name.FontWeight = FontWeight.SemiBold;
        return new Border { Child = name, Padding = new Thickness(6, 4), Background = EditorTheme.Raised };
    }

    private static Border Panel(Control control) => new() { Child = control, Background = EditorTheme.Panel };
    private static ScrollViewer Scroll(Control body) => new() { Content = body };
    private static MenuItem Menu(string header, Action action, string? gesture = null)
    {
        var item = new MenuItem { Header = header };
        if (gesture is not null) item.InputGesture = KeyGesture.Parse(gesture);
        item.Click += (_, _) => action();
        return item;
    }
}
