# Map Ground Storage Fix 1.0.1

Client-side fix for Vintage Story 1.22.7 and 1.22.8. Its code runs only in the game client.

Since 1.0.1 the mod is marked Universal and required on clients, so a server can install it to make every joining player download it automatically. The server loads it but does nothing with it. Players can also install it on their own for any server.

The October 8, 2026 18:26:56 crash was a NullReferenceException in BlockGroundStorage.GetColorWithoutTint, called by ChunkMapLayer.GenerateChunkImage on the background world-map thread. Attribute Rendering Library 3.2.0 had patched Block.GetColor, but its installed patch is a postfix; its presence alone does not establish responsibility for the original method's exception. The exact missing object/pile remains unknown.

This mod replaces only the two color calls inside GenerateChunkImage with guarded wrappers. They still invoke the original Block.GetColor / Block.GetRandomColor methods, including existing mod patches. If a ground-storage block throws NullReferenceException, the wrapper returns opaque gray (0xff808080) so map generation can continue. The random-color lookup is also protected because the installed ground-storage implementation performs the same inventory lookup there. Valid colors are preserved, errors from other block classes or of other exception types propagate, and direct block color calls outside the map are unchanged. No inventory, world, or server data is modified. An affected map pixel may be gray until regenerated with usable data.

Warnings record the operation, block code, coordinates, dimension and exception, at most once per 30 seconds. The recovery counter counts color calls, not distinct piles. `.mapstoragefix` reports activation and recovery count. Unsupported map code fails installation explicitly and logs an inactive error. Dispose removes this mod's patches.

Build with a .NET 10 SDK and VINTAGE_STORY pointing to the installed game directory:

```sh
dotnet publish MapGroundStorageFix.csproj -c Release -o build
dotnet run --project tests/Tests.csproj -c Release
```

Validation: 24 checks against the installed game/API/Harmony assemblies. Tests reproduce the ground-storage NRE using a real inventory with an unresolved collectible, test both color paths and healthy recovery, verify both rewritten calls in the real game map method, execute the transpiler through a small Harmony fixture, check unrelated errors, reject missing/duplicate call signatures and restore original behavior on unpatch. The fixture does not run a complete world map or GPU client. Live in-game validation is pending. This is a targeted crash mitigation; it does not repair the unknown source of missing ground-storage data or prevent unrelated crashes.

Package only MapGroundStorageFix.dll, its deps.json, modinfo.json and README.md. Do not ship game libraries or test artifacts.

Download it from [ModDB](https://mods.vintagestory.at/mapgroundstoragefix). Report problems in [Issues](https://github.com/ProsperCraft/MapGroundStorageFix/issues).

**For the Vintage Story developers** — Anego Studios and the original game authors may [reuse any of our own code in the game](UPSTREAM-PERMISSION.md), including in commercial releases.
