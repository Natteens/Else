# Textures and sprites

Place a PNG under the managed asset directory and run the [authoring refresh](../development/building.md#project-builds). Keep its `.meta` file in version control. A source asset can publish a texture, a full-image sprite and any number of authored sprite regions. The texture owns the image pixels. Sprites describe how to use those pixels.

## PNG and import settings

The importer accepts static non-interlaced 8-bit RGB and RGBA PNGs up to 4,096 pixels on each axis and 32 MiB compressed. RGB becomes opaque RGBA8. RGBA alpha remains straight alpha. Indexed and grayscale PNGs, Adam7, animated PNGs and RGB transparency keys are excluded. [PNG specification](https://www.w3.org/TR/png-3/)

Version 1 sidecars accept an optional `sprites` collection alongside `texture`. A sidecar without regions still exposes the texture and the full-image sprite.

```json
{
  "version": 1,
  "id": "75600f6f-1901-462f-adf0-da5be5aaa27d",
  "texture": {
    "sampling": 0,
    "pixelsPerUnit": 16,
    "pivotX": 0.5,
    "pivotY": 1
  },
  "sprites": [
    {
      "id": "518be093-ae2c-47e1-99da-549a52b820ae",
      "name": "Run_00",
      "rect": { "x": 0, "y": 0, "width": 16, "height": 16 }
    }
  ]
}
```

Sampling is `0` for nearest and `1` for linear and applies to every region on the texture. The texture defaults are 32 pixels per unit and a centered pivot. Each region can override `pivotX`, `pivotY` or `pixelsPerUnit` independently. Pixels per unit must be finite and positive. Both rectangle and UV origins are at the texture's top left. Pivot coordinates are normalized from the region's **left and top**. A `pivotY` of 1 anchors the bottom edge in Else's +Y-up world. This is the existing renderer behavior. Earlier documentation described the Y origin incorrectly.

Regions may overlap. Bounds must fit the source image, names must be unique ignoring case, and the names `sprite` and `texture` are reserved. Each region ID is unique within its parent texture. Moving the texture with its sidecar, including moving a containing directory, preserves both IDs. Duplicating the source copies its region IDs under a new parent ID.

## Authoring rectangles and grids

Use `AssetDatabase.GetSpriteRegions` to list authored regions. `CreateSpriteRegion`, `UpdateSpriteRegion`, `DuplicateSpriteRegion`, `RemoveSpriteRegion` and `ReorderSpriteRegions` edit the sidecar. Updates identify an existing region by its ID. Renaming or changing a rectangle preserves that ID. The database validates changes against the source before atomically writing the sidecar.

```csharp
using Else;

public static class AuthorSprites
{
    public static AssetReference AddIcon(AssetDatabase assets, AssetId image)
    {
        var icon = assets.CreateSpriteRegion(image, "Icon", new PixelRegion(0, 0, 16, 16));
        assets.UpdateSpriteRegion(image, icon with { PivotX = 0.5f, PivotY = 1 });
        return assets.FindSpriteRegion(image, "Icon");
    }
}
```

`PlanSpriteGrid` previews row-major slicing, from left to right and top to bottom. The grid accepts a left/top offset, spacing on both axes and right/bottom margins. Incomplete cells are omitted. An exact rectangle match preserves the region's ID, name and overrides. Multiple exact matches block application until the author resolves the ambiguity. The default appends missing cells and retains unmatched regions. Explicit replacement orders the matched and new regions by the grid and removes unmatched ones. A plan fails if the source dimensions or region list changed after preview.

The tool previews by default. Add `--apply` to write. Add `--replace` only when the preview's removals are intended.

```sh
dotnet run --project src/Else.ProjectTool -- slice samples/Else.Platformer/Platformer.elseproject Character/Run.png 16 16 Run
dotnet run --project src/Else.ProjectTool -- slice samples/Else.Platformer/Platformer.elseproject Character/Run.png 16 16 Run --apply
dotnet run --project src/Else.ProjectTool -- sprites samples/Else.Platformer/Platformer.elseproject Character/Run.png
```

Use `--offset x y`, `--spacing x y` and `--margin right bottom` for bounded grids. Reapplying an unchanged grid preserves IDs and sidecar bytes. The [Platformer](../../samples/Else.Platformer/README.md) uses persistent idle and crouch regions and displays all eight regions from the run sheet as a static gallery.

## Runtime resources and scene references

```csharp
using Else;

public sealed class CharacterVisuals : Component
{
    public Sprite? Idle;
    public Sprite[] Poses = [];
}

public static class LoadRegion
{
    public static Sprite Load(AssetDatabase assets, AssetId image) =>
        assets.LoadSprite(assets.FindSpriteRegion(image, "Run_00"));
}
```

A scene uses `{"asset":"guid","subAsset":"texture"}` for the texture, `"sprite"` for the full-image sprite, and `"sprite/<region-guid>"` for an authored region. Region GUID keys use canonical lowercase hyphenated form. Name lookup is a case-insensitive convenience. Typed fields, arrays and lists resolve before `Awake`. Asset references record the parent ID and exact sub-asset key during capture. A removed region remains explicitly unresolved in the scene document and fails runtime hydration until repaired.

`AssetDatabase.LoadSprite(AssetId)` still loads the full-image sprite. `LoadSprite(AssetReference)` also loads authored regions. `Sprite.Reference` and `Sprite.Name` expose the imported reference and region display name. Procedural sprites made with `new Sprite(...)` can render, but scene capture rejects them because they have no persistent resource reference.

One image is decoded and uploaded once per content database and asset ID in an application run. A sprite does not own or dispose its texture. World teardown runs while textures are still alive. The graphics context then releases its uploads, and retained textures report `IsValid == false`. Independent runs create fresh resources. Different regions can batch when the rest of their draw state is compatible.

## Build and cache

`prepare` publishes region descriptors in the runtime manifest. Published games resolve regions without sidecars or authoring writes. Region edits revalidate descriptors against the cached PNG dimensions without creating another image artifact. Pixel or texture setting changes update the image cache key. Region changes leave the generated input source untouched. If an image shrinks past an authored rectangle, prepare fails and keeps the last valid manifest.

A future importer can publish region descriptors backed by derived texture content and let animation clips reference their persistent keys. The PNG pipeline currently uses one image per source. Animation, trimming, rotated packing, atlases, alpha slicing and Aseprite decoding are separate work.

[World-space drawing](graphics-2d.md) · [Project assets](assets.md)
