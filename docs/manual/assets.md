# Assets and metadata

A project derives its asset index from source paths and their adjacent JSON sidecars. A file such as `Main.scene` has `Main.scene.meta`. A managed directory such as `Scenes/` has `Scenes.meta` next to the directory.

```json
{
  "version": 1,
  "id": "4ba5b8bd-0db0-4691-a398-a08eadf6aa01"
}
```

Keep sidecars with their source entries in version control. Their GUIDs identify logical assets across content edits, moves and renames. A scene already carries its own GUID. First adoption uses that same GUID and subsequent scans reject disagreement. Input assets store map, action and binding identities internally and take their asset identity from the sidecar.

## Authoring

Open a project with `GameProject.Load(path)` and call `project.OpenAssets(path)`. Invoke `Refresh()` after adding content, or run the [project tooling refresh command](../development/building.md#project-builds). Refresh validates the managed root and adds sidecars for new files and directories. The read-only `ReadSource()` scan requires complete metadata. The index is scoped to the project and can be rebuilt from the source tree. The runtime manifest and generated files are disposable build outputs.

Use `Move(source, destination)` for a coordinated move or rename. Directory movement preserves descendant identities. Use `Duplicate(source, destination)` to copy a file with a new identity. Duplicating a scene changes its embedded scene GUID and keeps its contained object and component GUIDs. The destination directory must already exist. A source and sidecar move is two filesystem operations with best-effort rollback.

A remembered path with missing metadata fails refresh. `RestoreMissingMetadata(path)` can restore the last indexed ID at that path. Verify the source matches the intended asset before restoring. A fresh process without the sidecar cannot infer the identity of an ordinary file from its path or content. Duplicate GUIDs, orphan sidecars, case collisions and links below the managed boundary fail validation. Git checkouts may omit empty directories. Recreate an intended empty directory before refreshing, or remove its sidecar as part of an intentional asset deletion. Hidden files, build and cache directories and temporary files are excluded.

## References and resources

`AssetId` is an explicit GUID-backed value. Use `AssetReference` when a component needs to retain a reference for later resolution. It serializes as `{"asset":"guid"}` or `null` for the empty value. Unresolved explicit references retain their GUID. `Resolve(assets, kind)` checks the project index and reports missing or incompatible assets.

A component can also declare an `InputAsset?` field. Instantiation resolves it to the immutable input definition via the project asset context. This loads the definition without activating it. Capture requires that the definition came from the same asset context. Missing or incompatible required resources fail scene instantiation. The asset database caches input definitions within its own lifetime. Mutable map and action state belongs to each application run.

Scenes, input definitions and imported PNG textures and sprites are supported runtime assets. See [Textures and sprites](textures-and-sprites.md) for import settings and the two resource keys. The authoring index tracks other files as source entries. Build output contains the supported native formats and their derived manifest. Runtime lookup through the manifest performs no authoring writes. See [Scenes](scenes.md) for capture and loading.
