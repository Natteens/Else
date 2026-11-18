# Editor package preparation

The manual **Prepare editor package** workflow takes an existing, approved `v<version>` tag and its full commit SHA. It checks the tag, checkout and version in `Directory.Build.props` before building anything. It publishes the editor locally in the runner as a self-contained Windows x64 application, verifies required content, and uploads a ZIP and SHA-256 file as Actions artifacts. The workflow uses read-only repository permissions and creates no tags or releases.

To prepare the same editor output locally:

```sh
dotnet publish src/Else.Editor -c Release -r win-x64 --self-contained true
```

The package carries the [editor notice](../../src/Else.Editor/THIRD-PARTY-NOTICES.md) and the Windows native package notices. The editor package is separate from a published game. A maintainer should inspect the archive, verify the hash, smoke test the executable on the target OS and review the applicable notices before manually attaching artifacts to a draft release. Windows builds are unsigned. macOS packaging, signing and notarization are outside the current workflow. Extend the packaging matrix only after checking native dependencies and archive executable permissions for each new target.

The repository separates ordinary cross-platform checks from publication preparation, following the separation used by [Godot's workflows](https://github.com/godotengine/godot/tree/master/.github), [build tooling](https://github.com/godotengine/godot-build-scripts) and [build distribution repository](https://github.com/godotengine/godot-builds). Else uses its existing .NET publish targets instead of a separate build system.
