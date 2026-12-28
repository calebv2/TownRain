# TownRain

TownRain adds server-controlled rain and snow to **A Township Tale**. Players running TownRain see the same storm phase on a shared server, including when they join midway through. The sky darkens as clouds gather, precipitation starts after the buildup, and the weather tapers off as the storm ends.

Rain includes thunder, roof runoff, ground splashes, and puddles that dry over time. Snow settles on exposed surfaces and gradually melts. Overhead cover blocks precipitation. Mines and combat trials suppress weather effects.

## Install

### Windows PCVR and dedicated server

1. Download [TownRain.dll](https://github.com/calebv2/TownRain/releases/download/v1.12.12/TownRain.dll).
2. Put the same DLL in the `Mods` folder of the MelonLoader-enabled dedicated server and each MelonLoader-enabled PCVR client.
3. If upgrading, remove `TownRainTest.dll` from the client and `TownRainServer.dll` from the server.
4. Restart the server and clients. TownRain detects its role automatically.

The server schedules the storms. Players install the mod on their clients to see and hear the weather. No hotkey is required.

### Standalone Quest

Put [TownRain.Quest.dll](https://github.com/calebv2/TownRain/releases/download/v1.12.12/TownRain.Quest.dll) in the `Mods` folder of an existing LemonLoader-enabled Quest installation, and remove any older TownRain DLL there (some mod packs name it `TownRain.dll`). Restart the game and join a server running TownRain. The Quest version is a client only and shows the same storms as PC.

## What is in 1.12.12

- **Rain** falls out to 136 m on PC and 72 m on Quest, starts above rooftops, and stays in place while you walk instead of following you.
- **Storm sky** recolours the game's own outdoor sky and dims the sun, so no cloud dome or dark overlay surrounds the player during rain.
- **Wet world** darkens exposed ground, roofs and rocks, and trees and eaves drip after the rain. This is on by default on PC and off by default on Quest, where it costs frame rate.
- **Roof sound** uses a recording of rain on roof tiles and also works under player-built roofs.
- **Snow peak**: the Winter Town summit keeps its own snowfall, so TownRain storms stop there. PC 1.12.12 fixes this; Quest 1.12.11 already had it.
- **Forecast** lists the next three storms on the server, through `townweather forecast` and `UserData/TownRain/forecast.json`.

## Winter encounters preview

The [1.9.0 preview](https://github.com/calebv2/TownRain/releases/tag/v1.9.0-preview.1) adds a distant snow layer and native winter items. Update the server for shared pickups and each client for the longer view. During active snowfall the server checks every 25–50 seconds for exposed, gently sloping ground near a connected TownRain player. It places up to three loose snowballs at a site, with up to nine unclaimed balls at once. Collecting balls frees slots for later spawns. After the first three items, each check has a 5% chance to try a snowman, with at most one per storm. Short storms can finish without one.

The [1.9.1 snow lighting preview](https://github.com/calebv2/TownRain/releases/tag/v1.9.1-preview.1) gives settled snow and falling flakes a shared Lambert shader. Scene lighting supplies their brightness and color, and more of the underlying terrain shows through at night. Install this update on each client. Servers already running 1.9.0 can keep their current build.

## Frozen water preview

Install the [1.7.0 preview](https://github.com/calebv2/TownRain/releases/tag/v1.7.0-preview.1) on the dedicated server and each participating client. Use `TownRain.dll` for Windows and `TownRain.Quest.dll` for standalone Quest.

During snowfall, puddles ice over first. On supported outdoor ponds, shallow water freezes before deep water. Thick ice supports players. With smooth locomotion, walk onto the ice and release the stick to coast. Steering changes direction gradually. The server tracks the cold through weather changes so joining players can see a partially frozen or thawing lake.

To try it, run `townweather start snow 30` and visit a pond. Allow several minutes after cloud buildup for solid ice near shore. Use `townweather clear` to start the thaw. Ponds need a recognizable flat water mesh, and solid footing requires readable mesh geometry. Headset playtesting is pending.

## Server owner commands

Run these through the server console or a server command interface with owner permissions.

| Command | What it does |
| --- | --- |
| `townweather status` | Shows the time until the next storm or the current storm's phase and time remaining. |
| `townweather start rain 10` | Starts cloud buildup for a 10-minute rain storm. Accepts 1–15 minutes. |
| `townweather start snow 30` | Starts cloud buildup for a 30-minute snow storm. Accepts 1–60 minutes. |
| `townweather forecast` | Prints the current weather and the next three storms as JSON. |
| `townweather clear` | Ends the current storm and starts a new clear interval. |

Manual durations include cloud buildup and tapering. To test the install, run `townweather status` and then `townweather start rain 2`. Wait for the cloud buildup before checking for rain.

## Configure weather

After the first server launch, edit `[TownRainSchedule]` in the server's `UserData/MelonPreferences.cfg` and restart the server. Each range uses `MinSeconds` and `MaxSeconds` keys. For example, `BetweenStormsMinSeconds` sets the shortest clear interval between storms.

| Setting prefix or key | Default | What it controls |
| --- | --- | --- |
| `FirstStormWait` | 5–15 min | Clear interval after server startup. |
| `BetweenStorms` | 12–40 min | Clear interval between storms. |
| `RainLength` | 4–15 min | Total duration of an automatic rain storm. |
| `SnowLength` | 12–60 min | Total duration of an automatic snow storm. |
| `CloudBuild` | 25–65 sec | Time for clouds to gather before precipitation starts. |
| `Clearing` | 15–45 sec | Time for precipitation to taper at the end of a storm. |
| `SnowChancePercent` | 55 | Percent chance that an automatic storm is snow. The remaining chance is rain. |

### Lightning

During rain the server picks when and where lightning strikes, anywhere from about 140 m to 1.3 km from a player, and sends each strike to every TownRain client a moment ahead so all players see the same bolt. Heavier rain brings more frequent strikes. Rarely, a bolt targets a player who is outdoors with nothing overhead. That player hears a static crackle about a second before it hits and can dodge by moving a few metres or taking cover. A direct hit never kills. Adjust this under `[TownRainLightning]` in the server's `UserData/MelonPreferences.cfg`:

| Key | Default | What it controls |
| --- | --- | --- |
| `LightningStrikesPlayers` | `true` | Whether lightning can hit players at all. |
| `PlayerStrikeChance` | `0.0067` | Chance (0–1) that a strike targets an exposed player, about 1 in 150. |
| `PlayerStrikeDamage` | `35` | Damage of a direct hit, in percent of the player's maximum health. |

Servers running an older TownRain still show lightning on updated clients, but without targeted strikes.

Clients can adjust `RainAmbienceVolume` (default `0.16`, range `0` to `1`), `CloudFlashStrength` (default `0.45`), `SnowBrightness` (default `1`, range `0.3` to `1.5`, lowers or raises the brightness of falling and settled snow), `GpuSnowfall` (default `true`; set it to `false` to use the older particle snow if falling snow doesn't show), and `WetSurfaces` (default `true` on PC, `false` on Quest) under `[TownRain]` in their own `UserData/MelonPreferences.cfg`. Restart the client to apply changes.

## Build from source

`src/` is the PC and dedicated server mod. `quest/` is the standalone Quest client, a separate port, currently at 1.12.11. `unity/` holds the shaders and the storm cloud generator that both use.

Use Unity **2020.3.23f1**, Python 3 with NumPy, and PowerShell. From the repository root, set the paths to your Windows game installation and Unity editor.

```powershell
python -m pip install numpy
$game = 'C:\path\to\A Township Tale'
$unity = 'C:\path\to\Unity.exe'

.\tools\Build.ps1 -Target Windows -References "$game\A Township Tale_Data\Managed" -UnityEditor $unity -MelonLoaderDirectory "$game\MelonLoader\net35"
```

The Windows build writes `build/TownRain.dll`. For Quest, install Unity's Android Build Support and the .NET 8 SDK. Pass the directory containing your Quest IL2CPP and loader reference DLLs.

```powershell
.\tools\Build.ps1 -Target Quest -References 'C:\path\to\Quest references' -UnityEditor $unity
```

The Quest build writes `quest/bin/Release/net8.0/TownRain.dll`. The released Quest DLL also went through a private post-build pass that speeds up vector maths and keeps loaded assets in memory, so a local build runs the same code but is not byte-identical.
