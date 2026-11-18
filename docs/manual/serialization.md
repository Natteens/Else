# Serializable component state

Scene serialization persists component configuration and in-scene references. Component types use the same lifecycle methods whether they are added at runtime or loaded from a scene.

```csharp
using Else;

public sealed class PlayerController : Component
{
    [FormerlySerializedAs("Speed")]
    public float MovementSpeed = 250f;

    [Serialize]
    private float _jumpForce = 7f;

    public float JumpForce => _jumpForce;

    [Serialize]
    public GameObject? ResetPoint { get; set; }

    [NonSerialized]
    public float CurrentVelocity;

    [HideInInspector]
    public int InternalState;
}
```

## Member rules

Public instance fields are included by default. Non-public fields and properties require `[Serialize]`. Private base fields can opt in. Static, constant, readonly and compiler-generated fields are excluded. `[NonSerialized]` excludes a field even when it also has `[Serialize]`. Discovery stops before Else's base `Component` members.

Opt-in properties must have an instance getter and setter and use neither indexing nor init-only accessors. Capture calls the getter and instantiation calls the setter. Keep these accessors free of side effects where possible. Public fields of unsupported types fail registration with the name and type of the member. Use `[NonSerialized]` for live input handles, resources and other runtime-only state.

`[HideInInspector]` records visibility independently of persistence. A hidden field still saves if it meets the serialization rules. `ComponentRegistry.Register<T>()` returns the type's metadata, including the selected members, declaring types, value types, aliases and visibility. This metadata is available to future tools.

Keys are case-sensitive member names and are written in ordinal order. Hidden fields or properties that produce duplicate keys fail registration, including collisions with aliases. `[FormerlySerializedAs("OldName")]` accepts an old key. When both keys are present, the current key wins. Multiple old keys without the current key are ambiguous. Saving writes the current names. A type change requires a compatible value or an explicit content migration. Missing keys keep the component's constructed defaults.

## Values and references

| CLR type | JSON representation |
| --- | --- |
| `bool`, signed and unsigned integers, finite `float` and `double`, `string` | JSON scalars |
| Enum | A case-sensitive declared name. Combined flags require a declared name for that value. |
| Nullable supported value | The underlying representation or `null` |
| `Vector2`, `Vector3`, `Vector4`, `Quaternion` | Numeric arrays in XY, XYZ or XYZW order |
| `Color32` | Four byte channels in RGBA order |
| One-dimensional arrays and `List<T>` | Arrays of supported values |
| Struct marked `[SerializableValue]` | Nested member object using the same field and property rules |
| `GameObject` or a `Component` type | Persistent GUID string or `null` |
| `Texture2D` or `Sprite` | [Asset GUID and sub-asset key](textures-and-sprites.md#runtime-resources-and-scene-references), or `null` |

Nested structs load from a zero-initialized value, with serialized members applied afterward. Recursive value shapes are rejected. The format supports declared value types and typed scene references. Dictionaries, arbitrary CLR object graphs, value polymorphism and external scene-object references are outside version 1. See [asset references](assets.md#references-and-resources) for project-scoped resource fields.

Reference fields can point forward in document order, including to a component attached to another object. Component references must be assignable to the member's declared type. Capturing a reference to a removed target or an object or component owned by another world fails. Reference cycles between scene objects or components are supported because the format stores IDs.

[Scenes and registration](scenes.md)
