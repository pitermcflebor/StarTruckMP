# Star Trucker MP ReBorn

Star Trucker co-op / multiplayer fork of [StarTruckMP](https://github.com/pitermcflebor/StarTruckMP).

This is an early alpha. Expect bugs and crashes.

Download the latest build from [Releases](https://github.com/whagan1310-droid/StarTruckMP/releases) or [Nexus](https://www.nexusmods.com/startrucker/mods/32).

## Install

Every player installs the same files.

1. Install Star Trucker from Steam.
2. Install [MelonLoader 0.7.5](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.5) and select `Star Trucker.exe`.
3. Install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0).
4. Install the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). The host needs this to run the local server.
5. Copy `G3GModManager.dll` into `Star Trucker\Mods\`.
6. Extract `StarTruckMP-ReBorn.zip` so `StarTruckMP-ReBorn` is inside `Star Trucker\Mods\`.
7. Start the game. Steam must be open and logged in. MelonLoader should log:
   `G3G-Mod-Manager 1.0.1 by GAM3RGOON loaded.`
   `Star Trucker MP ReBorn 1.0.1 by GAM3RGOON loaded.`

## Use

Host:

1. Start Star Trucker.
2. On the main menu, open **Co-Op**. You can also pause in a save and open **Co-Op** there.
3. Click **Host Local**.
4. Click **Invite Friends**, or have a friend join from the friend lobby list.
5. Load a save and play. The host PC runs the local server in the background.

Friend:

1. Start Star Trucker with the same mod build. Steam must be open and logged in.
2. Accept the Steam invite, or open **Co-Op** on the main menu or pause menu and click **Join**.
3. Load a save.

Steam Relay carries the friend connection to the host. Friends do not need the host LAN address, and they do not need port 7777 opened. This is friends-only Steam join.

The default port is **7777**. Leave it unless that port is blocked on the host PC.

To change the port:

1. Open **Mods** on the main menu or pause menu.
2. Select **Star Trucker MP ReBorn**.
3. Change **Server Port**.
4. Press **Save**.
5. Restart the game, then Host Local again.

Friends who join through Steam receive the host port automatically.

Enable Debuggers is on the same Mod Manager page. It starts off. Turn it on only if you need F3, F6, or F8.

Hotkeys:

- **F2** overlay mouse on or off
- **F4** Host Local
- **F5** Invite Steam friends
- **Esc** closes the Co-Op panel
- **F3**, **F6**, and **F8** need Enable Debuggers

The host must keep Star Trucker open. If the host closes the game, the local server stops and friends disconnect.

## Tested

The host path was tested clean on one PC: pause-menu **Mods** and **Co-Op**, Host Local, save, exit to menu, and close the game. A friend joining from another network has not been tested yet.

## Build

This build needs Star Trucker with MelonLoader 0.7.5 already installed.

```powershell
.\Build-StarTruckMP-ReBorn.ps1
.\Build-StarTruckMP-ReBorn.ps1 -CopyToGame
.\Build-StarTruckMP-ReBorn.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Star Trucker"
.\Build-StarTruckMP-ReBorn.ps1 -PackageRelease
```

`-CopyToGame` installs the client into the game `Mods\StarTruckMP-ReBorn` folder.
`-PackageRelease` writes the release zips to `artifacts\release`.

G3G Mod Manager source is not part of this repo. Ship only `G3GModManager.dll`.

## Credits

- [JayJay34](https://github.com/JayJay34) - started the original Star Trucker multiplayer project
- [PiterMcFlebor](https://github.com/pitermcflebor) - rewrote and currently maintains StarTruckMP
- GAM3RGOON - Star Trucker MP ReBorn fork author, and G3G Mod Manager
- [MelonLoader](https://github.com/LavaGang/MelonLoader)
