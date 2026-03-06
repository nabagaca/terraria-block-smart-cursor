# Block Smart Cursor

![block smart cursor banner](docs/images/terriria_block_smart_cursor_banner.png)

A standalone Terraria Modder plugin that allows the use of smart cursor with solid blocks.

Currently, only horizontal placement is supported.

## What It Does
- Enables horizontal smart-targeting for solid block placement.
- Restricts targets to the side the cursor is facing (left/right of the player).

## Install
To install the mod
1. Download the latest release `.zip` from the GitHub Releases page.
2. Extract the zip contents.
3. Copy the `block-smart-cursor` mod folder (containing `BlockSmartCursor.dll` and `manifest.json`) into:
   `C:\Program Files (x86)\Steam\steamapps\common\Terraria\TerrariaModder\mods\`

## Build
To build the project, run the following from this repo root:

```powershell
dotnet build .\BlockSmartCursor.csproj -c Release
```

Output DLL:
- `build\plugins\BlockSmartCursor.dll`

## License
This project is licensed under the MIT License. See [LICENSE](LICENSE) for details.
