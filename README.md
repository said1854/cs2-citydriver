# CityDriver

**You planned every street. Now drive them.** A mod for Cities: Skylines II that lets you take the wheel of any
car in your own city, with turn-by-turn navigation, a minimap and six camera views.

**[Get it on Paradox Mods](https://mods.paradoxplaza.com/mods/172768/Windows)** · for game version 1.7

![Driving a taxi with navigation signs, the minimap, speedometer and speed limit](publish/screenshot-1.jpg)

![Driving a car under a bridge](publish/screenshot-2.jpg)

![Choosing a destination on the map, with the car marked "You are here"](docs/destination-map.jpg)

## Features

- Drive cars, vans and trucks from your city's traffic, parked or moving; the game takes them back when you leave
- **Navigation:** click a destination, then follow the instruction card and the signs floating over each turn,
  including motorway exits and loop ramps; one-way streets are respected
- Speedometer in km/h or mph, the road's speed limit, street name, district, time and weather
- Round minimap with your route
- **Ghost mode** (default) passes through everything; **solid mode** lets you crash
- Working turn signals, and saving the city while driving is safe

## Playing

In a loaded city, click **Drive a car** on the left (or press **Ctrl+Shift+D**), then click the car you want.

| Key | Action |
|---|---|
| Ctrl+Shift+D | Choose a car; while driving, leave it |
| W / S | Accelerate / brake and reverse |
| A / D | Steer (arrow keys work too) |
| N | Choose a destination: click to set it; WASD or right-drag moves the map, scroll zooms, Backspace cancels |
| Q / E | Left / right turn signal |
| C | Next camera view: in car, hood, close, near, far, top |
| Right mouse (hold) | Look around |
| G | Ghost or solid mode |
| R | Back to the nearest road |
| [ / ] | Steering sensitivity down / up |
| H / P | Show or hide the help window / the side panel |

Steering sensitivity and top speed are also on the side panel and under Options, where the speedometer can be
switched to mph.

Not yet supported: trailers, bicycles and gamepads. Trees are not solid, and traffic does not steer around you.
The mod's screens are in English.

## Building

Needs Windows, the game, and the .NET 10 SDK. The build references the DLLs of your game installation;
none of them are part of this repository.

```powershell
tools\build.ps1            # build
tools\security-check.ps1   # check the source, the DLL and the tracked files
tools\build.ps1 -Deploy    # build and copy into the game's local Mods folder (game closed)
```

For a game installed elsewhere, set the `Cs2ManagedPath` environment variable to its `Cities2_Data\Managed` folder.

The game-independent logic (vehicle motion, collisions, loop detection) is in `src/CityDriver.Core` and has
unit tests:

```powershell
dotnet test tests/CityDriver.Core.Tests
```

## Privacy

The mod has no network or file access of its own, starts no programs and collects nothing. It saves its
options through the game's settings system, and writes a log to the game's log folder.

## License and credits

CityDriver is released under the [MIT License](LICENSE). Parts of it are adapted from
[Drive the City II](https://github.com/michelbr84/DriveTheCityII) by michelbr84, also MIT; see
[NOTICE.md](NOTICE.md).

This is an unofficial fan project, not affiliated with Paradox Interactive or Colossal Order.
