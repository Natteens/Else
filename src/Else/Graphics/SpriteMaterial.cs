using System.Numerics;
using System.Reflection;

namespace Else;

public enum ShaderBinaryFormat { Dxil, SpirV }
public enum SpriteBlendMode { Alpha, Opaque }
public enum SpriteParameterType { Float, Color }

/// <summary>Compiled vertex and fragment bytecode for one graphics format.</summary>
public sealed class SpriteShaderStages
{
    private readonly byte[] _vertex;
    private readonly byte[] _fragment;

    public SpriteShaderStages(ShaderBinaryFormat format, ReadOnlySpan<byte> vertex, ReadOnlySpan<byte> fragment)
    {
        ReadOnlySpan<byte> signature = format switch
        {
            ShaderBinaryFormat.Dxil => "DXBC"u8,
            ShaderBinaryFormat.SpirV => [3, 2, 35, 7],
            _ => throw new ArgumentOutOfRangeException(nameof(format))
        };
        if (!vertex.StartsWith(signature) || !fragment.StartsWith(signature) ||
            format == ShaderBinaryFormat.SpirV && (vertex.Length % 4 != 0 || fragment.Length % 4 != 0))
            throw new ArgumentException($"Expected vertex and fragment bytecode in {format} format.");
        Format = format;
        _vertex = vertex.ToArray();
        _fragment = fragment.ToArray();
    }

    public ShaderBinaryFormat Format { get; }
    public ReadOnlySpan<byte> Vertex => _vertex;
    public ReadOnlySpan<byte> Fragment => _fragment;
}

/// <summary>One named float4 slot in the sprite fragment uniform block.</summary>
public readonly struct SpriteShaderParameter
{
    private SpriteShaderParameter(string name, SpriteParameterType type, Vector4 value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Type = type;
        DefaultValue = value;
    }

    public string Name { get; }
    public SpriteParameterType Type { get; }
    internal Vector4 DefaultValue { get; }

    public static SpriteShaderParameter Float(string name, float value = 0)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        return new(name, SpriteParameterType.Float, new(value, 0, 0, 0));
    }

    public static SpriteShaderParameter Color(string name, Color32 value) =>
        new(name, SpriteParameterType.Color, Normalize(value));

    internal static Vector4 Normalize(Color32 value) => new Vector4(value.R, value.G, value.B, value.A) / 255f;
}

/// <summary>A cached parameter lookup bound to one shader layout.</summary>
public readonly struct SpriteParameterId
{
    internal SpriteParameterId(SpriteShader shader, int index) { Shader = shader; Index = index; }
    internal SpriteShader? Shader { get; }
    internal int Index { get; }
}

/// <summary>Device-independent shader data for Else's fixed sprite vertex and texture layout.</summary>
public sealed class SpriteShader
{
    private readonly SpriteShaderStages[] _formats;
    private readonly SpriteShaderParameter[] _parameters;
    private readonly Dictionary<string, int> _names = new(StringComparer.Ordinal);

