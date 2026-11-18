# Worlds and game objects

Use the `World` passed to `IGame.Initialize` to create named objects with `CreateGameObject(name)`. Configure and query objects on their world's owning thread. Names may repeat.

## Runtime identity

`GameObject.Id` and `Component.Id` are opaque eight-byte `ObjectId` values. Each instance receives an ID that is unique for the process lifetime, including across separate worlds and application runs. IDs support equality and hash collections. Use the text form for diagnostics. Compare IDs directly, since distinct IDs can share a hash code. Lifecycle order follows world and component insertion order.

`ObjectId.None` equals the default value. `IsValid` tells you whether an identity was assigned. Use the owning world to check whether the instance is still live.

```csharp
using Else;

static class Selection
{
    public static GameObject? Resolve(World world, ObjectId id)
        => world.TryGetGameObject(id, out var gameObject) ? gameObject : null;
}
```

`TryGetGameObject` and `TryGetComponent` return false for invalid, foreign, removed or destroyed instances. Both return false on the owning thread after disposal. A pending addition becomes visible when it commits. Pending removals and destruction remain visible until they commit, then leave lookup before teardown callbacks. Disabled objects and components remain live. For stable file references, use [persistent scene identities](scenes.md).

`GameObject.Active` is local and defaults to true. `ActiveInHierarchy` is true for a live object when it and every ancestor are locally active. A component runs active callbacks when it is attached and enabled and its object is active in the hierarchy. Parent activation changes preserve each child's local flag.

An activation or reparenting commit computes effective flags for the whole affected subtree before invoking callbacks. Activation changes dispatch parent before child, with siblings visited in hierarchy order and components in attachment order. Setting a flag without changing effective activation emits no callback.

Creation, destruction, reparenting, component attachment and removal, and activation changes requested during world callbacks commit in request order after the current pass. A new object can be configured immediately, but its pending components become visible to queries at commit. An object scheduled for destruction still participates in the current pass.

`Destroy()` removes the entire subtree from live lookup before teardown. Teardown visits descendants before ancestors, reversing sibling traversal. Detach or move a child before the destroy commits to preserve it. Deferred requests run in order. If destruction wins, a queued reparent involving a destroyed endpoint has no effect. A committed reparent is checked again for cycles. Requests made in teardown during a normal commit join the queue. World disposal closes mutations and tears down all remaining hierarchies.

After `Destroy()` commits, `IsDestroyed` is true. `Name`, `Id` and `World` remain readable. Component queries, activation and access through `GameObject.Transform` throw. See [Components](components.md) for attachment and cleanup and [Transforms](transforms.md) for what happens to children.
