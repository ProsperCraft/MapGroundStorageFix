# Map Ground Storage Fix 1.0.2

Client-side fix for Vintage Story 1.22.8. Its code runs only in the game client.

Since 1.0.1 the mod is marked Universal and required on clients, so a server can install it to make every joining player download it automatically. The server loads it but does nothing with it. Players can also install it on their own for any server.

It covers two crashes on ground-storage piles with missing data: one while drawing the world map, and one while drawing a pile's smoke and other particles (new in 1.0.2).

## World map

The October 8, 2026 18:26:56 crash was a NullReferenceException in BlockGroundStorage.GetColorWithoutTint, called by ChunkMapLayer.GenerateChunkImage on the background world-map thread. Attribute Rendering Library 3.2.0 had patched Block.GetColor, but its installed patch is a postfix; its presence alone does not establish responsibility for the original method's exception. The exact missing object/pile remains unknown.

The mod replaces only the two color calls inside GenerateChunkImage with guarded wrappers. They still invoke the original Block.GetColor / Block.GetRandomColor methods, including existing mod patches. If a ground-storage block throws NullReferenceException, the wrapper returns opaque gray (0xff808080) so map generation can continue. The random-color lookup is also protected because the installed ground-storage implementation performs the same inventory lookup there. Valid colors are preserved, errors from other block classes or of other exception types propagate, and direct block color calls outside the map are unchanged. No inventory, world, or server data is modified. An affected map pixel may be gray until regenerated with usable data.

## Pile particles

The December 28, 2026 crash was a NullReferenceException in BlockGroundStorage.OnAsyncClientParticleTick. The game runs that method on its background particle thread without a lock, and any exception there closes the game. When a pile's contents are updated, the main thread stores each item in its slot first and looks up what the item is afterwards. A particle tick between those two steps finds an item without a type and fails. A two-thread test on the real game code reproduced this with the same exception, method and reported line; the player's log can't show whether it was the cause in that case.

A Harmony finalizer on that one method drops the failed particle tick for that pile, and the game tries the pile again on its next tick. It covers the errors an unsynchronised read can cause (NullReferenceException, IndexOutOfRangeException, ArgumentOutOfRangeException, InvalidOperationException), including those raised by block behaviors the method calls. Other errors still surface. Healthy piles keep their particles.

## Reporting

Warnings in client-main.log record the position, dimension and exception, at most once per 30 seconds for each of the two protections. Map warnings add the operation and block code; particle warnings add what the pile looks like right after the failure (layout, slots, unknown items). The recovery counters count color calls and particle ticks, not distinct piles. `.mapstoragefix` reports whether each protection is active and its count. The two are installed separately; if one doesn't fit the game version, it logs an error and the other keeps working. Dispose removes this mod's patches.

## Building

Build with a .NET 10 SDK and VINTAGE_STORY pointing to the installed game directory:

```sh
dotnet publish MapGroundStorageFix.csproj -c Release -o build
dotnet run --project tests/Tests.csproj -c Release
```

Validation: 48 checks against the game/API/Harmony assemblies of 1.22.8. The map tests reproduce the ground-storage NRE using a real inventory with an unresolved collectible, test both color paths and healthy recovery, verify both rewritten calls in the real game map method, execute the transpiler through a small Harmony fixture, check unrelated errors, reject missing/duplicate call signatures and restore original behavior on unpatch. The particle tests run the real game method on four kinds of damaged pile, before and after the guard, and check healthy piles, unrelated errors, the log description and unpatching. Nothing here runs a complete world map, particle thread or GPU client. Live in-game validation is pending. This is a targeted crash mitigation; it does not repair the unknown source of missing ground-storage data or prevent unrelated crashes.

The version is part of the DLL name (`MapGroundStorageFix-1.0.2.dll`), because a running client cannot replace a DLL it has already loaded. Change it in the project file and modinfo.json together.

Package only that DLL, its deps.json, modinfo.json and README.md. Do not ship game libraries or test artifacts.

Download it from [ModDB](https://mods.vintagestory.at/mapgroundstoragefix). Report problems in [Issues](https://github.com/ProsperCraft/MapGroundStorageFix/issues).

**For the Vintage Story developers** — Anego Studios and the original game authors may [reuse any of our own code in the game](UPSTREAM-PERMISSION.md), including in commercial releases.
