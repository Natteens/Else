# Transforms

Every game object has a `Transform`. Its `Position`, quaternion `Rotation` and `Scale` are local to the parent. Rotation assignments normalize the quaternion and reject invalid lengths. System.Numerics rotation factories take radians.

Else uses a right-handed 3D convention with +X right, +Y up and −Z forward. With System.Numerics row vectors, `LocalMatrix` is scale × rotation × translation, and `WorldMatrix` is local × parent world. `WorldPosition` reads the translation from the world matrix. Nonuniform scale in a hierarchy can introduce shear, which the world matrix preserves.

Set `child.Transform.Parent = parent.Transform` to reparent while keeping the child's local coordinates. Parents must be live objects in the same world and cycles are rejected. Reparenting from a world callback commits after the pass and can change effective activation. Set `Parent` to null before a parent's destruction commits to preserve the child. Use `Children` to inspect the resulting hierarchy.

Use `ToWorldPoint` and `ToLocalPoint` to convert points. The inverse conversion throws for a singular world matrix. For pixel coordinates, see [Graphics2D](graphics-2d.md).
