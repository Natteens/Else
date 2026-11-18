using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Dock.Avalonia.Themes.Fluent;

namespace Else.Editor;

internal static class EditorTheme
{
    public static readonly IBrush Canvas = Brush("#17191D");
    public static readonly IBrush Panel = Brush("#222429");
    public static readonly IBrush Raised = Brush("#30343B");
    public static readonly IBrush Recessed = Brush("#191C21");
    public static readonly IBrush Border = Brush("#434953");
    public static readonly IBrush Text = Brush("#E1E5EB");
    public static readonly IBrush Muted = Brush("#A9B2BF");
    public static readonly IBrush Accent = Brush("#90B9D5");
    public static readonly IBrush Warning = Brush("#E9B886");
    public static readonly IBrush Grid = Brush("#272B32");
    public static readonly IBrush Axis = Brush("#434C58");
    public static readonly IBrush Flow = Accent;
    public static readonly IBrush Data = Brush("#D2AE82");

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));

    public static void Apply(Avalonia.Application app)
    {
        app.RequestedThemeVariant = ThemeVariant.Dark;
        app.Styles.Add(new FluentTheme());
        var docking = new DockFluentTheme();
        foreach (var (key, brush) in new (string, IBrush)[]
        {
            ("DockBorderStrongBrush", Border), ("DockBorderSubtleBrush", Border),
            ("DockDocumentContentBorderBrush", Border), ("DockThemeBorderLowBrush", Border),
            ("DockSurfaceWorkbenchBrush", Canvas), ("DockSurfaceEditorBrush", Canvas),
            ("DockSurfacePanelBrush", Panel), ("DockSurfaceSidebarBrush", Panel),
            ("DockSurfaceHeaderBrush", Raised), ("DockSurfaceHeaderActiveBrush", Axis),
            ("DockThemeBackgroundBrush", Panel), ("DockThemeControlBackgroundBrush", Raised),
            ("DockThemeForegroundBrush", Text), ("DockTabBackgroundBrush", Panel),
            ("DockTabActiveBackgroundBrush", Axis), ("DockTabHoverBackgroundBrush", Raised),
            ("DockTabForegroundBrush", Muted), ("DockTabActiveForegroundBrush", Text),
            ("DockTabSelectedForegroundBrush", Text), ("DockTabActiveIndicatorBrush", Accent),
            ("DockApplicationAccentForegroundBrush", Text), ("DockChromeButtonForegroundBrush", Muted),
            ("DockSplitterIdleBrush", Border), ("DockSplitterHoverBrush", Accent)
        })
        {
            docking.Resources[key] = brush;
            app.Resources[key] = brush;
        }
        app.Styles.Add(docking);

        app.Resources["SystemAccentColor"] = Color.Parse("#90B9D5");
        app.Resources["SystemAccentColorLight1"] = Color.Parse("#A9CBE3");
        app.Resources["SystemAccentColorDark1"] = Color.Parse("#638DA9");
        var button = new Style(selector => selector.OfType<Button>().Class("editor-tool"));
        button.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 4)));
        button.Setters.Add(new Setter(Layoutable.MinHeightProperty, 28d));
        button.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, 12d));
        button.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Raised));
        button.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Text));
        button.Setters.Add(new Setter(TemplatedControl.BorderBrushProperty, Border));
        app.Styles.Add(button);

        var field = new Style(selector => selector.OfType<TextBox>().Class("editor-field"));
        field.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Recessed));
        field.Setters.Add(new Setter(TemplatedControl.ForegroundProperty, Text));
        field.Setters.Add(new Setter(TemplatedControl.FontSizeProperty, 12d));
        field.Setters.Add(new Setter(Layoutable.MinHeightProperty, 28d));
        app.Styles.Add(field);

        var row = new Style(selector => selector.OfType<ListBoxItem>());
        row.Setters.Add(new Setter(Layoutable.MinHeightProperty, 26d));
        row.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 3)));
        app.Styles.Add(row);
    }
}

public static class EditorUI
{
    public static TextBlock Label(string text) => new()
    {
        Text = text, FontSize = 12, Foreground = EditorTheme.Text, TextWrapping = TextWrapping.Wrap
    };

    internal const string FolderIcon = "M 1 4 L 6 4 L 8 6 L 15 6 L 15 13 L 1 13 Z";
    internal const string GraphIcon = "M 1 2 L 5 2 L 5 5 L 8 7 L 11 5 L 11 2 L 15 2 L 15 6 L 12 6 L 9 8 L 9 11 L 11 11 L 11 15 L 6 15 L 6 11 L 8 11 L 8 8 L 4 6 L 1 6 Z";

    public static Button Button(string title, Action action, string? icon = null)
    {
        var button = new Button { Content = title };
        if (icon is not null)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            content.Children.Add(new PathIcon { Data = Geometry.Parse(icon), Width = 14, Height = 14 });
            content.Children.Add(Label(title));
            button.Content = content;
            Avalonia.Automation.AutomationProperties.SetName(button, title);
        }
        button.Classes.Add("editor-tool");
        button.Click += (_, _) => action();
        return button;
    }

    public static TextBox TextField(string text, string label)
    {
        var field = new TextBox { Text = text, PlaceholderText = label };
        field.Classes.Add("editor-field");
        Avalonia.Automation.AutomationProperties.SetName(field, label);
        return field;
    }
}
