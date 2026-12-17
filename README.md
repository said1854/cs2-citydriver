# CityDriver

A mod for Cities: Skylines II that lets you drive the cars in the city you built. Work in progress.

## Playing

Click a car in a loaded city, then press **Ctrl+Shift+D**. Without a clicked car, the nearest one is used.

| Key | Action |
|---|---|
| W / S | Accelerate / brake and reverse |
| A / D | Steer |
| [ / ] | Steering sensitivity down / up |
| C | Next camera view: near, far, hood, top |
| Right mouse (hold) | Look around |
| R | Back to the nearest road |
| N | Navigate to the spot under the mouse pointer (also before taking a car) |
| Ctrl+Shift+D | Leave the car |

A round map at the top left shows the roads around you and the route. At each turn, arrows are painted
on the road.

Steering sensitivity and top speed are also on the on-screen panel and under Options, where the
speedometer can be switched to mph.

Not yet supported: collisions, trailers, bicycles, gamepad.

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
