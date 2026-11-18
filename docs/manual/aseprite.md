# Aseprite import

The Aseprite importer is a build-time tool. It reads a `.aseprite` source document and writes ordinary Else assets beside it: a derived sprite sheet, its sprite identities, and one animation clip per tag. The runtime never parses `.aseprite` files, and a built game contains only the derived assets.

## Import a document

From the repository root, pass the project file and the source path relative to the asset root:

```bash
dotnet run --project src/Else.ProjectTool -- aseprite samples/Else.Platformer/Platformer.elseproject Character/Character.aseprite
```

The command writes these files beside the source:

| File | Contents |
| --- | --- |
| `<name>.aseprite.png` | One horizontal strip with every frame, 16 pixels per frame for a 16 × 16 document. |
| `<name>.aseprite.png.meta` | The sheet's identity and its sprite regions. Keep it in version control. |
| `<name>.aseprite.<Tag>.anim` | One clip per tag, with a sprite key for each frame in playback order. |

The command then refreshes the asset index, so the new `.meta` identities are created for the clips. Run the import again after the source changes. Rebuild the game afterwards to copy the derived assets to the runtime content.

The Platformer's `Character.aseprite` produces twelve tags. Each composited frame matches the existing sheet of the same name, `Run.png` for the `Run` tag, pixel for pixel.

## Identities

Each sprite region is named after its tag and its index within the tag, for example `Run_03`. A frame outside every tag is named `frame_NN`. Reimporting keeps the identity of every region whose name still exists. Inserting a frame near the start of the document therefore does not change the identity of the frames in a tag. Renaming a tag gives its regions new names, and new identities.

Clips are not deleted automatically. The command lists clips for tags that no longer exist. Delete them yourself.

## Supported subset

| Feature | Behavior |
| --- | --- |
| Color mode | RGBA (32-bit). Indexed and grayscale documents are rejected. |
| Layers | Normal layers, visible or hidden, with layer opacity. Hidden layers are not composited. |
| Blend mode | Normal only. Other blend modes are rejected. |
| Groups, tilemaps, masks | Rejected. |
| Cels | Raw, compressed (zlib) and linked cels. Tilemap cels are rejected. Cel opacity is applied. |
| Cel position | Cels may extend past the canvas. The part outside is clipped. |
| Frame durations | Used as clip key times, in milliseconds converted to seconds. |
| Tags | Forward, reverse, ping-pong and reverse ping-pong. Tags with a repeat count are rejected. |
| Color profile | No profile and sRGB are accepted. An embedded ICC profile is rejected. |
| Palettes, user data, slices, paths, cel extra data | Ignored. They do not change the sprites or clips. |

Playback order for a ping-pong tag does not repeat its end frames. A tag with frames 0 to 2 plays 0, 1, 2, 1. Clips do not loop by themselves. An `AnimationPlayer` decides whether to loop.

The reader rejects malformed input before it allocates output. A compressed cel must inflate to exactly its declared size. Declared canvas and cel sizes are limited to 4096 pixels per side.

## Limits

- The importer does not write a new `.aseprite` document, and it does not edit the source file.
- Compositing follows straight-alpha normal blending. It has been checked only against the Platformer's artist sheets, not against other documents.
- Stale clips are reported, not deleted.
- Animation tags with repeat counts are not supported.
- Only the first frame may contain tags.

[Textures and sprites](textures-and-sprites.md) · [Animation](animation.md) · [Assets and metadata](assets.md)
