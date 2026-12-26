# CouchKeys

Several keyboards and mice on one PC, each one its own Xbox controller. For couch multiplayer on Windows 10 and 11 (x64).

1. Pair the keyboards with Windows as usual (Bluetooth, USB or a dongle).
2. Open `CouchKeys.exe`. The first time, click **Install driver**.
3. Each player presses any key on their keyboard. That's it: they have a controller.
4. Optional: a player who wants a mouse clicks **Add mouse** with that mouse.
5. Start the game.

Layouts, mice and mouse speed are remembered per keyboard. If a Bluetooth keyboard falls asleep, its controller
stays plugged in and the player carries on when it wakes.

## Default keys

| Controller | Key | Mouse |
| --- | --- | --- |
| Left stick | W A S D | |
| Right stick | Arrow keys | Movement |
| A / B / X / Y | K or Space / L / J / I | |
| LB / RB | U / O | Side buttons |
| LT / RT | Q / E | Right / left click |
| D-pad | T F G H | |
| L3 / R3 | Left Shift / V | Middle click (R3) |
| Start / Back / Xbox | Enter / Backspace / Home | |

**Change keys** has more layouts (arrow keys, racing, second player) and lets you change any key. **Second player** avoids
the keys that games usually give the keyboard player, which helps when one player's keys also move player 1.

## Good to know

- **One player's keys also move another player?** The game is reading the normal key presses too. Two ways to stop it:
  - **Controller-only** (USB keyboards, any game): takes that keyboard away from Windows, so it exists only as a controller.
    It can't type until you click **Give back**, even after CouchKeys is closed or the PC restarts. Do this for every player
    except the one the game treats as the keyboard player, and always keep one normal keyboard.
  - **Hide keys from game** (any keyboard, some games): set the game to borderless or windowed first. An invisible window
    catches keys and clicks. Esc or Alt+Tab stops it. The game must accept controllers while in the background.
- **Getting a keyboard back by hand:** Device Manager > Universal Serial Bus devices > right-click the keyboard (often
  "WinUsb Device") > Uninstall device, then unplug it and plug it back in.
- There is no keyboard filter driver on purpose. The usual one (Interception) can leave a PC without a working keyboard
  after Bluetooth reconnects, and Windows 11 is phasing out the way it is signed.
- Four players at most; that is the limit of Xbox controllers on Windows.
- Two keyboards on one shared USB receiver can look like a single keyboard to Windows. Bluetooth has no such problem.
- If the game runs as administrator, run CouchKeys as administrator too.
- Some anti-cheat systems reject virtual controllers.
- Keyboards join only while the CouchKeys window is in front. **Pause controllers** lets everyone type normally.

## How it works

| Part | Job |
| --- | --- |
| `src/CouchKeys.Core` | Players, layouts, key and mouse mapping. No Windows code. |
| `src/CouchKeys.App/Windows` | Raw Input (which device sent what), ViGEmBus (virtual Xbox 360 pads), driver setup |
| `src/CouchKeys.App/Windows/DriverSwap.cs`, `TakenKeyboards.cs` | Controller-only: switches one USB keyboard to Microsoft's WinUSB driver and reads it directly |
| `src/CouchKeys.App` | The Avalonia window |

ViGEmBus is retired but still the standard driver for this. It sits behind `IPadFactory`, so it can be replaced.
The driver installer is downloaded from its official GitHub release and checked against a fixed SHA-256.

Mouse smoothing and the response curve come from [Hand Control](https://github.com/TJ-Rustamov/virtual-controller).

## Build

Needs the .NET 10 SDK.

```bash
dotnet test
dotnet publish src/CouchKeys.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -o artifacts/win-x64
```
