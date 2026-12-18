# CityDriver

A mod for Cities: Skylines II that lets you drive the cars in the city you built. Work in progress.

## Playing

In a loaded city, click the **Drive a car** button on the left (or press **Ctrl+Shift+D**), then click the car
you want. A ring marks the car under the mouse.

| Key | Action |
|---|---|
| W / S | Accelerate / brake and reverse |
| A / D | Steer |
| [ / ] | Steering sensitivity down / up |
| Q / E | Left / right turn signal |
| G | Ghost mode (default, pass through everything) or solid mode (crash into vehicles and buildings) |
| H / P | Show or hide the help window / the side panel |
| C | Next camera view: in car, hood, close, near, far, top |
| Right mouse (hold) | Look around |
| R | Back to the nearest road |
| N | Choose a destination: a marker follows the mouse; click to set it; WASD or right-drag moves the map, scroll zooms, Backspace cancels |
| Ctrl+Shift+D | Choose a car; while driving, leave it |

A round map at the top left shows the roads around you and the route. At each turn, arrow signs float
over the junction.

Above the speedometer are the street, district, time and weather; beside it, the road's speed limit.

Steering sensitivity and top speed are also on the on-screen panel and under Options, where the
speedometer can be switched to mph.

Not yet supported: trailers, bicycles, gamepad.

## Building

Needs Windows, the game, and the .NET 10 SDK. The build references the DLLs of your game installation;
none of them are part of this repository.

```powershell
tools\build.ps1            # build
tools\security-check.ps1   # check the source, the DLL and the tracked files
tools\build.ps1 -Deploy    # build and copy into the game's local Mods folder (game closed)
```

For a game installed elsewhere, set the `Cs2ManagedPath` environment variable to its `Cities2_Data\Managed` folder.

## Privacy

The mod has no network or file access of its own, starts no programs and collects nothing. It saves its
options through the game's settings system, and writes a log to the game's log folder.

See [NOTICE.md](NOTICE.md) for third-party code. This is an unofficial fan project.
