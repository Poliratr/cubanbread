# VT Stack Fix (Cities: Skylines II code mod)

Fixes buildings and props that load with **missing or broken textures** when you run a lot of asset mods.

- Paradox Mods page: https://mods.paradoxplaza.com/mods/170468/Windows
- Feedback / bug reports: https://forum.paradoxplaza.com/forum/threads/code-mod-vt-stack-fix-fixes-failed-to-load-vt-surface-asset.1952875/ (or open an issue here)

This folder is the complete source code of the mod, so anyone can read exactly what it does before installing it.

---

## What it fixes

With a lot of asset mods, the game runs out of room on its virtual-texture sheet and opens an extra one. The moment that happens your `Player.log` shows:

```
The system just created an extra stack and there's a bug with PVT using global VT properties ...
```

and from then on, texture sets that land on the extra sheet fail to load:

```
[CRITICAL] System update error during PrefabUpdate->TextureStreamingSystem: System.Exception: Failed to load VT surface asset! ... ArgumentOutOfRangeException
```

In game you see buildings or props with blank, blurry or missing textures. Which ones are hit changes from run to run, because it depends on load order.

## Is it safe?

- **It does not break your game.** It changes one number inside one game function while the game is running. Nothing in your game folder is changed.
- **It does not touch your saves.** Nothing is written into a save. You can turn the mod off or remove it any time and your saves keep loading exactly as before.
- **No simulation changes**, no gameplay changes, no settings.
- **No internet access, no file access.** The only thing it writes is one line in its own log file.
- **If a game update changes that function, the mod changes nothing** and its log says `fix NOT active`.

## How to check it works

Open `%USERPROFILE%\AppData\LocalLow\Colossal Order\Cities Skylines II\Logs\VTStackFix.log`. You should see:

```
[VTStackFix] fix ACTIVE: footer index stackGlobalIndex -> stackConfigIndex in VTSurfaceDataHandler.AddToSystem.
```

and `Player.log` (same folder, one level up) no longer shows `Failed to load VT surface asset`.

Tested on game version 1.7.0f1. In a heavily modded test city, texture load failures went from 61 to 0.

---

## What's in the download

| File | What it is | SHA256 |
|---|---|---|
| `VTStackFix.dll` | this mod, built from `src/` | `2295b92835fd28784762c7781c751885b0b6fb7777b573be4b2cc113e4738e28` |
| `0Harmony.dll` | Harmony 2.2.2 by Andreas Pardeike (MIT). Byte-identical to `lib/net48/0Harmony.dll` in the official [Lib.Harmony 2.2.2 NuGet package](https://www.nuget.org/packages/Lib.Harmony/2.2.2), the same file many other Cities: Skylines II code mods ship | `0de0118c8f1d4408de389ca33b46d2ff7778f3a8541b430cae729ec913d899c7` |
| `Harmony-LICENSE.txt` | Harmony's MIT license | |

## Check it yourself

1. **Read the code.** It is one file, [`src/Mod.cs`](src/Mod.cs), about 160 lines.
2. **Compare the hash of your download.** In PowerShell:
   ```powershell
   Get-FileHash "$env:USERPROFILE\AppData\LocalLow\Colossal Order\Cities Skylines II\.cache\Mods\pdx_mods\<mod id>_<version>\VTStackFix.dll"
   ```
   It should match the SHA256 above.
3. **Build it yourself.** With the game installed and the [.NET SDK](https://dotnet.microsoft.com/download) (8.x), run this in `VTStackFix/src`:
   ```
   dotnet build -c Release
   ```
   The result lands in `VTStackFix/bin/VTStackFix.dll`. The build is deterministic: with .NET SDK 8.0.428 and game 1.7.0f1 it gives the exact SHA256 above. If your game is not in the default Steam folder, add `-p:GameDir="<your Cities Skylines II folder>"`.
4. **Or decompile the DLL** with [ILSpy](https://github.com/icsharpcode/ILSpy) or dnSpy and compare it with `src/Mod.cs`.

## How it works (technical)

`Colossal.IO.AssetDatabase.VTSurfaceDataHandler.AddToSystem(...)` reads

```csharp
m_FooterData.compressedTileOffsetPerStack[vtAtlassingInfo.stackGlobalIndex]
```

`compressedTileOffsetPerStack` holds one entry per stack **of that surface file**, so the right index is the method's own `stackConfigIndex` argument. While only one stack exists the two numbers are the same, so nothing goes wrong. Once the game creates an extra (overflow) stack, the global number runs past the end of the list, the read throws `ArgumentOutOfRangeException`, and the surface never loads.

The mod uses a [Harmony](https://github.com/pardeike/Harmony) transpiler to swap that one index load (`ldfld stackGlobalIndex`) for `stackConfigIndex`. It checks that it finds **exactly one** such spot; if it finds zero or more than one (for example after a game update), it leaves the method untouched and logs `fix NOT active`. Nothing else in the game is patched.

The separate game warning about "batching two entries on different stacks" is a different issue and this mod does not change it.

---

## Credits and license

- Harmony 2.2.2 by Andreas Pardeike, MIT license (see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)).
- This mod is released under the MIT license (see [LICENSE](LICENSE)).

**AI disclosure:** this mod was created with assistance from AI (Claude by Anthropic), then tested in game by me.
