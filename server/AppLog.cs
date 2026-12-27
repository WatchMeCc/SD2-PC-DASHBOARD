namespace Sd2MetricsTray;

internal static class AppLog
{
    private static readonly Dictionary<string, long> LastWrite = new();
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sd2MetricsTray");

    public static string FilePath => Path.Combine(Folder, "app.log");

    public static void Error(string component, Exception error)
    {
        // Only use fixed component names. Do not write on every failed sample.
        lock (LastWrite)
        {
            long now = Environment.TickCount64;
            if (LastWrite.TryGetValue(component, out long last) && now - last < 60_000)
                return;
            LastWrite[component] = now;
            try
            {
                Directory.CreateDirectory(Folder);
                var log = new FileInfo(FilePath);
                if (log.Exists && log.Length >= 256 * 1024)
                    File.Move(FilePath, FilePath + ".1", overwrite: true);
                File.AppendAllText(FilePath, $"{DateTimeOffset.Now:O} [{component}] {error}{Environment.NewLine}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A read-only profile must not take down sampling.
            }
        }
    }
}
