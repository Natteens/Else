# Gameplay reload proposal

This proposal builds on the [current runtime architecture](../development/architecture.md). The runtime is a single assembly. Raylib owns its native window and presentation loop mechanics. An internal platform boundary exposes only the window, physical input and drawing operations the application actually uses. The small headless platform in tests proves that managed ownership, frame order and cleanup can be exercised independently of OpenGL.

World-local metadata caches and per-component delegates keep gameplay method resolution out of the frame loop. A cache may hold gameplay types as long as its world is alive. Removing one component clears its bound delegates. Disposal clears the metadata cache. When reload arrives, the replacement transaction will need an explicit cache eviction step for any persistent world.

Scene v1 now separates persistent scene, object and component GUIDs from runtime handles and stores registered type keys independent of assembly versions. Member aliases cover renames. Replacement CLR instances can receive new runtime ObjectIds while keeping their persistent GUIDs. Editor selection that needs to survive replacement must use persistent scene identity. The component registry and its metadata have an explicit lifetime per gameplay version. Replacing a version must release its registry, retained metadata and the world's lifecycle cache or replace the world. Serializing a scene captures opted-in state. Runtime input handles, subscriptions and native resources need separate policies.

## Proposed reload workflow

Compile gameplay separately with Roslyn and leave the working version active when compilation fails. A patch to a supported method body can use .NET metadata updates where that workflow is available. Changes to type layout or member sets require compatibility checks. Structural changes, state migrations and complete assembly replacement need a path that supports loading a candidate gameplay assembly into a collectible `AssemblyLoadContext` while sharing the engine contracts from the default context.

Validate the candidate before changing the active world. At a frame boundary, capture versioned serializable state keyed by persistent object and component IDs. Prepare new instances, migrate compatible fields, and preserve the working graph until the candidate is ready to commit. Report failed migrations with object and component identities, then roll back to the previous version on failure.

On successful replacement, cancel and await the old version's owned tasks. Unsubscribe events, clear static holders, release component delegates and invalidate metadata cache entries before asking the old context to unload. Report external roots that keep the context alive. Forced collection alone cannot remove those roots. This design requires serialized component identity and a registry for gameplay-owned work before it can be implemented safely.
