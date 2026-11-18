# Changelog

## [Unreleased]

### Added

- Repository-local `dotnet new` starter template (`templates/Else.Game`) that creates a standalone game project with a startup scene, a minimal component and asset identities.
- Aseprite import for a documented subset of RGBA documents: normal layers, raw, compressed and linked cels, frame durations and tags. The import writes a derived sprite sheet with stable sprite identities and one persistent clip per tag.
- Animation tracks can name components and members by alias (`ComponentTypeAttribute`, `FormerlySerializedAsAttribute`), and runtime `Sprite` tracks can be used in procedural clips. Animation playback has `Restart` and `Play(clip)`.
- Engine source is licensed under the MIT License. Dependency licenses and sample asset provenance are listed in `THIRD-PARTY-NOTICES.md`, and the root notice is copied into published builds.
- Animation core: typed clips and tracks, interpolation for float, vector, quaternion and color values, held boolean and sprite keys, playback with events, completion and loops, and blending of several players by weight.
- Versioned `.anim` clip assets loaded through `AssetDatabase.LoadAnimation`, with sprite references validated against the sprite index.
- Platformer character animation: idle, run, jump, fall, crouch, crouch walk, dash and wall slide clips driven by the controller's gameplay state.
- Animation manual page and a root README for the repository.
- Repository `.gitattributes` that stores text with LF line endings and keeps binary assets intact.

### Fixed

- Stopping an animation no longer overwrites a member that gameplay changed after the animation's last write.
- Renamed animation targets keep resolving through their declared aliases, and missing targets list the attached components.
- The Platformer character's states use clips imported from `Character.aseprite`. The manual clip is kept only for the fall state.
- The `.gitignore` no longer ignores `.meta` files, so persistent asset identities are tracked.
- The first-game marker example converts its world position to screen space before drawing.
- Transform cycle errors are reported at the call site, not at the end of the frame.

- Desktop application runtime with fixed and variable updates, game objects, components and hierarchical transforms.
- Typed input actions and maps, rectangle drawing and an interactive Sandbox.
- Headless runtime tests and a Windows, Linux and macOS build matrix.
- Avalonia and Dock editor with scene hierarchy authoring, component and asset reference editing, undo and redo, and scene saving.
- Incremental PNG import, typed texture and sprite resources, and orthographic world-space sprite rendering.
- Hierarchical activation and subtree destruction.
- Portable game projects with component discovery, asset sidecars and built content manifests.
- Input Action assets and generated typed gameplay access.
- Opaque 64-bit runtime object and component IDs with world-owned live lookup.
- Versioned scene assets with staged instantiation, persistent references and a scene-loaded Sandbox.
- Component registration and serializable member metadata with rename aliases.
- Getting-started guides, a user manual, contributor documentation and project standards.
