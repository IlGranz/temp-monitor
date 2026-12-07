using System.ComponentModel;
using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace TempMonitor;

public sealed class MainForm : Form
{
    readonly SensorService _service = new();
    readonly PhoneBoxPush _phoneBox = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly Dictionary<string, ListViewItem> _items = new();
    readonly Dictionary<string, KpiCard> _kpis = new();
    readonly ToolTip _kpiTips = new();
    bool _busy;

    readonly Label _title = new() { Text = "Temp Monitor", AutoSize = true, ForeColor = Theme.Text, BackColor = Theme.Bar };
    readonly Label _updated = new() { Text = "", AutoSize = true, ForeColor = Theme.TextMuted, BackColor = Theme.Bar };
    readonly SegmentedControl _range = new() { Items = new[] { "1 min", "5 min", "15 min", "1 ora" } };
    readonly FluentButton _resetButton = new() { Text = "Azzera min/max", IsAccent = true };
    readonly FluentButton _adminButton = new() { Text = "Riavvia come amministratore" };
    readonly TableLayoutPanel _kpiRow = new() { Dock = DockStyle.Top, BackColor = Theme.Background, RowCount = 1 };
    readonly SplitContainer _split = new() { Dock = DockStyle.Fill, BackColor = Theme.Background, FixedPanel = FixedPanel.Panel1 };
    readonly SensorListView _list = new();
    readonly ImageList _swatches = new() { ColorDepth = ColorDepth.Depth32Bit };
    readonly TempChart _chart = new() { Dock = DockStyle.Fill };
    readonly Label _status = new() { Dock = DockStyle.Bottom, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.TextMuted, BackColor = Theme.Bar };

