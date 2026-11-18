using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Else.Editor;

internal sealed class DialogueTool : DockableEditorTool
{
    public override string Id => "dialogue";
    public override string Title => "Dialogue graph";
    public override Control Build() => new GraphView();
}

internal sealed class GraphView : DockPanel
{
    private readonly DialogueGraph _graph = new();
    private readonly Dictionary<Guid, NodeVisual> _nodes = [];
    private readonly Canvas _canvas = new();
    private readonly Grid _surface = new() { Background = EditorTheme.Canvas, ClipToBounds = true, Focusable = true };
    private readonly TextBlock _status = EditorUI.Label("Select an output, then an input. Middle-drag to pan; wheel to zoom.");
    private readonly WireLayer _wires;
    private Endpoint? _pending;
    private Guid? _selected;
    private Connection? _selectedEdge;
    private Point? _pointer;
    private Guid? _moving;
    private Point _pan = new(24, 36);
    private double _zoom = .87;

    public GraphView()
    {
        _wires = new WireLayer(this) { IsHitTestVisible = false };
        LastChildFill = true;
        Background = EditorTheme.Panel;
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(9, 5) };
        toolbar.Children.Add(EditorUI.Button("Add dialogue", () =>
        {
            var n = _graph.Add(DialogueKind.Line, "New line");
            AddNode(n, new Point(60 + _nodes.Count % 3 * 110, 230 + _nodes.Count / 3 * 30));
            Select(n.Id);
        }));
        toolbar.Children.Add(EditorUI.Button("Delete selection", DeleteSelection));
        toolbar.Children.Add(EditorUI.Button("Reset view", () => { _pan = new(24, 36); _zoom = .87; Refresh(); }));
        var heading = EditorUI.Label("Dialogue authoring");
        heading.VerticalAlignment = VerticalAlignment.Center;
        heading.Foreground = EditorTheme.Muted;
        toolbar.Children.Add(heading);
        DockPanel.SetDock(toolbar, Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        var footer = new Border { Padding = new Thickness(10, 6), Background = EditorTheme.Panel, Child = _status };
        DockPanel.SetDock(footer, Avalonia.Controls.Dock.Bottom);
        Children.Add(footer);

        _surface.Children.Add(_wires);
        _surface.Children.Add(_canvas);
        _surface.PointerPressed += PressSurface;
        _surface.PointerMoved += MovePointer;
        _surface.PointerReleased += (_, e) => EndDrag(e.Pointer);
        _surface.PointerCaptureLost += (_, _) => { _pointer = null; _moving = null; };
        _surface.PointerWheelChanged += Zoom;
        _surface.KeyDown += (_, e) =>
        {
            if (e.Source is TextBox) return;
            if (e.Key == Avalonia.Input.Key.Delete) { DeleteSelection(); e.Handled = true; }
            if (e.Key == Avalonia.Input.Key.Escape) { _pending = null; Select(null); e.Handled = true; }
        };
        Avalonia.Automation.AutomationProperties.SetName(_surface, "Dialogue graph canvas");
        Children.Add(_surface);

        var start = _graph.Add(DialogueKind.Start);
        var line = _graph.Add(DialogueKind.Line, "The relay is still transmitting.");
        var choice = _graph.Add(DialogueKind.Choice, "Follow the signal");
        var end = _graph.Add(DialogueKind.End);
        AddNode(start, new(0, 40));
        AddNode(line, new(204, 87));
        AddNode(choice, new(408, 35));
        AddNode(end, new(612, 108));
        _graph.Connect(new(start.Id, "next"), new(line.Id, "in"));
        _graph.Connect(new(line.Id, "next"), new(choice.Id, "in"));
        _graph.Connect(new(line.Id, "text"), new(choice.Id, "label"));
        _graph.Connect(new(choice.Id, "next"), new(end.Id, "in"));
        Refresh();
    }

