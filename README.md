# Temp Monitor

A small Windows 11 app that shows the temperature and usage of your PC's components, in a Fluent dark window and in the tray.

- **Summary tiles** for CPU, GPU, RAM, disks and motherboard: the hottest current temperature with its status (normal / hot / critical), and how busy the component is (CPU total, GPU core, RAM in use, disk activity) with a usage bar. Hover a tile to see which sensor and hardware it shows.
- **Sensor list** with current, min and max readings; tick a sensor to draw it on the chart.
- **Chart** of the last 1 min, 5 min, 15 min or 1 hour.
- **Tray icon**: closing the window keeps the app running; the tooltip shows CPU and GPU temperature and usage. "Avvia con Windows" in the tray menu starts it at logon, elevated, without the UAC prompt (via a Task Scheduler task).
- **PhoneBox push** (optional): sends every component's temperature and usage to a [PhoneBox](https://github.com/ersinkoc/phonebox) agent on the same PC (`http://127.0.0.1:8765/api/push/tempmonitor.*`), so a phone on the desk can show them. If PhoneBox isn't running, nothing happens.

The interface is in Italian.

Sensors are read with [LibreHardwareMonitorLib](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). The app asks for administrator rights, which most temperature sensors need; the CPU temperature may also need the [PawnIO](https://pawnio.eu) driver.

## Build

Requires the .NET 10 SDK.

```powershell
dotnet build TempMonitor -c Release
```

The app is in `TempMonitor\bin\Release\net10.0-windows\TempMonitor.exe`.

## Command-line options

| Option | What it does |
|---|---|
| `--dump <file>` | Writes every temperature and load sensor found to a text file (diagnostics). |
| `--screenshot <file.png>` | Renders the window with demo data, off screen, and saves it. |
| `--tray` | Starts hidden in the tray (used by the startup task). |
