# Animation

The animation core plays typed curves on component members and object transforms. A clip is immutable data. An `AnimationPlayer` component plays one clip on its object and on the child objects its tracks name.

## Concepts

| Type | Role |
| --- | --- |
| `AnimationKey<T>` | A value at a time in seconds from the clip start. |
| `AnimationTrack<T>` | Sorted keys that write one public member of one target. |
| `AnimationEvent` | A named notification at a clip time. |
| `AnimationClip` | Duration, tracks and events. A project clip is a `.anim` asset. |
| `AnimationPlayer` | A component that plays a clip and blends it with other players. |

Track value types:

| Type | Keys | Between keys |
| --- | --- | --- |
| `float`, `Vector2`, `Vector3`, `Quaternion`, `Color32` | Interpolated | Linear, or spherical for `Quaternion`. |
| `bool` | Held | Previous key. |
| `AssetReference` to a sprite region | Held | Previous key. Written to a `Sprite` member. |

Continuous values never interpolate through sprites or booleans.

## Create a clip in code

```csharp
using System.Numerics;
using Else;

public static class FadeClips
{
    public static AnimationClip CreateFadeOut() =>
        new("Fade out", 0.5f,
            [
                new AnimationTrack<Color32>("", "Else.SpriteRenderer", "Tint",
                    [new(0, new Color32(255, 255, 255, 255)), new(0.5f, new Color32(255, 255, 255, 0))]),
            ],
            [new(0.5f, "faded")]);
}
```

Target types are CLR full names. Use `Transform` as the component name to animate an object's transform, for example `Position` as a `Vector3` track.

## Play it

```csharp
using Else;

public static class FadeDemo
{
    public static AnimationPlayer Attach(GameObject target)
    {
        var clip = new AnimationClip("Fade out", 0.5f,
            [
                new AnimationTrack<Color32>("", "Else.SpriteRenderer", "Tint",
                    [new(0, new Color32(255, 255, 255, 255)), new(0.5f, new Color32(255, 255, 255, 0))]),
            ],
            [new(0.5f, "faded")]);
        var player = target.AddComponent(new AnimationPlayer { Clip = clip, Loop = false });
        player.EventRaised += item => { /* item.Name is "faded" when the fade ends */ };
        player.Play();
        return player;
    }
}
```

Assigning `Clip` stops playback and rewinds to zero. Call `Play`, `Pause`, `Resume`, `Stop`, `Seek` or `Sample` to control playback. `Seek` moves the playhead and holds the pose there. `Sample` does the same and also pauses a stopped player.

## Project clips

Save a clip with `AnimationClip.Save(path)`, then run an authoring refresh so the file gets an identity sidecar. Load it through the project's asset database:

```csharp
using Else;

public static class ClipLoading
{
    public static AnimationClip Load(AssetDatabase assets, AssetId id) => assets.LoadAnimation(id);
}
```

Clips are cached per database. Scenes store an `AnimationPlayer.Clip` reference by asset identity, so a scene that references a clip loads it on hydration.

A clip sprite key must name a sprite region of an imported texture. A missing texture or region fails `LoadAnimation` with the clip path in the message.

### File format

Version 1 is JSON:

```json
{
  "version": 1,
  "name": "Blink",
  "duration": 0.5,
  "tracks": [
    {
      "target": "",
      "component": "Else.SpriteRenderer",
      "member": "Tint",
      "kind": "color",
      "keys": [
        { "time": 0, "value": [255, 255, 255, 255] },
        { "time": 0.5, "value": [255, 255, 255, 0] }
      ]
    }
  ],
  "events": [{ "time": 0.5, "name": "faded" }]
}
```

Kinds are `float`, `vector2`, `vector3`, `quaternion`, `color`, `bool` and `sprite`. A `sprite` value is `{ "asset": "<guid>", "subAsset": "sprite/<guid>" }`. Unknown properties are rejected, and so are keys out of order, times outside the clip, and two tracks that write the same member of the same target.

## Timing rules

- `Update` advances by `Time.DeltaTime`, or by `Time.UnscaledDeltaTime` when `UseUnscaledTime` is set. The result is multiplied by `Speed`. Playback is evaluated only in variable updates. Fixed-step code does not drive animation.
- `Speed` must be nonnegative. Reverse playback is not supported.
- `Seek` and `Sample` never fire events. Playback after a seek fires only events strictly after the seek position.
- `Play` on a stopped clip, or after completion, fires events at time zero.
- A loop wrap fires events at the end of the clip, then events at time zero of the next pass. `Looped` is raised at each wrap.
- A one-shot clip raises `Completed` once, after its events, and holds its final pose.
- A large step fires every crossed event in time order.
- If an event handler stops or seeks the player, the rest of that step's events are skipped.

## Blending and restoring

- Several players may target the same member. Each player contributes in update order. Continuous values blend toward its sample by `Weight`. Discrete values take the last contribution with a positive weight.
- The first player to target a member captures its base value. When the last player stops, the member returns to that base value.
- Stopping one of several players restores nothing until the last one stops. The remaining players' values stay until they update.
- Disabling an `AnimationPlayer` releases its members without changing its playback time. Destroying the object does the same.

## Limits

- No animator controller, state machine or playables graph. Switch clips from code.
- No layer priorities. Mixing uses update order and weights.
- No animation of bool or sprite members by blending. Only the last contribution applies.
- Sprite tracks need a clip loaded from a project asset. Clips created in code cannot use sprites.
- Animation writes members on the owning world's thread. Allocation during playback has not been measured.

[Components and lifecycle](components.md) · [Scenes](scenes.md) · [Textures and sprites](textures-and-sprites.md)
