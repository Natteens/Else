# Edit an Else scene

From the checkout root, build the solution with the .NET 10 SDK and open the Sandbox:

```sh
dotnet build Else.slnx
dotnet run --project src/Else.Editor --no-build -- samples/Else.Sandbox/Else.Sandbox.elseproject --assembly samples/Else.Sandbox/bin/Debug/net10.0/Else.Sandbox.dll
```

Use **File > Open project** to open a project without command-line arguments. Use **File > Load gameplay metadata** or the optional `--assembly` argument to select a trusted, already built gameplay assembly. Built-in components are available without it. Build gameplay before opening its assembly in the editor.

## Edit the scene

- Select an object in **Hierarchy** or click its sprite in **Scene**. Choose **New object** to create a root object or right-click an object and choose **Create child**. Expand or collapse branches and use the search field to find named objects.
- Rename the selected object in **Inspector**, or press **F2** from the Hierarchy to focus its name. Press **Delete** in the Hierarchy to remove a subtree. Clear references to the object or its components before deleting them.
- Use **Active locally** to edit activation and **Parent** to move an object under an existing object or the scene root. Reparenting preserves the object's local transform. An inactive ancestor also makes its children inactive. The dimmed Hierarchy label and its tooltip show effective activation.
- Enter comma-separated local position, rotation or scale values. Rotation fields display X pitch, Y yaw and Z roll in degrees. Else saves the result of .NET's yaw–pitch–roll conversion as a quaternion.
- Press **Enter** to apply a text or number edit and **Escape** to restore the field's previous text. Each applied edit produces one undo entry. Use **Ctrl+Z** to undo and **Ctrl+Y** to redo.

## Edit components and assign assets

Expand a component to edit its enabled state and serialized fields, or remove it using **Remove component**. Search and select a registered type in the component search field, then click **Add Component**. Missing gameplay values display **Runtime default** until explicitly authored. The runtime applies the component's constructed values for fields you leave unset.

The Inspector supports booleans, numbers, strings, enums, Vector2, Vector3, Color32 and direct object, component, sprite, texture and input asset references. Complex values, including collections and custom structs, display as read-only. Hidden serialized members are preserved. Unavailable metadata leaves values read-only.

For a Sprite Renderer's **Sprite** field, choose an indexed PNG's sprite. Texture fields choose the texture sub-asset from the same kind of source. Input fields select input assets. Reference pickers display compatible targets and offer **None** to clear a reference. An unresolved identity remains stored and available in the field's tooltip. Browse **Assets** by opening a folder with double-click or **Enter**, and use **Up** to return to its parent.

## Save and run

- **Ctrl+S** saves the source scene. An asterisk and the status bar indicate unsaved changes. Undoing or redoing to the saved revision clears the indicator.
- **File > Save as** writes a new `.scene` and sidecar inside the existing asset root, then switches the editor to that copy. It gives the scene a new ID and keeps the IDs of its objects and components. The project's startup scene setting still points to the original asset.
- If the file changed on disk, choose **Reload**, **Overwrite** or **Cancel**. Leaving a dirty scene prompts you to save, discard or cancel.
- Use **File > Open scene** to reopen an indexed scene. To run the saved startup scene, rebuild and run the usual [standalone game project](first-game.md#create-the-project).

Middle- or right-drag to pan the viewport, scroll to zoom, press **F** to frame a selected sprite and press **Home** to reset the view. The viewport camera is editor state, so navigating has no effect on the saved scene.

[Editor architecture and platform scope](../development/editor.md) · [Scene format](../manual/scenes.md)
