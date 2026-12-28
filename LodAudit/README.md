# LOD Audit (Cities: Skylines II code mod)

Lists the **triangle count of every LOD** for every asset mod you are subscribed to, in one sortable panel inside the game, with the mod ID next to it.

- Paradox Mods page: https://mods.paradoxplaza.com/mods/174691/Windows
- Feedback / bug reports: https://forum.paradoxplaza.com/forum/threads/code-mod-lod-audit-triangle-counts-per-lod-for-all-your-asset-mods.1957574/ (or open an issue here)

This folder is the complete source code of the mod, so anyone can read exactly what it does before installing it.

---

## Quick use guide

1. Subscribe, then start or restart the game.
2. Go to **Options > LOD Audit** and press **Open LOD Audit**.
3. The first time, wait about 15 seconds while it reads your mods.
4. Pick **All assets** (one row per asset) or **By mod** (one row per mod).
5. Click a column title to sort. Start with **LOD0** (up close) or **Last LOD** (far away) to see the heaviest first.
6. Press **Only flagged** to see just the assets over a limit, or type in the search box to find an asset, mod, author or ID.
7. Press **Open** to see the mod's store page, or **Copy** to copy its ID.
8. Unsubscribed from something? It drops off the list by itself. Subscribed to something new? Press **Rescan**.

**Step 2 in pictures**

![Options menu with LOD Audit marked in red in the list on the left](docs/options_1_lod_audit.png)

![The LOD Audit page with the Open LOD Audit button marked in red](docs/options_2_open_button.png)

## What it shows

Two views:

- **All assets**: one row per building, prop, tree or vehicle.
- **By mod**: one row per mod.

| Column | Meaning |
|---|---|
| LOD0, LOD1, LOD2, LOD3 | triangles at each distance; LOD0 is the closest |
| Last LOD | triangles of the model used farthest away |
| Sub Objects | props, trees and other objects placed on the asset |
| Effects | lights, sounds, smoke |
| Textures | unpacked size of all textures in the whole mod |
| Mod, Mod ID | which mod it comes from, with Copy and Open buttons |

Click a column title to sort. You can search, show only flagged assets, or show only mods that are switched on.

## What the flags mean

| Flag | When |
|---|---|
| NO LODS | the asset has a single model for every distance, and it is over 1,024 triangles |
| LAST LOD | the farthest model is over 1,024 triangles |
| LOD0 | the closest model is over 118,967 triangles (shown when neither of the two flags above applies) |
| SUB OBJECTS | more than 278 objects placed on it |
| EFFECTS | more than 82 effects |

**These limits are mine, not an official Paradox or Colossal Order rule.** I measured the 4,438 buildings in the eight official region packs and took the value that 99 % of them stay under. A flag means "heavier than almost every official building". It does not mean the asset is broken or badly made: a very large building can have a good reason to be over a limit.

## How accurate is it?

I checked it against my own assets, where I have the original models. For all 1,790 of them (buildings, props and lights) the numbers in the panel are the same as the triangle totals stored in the geometry files the game draws.

Good to know:

- The counts cover the asset's **own** models. If it also uses base-game models, those triangles are not in the mod's files and are not added.
- When an asset has models that replace each other (for example left-hand and right-hand traffic), the heaviest one is counted.
- Props placed on a building are counted as Sub Objects. Their triangles are not added to the building.

## Is it safe?

- **It only reads.** It opens the mod files on your PC to read the numbers. It never changes, moves or deletes them.
- **It does not touch your saves.** Nothing is written into a save. You can remove the mod any time.
- **No simulation or gameplay changes**, and no game code is patched.
- **It sends nothing.** The only online part is the **Open** button, which shows that mod's Paradox Mods page when you click it.
- The only thing it writes is its own log file, `Logs/LodAudit.log`.

---

## What's in the download

| File | What it is | SHA256 |
|---|---|---|
| `LodAudit.dll` | the scanner and the panel's data, built from `src/` | `be9d362937975f0e4ee6072622bbef2186dae01c65c22859ef138e5a5892ca00` |
| `LodAudit.mjs` | the panel you see, plain readable JavaScript, same file as `src/LodAudit.mjs` | `1ffdb03e17c8b83691fb6d183bebe263810737fe2e1b92b083725a5053399877` |

## Check it yourself

1. **Read the code.** It is all in [`src/`](src/):
   - `Scanner.cs` finds the mod files and adds up the numbers
   - `PrefabReader.cs` reads one asset file
   - `PlaysetTracker.cs` knows which mods are subscribed and switched on
   - `ListView.cs` sorts, searches and flags
   - `Mod.cs` and `OptionsPage.cs` connect it to the game
   - `LodAudit.mjs` draws the panel
2. **Compare the hash of your download.** In PowerShell:
   ```powershell
   Get-FileHash "$env:USERPROFILE\AppData\LocalLow\Colossal Order\Cities Skylines II\.cache\Mods\pdx_mods\<mod id>_<version>\LodAudit.*"
   ```
   It should match the SHA256 above.
3. **Build it yourself.** With the game installed and the [.NET SDK](https://dotnet.microsoft.com/download) (8.x), run this in `LodAudit/src`:
   ```
   dotnet build -c Release
   ```
   The result lands in `LodAudit/bin/`. The build is deterministic: with .NET SDK 8.0.428 and game 1.7.0f1 it gives the exact SHA256 above. If your game is not in the default Steam folder, add `-p:GameDir="<your Cities Skylines II folder>"`.
4. **Or decompile the DLL** with [ILSpy](https://github.com/icsharpcode/ILSpy) or dnSpy and compare it with `src/`.

## How it works (technical)

Every subscribed mod sits in `.cache/Mods/pdx_mods/<mod id>_<version>`, mostly as `.cok` packages, which are zip files. For each `.Prefab` in there, the mod reads `m_IndexCount` of the render meshes (three indices are one triangle), follows the links to the LOD meshes, and counts the entries in the sub object and effect lists. Prefabs come in two formats, text and Odin binary; both are read directly, without loading any asset into the game.

---

## License

Released under the MIT license (see [LICENSE](LICENSE)).

**AI disclosure:** this mod was created with assistance from AI (Claude by Anthropic).
