using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.Hardware;

namespace TempMonitor;

public readonly record struct DataPoint(DateTime Time, float Value);

/// <summary>How busy one component is right now (0–100 %): CPU total, GPU core, RAM in use, disk activity.</summary>
public readonly record struct Usage(string Hardware, HardwareType Type, float Value);

/// <summary>One temperature sensor plus its recent history.</summary>
public sealed class TempSensor
{
    public static readonly TimeSpan MaxHistory = TimeSpan.FromHours(1);

    public TempSensor(string id, string hardware, string name, HardwareType type, Color color)
    {
        Id = id;
        Hardware = hardware;
        Name = name;
        Type = type;
        Color = color;
    }

    public string Id { get; }
    public string Hardware { get; }
    public string Name { get; }
    public HardwareType Type { get; }
    public Color Color { get; }
    /// <summary>Discovery order, used as a stable tie-breaker when sorting.</summary>
    public int Order { get; } = System.Threading.Interlocked.Increment(ref _nextOrder);
    static int _nextOrder;
    public bool Visible { get; set; } = true;
    public List<DataPoint> History { get; } = new();
    public float? Current { get; private set; }
    public float? Min { get; private set; }
    public float? Max { get; private set; }

    public void Add(DateTime now, float value)
    {
        Current = value;
        Min = Min is null ? value : Math.Min(Min.Value, value);
        Max = Max is null ? value : Math.Max(Max.Value, value);
        History.Add(new DataPoint(now, value));

        var cutoff = now - MaxHistory;
        int old = 0;
        while (old < History.Count && History[old].Time < cutoff) old++;
        if (old > 0) History.RemoveRange(0, old);
    }

    public void ResetMinMax()
    {
        Min = Max = Current;
    }
}

/// <summary>Wraps LibreHardwareMonitor and turns its temperature sensors into <see cref="TempSensor"/>s.</summary>
public sealed class SensorService : IDisposable
{
    // Line colors chosen to read well on the Fluent dark card and to stay distinct from the status colors.
    static readonly Color[] Palette =
    {
        Color.FromArgb(0x60, 0xCD, 0xFF), Color.FromArgb(0xB4, 0xA0, 0xFF), Color.FromArgb(0xFF, 0x9F, 0x6B),
        Color.FromArgb(0x4F, 0xE0, 0xB5), Color.FromArgb(0xF7, 0xA8, 0xD8), Color.FromArgb(0x9F, 0xB8, 0xFF),
        Color.FromArgb(0xFF, 0xD2, 0x7A), Color.FromArgb(0x8D, 0xE0, 0xFF), Color.FromArgb(0xD0, 0xA6, 0xFF),
        Color.FromArgb(0xFF, 0xB3, 0xA1), Color.FromArgb(0x7F, 0xE3, 0xC7), Color.FromArgb(0xC9, 0xC9, 0xC9),
    };

