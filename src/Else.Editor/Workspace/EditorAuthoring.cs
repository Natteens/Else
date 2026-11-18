using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace Else.Editor;

internal sealed partial class EditorWindow
{
    private readonly MenuItem _saveMenu = new() { Header = "_Save scene", InputGesture = KeyGesture.Parse("Ctrl+S") };
    private readonly MenuItem _undoMenu = new() { Header = "_Undo", InputGesture = KeyGesture.Parse("Ctrl+Z") };
    private readonly MenuItem _redoMenu = new() { Header = "_Redo", InputGesture = KeyGesture.Parse("Ctrl+Y") };
    private ObservableCollection<HierarchyRow> _rows = [];
    private readonly HashSet<Guid> _collapsed = [];
    private readonly Dictionary<Guid, bool> _expandedComponents = [];
    private readonly TextBox _search = new() { PlaceholderText = "Search hierarchy" };
    private readonly TextBlock _hierarchyTitle = EditorUI.Label("Scene");
    private string _folder = "";
    private readonly TextBlock _folderPath = EditorUI.Label("Assets");
    private string? _projectPath;
    private string? _assemblyPath;
    private bool _closingConfirmed;
    private bool _promptingClose;
    private bool _updating;
    private bool _editingLocked;
    private bool _keepInspector;
    private long _shownRevision;
    private SceneData? _shownData;
    private Choice[]? _parentChoices;
    private TextBox? _nameField;
    private SceneDocument? Document => _project?.Document;
    private Guid? Selected => (_tree.SelectedItem as HierarchyRow)?.Object.Id;

