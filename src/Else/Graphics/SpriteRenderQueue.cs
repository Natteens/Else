using System.Numerics;
using System.Runtime.InteropServices;

namespace Else;

internal sealed class SpriteRenderQueue
{
    private readonly List<Draw> _draws = [];
    private readonly List<Vector4> _parameters = [];
    private bool _needsSort;

    public void Add(GraphicsTextureHandle texture, in SpriteQuad quad, Color32 tint, int sortingOrder, SpriteMaterial? material)
    {
        int sequence = _draws.Count;
        if (sequence > 0 && sortingOrder < _draws[^1].SortingOrder) _needsSort = true;
        int parameterOffset = _parameters.Count;
        if (material is not null)
            foreach (var value in material.ParameterValues) _parameters.Add(value);
        _draws.Add(new(texture, quad, tint, sortingOrder, sequence, material?.Definition, parameterOffset));
    }

    public void Flush(IGraphicsDevice device)
    {
        if (_needsSort)
            _draws.Sort(static (left, right) =>
            {
                int order = left.SortingOrder.CompareTo(right.SortingOrder);
                return order == 0 ? left.Sequence.CompareTo(right.Sequence) : order;
            });
        try
        {
            var values = CollectionsMarshal.AsSpan(_parameters);
            foreach (ref readonly var draw in CollectionsMarshal.AsSpan(_draws))
            {
                if (draw.Material is null)
                    device.DrawSprite(draw.Texture, draw.Quad, draw.Tint);
                else
                    ((ISpriteMaterialDevice)device).DrawSprite(draw.Texture, draw.Quad, draw.Tint, draw.Material,
                        values.Slice(draw.ParameterOffset, draw.Material.Shader.Parameters.Count));
            }
        }
        finally
        {
            _draws.Clear();
            _parameters.Clear();
            _needsSort = false;
        }
    }

    private readonly record struct Draw(GraphicsTextureHandle Texture, SpriteQuad Quad, Color32 Tint,
        int SortingOrder, int Sequence, SpriteMaterialDefinition? Material, int ParameterOffset);
}
