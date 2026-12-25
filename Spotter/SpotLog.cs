using System;
using System.IO;
using System.Linq;
using System.Text;
using Dalamud.Plugin.Services;

namespace Spotter;

/// <summary>What Spotter has to say, in Dalamud's log and in a file of its own for each time it is loaded (the newest 10 stay).</summary>
public sealed class SpotLog : IDisposable
{
    private const int FilesToKeep = 10;

    private readonly IPluginLog _dalamud;
    private readonly object _gate = new();
    private StreamWriter? _writer;

    public SpotLog(string folder, IPluginLog dalamud)
    {
        _dalamud = dalamud;
        try
        {
            var logs = Directory.CreateDirectory(Path.Combine(folder, "logs"));
            var file = Path.Combine(logs.FullName, $"spotter-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.log");
            _writer = new StreamWriter(new FileStream(file, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
            {
                AutoFlush = true
            };
            File = file;

            foreach (var old in logs.GetFiles("spotter-*.log").OrderByDescending(f => f.Name, StringComparer.Ordinal).Skip(FilesToKeep))
                old.Delete();
        }
        catch (Exception ex)
        {
            dalamud.Warning($"The log file does not work: {ex.Message}");
        }
    }

    /// <summary>The file of this session, or null when there is none.</summary>
    public string? File { get; }

    public void Add(string text)
    {
        _dalamud.Information("{Text:l}", text);
        lock (_gate)
        {
            try
            {
                _writer?.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {text}");
            }
            catch (IOException)
            {
                // It is still in Dalamud's log.
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }
}