    private void ConfigureAuthoring()
    {
        _saveMenu.Click += (_, _) => SaveScene();
        _undoMenu.Click += (_, _) => Run(doc => doc.Undo());
        _redoMenu.Click += (_, _) => Run(doc => doc.Redo());
        _tree.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Delete && Selected is { } id)
            {
                Run(doc => doc.Delete(id));
                e.Handled = true;
            }
            if (e.Key == Avalonia.Input.Key.F2 && _nameField is { } name)
            {
                name.Focus();
                name.SelectAll();
                e.Handled = true;
            }
        };
        Closing += async (_, e) =>
        {
            if (_closingConfirmed || Document?.Dirty != true) return;
            e.Cancel = true;
            if (_promptingClose) return;
            _promptingClose = true;
            try
            {
                if (await ConfirmDiscard())
                {
                    _closingConfirmed = true;
                    Close();
                }
            }
            finally { _promptingClose = false; }
        };
        UpdateDocumentState();
    }

    private Control BuildAssetBrowser()
    {
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, Margin = new Thickness(6) };
        top.Children.Add(EditorUI.Button("Up", () => ShowFolder(ParentFolder(_folder))));
        top.Children.Add(_folderPath);
        _assets.DoubleTapped += (_, _) =>
        {
            if (_assets.SelectedItem is AssetEntry { Kind: AssetKind.Directory } folder) ShowFolder(folder.Path);
        };
        _assets.KeyDown += (_, e) =>
        {
            if (e.Key == Avalonia.Input.Key.Enter && _assets.SelectedItem is AssetEntry { Kind: AssetKind.Directory } folder)
            {
                ShowFolder(folder.Path);
                e.Handled = true;
            }
        };
        var panel = new DockPanel();
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(_assets);
        return Panel(panel);
    }

    private void ShowFolder(string path)
    {
        _folder = path;
        _folderPath.Text = path.Length == 0 ? "Assets" : $"Assets / {path}";
        _assets.ItemsSource = _project?.Assets.Where(entry => ParentFolder(entry.Path) == path)
            .OrderBy(entry => entry.Kind != AssetKind.Directory).ThenBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static string ParentFolder(string path) =>
        path.LastIndexOf('/') is var separator && separator >= 0 ? path[..separator] : "";

    private Control BuildHierarchyTools()
    {
        var add = EditorUI.Button("New object", () => Run(doc => SelectObject(doc.Create())));
        _search.TextChanged += (_, _) => SyncHierarchy(Selected);
        _tree.ContextMenu = new()
        {
            ItemsSource = new[]
            {
                Menu("Create child", () => { if (Selected is { } id) Run(doc => SelectObject(doc.Create(id))); }),
                Menu("Delete", () => { if (Selected is { } id) Run(doc => doc.Delete(id)); })
            }
        };
        var top = new StackPanel { Spacing = 5, Margin = new Thickness(6) };
        top.Children.Add(_hierarchyTitle);
        top.Children.Add(add);
        top.Children.Add(_search);
        var panel = new DockPanel();
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(_tree);
        return Panel(panel);
    }

    private void SelectObject(Guid id)
    {
        _search.Text = "";
        var current = _items.GetValueOrDefault(id)?.Object;
        while (current?.Parent is { } parent)
        {
            _collapsed.Remove(parent);
            current = _items.GetValueOrDefault(parent)?.Object;
        }
        SyncHierarchy(id);
    }

    private void SyncHierarchy(Guid? selected, bool refreshInspector = true)
    {
        if (_project is null) return;
        _updating = true;
        try
        {
            var hierarchy = _project.Hierarchy;
            _items.Clear();
            var visible = new List<HierarchyRow>();
            var filter = _search.Text?.Trim() ?? "";
            var hiddenDepth = int.MaxValue;
            foreach (var row in hierarchy)
            {
                _items.Add(row.Object.Id, row);
                if (filter.Length != 0)
                {
                    if (row.Object.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) visible.Add(row);
                    continue;
                }
                if (row.Depth > hiddenDepth) continue;
                hiddenDepth = _collapsed.Contains(row.Object.Id) ? row.Depth : int.MaxValue;
                visible.Add(row);
            }

            UpdateVisibleRows(visible);
            _tree.SelectedItem = _rows.FirstOrDefault(row => row.Object.Id == selected);
        }
        finally { _updating = false; }
        if (refreshInspector || Selected != selected)
            Inspect(Selected is { } id ? Document?.Data.Objects.FirstOrDefault(obj => obj.Id == id) : null);
    }

    private void UpdateVisibleRows(List<HierarchyRow> visible)
    {
        var first = 0;
        var common = Math.Min(_rows.Count, visible.Count);
        while (first < common && _rows[first].Object.Id == visible[first].Object.Id) first++;
        if (first != common || _rows.Count != visible.Count)
        {
            if (visible.Count == _rows.Count + 1 &&
                _rows.Skip(first).Select(row => row.Object.Id).SequenceEqual(visible.Skip(first + 1).Select(row => row.Object.Id)))
                _rows.Insert(first, visible[first]);
            else if (visible.Count == _rows.Count - 1 &&
                _rows.Skip(first + 1).Select(row => row.Object.Id).SequenceEqual(visible.Skip(first).Select(row => row.Object.Id)))
                _rows.RemoveAt(first);
            else if (visible.Count != _rows.Count || !TryMove())
            {
                _rows = new(visible);
                _tree.ItemsSource = _rows;
                return;
            }
        }
        for (int i = 0; i < visible.Count; i++)
        {
            var before = _rows[i];
            var after = visible[i];
            if (before.Object.Name != after.Object.Name || before.Object.Active != after.Object.Active ||
                before.EffectiveActive != after.EffectiveActive || before.HasChildren != after.HasChildren || before.Depth != after.Depth)
                _rows[i] = after;
        }
        bool TryMove()
        {
            var target = visible[first].Object.Id;
            for (int i = first + 1; i < _rows.Count; i++)
                if (_rows[i].Object.Id == target && MatchesMove(i, first))
                {
                    _rows.Move(i, first);
                    return true;
                }
            var moved = _rows[first].Object.Id;
            int destination = visible.FindIndex(first + 1, row => row.Object.Id == moved);
            if (destination < 0 || !MatchesMove(first, destination)) return false;
            _rows.Move(first, destination);
            return true;
        }

        bool MatchesMove(int source, int destination)
        {
            for (int i = first; i < visible.Count; i++)
            {
                var index = i == destination ? source :
                    source < destination && i >= source && i < destination ? i + 1 :
                    destination < source && i > destination && i <= source ? i - 1 : i;
                if (_rows[index].Object.Id != visible[i].Object.Id) return false;
            }
            return true;
        }
    }

    private void DocumentChanged()
    {
        if (_project is null) return;
        if (_project.Document.Revision != _shownRevision)
        {
            var selected = Selected;
            var previous = _shownData;
            var current = _project.Document.Data;
            var hierarchyChanged = previous is null ||
                !previous.Objects.Select(obj => (obj.Id, obj.Parent, obj.Name, obj.Active))
                    .SequenceEqual(current.Objects.Select(obj => (obj.Id, obj.Parent, obj.Name, obj.Active)));
            var previewChanged = previous is null || previous.Objects.Length != current.Objects.Length ||
                !previous.Objects.Zip(current.Objects, SamePreview).All(same => same);
            var selectionChanged = selected is { } id &&
                !ReferenceEquals(previous?.Objects.FirstOrDefault(obj => obj.Id == id), current.Objects.FirstOrDefault(obj => obj.Id == id));
            if (previous is null || !previous.Objects.Select(obj => (obj.Id, obj.Name))
                .SequenceEqual(current.Objects.Select(obj => (obj.Id, obj.Name))))
                _parentChoices = null;
            _shownData = current;
            _shownRevision = _project.Document.Revision;
            if (previewChanged)
            {
                _project.Refresh();
                _viewport.SetScene(_project, reset: false);
                foreach (var diagnostic in _project.Diagnostics) Log(diagnostic, true);
            }
            else if (hierarchyChanged) _project.RefreshHierarchy();
            if (hierarchyChanged)
                SyncHierarchy(selected, refreshInspector: !_keepInspector);
            else if (selectionChanged && !_keepInspector)
                Inspect(current.Objects.FirstOrDefault(obj => obj.Id == selected));
        }
        UpdateDocumentState();

        static bool SamePreview(ObjectData before, ObjectData after) =>
            ReferenceEquals(before, after) ||
            before.Id == after.Id && before.Active == after.Active && before.Parent == after.Parent && before.Transform == after.Transform &&
            before.Components.Where(component => component.Type == "Else.SpriteRenderer")
                .SequenceEqual(after.Components.Where(component => component.Type == "Else.SpriteRenderer"));
    }

    private void UpdateDocumentState()
    {
        var doc = Document;
        _undoMenu.IsEnabled = doc?.CanUndo == true;
        _redoMenu.IsEnabled = doc?.CanRedo == true;
        _saveMenu.IsEnabled = doc?.Dirty == true;
        if (doc is null) return;
        _sceneName.Text = doc.Name + (doc.Dirty ? " *" : "");
        _hierarchyTitle.Text = doc.Name + "  ·  Scene";
        _status.Text = $"{doc.Data.Objects.Length} objects · {(doc.Dirty ? "Unsaved changes" : "Saved")}";
    }

    private void Run(Action<SceneDocument> edit, bool keepInspector = false)
    {
        if (_editingLocked || _loadRequest is not null || Document is not { } doc) return;
        var previous = _keepInspector;
        _keepInspector = keepInspector;
        try { edit(doc); }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or InvalidOperationException or JsonException or FormatException or UnauthorizedAccessException)
        {
            _status.Text = error.Message;
            Log(error.Message, true);
        }
        finally { _keepInspector = previous; }
    }

    private bool SaveScene(bool overwrite = false)
    {
        if (_editingLocked || _loadRequest is not null || Document is not { } doc) return false;
        try { doc.Save(overwrite); return true; }
        catch (SceneConflictException error)
        {
            _status.Text = error.Message;
            ResolveSaveConflict();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            _status.Text = error.Message;
            Log(error.Message, true);
        }
        return false;
    }

    private async void ResolveSaveConflict()
    {
        if (_editingLocked || _loadRequest is not null || Document is not { } doc) return;
        var result = await Ask("Scene changed on disk", "Reload the file or replace it with your unsaved scene.", "Reload", "Overwrite", "Cancel");
        if (result == "Overwrite") SaveScene(overwrite: true);
        if (result == "Reload" && _projectPath is { } path) await LoadProject(path, _assemblyPath, doc.Asset);
    }

    private async void ChooseScene()
    {
        if (_editingLocked || _project is null || _projectPath is not { } path) return;
        var entries = _project.Assets.Where(asset => asset.Kind == AssetKind.Scene).ToArray();
        var choice = await Ask("Open scene", "Choose an indexed scene.", entries.Select(item => item.Path).ToArray());
        var entry = entries.FirstOrDefault(item => item.Path == choice);
        if (entry is not null && await ConfirmDiscard()) await LoadProject(path, _assemblyPath, entry.Id);
    }

    private async void SaveAs()
    {
        if (_editingLocked || _loadRequest is not null || Document is not { } doc) return;
        _editingLocked = true;
        string? path;
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = "Save scene as", DefaultExtension = "scene",
                SuggestedFileName = doc.Name + " Copy.scene",
                FileTypeChoices = [new("Else scene") { Patterns = ["*.scene"] }]
            });
            path = file is null ? null : Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file);
        }
        catch (Exception error)
        {
            _status.Text = error.Message;
            Log(error.Message, true);
            return;
        }
        finally { _editingLocked = false; }
        if (path is null || _closed || !ReferenceEquals(doc, Document)) return;
        Run(current => current.SaveAs(path));
        ShowFolder(_folder);
    }

    private async Task<bool> ConfirmDiscard()
    {
        if (Document?.Dirty != true) return true;
        var result = await Ask("Unsaved scene", "Save your changes before leaving this scene?", "Save", "Discard", "Cancel");
        return result == "Discard" || result == "Save" && SaveScene();
    }

    private async Task<string?> Ask(string title, string message, params string[] choices)
    {
        var body = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        body.Children.Add(EditorUI.Label(message));
        var dialog = new Window { Title = title, Width = 400, MaxHeight = 520, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Content = new ScrollViewer { Content = body } };
        foreach (var choice in choices)
            body.Children.Add(EditorUI.Button(choice, () => dialog.Close(choice)));
        _editingLocked = true;
        try { return await dialog.ShowDialog<string?>(this); }
        finally { _editingLocked = false; }
    }

    private void Inspect(ObjectData? obj)
    {
        if (_updating) return;
        _viewport.Selection = obj?.Id;
        _inspect.Children.Clear();
        _nameField = null;
        if (obj is null || _project is null)
        {
            _inspect.Children.Add(EditorUI.Label("Select a GameObject."));
            return;
        }
        var id = obj.Id;
        _nameField = AddField("Name", obj.Name, text => Run(doc => doc.Rename(id, text)));
        Check("Active locally", obj.Active, active => Run(doc => doc.Activate(id, active), keepInspector: true), _inspect);
        var excludedParents = new HashSet<Guid>();
        var descendants = new Stack<Guid>();
        descendants.Push(id);
        while (descendants.TryPop(out var item))
        {
            excludedParents.Add(item);
            foreach (var child in _project.Children[item]) descendants.Push(child.Id);
        }
        _parentChoices ??= _project.Document.Data.Objects
            .Select(other => new Choice(other.Name, JsonSerializer.SerializeToElement(other.Id), other.Id))
            .Prepend(new("Scene root", NullValue)).ToArray();
        var parentOptions = _parentChoices.Where(choice => choice.Target is not { } target || !excludedParents.Contains(target)).ToArray();
        Picker("Parent", parentOptions, JsonSerializer.SerializeToElement(obj.Parent), value =>
            Run(doc => doc.Reparent(id, value.ValueKind == JsonValueKind.Null ? null : value.GetGuid())), _inspect);
        _inspect.Children.Add(Section("Transform"));
        AddField("Position XYZ", Format(obj.Transform.Position), text =>
            EditTransform(t => new() { Position = ParseFloats(text, 3), Rotation = t.Rotation, Scale = t.Scale }));
        AddField("Rotation XYZ (°)", Format(Euler(obj.Transform.Rotation)), text =>
            EditTransform(t => new() { Position = t.Position, Rotation = Rotation(text), Scale = t.Scale }));
        AddField("Scale XYZ", Format(obj.Transform.Scale), text =>
            EditTransform(t => new() { Position = t.Position, Rotation = t.Rotation, Scale = ParseFloats(text, 3) }));

        foreach (var component in obj.Components)
        {
            var metadata = _project.Metadata(component);
            var details = new StackPanel { Spacing = 4 };
            Check("Enabled", component.Enabled, enabled => Run(doc => doc.EnableComponent(id, component.Id, enabled), keepInspector: true), details);
            if (metadata is null)
            {
                details.Children.Add(EditorUI.Label("Gameplay metadata unavailable. Use File > Load gameplay metadata to edit these fields."));
                foreach (var (key, value) in _project.InspectorValues(component))
                    details.Children.Add(Heading(DisplayName(key), DescribeValue(value)));
            }
            else
            {
                foreach (var member in metadata.Members.Where(member => member.VisibleInInspector))
                {
                    var value = component.Values.GetValueOrDefault(member.Name);
                    if (value.ValueKind == JsonValueKind.Undefined)
                        foreach (var alias in member.Aliases)
                            if (component.Values.TryGetValue(alias, out value)) break;
                    BuildMember(details, member, value, next =>
                        Run(doc => doc.SetValue(id, component.Id, member, next), keepInspector: true));
                }
                foreach (var (key, value) in component.Values.Where(pair => !metadata.Schema.Keys.ContainsKey(pair.Key)))
                    details.Children.Add(Heading(DisplayName(key), value.GetRawText()));
            }
            details.Children.Add(EditorUI.Button("Remove component", () => Run(doc => doc.RemoveComponent(id, component.Id))));
            var section = new Expander
            {
                Header = EditorIcons.Label(EditorIcons.Component(metadata), DisplayName(metadata?.ClrType.Name ?? component.Type.Split('.').Last())),
                Content = details, IsExpanded = _expandedComponents.GetValueOrDefault(component.Id, true),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            section.PropertyChanged += (_, e) =>
            {
                if (e.Property == Expander.IsExpandedProperty) _expandedComponents[component.Id] = section.IsExpanded;
            };
            _inspect.Children.Add(section);
        }
        var types = _project.ComponentTypes.Select(type => new ComponentChoice(type.Id,
            DisplayName(type.ClrType.Name) + (type.ClrType.Assembly == typeof(Component).Assembly ? " · Built-in" : " · Gameplay")))
            .OrderBy(type => type.Label).ToArray();
        var componentPicker = new AutoCompleteBox
        {
            PlaceholderText = "Search components", ItemsSource = types,
            ValueMemberBinding = new Avalonia.Data.Binding(nameof(ComponentChoice.Label))
        };
        var add = EditorUI.Button("Add Component", () =>
        {
            if (componentPicker.SelectedItem is ComponentChoice type)
                Run(doc => doc.AddComponent(id, type.TypeId));
        });
        _inspect.Children.Add(componentPicker);
        _inspect.Children.Add(add);

        void EditTransform(Func<TransformData, TransformData> edit) =>
            Run(doc => doc.Transform(id, edit(doc.Data.Objects.Single(item => item.Id == id).Transform)), keepInspector: true);
    }

    private void BuildMember(StackPanel panel, SerializedMember member, JsonElement value, Action<JsonElement> edit)
    {
        var type = Nullable.GetUnderlyingType(member.ValueType) ?? member.ValueType;
        var label = DisplayName(member.Name);
        if (type == typeof(bool) && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            Check(label, value.GetBoolean(), state => edit(JsonSerializer.SerializeToElement(state)), panel);
            return;
        }
        if (type.IsEnum)
        {
            Picker(label, Enum.GetNames(type).Select(name => new Choice(DisplayName(name),
                JsonSerializer.SerializeToElement(name))).ToArray(), value, edit, panel);
            return;
        }
        if (type == typeof(bool))
        {
            Picker(label, [new("True", JsonSerializer.SerializeToElement(true)), new("False", JsonSerializer.SerializeToElement(false))],
                value, edit, panel);
            return;
        }
        if (type == typeof(GameObject) || typeof(Component).IsAssignableFrom(type))
        {
            var choices = _project!.Document.Data.Objects.SelectMany(obj => type == typeof(GameObject)
                ? new[] { new Choice(obj.Name, JsonSerializer.SerializeToElement(obj.Id)) }
                : obj.Components.Where(comp => _project.Metadata(comp) is { } meta && type.IsAssignableFrom(meta.ClrType))
                    .Select(comp => new Choice($"{obj.Name} / {DisplayName(comp.Type.Split('.').Last())}", JsonSerializer.SerializeToElement(comp.Id))));
            Picker(label, choices.Prepend(new("None", NullValue)).ToArray(), value, edit, panel);
            return;
        }
        if (type == typeof(Sprite) || type == typeof(Texture2D) || type == typeof(InputAsset))
        {
            bool input = type == typeof(InputAsset);
            var key = type == typeof(Sprite) ? TextureDescriptor.SpriteKey : TextureDescriptor.TextureKey;
            var choices = _project!.Assets.Where(asset => asset.Kind == (input ? AssetKind.Input : AssetKind.Texture))
                .Select(asset => new Choice(asset.Path, input ? JsonSerializer.SerializeToElement(new { asset = asset.Id }) :
                    JsonSerializer.SerializeToElement(new { asset = asset.Id, subAsset = key })));
            Picker(label, choices.Prepend(new("None", NullValue)).ToArray(), value, edit, panel);
            return;
        }
        int vectorSize = type == typeof(Vector2) ? 2 : type == typeof(Vector3) ? 3 : type == typeof(Color32) ? 4 : 0;
        bool numeric = type == typeof(float) || type == typeof(double) ||
            Type.GetTypeCode(type) is >= TypeCode.SByte and <= TypeCode.UInt64;
        if (vectorSize == 0 && !numeric && type != typeof(string))
        {
            panel.Children.Add(Heading(label, value.ValueKind == JsonValueKind.Undefined ? "Runtime default · read-only" : value.GetRawText()));
            return;
        }
        var initial = value.ValueKind == JsonValueKind.Array ? string.Join(", ", value.EnumerateArray().Select(x => x.GetRawText())) :
            value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? "" :
            value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
        AddField(label, initial, text => Run(_ =>
        {
            var next = type == typeof(string) ? JsonSerializer.SerializeToElement(text) :
                type == typeof(Color32) ? JsonSerializer.SerializeToElement(text.Split(',').Select(part =>
                    byte.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray()) :
                vectorSize > 0 ? JsonSerializer.SerializeToElement(ParseFloats(text, vectorSize)) :
                JsonSerializer.Deserialize<JsonElement>(text);
            edit(next);
        }), panel, value.ValueKind == JsonValueKind.Undefined ? "Runtime default" : null);
    }

    private TextBox AddField(string label, string initial, Action<string> commit, StackPanel? panel = null, string? watermark = null)
    {
        var field = EditorUI.TextField(initial, label);
        field.PlaceholderText = watermark;
        field.MinWidth = 90;
        Avalonia.Automation.AutomationProperties.SetName(field, label);
        // Enter commits one undo step. Leaving the field leaves the authored value intact.
        field.KeyDown += (_, args) =>
        {
            if (args.Key == Avalonia.Input.Key.Enter && field.Text is { } next && next != initial)
            {
                long? previous = Document?.Revision;
                commit(next);
                if (Document?.Revision != previous) initial = next;
                args.Handled = true;
            }
            else if (args.Key == Avalonia.Input.Key.Escape) field.Text = initial;
        };
        (panel ?? _inspect).Children.Add(PropertyRow(label, field));
        return field;
    }

    private static void Check(string label, bool initial, Action<bool> edit, StackPanel panel)
    {
        var check = new CheckBox { IsChecked = initial, Content = label };
        check.Click += (_, _) => edit(check.IsChecked == true);
        panel.Children.Add(check);
    }

    private static void Picker(string label, Choice[] options, JsonElement value, Action<JsonElement> edit, StackPanel panel)
    {
        var current = value.ValueKind == JsonValueKind.Undefined ? null :
            options.FirstOrDefault(option => JsonElement.DeepEquals(option.Value, value));
        var picker = new ComboBox { ItemsSource = options, SelectedItem = current, HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = value.ValueKind == JsonValueKind.Undefined ? "Runtime default" : "Unresolved reference" };
        Avalonia.Automation.AutomationProperties.SetName(picker, label);
        if (current is null && value.ValueKind != JsonValueKind.Undefined) ToolTip.SetTip(picker, value.GetRawText());
        picker.SelectionChanged += (_, _) => { if (picker.SelectedItem is Choice option) edit(option.Value); };
        panel.Children.Add(PropertyRow(label, picker));
    }

    private static Grid PropertyRow(string label, Control field)
    {
        var row = new Grid { ColumnDefinitions = new("2*,3*"), ColumnSpacing = 6 };
        row.Children.Add(EditorUI.Label(label));
        Grid.SetColumn(field, 1);
        row.Children.Add(field);
        return row;
    }

    private sealed record Choice(string Label, JsonElement Value, Guid? Target = null)
    {
        public override string ToString() => Label;
    }

    private sealed record ComponentChoice(string TypeId, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly JsonElement NullValue = JsonSerializer.SerializeToElement<object?>(null);
    internal static string DisplayName(string name) => Regex.Replace(name.TrimStart('_').Replace('_', ' '),
        "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ") is { Length: > 0 } words
        ? char.ToUpperInvariant(words[0]) + words[1..] : name;

    private static string Format(IEnumerable<float> values) =>
        string.Join(", ", values.Select(value => value == 0 ? "0" : value.ToString("G9", CultureInfo.InvariantCulture)));

    internal static float[] ParseFloats(string text, int expected)
    {
        var values = text.Split(',').Select(part => float.Parse(part.Trim(), CultureInfo.InvariantCulture)).ToArray();
        if (values.Length != expected || values.Any(value => !float.IsFinite(value)))
            throw new FormatException($"Enter {expected} finite values separated by commas.");
        return values;
    }

    private static float[] Euler(float[] values)
    {
        var q = Quaternion.Normalize(new(values[0], values[1], values[2], values[3]));
        var matrix = Matrix4x4.CreateFromQuaternion(q);
        var pitch = MathF.Asin(Math.Clamp(-matrix.M32, -1, 1));
        var yaw = MathF.Abs(matrix.M32) > .999999f ? MathF.Atan2(-matrix.M13, matrix.M11) : MathF.Atan2(matrix.M31, matrix.M33);
        var roll = MathF.Abs(matrix.M32) > .999999f ? 0 : MathF.Atan2(matrix.M12, matrix.M22);
        const float degrees = 180f / MathF.PI;
        return [pitch * degrees, yaw * degrees, roll * degrees];
    }

    private static float[] Rotation(string text)
    {
        var angles = ParseFloats(text, 3);
        const float radians = MathF.PI / 180f;
        var q = Quaternion.CreateFromYawPitchRoll(angles[1] % 360 * radians, angles[0] % 360 * radians, angles[2] % 360 * radians);
        return [q.X, q.Y, q.Z, q.W];
    }
}