    public SpriteShader(string name, string vertexEntryPoint, string fragmentEntryPoint,
        IEnumerable<SpriteShaderStages> formats, params SpriteShaderParameter[] parameters)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(vertexEntryPoint);
        ArgumentException.ThrowIfNullOrWhiteSpace(fragmentEntryPoint);
        ArgumentNullException.ThrowIfNull(formats);
        ArgumentNullException.ThrowIfNull(parameters);
        if (vertexEntryPoint.Contains('\0') || fragmentEntryPoint.Contains('\0'))
            throw new ArgumentException("Shader entry points cannot contain a NUL.");
        Name = name;
        VertexEntryPoint = vertexEntryPoint;
        FragmentEntryPoint = fragmentEntryPoint;
        _formats = formats.ToArray();
        if (_formats.Length == 0 || _formats.Any(item => item is null) ||
            _formats.Select(item => item.Format).Distinct().Count() != _formats.Length)
            throw new ArgumentException("Provide one stage pair per supported shader format.", nameof(formats));
        if (parameters.Length > 8) throw new ArgumentException("Sprite shaders support at most eight parameter slots.", nameof(parameters));
        _parameters = parameters.ToArray();
        for (int i = 0; i < _parameters.Length; i++)
            if (string.IsNullOrWhiteSpace(_parameters[i].Name) || !_names.TryAdd(_parameters[i].Name, i))
                throw new ArgumentException("Parameter names must be nonempty and unique.", nameof(parameters));
        Parameters = Array.AsReadOnly(_parameters);
    }

    public string Name { get; }
    public string VertexEntryPoint { get; }
    public string FragmentEntryPoint { get; }
    public IReadOnlyList<SpriteShaderParameter> Parameters { get; }

    public SpriteShaderStages GetStages(ShaderBinaryFormat format)
    {
        foreach (var stages in _formats)
            if (stages.Format == format) return stages;
        throw new NotSupportedException($"Sprite shader '{Name}' has no {format} stage binaries.");
    }

    public SpriteParameterId GetParameter(string name) =>
        _names.TryGetValue(name, out int index) ? new(this, index) :
        throw new ArgumentException($"Shader '{Name}' has no parameter named '{name}'.", nameof(name));

    public static SpriteShader FromEmbeddedResources(Assembly assembly, string prefix, params SpriteShaderParameter[] parameters)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return new(prefix, "VSMain", "PSMain",
            [new(ShaderBinaryFormat.Dxil, Read("vs.dxil"), Read("ps.dxil")),
             new(ShaderBinaryFormat.SpirV, Read("vs.spv"), Read("ps.spv"))], parameters);

        byte[] Read(string suffix)
        {
            var resource = prefix + "." + suffix;
            using var stream = assembly.GetManifestResourceStream(resource) ??
                throw new InvalidOperationException($"Shader resource '{resource}' was not embedded. Check the DXC build and resource name.");
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            return bytes;
        }
    }
}

/// <summary>Shared shader and pipeline state. Create instances for mutable values.</summary>
public sealed class SpriteMaterialDefinition
{
    public SpriteMaterialDefinition(SpriteShader shader, SpriteBlendMode blend = SpriteBlendMode.Alpha)
    {
        Shader = shader ?? throw new ArgumentNullException(nameof(shader));
        if (blend is not (SpriteBlendMode.Alpha or SpriteBlendMode.Opaque))
            throw new ArgumentOutOfRangeException(nameof(blend));
        Blend = blend;
    }

    public SpriteShader Shader { get; }
    public SpriteBlendMode Blend { get; }
    public SpriteMaterial CreateInstance() => new(this);
}

/// <summary>Mutable parameter values. Assigning the same instance to multiple sprites shares its values.</summary>
public sealed class SpriteMaterial
{
    private readonly Vector4[] _values;
    internal SpriteMaterial(SpriteMaterialDefinition definition)
    {
        Definition = definition;
        _values = definition.Shader.Parameters.Select(parameter => parameter.DefaultValue).ToArray();
    }

    internal SpriteMaterial(SpriteMaterialDefinition definition, ReadOnlySpan<Vector4> values)
    {
        Definition = definition;
        _values = values.ToArray();
    }

    public SpriteMaterialDefinition Definition { get; }
    public ReadOnlySpan<Vector4> ParameterValues => _values;

    public void SetFloat(string name, float value) => SetFloat(Definition.Shader.GetParameter(name), value);
    public void SetColor(string name, Color32 value) => SetColor(Definition.Shader.GetParameter(name), value);

    public void SetFloat(SpriteParameterId parameter, float value)
    {
        if (!float.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        _values[Check(parameter, SpriteParameterType.Float)] = new(value, 0, 0, 0);
    }

    public void SetColor(SpriteParameterId parameter, Color32 value) =>
        _values[Check(parameter, SpriteParameterType.Color)] = SpriteShaderParameter.Normalize(value);

    private int Check(SpriteParameterId parameter, SpriteParameterType expected)
    {
        if (parameter.Shader != Definition.Shader)
            throw new ArgumentException("This parameter belongs to another shader layout.", nameof(parameter));
        if (Definition.Shader.Parameters[parameter.Index].Type != expected)
            throw new ArgumentException($"Parameter '{Definition.Shader.Parameters[parameter.Index].Name}' is not a {expected}.", nameof(parameter));
        return parameter.Index;
    }
}

/// <summary>Optional device capability for custom sprite shader programs.</summary>
public interface ISpriteMaterialDevice
{
    void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint, SpriteMaterial material);

    /// <summary>Draws with values captured at the sprite's Render callback.</summary>
    void DrawSprite(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint, SpriteMaterialDefinition material,
        ReadOnlySpan<Vector4> parameters) => DrawSprite(texture, quad, tint, new SpriteMaterial(material, parameters));
}