    readonly Computer _computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMotherboardEnabled = true,
        IsStorageEnabled = true,
        IsMemoryEnabled = true,
        IsControllerEnabled = true,
    };

    readonly UpdateVisitor _visitor = new();
    readonly Dictionary<string, TempSensor> _byId = new();

    public List<TempSensor> Sensors { get; } = new();
    /// <summary>Latest usage of each component that reports one; rebuilt by every <see cref="Collect"/>.</summary>
    public List<Usage> Usages { get; private set; } = new();
    public bool IsOpen { get; private set; }
    public bool HasCpu { get; private set; }
    public bool HasCpuTemperature => Sensors.Any(s => s.Type == HardwareType.Cpu);

    public static bool IsAdministrator =>
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public Task OpenAsync() => Task.Run(() =>
    {
        _computer.Open();
        HasCpu = _computer.Hardware.Any(h => h.HardwareType == HardwareType.Cpu);
        IsOpen = true;
    });

    /// <summary>Fills in made-up sensors with 5 minutes of history, for previews without real hardware access.</summary>
    public void LoadDemo()
    {
        var demo = new (string Hw, HardwareType Type, string Name, float Base, float Amp)[]
        {
            ("AMD Ryzen 7 9800X3D", HardwareType.Cpu, "Core (Tctl/Tdie)", 70, 5),
            ("AMD Ryzen 7 9800X3D", HardwareType.Cpu, "CCD1 (Tdie)", 68, 5),
            ("NVIDIA GeForce RTX 5060 Ti", HardwareType.GpuNvidia, "GPU Core", 69, 4),
            ("NVIDIA GeForce RTX 5060 Ti", HardwareType.GpuNvidia, "GPU Memory Junction", 66, 3),
            ("Corsair CMH32GX5M2E6000C36", HardwareType.Memory, "DIMM #1", 47, 1),
            ("CT1000P310SSD8", HardwareType.Storage, "Composite Temperature", 46, 1.5f),
            ("ST1000DM010-2EP102", HardwareType.Storage, "Temperature", 34, 0.5f),
            ("MSI PRO X870E-P WIFI", HardwareType.Motherboard, "Chipset", 52, 1),
            ("MSI PRO X870E-P WIFI", HardwareType.Motherboard, "VRM MOS", 48, 1.5f),
        };
        var now = DateTime.Now;
        for (int k = 0; k < demo.Length; k++)
        {
            var d = demo[k];
            var sensor = new TempSensor($"demo/{k}", d.Hw, d.Name, d.Type, Palette[k % Palette.Length]);
            for (int i = 300; i >= 0; i--)
            {
                float v = d.Base + MathF.Sin(i / 25f + k) * d.Amp + MathF.Sin(i / 7f + k * 2) * d.Amp * 0.3f;
                sensor.Add(now.AddSeconds(-i), v);
            }
            Sensors.Add(sensor);
        }
        Usages = new()
        {
            new("AMD Ryzen 7 9800X3D", HardwareType.Cpu, 23),
            new("NVIDIA GeForce RTX 5060 Ti", HardwareType.GpuNvidia, 64),
            new("Total Memory", HardwareType.Memory, 41.7f),
            new("CT1000P310SSD8", HardwareType.Storage, 3),
            new("ST1000DM010-2EP102", HardwareType.Storage, 0),
        };
    }

    /// <summary>Reads fresh values from the hardware. Slow-ish, so it runs off the UI thread.</summary>
    public Task UpdateAsync() => Task.Run(() => _computer.Accept(_visitor));

    /// <summary>Copies the latest values into the sensors' histories. Call after <see cref="UpdateAsync"/>.</summary>
    public void Collect(DateTime now)
    {
        var usages = new List<Usage>();
        foreach (var hw in _computer.Hardware)
            Visit(hw, hw, now, usages);
        Usages = usages;
    }

    void Visit(IHardware hw, IHardware top, DateTime now, List<Usage> usages)
    {
        foreach (var s in hw.Sensors)
        {
            if (IsMainLoad(top, s, out float load))
                usages.Add(new Usage(top.Name, top.HardwareType, load));

            if (!IsUsefulTemperature(s, out float value)) continue;

            string id = s.Identifier.ToString();
            if (!_byId.TryGetValue(id, out var sensor))
            {
                sensor = new TempSensor(id, top.Name, s.Name, top.HardwareType, Palette[Sensors.Count % Palette.Length])
                {
                    Visible = ShowByDefault(top.HardwareType, s.Name),
                };
                _byId[id] = sensor;
                Sensors.Add(sensor);
            }
            sensor.Add(now, value);
        }

        foreach (var sub in hw.SubHardware)
            Visit(sub, top, now, usages);
    }

    /// <summary>The one load sensor that says how busy a component is (LibreHardwareMonitor reports many).</summary>
    static bool IsMainLoad(IHardware top, ISensor s, out float value)
    {
        value = 0;
        if (s.SensorType != SensorType.Load || s.Value is not float v || float.IsNaN(v)) return false;
        bool main = top.HardwareType switch
        {
            HardwareType.Cpu => s.Name == "CPU Total",
            HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => s.Name == "GPU Core",
            // Physical RAM ("Total Memory"), not the page-file-backed "Virtual Memory".
            HardwareType.Memory => s.Name == "Memory" && !top.Name.Contains("Virtual", StringComparison.OrdinalIgnoreCase),
            HardwareType.Storage => s.Name == "Total Activity",
            _ => false,
        };
        if (!main) return false;
        value = Math.Clamp(v, 0, 100);
        return true;
    }

    static bool IsUsefulTemperature(ISensor s, out float value)
    {
        value = 0;
        if (s.SensorType != SensorType.Temperature) return false;
        // "Distance to TjMax" is a temperature-typed sensor but not an actual temperature.
        if (s.Name.Contains("Distance to TjMax", StringComparison.OrdinalIgnoreCase)) return false;
        // Thresholds reported by SSDs and RAM ("Warning Temperature", "High Limit", ...) are fixed values, not readings.
        string[] thresholds = { "Limit", "Resolution", "Warning", "Critical" };
        if (thresholds.Any(t => s.Name.Contains(t, StringComparison.OrdinalIgnoreCase))) return false;
        if (s.Value is not float v || float.IsNaN(v)) return false;
        // Unconnected motherboard probes often report 0, -128 or 127+; skip readings that can't be real.
        if (v <= 0 || v >= 125) return false;
        value = v;
        return true;
    }

    // Per-core CPU temperatures are numerous; keep them in the list but off the chart until ticked.
    static bool ShowByDefault(HardwareType type, string name) =>
        !(type == HardwareType.Cpu && name.StartsWith("CPU Core #", StringComparison.OrdinalIgnoreCase)
          || type == HardwareType.Cpu && name.StartsWith("Core #", StringComparison.OrdinalIgnoreCase)
          || type == HardwareType.Cpu && name.StartsWith("CCD", StringComparison.OrdinalIgnoreCase) && name.Contains('('));

    public void Dispose()
    {
        if (IsOpen) _computer.Close();
    }

    public static void Dump(string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Administrator: {IsAdministrator}");
        using var service = new SensorService();
        service.OpenAsync().Wait();
        for (int i = 0; i < 2; i++)
        {
            service.UpdateAsync().Wait();
            Thread.Sleep(500);
        }

        void Walk(IHardware hw, string indent)
        {
            sb.AppendLine($"{indent}[{hw.HardwareType}] {hw.Name}");
            foreach (var s in hw.Sensors.Where(s => s.SensorType == SensorType.Temperature))
                sb.AppendLine($"{indent}    {s.Name} = {s.Value?.ToString("0.0") ?? "n/a"} °C");
            foreach (var s in hw.Sensors.Where(s => s.SensorType == SensorType.Load))
                sb.AppendLine($"{indent}    [Load] {s.Name} = {s.Value?.ToString("0.0") ?? "n/a"} %");
            foreach (var sub in hw.SubHardware) Walk(sub, indent + "    ");
        }

        foreach (var hw in service._computer.Hardware) Walk(hw, "");
        File.WriteAllText(path, sb.ToString());
    }

    sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer computer) => computer.Traverse(this);

        public void VisitHardware(IHardware hardware)
        {
            hardware.Update();
            foreach (var sub in hardware.SubHardware) sub.Accept(this);
        }

        public void VisitSensor(ISensor sensor) { }
        public void VisitParameter(IParameter parameter) { }
    }
}