    static readonly TimeSpan[] Ranges = { TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1) };

    // Summary tiles, in display order.
    // Key = PhoneBox push key suffix (tempmonitor.<key>).
    static readonly (string Name, string Key, HardwareType[] Types)[] Categories =
    {
        ("CPU", "cpu", new[] { HardwareType.Cpu }),
        ("GPU", "gpu", new[] { HardwareType.GpuNvidia, HardwareType.GpuAmd, HardwareType.GpuIntel }),
        ("RAM", "ram", new[] { HardwareType.Memory }),
        ("Dischi", "dischi", new[] { HardwareType.Storage }),
        ("Scheda madre", "scheda-madre", new[] { HardwareType.Motherboard }),
    };

    /// <summary>Use made-up data instead of the hardware (for the --screenshot preview).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Demo { get; init; }

    /// <summary>Start in the tray, without showing the window (Temp Monitor started with Windows).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool StartHidden { get; init; }

    // Tray icon: the X hides the window there, "Esci" in its menu closes the app.
    NotifyIcon? _tray;
    readonly ToolStripMenuItem _startupItem = new("Avvia con Windows");
    bool _exiting;
    bool _allowShow;
    bool _started;
    bool _trayHintShown;
    EventWaitHandle? _showEvent;

    public MainForm()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Temp Monitor";
        Font = Theme.UiFont(9.5f);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        ClientSize = new Size(1200, 720);
        MinimumSize = new Size(860, 520);
        StartPosition = FormStartPosition.CenterScreen;

        // Top bar: title + last update on the left, controls on the right.
        var top = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bar, Padding = new Padding(16, 0, 16, 0) };
        _title.Font = Theme.UiFont(13f, FontStyle.Bold);
        _title.Location = new Point(16, 14);
        _updated.Location = new Point(160, 21);
        top.Controls.Add(_title);
        top.Controls.Add(_updated);

        var right = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            AutoSize = true, BackColor = Theme.Bar, Padding = new Padding(0, 12, 0, 0),
        };
        _resetButton.Size = new Size(130, 32);
        _resetButton.Click += (_, _) => { foreach (var s in _service.Sensors) s.ResetMinMax(); RefreshList(); };
        _range.Size = new Size(260, 32);
        _range.Margin = new Padding(0, 0, 10, 0);
        _range.SelectedIndex = 1;
        _range.SelectedIndexChanged += (_, _) => { _chart.Window = Ranges[_range.SelectedIndex]; _chart.Invalidate(); };
        _adminButton.Size = new Size(210, 32);
        _adminButton.Margin = new Padding(0, 0, 10, 0);
        _adminButton.Visible = !SensorService.IsAdministrator;
        _adminButton.Click += (_, _) => RestartAsAdmin();
        right.Controls.Add(_resetButton);
        right.Controls.Add(_range);
        right.Controls.Add(_adminButton);
        top.Controls.Add(right);

        // Summary tiles.
        _kpiRow.Height = 100;
        _kpiRow.Padding = new Padding(10, 12, 10, 0);

        // Body: sensor list card | chart card.
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 12), BackColor = Theme.Background };
        var listCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(6, 8, 6, 8) };
        var chartCard = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(8, 10, 10, 8) };
        _list.SmallImageList = _swatches;
        _list.ListViewItemSorter = new SensorOrder();
        _list.ItemChecked += (_, e) =>
        {
            if (e.Item.Tag is TempSensor s) { s.Visible = e.Item.Checked; _chart.Invalidate(); }
        };
        listCard.Controls.Add(_list);
        chartCard.Controls.Add(_chart);
        _split.Panel1.Controls.Add(listCard);
        _split.Panel2.Controls.Add(chartCard);
        _split.Panel1.BackColor = _split.Panel2.BackColor = Theme.Background;
        _chart.Sensors = _service.Sensors;
        body.Controls.Add(_split);

        _status.Height = 28;
        _status.Padding = new Padding(16, 0, 0, 0);
        _status.Font = Theme.UiFont(8.5f);

        // Dock order: Fill first, then the Top bars (last added sits on top), then the bottom bar.
        Controls.Add(body);
        Controls.Add(_kpiRow);
        Controls.Add(top);
        Controls.Add(_status);
        ResumeLayout();

        Icon = AppIcon.Window();

        _timer.Tick += async (_, _) => await TickAsync();
        Load += (_, _) => EnsureStarted();
        FormClosing += OnFormClosing;
        FormClosed += (_, _) =>
        {
            _timer.Stop();
            if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
            _showEvent?.Dispose();
            _service.Dispose();
            _phoneBox.Dispose();
        };
    }

    void EnsureStarted()
    {
        if (_started) return;
        _started = true;
        if (!Demo) SetUpTray();
        _ = StartAsync();
    }

    // ---------------------------------------------------------------- tray

    void SetUpTray()
    {
        var open = new ToolStripMenuItem("Apri Temp Monitor", null, (_, _) => ShowFromTray()) { Font = new Font(Font, FontStyle.Bold) };
        var exit = new ToolStripMenuItem("Esci", null, (_, _) => ExitApp());
        _startupItem.Click += (_, _) => ToggleStartup();
        var menu = new ContextMenuStrip();
        menu.Items.AddRange(new ToolStripItem[] { open, _startupItem, new ToolStripSeparator(), exit });
        menu.Opening += (_, _) => _startupItem.Checked = SafeIsStartupEnabled();

        _tray = new NotifyIcon { Icon = AppIcon.Tray(), Text = "Temp Monitor", ContextMenuStrip = menu, Visible = true };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };

        // Another copy was opened: it signals this event and quits, this one shows its window.
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) =>
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(ShowFromTray);
        }, null, Timeout.Infinite, false);
    }

    // Started with Windows: keep the window hidden on the first Show (the app still loads and reads the sensors).
    protected override void SetVisibleCore(bool value)
    {
        if (value && StartHidden && !_allowShow)
        {
            value = false;
            if (!IsHandleCreated) CreateHandle();
            BeginInvoke(EnsureStarted);
        }
        base.SetVisibleCore(value);
    }

    void ShowFromTray()
    {
        _allowShow = true;
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
    }

    void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_exiting || _tray is null || e.CloseReason != CloseReason.UserClosing) return;
        // The X hides the window: Temp Monitor keeps reading the sensors and sending them to PhoneBox.
        e.Cancel = true;
        Hide();
        if (!_trayHintShown)
        {
            _trayHintShown = true;
            _tray.ShowBalloonTip(4000, "Temp Monitor è ancora attivo",
                "Lo trovi qui vicino all'orologio. Per chiuderlo: tasto destro sull'icona → Esci.", ToolTipIcon.None);
        }
    }

    void ExitApp()
    {
        _exiting = true;
        Close();
    }

    static bool SafeIsStartupEnabled()
    {
        try { return StartupTask.IsEnabled(); } catch (Exception) { return false; }
    }

    void ToggleStartup()
    {
        try
        {
            if (SafeIsStartupEnabled()) StartupTask.Disable(); else StartupTask.Enable();
            _startupItem.Checked = SafeIsStartupEnabled();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Non sono riuscito a cambiare l'avvio con Windows:\n" + ex.Message, "Temp Monitor",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Tray tooltip: the hottest CPU and GPU temperatures and their usage (at most 127 characters).</summary>
    void UpdateTrayText(List<Tile> tiles)
    {
        if (_tray is null) return;
        var parts = tiles.Where(t => t.Key is "cpu" or "gpu")
            .Select(t => string.Join(" ", new[]
            {
                t.Name,
                t.Hottest?.Current is float c ? $"{c:0}°" : null,
                t.Usage is Usage u ? $"{u.Value:0}%" : null,
            }.Where(p => p is not null)));
        string text = "Temp Monitor" + (parts.Any() ? "\n" + string.Join("  ·  ", parts) : "");
        if (text.Length > 127) text = text[..127];
        if (_tray.Text != text) _tray.Text = text;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle, Theme.Bar);
    }

    async Task StartAsync()
    {
        float s = DeviceDpi / 96f;
        _split.SplitterWidth = (int)(12 * s);
        _split.SplitterDistance = (int)(440 * s);
        _updated.Left = _title.Right + (int)(10 * s);
        _list.Columns.Add("Sensore", (int)(200 * s));
        _list.Columns.Add("Attuale", (int)(86 * s), HorizontalAlignment.Right);
        _list.Columns.Add("Min", (int)(58 * s), HorizontalAlignment.Right);
        _list.Columns.Add("Max", (int)(58 * s), HorizontalAlignment.Right);
        _list.FitFirstColumn();
        _swatches.ImageSize = new Size(1, (int)(42 * s)); // only sets the row height; rows are owner-drawn

        if (Demo)
        {
            _service.LoadDemo();
            RefreshList();
            RefreshKpis();
            _chart.Invalidate();
            UpdateStatus();
            return;
        }

        _status.Text = "Avvio dei sensori (può richiedere qualche secondo)…";
        try
        {
            await _service.OpenAsync();
        }
        catch (Exception ex)
        {
            _status.Text = "Impossibile leggere i sensori: " + ex.Message;
            return;
        }
        await TickAsync();
        _timer.Start();
    }

    async Task TickAsync()
    {
        if (_busy || !_service.IsOpen) return;
        _busy = true;
        try
        {
            await _service.UpdateAsync();
            _service.Collect(DateTime.Now);
            RefreshList();
            var tiles = RefreshKpis();
            var readings = tiles.Select(t => new PhoneBoxPush.Reading(t.Key, t.Name, t.Hottest, t.Usage, UsageLabel(_kpis[t.Name].Type))).ToList();
            _ = _phoneBox.SendAsync(readings); // fire and forget: never blocks or breaks the window
            UpdateTrayText(tiles);
            _chart.EmptyText = _service.Sensors.Count == 0 ? "Nessun sensore di temperatura trovato." : "Nessun sensore selezionato: spunta qualcosa nella lista.";
            _chart.Invalidate();
            UpdateStatus();
        }
        catch (Exception ex)
        {
            _status.Text = "Errore durante la lettura: " + ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>One summary tile: the hottest sensor of a component and how busy it is (either may be missing).</summary>
    sealed record Tile(string Name, string Key, TempSensor? Hottest, Usage? Usage);

    /// <summary>Updates the summary tiles and returns them (also sent to PhoneBox).</summary>
    List<Tile> RefreshKpis()
    {
        var tiles = new List<Tile>();
        foreach (var (name, key, types) in Categories)
        {
            var hottest = _service.Sensors
                .Where(s => types.Contains(s.Type) && s.Current is not null)
                // The motherboard's own "CPU" probe duplicates the CPU tile.
                .Where(s => !(s.Type == HardwareType.Motherboard && s.Name.Contains("CPU", StringComparison.OrdinalIgnoreCase)))
                .MaxBy(s => s.Current);
            var usage = UsageFor(types, hottest);
            // A tile with only the usage still helps, e.g. the CPU before running as administrator.
            if (hottest is not null || usage is not null)
                tiles.Add(new Tile(name, key, hottest, usage));
        }

        if (!tiles.Select(t => t.Name).SequenceEqual(_kpis.Keys))
            BuildKpiRow(tiles.Select(t => t.Name).ToList());

        foreach (var t in tiles)
        {
            var card = _kpis[t.Name];
            card.Type = t.Hottest?.Type ?? t.Usage!.Value.Type;
            card.Value = t.Hottest?.Current;
            card.Usage = t.Usage?.Value;
            card.Invalidate();
            // Which sensor and which hardware the tile shows: on hover only, to keep the tile clean.
            string tip = string.Join("\n", new[]
            {
                t.Hottest is { } h ? $"{h.Name} · {h.Hardware}" : null,
                t.Usage is Usage u ? $"{UsageLabel(u.Type)}: {u.Hardware}" : null,
            }.Where(x => x is not null));
            if (_kpiTips.GetToolTip(card) != tip) _kpiTips.SetToolTip(card, tip);
        }
        return tiles;
    }

    /// <summary>What a component's percentage measures (shown on the phone and in the tile's tooltip).</summary>
    static string UsageLabel(HardwareType type) => type switch
    {
        HardwareType.Memory => "in uso",
        HardwareType.Storage => "attività",
        _ => "utilizzo",
    };

    /// <summary>
    /// The usage shown next to a component's temperature: that of the same piece of hardware when it reports one
    /// (e.g. the dedicated GPU, not the integrated one), otherwise the busiest of its kind (RAM, disks).
    /// </summary>
    Usage? UsageFor(HardwareType[] types, TempSensor? hottest)
    {
        var candidates = _service.Usages.Where(u => types.Contains(u.Type)).ToList();
        if (candidates.Count == 0) return null;
        foreach (var u in candidates)
            if (hottest is not null && u.Hardware == hottest.Hardware) return u;
        return candidates.MaxBy(u => u.Value);
    }

    void BuildKpiRow(List<string> names)
    {
        _kpiRow.SuspendLayout();
        _kpiRow.Controls.Clear();
        foreach (var c in _kpis.Values) c.Dispose();
        _kpis.Clear();
        _kpiRow.ColumnStyles.Clear();
        _kpiRow.ColumnCount = Math.Max(1, names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            _kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / names.Count));
            var card = new KpiCard { Title = names[i], Dock = DockStyle.Fill, Margin = new Padding((int)(6 * DeviceDpi / 96f), 0, (int)(6 * DeviceDpi / 96f), 0) };
            _kpis[names[i]] = card;
            _kpiRow.Controls.Add(card, i, 0);
        }
        _kpiRow.ResumeLayout();
    }

    void RefreshList()
    {
        bool added = false;
        _list.BeginUpdate();
        foreach (var sensor in _service.Sensors)
        {
            if (!_items.TryGetValue(sensor.Id, out var item))
            {
                item = new ListViewItem(sensor.Name)
                {
                    Tag = sensor,
                    Checked = sensor.Visible,
                    UseItemStyleForSubItems = false,
                };
                item.SubItems.Add("");
                item.SubItems.Add("");
                item.SubItems.Add("");
                _items[sensor.Id] = item;
                _list.Items.Add(item);
                added = true;
            }

            SetCell(item.SubItems[1], sensor.Current, Theme.StatusColor(sensor.Type, sensor.Current));
            SetCell(item.SubItems[2], sensor.Min, Theme.TextMuted);
            SetCell(item.SubItems[3], sensor.Max, Theme.TextDim);
        }
        if (added) _list.Sort();
        _list.EndUpdate();
    }

    static void SetCell(ListViewItem.ListViewSubItem cell, float? value, Color color)
    {
        string text = value is float v ? $"{v:0.0}°" : "–";
        if (cell.Text != text) cell.Text = text;
        cell.ForeColor = color;
    }

    void UpdateStatus()
    {
        _updated.Text = $"aggiornato alle {DateTime.Now:HH:mm:ss}";
        string msg = $"{_service.Sensors.Count} sensori  ·  soglie: CPU/GPU 80°/90°, dischi 55°/70°, RAM 55°/75°";
        if (!_service.HasCpuTemperature)
        {
            msg += SensorService.IsAdministrator
                ? "  ·  Temperatura CPU non disponibile: serve il driver PawnIO (pawnio.eu)."
                : "  ·  Per la temperatura della CPU riavvia come amministratore.";
        }
        if (_status.Text != msg) _status.Text = msg;
    }

    void RestartAsAdmin()
    {
        try
        {
            Program.ReleaseSingleInstance(); // the new copy must not find this one still "running"
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" });
            ExitApp();
        }
        catch (Win32Exception)
        {
            // User clicked "No" on the UAC prompt: keep running as is.
        }
    }
}

/// <summary>Sorts the sensor list by component (CPU, GPU, RAM, disks, motherboard), keeping discovery order inside each.</summary>
sealed class SensorOrder : System.Collections.IComparer
{
    static int Rank(HardwareType t) => t switch
    {
        HardwareType.Cpu => 0,
        HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel => 1,
        HardwareType.Memory => 2,
        HardwareType.Storage => 3,
        HardwareType.Motherboard => 4,
        _ => 5,
    };

    public int Compare(object? x, object? y)
    {
        var a = (x as ListViewItem)?.Tag as TempSensor;
        var b = (y as ListViewItem)?.Tag as TempSensor;
        if (a is null || b is null) return 0;
        int r = Rank(a.Type).CompareTo(Rank(b.Type));
        return r != 0 ? r : a.Order.CompareTo(b.Order);
    }
}
