# CouchKeys

Several keyboards and mice on one PC, each one its own Xbox controller. For couch multiplayer on Windows 10 and 11 (x64).

1. Pair the keyboards with Windows as usual (Bluetooth, USB or a dongle).
2. Open `CouchKeys.exe`. The first time, click **Install driver**.
3. Each player presses any key on their keyboard. That's it: they have a controller. The first to press is player 1.
4. Optional: a player who wants a mouse clicks **Add mouse** with that mouse.
5. Pick the game's profile at the top, then start the game in full screen.

## Profiles

A profile is a named set of keys for one game. The drop-down at the top switches everyone at once; the one on a
player's card gives just that player something different, until the top one is used again.

- **New:** choose **+ New profile** in a drop-down. It starts as a copy of the profile in use.
- **Change:** click **Edit**. Click the name to rename it, or a key to replace it. Changes save as you make them.
- **One player only:** click **Edit** on their card, then **Change only player 1** (or 2, 3, 4). They get their own copy.
- **Delete:** the button is in the editor. Its players move to the profile at the top.

It starts with Standard, Blur, WRC and F1. The last three are the same driving keys, ready to be changed. Profiles are
kept in `%AppData%\CouchKeys\profiles.json`. Keys set up before profiles existed become profiles of their own.

Mice are remembered per keyboard. If a Bluetooth keyboard falls asleep, its controller
stays plugged in and the player carries on when it wakes.

## Keys in the Standard profile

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

The driving profiles use the arrow keys instead: ↑ accelerates (RT), ↓ brakes (LT), ← → steer. W A S D is the D-pad,
Space is A, X or Backspace is B, Z is X, C is Y, Tab is Back.

**Normal menu keys**, in the profile editor, makes menus work like on a normal keyboard: the arrow keys press the D-pad
as well, Enter is A (select), and Esc or Backspace is B (back). If Enter is also Start, tap it to select and hold it for
Start; Backspace works the same way for Back. It is on for Blur and WRC. The arrows
leave the D-pad alone while any other key is down. Turn it off if the
arrow keys do something unwanted while driving.

## Good to know

- **Everyone plays the same way.** A game mixes up all the keyboards Windows shows it, so CouchKeys leaves it just one:
  - The first keyboard to join stays normal and can type. While a program fills the whole screen, its keys go only to its
    controller, except Esc and F1 to F12, which stay normal keys unless the profile uses them. Shortcuts with Alt, such as Alt+Tab, always work, and so does Ctrl+Alt+Del. **Pause controllers** lets it
    type in full screen.
  - The other USB keyboards are taken away from Windows and are only controllers. They type again when CouchKeys closes.
    That is why it asks for administrator rights when it starts.
  - Bluetooth keyboards can't be taken. One is fine: it becomes the one that types. With more, set the game to windowed
    and use **Hide keys from game**, an invisible window that catches keys and clicks. Esc or Alt+Tab stops it. The game
    must accept controllers while in the background.
- **Player 1 goes first in a new game.** Games make the first controller that presses a button the main player. So the
  others do nothing until the first keyboard has started the game (A or Start) and moved in its menu.
- **A keyboard doesn't type after a crash or power cut?** Open CouchKeys and close it again.
- **Getting a keyboard back by hand:** Device Manager > Universal Serial Bus devices > right-click the keyboard (often
  "WinUsb Device") > Uninstall device, then unplug it and plug it back in.
- There is no keyboard filter driver on purpose. The usual one (Interception) can leave a PC without a working keyboard
  after Bluetooth reconnects, and Windows 11 is phasing out the way it is signed.
- Four players at most; that is the limit of Xbox controllers on Windows.
- Two keyboards on one shared USB receiver can look like a single keyboard to Windows. Bluetooth has no such problem.
- Some anti-cheat systems reject virtual controllers.
- Keyboards join only while the CouchKeys window is in front. **Pause controllers** lets everyone type normally.

## How it works

| Part | Job |
| --- | --- |
| `src/CouchKeys.Core` | Players, layouts, key and mouse mapping. No Windows code. |
| `src/CouchKeys.App/Windows` | Raw Input (which device sent what), ViGEmBus (virtual Xbox 360 pads), driver setup |
| `src/CouchKeys.App/Windows/DriverSwap.cs`, `TakenKeyboards.cs` | Switches USB keyboards to Microsoft's WinUSB driver and reads them directly |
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