    private void AddNode(DialogueNode node, Point position)
    {
        var panel = new StackPanel();
        var header = new Border { Background = node.Kind is DialogueKind.Start or DialogueKind.End
            ? EditorTheme.Raised : EditorTheme.Axis, Padding = new Thickness(9, 7), Height = 34 };
        var title = EditorUI.Label(node.Title);
        title.FontWeight = FontWeight.SemiBold;
        header.Child = title;
        header.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(_surface).Properties.IsLeftButtonPressed) return;
            Select(node.Id);
            _moving = node.Id;
            _pointer = e.GetPosition(_surface);
            e.Pointer.Capture(_surface);
            e.Handled = true;
        };
        panel.Children.Add(header);

        var ports = new Dictionary<string, Point>(StringComparer.Ordinal);
        for (var i = 0; i < node.Ports.Count; i++)
        {
            var port = node.Ports[i];
            var text = EditorUI.Label(port.Output ? $"{port.Label}  ●" : $"●  {port.Label}");
            text.Foreground = port.Kind == PortKind.Flow ? EditorTheme.Flow : EditorTheme.Data;
            var button = new Button { Content = text, Background = Brushes.Transparent,
                Padding = new Thickness(5, 1), Height = 24,
                HorizontalAlignment = port.Output ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            Avalonia.Automation.AutomationProperties.SetName(button,
                $"{node.Title} {port.Label} {port.Kind} {(port.Output ? "output" : "input")}");
            button.Click += (_, _) => OnPort(new(node.Id, port.Key), port);
            ports.Add(port.Key, new Point(port.Output ? 160 : 0, 34 + i * 24 + 12));
            panel.Children.Add(button);
        }

        if (node.Kind is DialogueKind.Line or DialogueKind.Choice)
        {
            var field = EditorUI.TextField(node.Text, node.Kind == DialogueKind.Line ? "Dialogue text" : "Choice label");
            field.Margin = new Thickness(7, 3, 7, 7);
            field.TextWrapping = TextWrapping.Wrap;
            field.TextChanged += (_, _) => node.Text = field.Text ?? "";
            panel.Children.Add(field);
        }
        var frame = new Border { Width = 160, Background = EditorTheme.Panel, BorderBrush = EditorTheme.Border,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Child = panel };
        _nodes.Add(node.Id, new NodeVisual(frame, position, ports));
        _canvas.Children.Add(frame);
        Refresh();
    }

    private void OnPort(Endpoint endpoint, Port port)
    {
        if (port.Output)
        {
            _pending = endpoint;
            Select(endpoint.Node);
            SetStatus($"Connect {port.Label} to a {port.Kind} input.");
            return;
        }
        if (_pending is not { } from)
        {
            SetStatus("Select an output first.", true);
            return;
        }
        var result = _graph.Connect(from, endpoint);
        if (result is null)
        {
            _pending = null;
            _selectedEdge = new Connection(from, endpoint);
        }
        SetStatus(result ?? "Connection added.", result is not null);
        Refresh();
    }

    private void PressSurface(object? sender, PointerPressedEventArgs e)
    {
        var properties = e.GetCurrentPoint(_surface).Properties;
        var p = e.GetPosition(_surface);
        if (properties.IsMiddleButtonPressed || properties.IsRightButtonPressed)
        {
            _surface.Focus();
            _moving = null;
            _pointer = p;
            e.Pointer.Capture(_surface);
            e.Handled = true;
        }
        else if (properties.IsLeftButtonPressed && (ReferenceEquals(e.Source, _surface) || ReferenceEquals(e.Source, _canvas)))
        {
            _surface.Focus();
            Select(null);
            foreach (var edge in _graph.Connections.Reverse())
                if (DistanceToWire(edge, p) < 8)
                {
                    _selectedEdge = edge;
                    SetStatus("Connection selected. Press Delete to remove.");
                    break;
                }
            Refresh();
        }
    }

    private void Select(Guid? node)
    {
        _selected = node;
        _selectedEdge = null;
        Refresh();
        _surface.Focus();
    }

    private void MovePointer(object? sender, PointerEventArgs e)
    {
        if (_pointer is not { } previous) return;
        var p = e.GetPosition(_surface);
        var dx = p.X - previous.X;
        var dy = p.Y - previous.Y;
        if (_moving is { } id)
        {
            var node = _nodes[id];
            node.Position = new Point(node.Position.X + dx / _zoom, node.Position.Y + dy / _zoom);
        }
        else _pan = new Point(_pan.X + dx, _pan.Y + dy);
        _pointer = p;
        Refresh();
    }

    private void EndDrag(IPointer pointer)
    {
        if (_pointer is null) return;
        _pointer = null;
        _moving = null;
        pointer.Capture(null);
    }

    private void Zoom(object? sender, PointerWheelEventArgs e)
    {
        var cursor = e.GetPosition(_surface);
        var next = Math.Clamp(_zoom * Math.Pow(1.12, e.Delta.Y), .35, 2);
        _pan = new Point(cursor.X - (cursor.X - _pan.X) * next / _zoom,
            cursor.Y - (cursor.Y - _pan.Y) * next / _zoom);
        _zoom = next;
        Refresh();
        e.Handled = true;
    }

    private void DeleteSelection()
    {
        if (_selectedEdge is { } edge)
        {
            _graph.Disconnect(edge);
            _selectedEdge = null;
            SetStatus("Connection removed.");
        }
        else if (_selected is { } node && _nodes.Remove(node, out var view))
        {
            _graph.Remove(node);
            _canvas.Children.Remove(view.Frame);
            _selected = null;
            if (_pending?.Node == node) _pending = null;
            SetStatus("Node and its connections removed.");
        }
        Refresh();
    }

    private void SetStatus(string message, bool warning = false)
    {
        _status.Text = message;
        _status.Foreground = warning ? EditorTheme.Warning : EditorTheme.Muted;
    }

    private void Refresh()
    {
        _canvas.RenderTransformOrigin = RelativePoint.TopLeft;
        _canvas.RenderTransform = new MatrixTransform(new Matrix(_zoom, 0, 0, _zoom, _pan.X, _pan.Y));
        foreach (var (id, node) in _nodes)
        {
            Canvas.SetLeft(node.Frame, node.Position.X);
            Canvas.SetTop(node.Frame, node.Position.Y);
            node.Frame.BorderBrush = id == _selected ? EditorTheme.Accent : EditorTheme.Border;
        }
        _wires.InvalidateVisual();
    }

    private Point Anchor(Endpoint endpoint)
    {
        var node = _nodes[endpoint.Node];
        var local = node.Ports[endpoint.Port];
        return new((_zoom * (node.Position.X + local.X)) + _pan.X, (_zoom * (node.Position.Y + local.Y)) + _pan.Y);
    }

    private (Point Start, Point Control1, Point Control2, Point End) Curve(Connection edge)
    {
        var start = Anchor(edge.From);
        var end = Anchor(edge.To);
        var tangent = Math.Max(36, Math.Abs(end.X - start.X) * .45);
        return (start, new(start.X + tangent, start.Y), new(end.X - tangent, end.Y), end);
    }

    private double DistanceToWire(Connection edge, Point point)
    {
        var (a, b, c, d) = Curve(edge);
        double min = double.MaxValue;
        for (int i = 0; i <= 24; i++)
        {
            double t = i / 24d, s = 1 - t;
            double x = s*s*s*a.X + 3*s*s*t*b.X + 3*s*t*t*c.X + t*t*t*d.X;
            double y = s*s*s*a.Y + 3*s*s*t*b.Y + 3*s*t*t*c.Y + t*t*t*d.Y;
            min = Math.Min(min, Math.Sqrt((x-point.X)*(x-point.X)+(y-point.Y)*(y-point.Y)));
        }
        return min;
    }

    private sealed class NodeVisual(Border frame, Point position, Dictionary<string, Point> ports)
    {
        public Border Frame { get; } = frame;
        public Point Position { get; set; } = position;
        public Dictionary<string, Point> Ports { get; } = ports;
    }

    private sealed class WireLayer(GraphView owner) : Control
    {
        private static readonly Pen Dot = new(EditorTheme.Axis, 1);
        private static readonly Pen Flow = new(EditorTheme.Flow, 1.5);
        private static readonly Pen Data = new(EditorTheme.Data, 1.5);
        private static readonly Pen Selected = new(EditorTheme.Text, 2.5);

        public override void Render(DrawingContext context)
        {
            double spacing = Math.Max(14, 24 * owner._zoom);
            for (double y = (owner._pan.Y % spacing + spacing) % spacing; y < Bounds.Height; y += spacing)
                for (double x = (owner._pan.X % spacing + spacing) % spacing; x < Bounds.Width; x += spacing)
                    context.DrawLine(Dot, new(x, y), new(x + 1, y));
            foreach (var edge in owner._graph.Connections)
            {
                var (start, c1, c2, end) = owner.Curve(edge);
                var path = new StreamGeometry();
                using (var geometry = path.Open())
                {
                    geometry.BeginFigure(start, false);
                    geometry.CubicBezierTo(c1, c2, end);
                    geometry.EndFigure(false);
                }
                owner._graph.TryPort(edge.From, out var port);
                context.DrawGeometry(null, owner._selectedEdge == edge ? Selected : port.Kind == PortKind.Flow ? Flow : Data, path);
            }
        }
    }
}
