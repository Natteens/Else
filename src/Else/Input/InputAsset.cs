namespace Else;

public sealed class InputAsset
{
    private readonly InputDocument _document;
    internal InputMapDefinition[] Maps => _document.Maps;
    internal AssetDatabase? Source { get; set; }
    public AssetId Id { get; internal set; }

    private InputAsset(InputDocument document) => _document = document;

    public static InputAsset Load(string path)
    {
        var document = AssetFiles.Read<InputDocument>(path);
        if (document.Version != 1 || document.Maps is null)
            throw new InvalidDataException($"'{path}': expected input schema version 1 and a maps array.");
        var ids = new HashSet<Guid>();
        var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Input", "Asset", "Map", "Enable", "Disable", "Actions" };
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var map in document.Maps)
        {
            if (map is null || map.Actions is null)
                throw new InvalidDataException($"'{path}': map and actions array are required.");
            string mapPath = $"{path}: map '{map.Name}' ({map.Id})";
            CheckIdentity(map.Id, map.Name, map.Identifier, mapPath, names, members);
            var actionMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Actions", "Enable", "Disable", "Map", map.Member };
            var actionNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var action in map.Actions)
            {
                if (action is null)
                    throw new InvalidDataException($"{mapPath}: null action.");
                string actionPath = $"{mapPath}, action '{action.Name}' ({action.Id})";
                CheckIdentity(action.Id, action.Name, action.Identifier, actionPath, actionNames, actionMembers);
                if (action.Kind is not ("button" or "scalar" or "vector2") || action.Bindings is not { Length: > 0 })
                    throw new InvalidDataException($"{actionPath}: unknown kind or no bindings.");
                foreach (var binding in action.Bindings)
                {
                    if (binding is null || binding.Id == Guid.Empty || !ids.Add(binding.Id))
                        throw new InvalidDataException($"{actionPath}: missing or duplicate binding identity '{binding?.Id}'.");
                    try
                    {
                        binding.Compiled = binding.Compile();
                        if (binding.Compiled.IsVector != (action.Kind == "vector2"))
                            throw new InvalidDataException("Binding dimensions do not match the action.");
                    }
                    catch (Exception error) when (error is InvalidDataException or ArgumentException)
                    {
                        throw new InvalidDataException($"{actionPath}, binding '{binding.Id}': {error.Message}", error);
                    }
                }
            }
        }
        return new InputAsset(document);

        void CheckIdentity(Guid id, string name, string? identifier, string context,
            HashSet<string> localNames, HashSet<string> localMembers)
        {
            if (id == Guid.Empty || !ids.Add(id) || string.IsNullOrWhiteSpace(name) || !localNames.Add(name))
                throw new InvalidDataException($"{context}: blank or duplicate name or identity.");
            string member = identifier ?? name;
            if (!IsIdentifier(member) || !localMembers.Add(member))
                throw new InvalidDataException($"{context}: invalid or conflicting generated identifier '{member}'. Supply a unique PascalCase ASCII identifier.");
        }
    }

    public void Save(string path) => AssetFiles.Write(path, _document);

    internal static bool IsIdentifier(string text) => text.Length > 0 && text[0] is >= 'A' and <= 'Z' &&
        text.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_');
}

internal sealed record InputDocument(int Version, InputMapDefinition[] Maps);

internal sealed record InputMapDefinition(Guid Id, string Name, InputActionDefinition[] Actions)
{
    public string? Identifier { get; init; }
    public bool Enabled { get; init; } = true;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Member => Identifier ?? Name;
}

internal sealed record InputActionDefinition(Guid Id, string Name, string Kind, InputBindingDefinition[] Bindings)
{
    public string? Identifier { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public string Member => Identifier ?? Name;
}

internal sealed record InputBindingDefinition(Guid Id, string Kind, string[] Controls)
{
    public int? Pad { get; init; }
    public float? DeadZone { get; init; }
    public bool? Normalize { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public InputBinding Compiled { get; set; } = null!;

    public InputBinding Compile()
    {
        bool gamepad = Kind is "button" or "axis" or "stick";
        bool analog = Kind is "axis" or "stick";
        if (!gamepad && Pad is not null || !analog && DeadZone is not null || Kind != "digital2d" && Normalize is not null)
            throw new InvalidDataException($"Options do not apply to binding kind '{Kind}'.");
        if (Controls is null)
            throw new InvalidDataException("Missing binding controls.");
        return Kind switch
        {
            "key" when Controls.Length == 1 => InputBinding.Key(Control<Key>(0)),
            "button" when Controls.Length == 1 => InputBinding.Button(Pad ?? 0, Control<GamepadButton>(0)),
            "axis" when Controls.Length == 1 => InputBinding.Axis(Pad ?? 0, Control<GamepadAxis>(0), DeadZone ?? .2f),
            "stick" when Controls.Length == 2 => InputBinding.Stick(Pad ?? 0, Control<GamepadAxis>(0), Control<GamepadAxis>(1), DeadZone ?? .2f),
            "digital2d" when Controls.Length == 4 => InputBinding.Digital2D(
                Control<Key>(0), Control<Key>(1), Control<Key>(2), Control<Key>(3), Normalize ?? true),
            _ => throw new InvalidDataException($"Unknown binding kind or wrong control count for '{Kind}'.")
        };
    }

    private T Control<T>(int index) where T : struct, Enum =>
        Enum.TryParse<T>(Controls[index], out var value) && Enum.GetName(value) == Controls[index] && Controls[index] is not null
            ? value : throw new InvalidDataException($"Unknown {typeof(T).Name} control '{Controls[index]}'.");
}
