namespace Else.Editor;

internal enum DialogueKind { Start, Line, Choice, End }
internal enum PortKind { Flow, Text }
internal readonly record struct Port(string Key, string Label, PortKind Kind, bool Output);
internal readonly record struct Endpoint(Guid Node, string Port);
internal readonly record struct Connection(Endpoint From, Endpoint To);

internal sealed class DialogueNode(DialogueKind kind, string text)
{
    private static readonly Port[] Start = [new("next", "Next", PortKind.Flow, true)];
    private static readonly Port[] Line = [new("in", "In", PortKind.Flow, false),
        new("next", "Next", PortKind.Flow, true), new("text", "Text", PortKind.Text, true)];
    private static readonly Port[] Choice = [new("in", "In", PortKind.Flow, false),
        new("next", "Next", PortKind.Flow, true), new("label", "Label", PortKind.Text, false)];
    private static readonly Port[] End = [new("in", "In", PortKind.Flow, false)];

    public Guid Id { get; } = Guid.NewGuid();
    public DialogueKind Kind { get; } = kind;
    public string Text { get; set; } = text;
    public string Title => Kind == DialogueKind.Line ? "Dialogue" : Kind.ToString();
    public IReadOnlyList<Port> Ports => Kind switch
    {
        DialogueKind.Start => Start, DialogueKind.Line => Line, DialogueKind.Choice => Choice, _ => End
    };
}

internal sealed class DialogueGraph
{
    private readonly Dictionary<Guid, DialogueNode> _nodes = [];
    private readonly List<Connection> _connections = [];
    public IReadOnlyCollection<DialogueNode> Nodes => _nodes.Values;
    public IReadOnlyList<Connection> Connections => _connections;

    public DialogueNode Add(DialogueKind kind, string text = "")
    {
        var node = new DialogueNode(kind, text);
        _nodes.Add(node.Id, node);
        return node;
    }

    public string? Connect(Endpoint from, Endpoint to)
    {
        if (!TryPort(from, out var output) || !TryPort(to, out var input))
            return "A port no longer exists.";
        if (!output.Output || input.Output)
            return "Connect an output to an input.";
        if (from.Node == to.Node)
            return "Choose a different node.";
        if (output.Kind != input.Kind)
            return $"{output.Kind} cannot connect to {input.Kind}.";
        var edge = new Connection(from, to);
        if (_connections.Contains(edge))
            return "These ports are already connected.";
        if (_connections.Any(existing => existing.To == to))
            return "Remove the current connection from that input first.";
        _connections.Add(edge);
        return null;
    }

    public bool Disconnect(Connection edge) => _connections.Remove(edge);

    public void Remove(Guid node)
    {
        if (_nodes.Remove(node))
            _connections.RemoveAll(edge => edge.From.Node == node || edge.To.Node == node);
    }

    public bool TryPort(Endpoint endpoint, out Port port)
    {
        if (_nodes.TryGetValue(endpoint.Node, out var node))
            foreach (var candidate in node.Ports)
                if (candidate.Key == endpoint.Port) { port = candidate; return true; }
        port = default;
        return false;
    }
}
