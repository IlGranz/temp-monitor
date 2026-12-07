using System.Globalization;
using System.Text;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;

namespace TempMonitor;

/// <summary>
/// Sends the hottest temperature of each component, and how busy it is, to the PhoneBox agent on this PC
/// (POST http://127.0.0.1:8765/api/push/{key}), so a "Pushed value" widget can show it on the phone.
/// Keys: tempmonitor.cpu, tempmonitor.gpu, tempmonitor.ram, tempmonitor.dischi, tempmonitor.scheda-madre,
/// plus tempmonitor (all of them as a list).
/// If PhoneBox is not running nothing happens: the app keeps working and retries a bit later.
/// </summary>
public sealed class PhoneBoxPush : IDisposable
{
    const string BaseUrl = "http://127.0.0.1:8765/api/push/";
    const string KeyPrefix = "tempmonitor";
    // Values disappear from the phone this long after Temp Monitor stops sending (closed or crashed).
    const int TtlSeconds = 15;
    static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);
    static readonly TimeSpan RetryAfterFailure = TimeSpan.FromSeconds(15);

    readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    DateTime _nextSend = DateTime.MinValue;
    bool _sending;

    /// <summary>One component: its hottest sensor and its usage (either may be missing, not both).</summary>
    public readonly record struct Reading(string Key, string Title, TempSensor? Sensor, Usage? Usage, string UsageLabel);

    /// <summary>Called every tick; actually sends at most every <see cref="Interval"/>. Never throws.</summary>
    public async Task SendAsync(IReadOnlyList<Reading> readings)
    {
        var now = DateTime.Now;
        if (_sending || now < _nextSend || readings.Count == 0) return;
        _sending = true;
        try
        {
            foreach (var r in readings)
                await PostAsync($"{KeyPrefix}.{r.Key}", Payload(r));

            await PostAsync(KeyPrefix, new
            {
                title = "Temperature",
                items = readings.Select(r => new
                {
                    label = r.Title,
                    value = string.Join(" · ", new[]
                    {
                        r.Sensor is null ? null : $"{Format(r.Sensor.Current)} °C",
                        r.Usage is Usage u ? $"{u.Value:0}%" : null,
                    }.Where(p => p is not null)),
                    level = r.Sensor is null ? null : Level(r.Sensor),
                }),
                ttl = TtlSeconds,
            });
            _nextSend = now + Interval;
        }
        catch (Exception)
        {
            // PhoneBox not installed, not running or busy: try again later without bothering the user.
            _nextSend = now + RetryAfterFailure;
        }
        finally
        {
            _sending = false;
        }
    }

    static object Payload(Reading r)
    {
        // Usage in percent (0–100) and what it measures ("utilizzo", "in uso", "attività"); null if not reported.
        double? usage = r.Usage is Usage u ? Math.Round(u.Value) : null;
        string? usageLabel = r.Usage is null ? null : r.UsageLabel;

        if (r.Sensor is null)
        {
            // Usage only (e.g. CPU temperature unreadable without administrator rights).
            return new
            {
                title = r.Title,
                value = (double?)null,
                unit = "°C",
                sub = r.Usage!.Value.Hardware,
                usage, usageLabel,
                ttl = TtlSeconds,
            };
        }

        var (_, crit) = Theme.Limits(r.Sensor.Type);
        float v = r.Sensor.Current ?? 0;
        return new
        {
            title = r.Title,
            value = Math.Round(v, 1),
            unit = "°C",
            sub = $"{r.Sensor.Name} · {r.Sensor.Hardware}",
            level = Level(r.Sensor),
            // Bar / gauge ring: full at the critical threshold.
            progress = Math.Round(Math.Clamp(v / crit, 0f, 1f), 3),
            usage, usageLabel,
            ttl = TtlSeconds,
        };
    }

    /// <summary>Same thresholds as the app's colors: Normale → ok, Caldo → warn, Critico → error.</summary>
    static string Level(TempSensor s)
    {
        if (s.Current is not float v) return "ok";
        var (warn, crit) = Theme.Limits(s.Type);
        return v >= crit ? "error" : v >= warn ? "warn" : "ok";
    }

    // Same format as the app's list (current culture: "62,3" in Italian).
    static string Format(float? v) => v is float f ? f.ToString("0.0", CultureInfo.CurrentCulture) : "–";

    async Task PostAsync(string key, object payload)
    {
        // A plain string body (with Content-Length) rather than PostAsJsonAsync's chunked stream: works with any server.
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(BaseUrl + key, content);
        response.EnsureSuccessStatusCode();
    }

    public void Dispose() => _http.Dispose();
}
