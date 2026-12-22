using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
#if WINDOWS
using Microsoft.UI.Dispatching;
#else
using Avalonia.Threading;
#endif

namespace SlimmerLauncher.Services;

public sealed class LogService
{
    private readonly object _fileLock = new();
    private readonly string _logFilePath;
#if WINDOWS
    private DispatcherQueue? _uiQueue;
#else
    private Dispatcher? _uiQueue;
#endif

    public ObservableCollection<string> Entries { get; } = [];
    public event Action<string>? EntryAdded;

    public LogService()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SlimmerLauncher");
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, "slimmer.log");
    }

#if WINDOWS
    public void AttachDispatcher(DispatcherQueue queue) => _uiQueue = queue;
    private void Enqueue(Action action) => _uiQueue!.TryEnqueue(() => action());
#else
    public void AttachDispatcher(Dispatcher queue) => _uiQueue = queue;
    private void Enqueue(Action action) => _uiQueue!.Post(action);
#endif

    public void Info(string message)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
        lock (_fileLock)
        {
            try { File.AppendAllText(_logFilePath, line + Environment.NewLine, Encoding.UTF8); } catch { }
        }

        if (_uiQueue != null)
        {
            Enqueue(() => AddToUi(line));
        }
        else
        {
            AddToUi(line);
        }
    }

    public void Clear()
    {
        if (_uiQueue != null) Enqueue(() => Entries.Clear());
        else Entries.Clear();
    }

    private void AddToUi(string line)
    {
        if (Entries.Count > 1200) Entries.RemoveAt(0);
        Entries.Add(line);
        EntryAdded?.Invoke(line);
    }
}