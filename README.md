# Star Trucker MP ReBorn

Star Trucker co-op / multiplayer fork of [StarTruckMP](https://github.com/pitermcflebor/StarTruckMP).

This fork converts the client from BepInEx to MelonLoader 0.7.5 and adds a main-menu Co-Op panel, Steam lobbies, and invites on App ID 2380050.

Please report bugs and issues on [this fork's Issues tab](https://github.com/whagan1310-droid/StarTruckMP/issues).

> This is an early alpha build. Expect bugs and crashes. This is **not** intended for production.

Download the latest build from [Releases](https://github.com/whagan1310-droid/StarTruckMP/releases). Alpha v0.20 is the first MelonLoader release of this fork.

## Requirements

Install these before launching the game:

1. **Star Trucker** on Steam, App ID 2380050. G3G Mod Manager 1.0.1 is built for game 1.76.0.0.
2. **MelonLoader 0.7.5 Open-Beta**. Use the [MelonLoader installer](https://github.com/LavaGang/MelonLoader/releases/tag/v0.7.5) and select `Star Trucker.exe`.
3. **.NET 6 Desktop Runtime**. MelonLoader 0.7.5 no longer downloads .NET for you. Get it from [.NET 6.0](https://dotnet.microsoft.com/download/dotnet/6.0).
4. **G3G Mod Manager 1.0.1** mod file `G3GModManager.dll` from the [Alpha v0.20 release](https://github.com/whagan1310-droid/StarTruckMP/releases/tag/alpha-v20). This fork ships the compiled mod file only.
5. **Star Trucker MP ReBorn** from `StarTruckMP-melonloader-win-x64.zip` on the same release.

Host Local and dedicated-server hosting also need:

6. **.NET 10 Runtime** from [.NET 10.0](https://dotnet.microsoft.com/download/dotnet/10.0).
7. **StarTruckMP.Server.exe** from `StarTruckMP-server-win-x64.zip`.

Each player uses a real Steam copy of Star Trucker, MelonLoader, G3G Mod Manager, and this mod.

## Install

1. Install MelonLoader 0.7.5 for Star Trucker. Launch the game once, then close it.
2. Download `G3GModManager.dll` and copy it into `Star Trucker\Mods\`.
3. Download `StarTruckMP-melonloader-win-x64.zip` and extract the `StarTruckMP-ReBorn` folder into `Star Trucker\Mods\`. MelonLoader 0.7.5 needs `manifest.json` in that folder before it will load the subfolder.
4. If you will use **Host Local**, install the .NET 10 runtime, download `StarTruckMP-server-win-x64.zip`, and extract it into `Star Trucker\Mods\StarTruckMP-ReBorn\server\`. Host Local looks for `StarTruckMP.Server.exe` there.
5. Launch the game. MelonLoader should log:
   `G3G-Mod-Manager 1.0.1 by GAM3RGOON loaded.`
   `Star Trucker MP ReBorn 1.0.0 by GAM3RGOON loaded.`
6. After the first launch, edit `UserData\StarTruckMP-ReBorn.cfg` if you need a different dedicated server address, port, or `LocalServerExe` path.

When the mod is loaded it authenticates with Steam and connects to the configured dedicated server. Steam lobbies and invites can share that server address with friends.

## Co-Op

On the main menu, open **Co-Op** beside the G3G **Mods** button:

1. **Host Local** starts the hidden localhost server, points this PC at `127.0.0.1:7777`, and creates a friends-only Steam lobby. The lobby advertises this PC's LAN address so friends can join.
2. **Host Dedicated** uses the saved server address and port and does not start a local server.
3. **Invite Friends** opens the Steam invite overlay.
4. Friends can also **Join** from the friend lobby list, accept a Steam invite, or use **Direct Connect**.
5. After the server address is set, load a save. UDP connects after the save reaches a sector.

`127.0.0.1` only works on the host PC. Friends on another PC need a reachable dedicated-server address: LAN IP, forwarded public port, or a VPS.

Open **Mods**, select Star Trucker MP ReBorn, and use the **Enable Debuggers** tick to turn the debug tools on or off. It starts off.

Hotkeys are also listed in the Co-Op panel and the live debugger:

- **F2** turns overlay mouse control on or off. **Esc** turns overlay mouse control off.
- **F3** inspects the object under the mouse. This needs Enable Debuggers.
- **F4** hosts a friends-only Steam lobby for the current host mode.
- **F5** opens the Steam invite overlay for that lobby.
- **F6** shows or hides the live debugger. This needs Enable Debuggers. The panel starts hidden. The debugger still records auth, server, sector, UDP handshake, and recent errors to `UserData\StarTruckMP-ReBorn-debug.log`.
- **F8** opens overlay diagnostics. This needs Enable Debuggers.
- **Esc** closes the Co-Op panel.
- Closing the game disconnects the client, stops the overlay, and stops a localhost dedicated server. The result is written to `UserData\StarTruckMP-ReBorn-shutdown.log`.

## Server hosting

This is a quick dedicated-server implementation. Expect bugs and crashes.

1. Download `StarTruckMP-server-win-x64.zip`, `StarTruckMP-server-linux-x64.zip`, or `StarTruckMP-server-docker.zip` from [Releases](https://github.com/whagan1310-droid/StarTruckMP/releases).
2. Install the .NET 10 runtime.
3. Run `StarTruckMP.Server.exe`.

Default listen address is port **7777** (HTTPS + LiteNetLib UDP).

## Developers

Source, docs, server, and build output live in this project folder. Only the test install is copied into the game. G3G Mod Manager source is not part of this repo.

The client build needs a local Star Trucker install with MelonLoader 0.7.5. Pass your game folder if it is not the default path:

```powershell
.\Build-StarTruckMP-ReBorn.ps1
.\Build-StarTruckMP-ReBorn.ps1 -CopyToGame
.\Build-StarTruckMP-ReBorn.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Star Trucker"
```

Internal namespaces remain `StarTruckMP.*` so this fork can stay close to upstream. GitHub Actions on this fork do not auto-publish releases. Alpha builds are packaged locally because the MelonLoader client needs the game and MelonLoader assemblies.

## Credits

- [JayJay34](https://github.com/JayJay34) - started the original Star Trucker multiplayer project
- [PiterMcFlebor](https://github.com/pitermcflebor) - rewrote and currently maintains StarTruckMP
- GAM3RGOON - Star Trucker MP ReBorn fork author, and G3G Mod Manager
- Co-authors and contributors on this fork
- [MelonLoader](https://github.com/LavaGang/MelonLoader) - the mod loader used by this fork
- [BepInEx](https://github.com/bepinex/bepinex) - original StarTruckMP loader
- [rnnoise](https://github.com/xiph/rnnoise) - library to reduce noise on PTT
- [RNNoise.Net](https://github.com/Yellow-Dog-Man/RNNoise.Net) - API for .NET to run rnnoise
- [NWaves](https://github.com/ar1st0crat/NWaves) - library used to make DSP in .NET
- [Concentus](https://github.com/lostromb/concentus) - API for .NET to run Opus encoder/decoder
