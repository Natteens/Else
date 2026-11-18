# Components and lifecycle

Derive from `Component`. Use `AddComponent<T>()` for a public parameterless constructor or pass a constructed instance to `AddComponent(instance)`. Multiple instances of the same type are allowed. `GetComponent<T>()` returns the first attached assignable component, or `null`. `RemoveComponent(instance)` detaches that instance. Each instance can attach once. An attachment cancelled before commit releases that reservation.

A component is active when it is attached, `Enabled` and on an object that is active in its hierarchy. `Enabled` defaults to true. When changed during a world callback, effective activation changes at the [commit boundary](game-objects.md).

| Optional callback | When it runs |
| --- | --- |
| `Awake` | On attachment, including disabled components |
| `OnEnable` | On entering the active state |
| `Start` | Once, immediately before the first eligible fixed or variable update |
| `FixedUpdate` | On each fixed pass while active |
| `Update` | On each variable pass while active |
| `Render` | On each render pass while active after reaching `Start` |
| `OnDisable` | On leaving the active state, including before active components are removed |
| `OnDestroy` | On removal, object destruction or world teardown |

An eligible fixed pass can run before a component's first variable update. A component attached during variable update waits for a later update pass before rendering. Objects and their components are visited in insertion order within each pass.

Callbacks can be private. Each recognized name must resolve to a single synchronous, non-generic instance method returning `void` with no parameters. The closest declaring type wins, including private methods inherited through a base declaration. Static methods, overload groups and invalid signatures at that level fail registration.

Release resources held by attached components in `OnDestroy`. The engine does not call `IDisposable.Dispose` on an attached component when it is removed or destroyed. It calls `Dispose` only on a component that was staged but never attached, such as one whose scene load failed (see [scenes](scenes.md)).
