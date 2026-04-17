# iRacing Endurance Stint Timer

A Windows WPF overlay for iRacing endurance racing. Connects directly to iRacing via the iRacing SDK and automatically tracks stint times without any manual input required.

## What It Does

Reads live telemetry from iRacing to detect pit entry and exit automatically. The stopwatch starts when you cross out of pit road and stops when you come to a complete stop in the pits. Each completed stint is logged on screen with its duration.

No button presses. No manual start/stop. The overlay handles timing from telemetry alone.

## Requirements

- Windows 10 or 11
- .NET 8 Runtime
- iRacing (must be running for telemetry connection)
- Visual Studio 2022 (to build from source)

## Building from Source

1. Clone the repo
2. Open IracingStopwatchOverlay.slnx in Visual Studio 2022
3. Restore NuGet packages (IRSDKSharper will be pulled automatically)
4. Build and Run

## Hotkeys

Ctrl + Shift + Alt + U — Toggle lock/unlock
Space — Manual start/stop (when window focused)
R — Reset all stints (when window focused)
Escape — Close (when window focused)

## How Stint Detection Works

Reads two telemetry values from iRacing:
- OnPitRoad — whether the car is in the pit lane
- Speed — current vehicle speed in m/s

Start trigger: OnPitRoad transitions from true to false (car exits pit road).
Stop trigger: OnPitRoad is true AND Speed drops to 0.05 m/s or less (car fully stopped in pits).

The stop only fires once per pit visit.

## Stack

- C# / WPF / .NET 8
- IRSDKSharper for iRacing telemetry
- Win32 API for click-through window behavior and global hotkey registration
