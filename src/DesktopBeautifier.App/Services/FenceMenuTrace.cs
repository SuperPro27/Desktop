using System.IO;
using System.Collections.Concurrent;
using System.Text;

namespace DesktopBeautifier.Services;

public static class FenceMenuTrace
{
    private static readonly object Gate = new();
    private static bool _enabled;
    private static string? _directoryOverride;
    private static readonly ConcurrentQueue<TraceEntry> Pending = new();
    private static int _writerRunning;

    public static void Configure(bool enabled, string? directory = null)
    {
        lock (Gate)
        {
            _enabled = enabled;
            _directoryOverride = directory;
        }
    }

    public static void Write(string message)
    {
        string? directory;
        lock (Gate)
        {
            if (!_enabled)
            {
                return;
            }

            directory = _directoryOverride;
        }

        directory ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "DesktopBeautifier");
        Pending.Enqueue(new TraceEntry(
            Path.Combine(directory, "fence-menu-current.log"),
            $"{DateTime.Now:O} {message}{Environment.NewLine}"));
        StartWriter();
    }

    public static async Task FlushAsync()
    {
        while (!Pending.IsEmpty || Volatile.Read(ref _writerRunning) == 1)
        {
            await Task.Delay(5);
        }
    }

    private static void StartWriter()
    {
        if (Interlocked.CompareExchange(ref _writerRunning, 1, 0) == 0)
        {
            _ = Task.Run(DrainAsync);
        }
    }

    private static async Task DrainAsync()
    {
        try
        {
            while (!Pending.IsEmpty)
            {
                var batches = new Dictionary<string, StringBuilder>(StringComparer.OrdinalIgnoreCase);
                while (Pending.TryDequeue(out var entry))
                {
                    if (!batches.TryGetValue(entry.Path, out var builder))
                    {
                        builder = new StringBuilder();
                        batches[entry.Path] = builder;
                    }

                    builder.Append(entry.Line);
                }

                foreach (var batch in batches)
                {
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(batch.Key)!);
                        await File.AppendAllTextAsync(batch.Key, batch.Value.ToString());
                    }
                    catch
                    {
                    }
                }
            }
        }
        finally
        {
            Interlocked.Exchange(ref _writerRunning, 0);
            if (!Pending.IsEmpty)
            {
                StartWriter();
            }
        }
    }

    private sealed record TraceEntry(string Path, string Line);
}
