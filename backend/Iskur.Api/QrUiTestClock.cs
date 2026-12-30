using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Iskur.Api;

// Only on the isolated UI-test branch. The clock advances normally between
// edits of a local text file, so the usual 30-second QR expiry is still tested.
internal sealed class QrUiTestClock : TimeProvider
{
    private readonly string path;
    private readonly object sync = new();
    private string selected;
    private DateTimeOffset anchor;
    private long started;

    private QrUiTestClock(string path)
    {
        this.path = Path.GetFullPath(path);
        selected = File.ReadAllText(this.path).Trim();
        anchor = Parse(selected);
        started = Stopwatch.GetTimestamp();
    }

    public static QrUiTestClock? FromConfiguration(bool development, string? connectionString)
    {
        var path = Environment.GetEnvironmentVariable("ISKUR_QR_TEST_CLOCK");
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (!development || string.IsNullOrWhiteSpace(connectionString) ||
            !new SqlConnectionStringBuilder(connectionString).InitialCatalog.StartsWith("IskurQrUi_", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("QR test saati yalnız Development ve IskurQrUi_ ile başlayan ayrı test veritabanında kullanılabilir.");
        return new QrUiTestClock(path);
    }

    private static DateTimeOffset Parse(string value)
    {
        if (!DateTime.TryParseExact(value, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var local))
            throw new FormatException("QR test saati yyyy-MM-dd HH:mm biçiminde olmalıdır.");
        return new DateTimeOffset(local, FinalRules.Istanbul.GetUtcOffset(local)).ToUniversalTime();
    }

    public override DateTimeOffset GetUtcNow()
    {
        lock (sync)
        {
            // While CMD overwrites the file, retain the last valid instant.
            try
            {
                var value = File.ReadAllText(path).Trim();
                if (value != selected)
                {
                    var next = Parse(value);
                    anchor = next;
                    selected = value;
                    started = Stopwatch.GetTimestamp();
                }
            }
            catch (IOException) { }
            catch (FormatException) { }
            return anchor + Stopwatch.GetElapsedTime(started);
        }
    }
}
