using System.Text;
using System.Text.Json;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed class ClipboardLedger
{
    public const int DefaultMaxEntries = 50;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly List<ClipboardEntry> _entries = new();
    private string? _suppressedSelfCopyText;
    private DateTimeOffset _suppressedUntilUtc = DateTimeOffset.MinValue;

    public int MaxEntries { get; }

    public bool IsPaused { get; private set; }

    public IReadOnlyList<ClipboardEntry> Entries => _entries;

    public ClipboardLedger(int maxEntries = DefaultMaxEntries)
    {
        MaxEntries = Math.Max(1, maxEntries);
    }

    public void SetPaused(bool paused) => IsPaused = paused;

    public bool TogglePaused()
    {
        IsPaused = !IsPaused;
        return IsPaused;
    }

    /// <summary>
    /// Marks text about to be copied by Daybook itself so the Win32 clipboard listener
    /// does not trigger a duplicate self-capture loop.
    /// </summary>
    public void SuppressSelfCapture(string text, TimeSpan? duration = null, DateTimeOffset? nowUtc = null)
    {
        _suppressedSelfCopyText = text;
        _suppressedUntilUtc = (nowUtc ?? DateTimeOffset.UtcNow) + (duration ?? TimeSpan.FromSeconds(2));
    }

    public bool ShouldSuppressCapture(string? text, DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(text) || _suppressedSelfCopyText is null)
        {
            return false;
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        if (now > _suppressedUntilUtc)
        {
            _suppressedSelfCopyText = null;
            return false;
        }

        if (string.Equals(text, _suppressedSelfCopyText, StringComparison.Ordinal))
        {
            _suppressedSelfCopyText = null;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Records a clipboard text entry unless the ledger is currently paused.
    /// Identical entries are deduplicated by bumping to the top (preserving pin state).
    /// Enforces MaxEntries by evicting the oldest unpinned items while never evicting pinned items.
    /// </summary>
    public ClipboardEntry? Record(string? text, DateTimeOffset? timestampUtc = null)
    {
        if (IsPaused || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        DateTimeOffset ts = timestampUtc ?? DateTimeOffset.UtcNow;
        int existingIndex = _entries.FindIndex(e => string.Equals(e.Text, text, StringComparison.Ordinal));

        ClipboardEntry entry;
        if (existingIndex >= 0)
        {
            entry = _entries[existingIndex];
            entry.TimestampUtc = ts;
            _entries.RemoveAt(existingIndex);
            _entries.Insert(0, entry);
        }
        else
        {
            entry = new ClipboardEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Text = text,
                TimestampUtc = ts,
                IsPinned = false
            };
            _entries.Insert(0, entry);
        }

        EnforceCapacity();
        return entry;
    }

    public bool TogglePin(string id)
    {
        var entry = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
        if (entry is null)
        {
            return false;
        }

        entry.IsPinned = !entry.IsPinned;
        EnforceCapacity();
        return true;
    }

    public bool SetPinned(string id, bool pinned)
    {
        var entry = _entries.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));
        if (entry is null)
        {
            return false;
        }

        entry.IsPinned = pinned;
        EnforceCapacity();
        return true;
    }

    public bool Remove(string id)
    {
        int idx = _entries.FindIndex(e => string.Equals(e.Id, id, StringComparison.Ordinal));
        if (idx < 0)
        {
            return false;
        }

        _entries.RemoveAt(idx);
        return true;
    }

    public int ClearUnpinned()
    {
        return _entries.RemoveAll(e => !e.IsPinned);
    }

    public IReadOnlyList<ClipboardEntry> Search(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return _entries.ToList();
        }

        string needle = query.Trim();
        return _entries
            .Where(e => e.Text.Contains(needle, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    public int PinnedCount => _entries.Count(e => e.IsPinned);

    public int UnpinnedCount => _entries.Count(e => !e.IsPinned);

    public void LoadFromFile(string filePath)
    {
        _entries.Clear();
        if (!File.Exists(filePath))
        {
            return;
        }

        try
        {
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<List<ClipboardEntry>>(json, JsonOptions);
            if (loaded is null)
            {
                return;
            }

            foreach (var item in loaded)
            {
                if (!string.IsNullOrWhiteSpace(item.Text))
                {
                    if (string.IsNullOrWhiteSpace(item.Id))
                    {
                        item.Id = Guid.NewGuid().ToString("N");
                    }

                    _entries.Add(item);
                }
            }

            EnforceCapacity();
        }
        catch
        {
            // Keep empty ledger on corrupt JSON rather than crashing startup.
        }
    }

    public void SaveToFile(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        string json = JsonSerializer.Serialize(_entries, JsonOptions);
        string tempPath = filePath + ".tmp";
        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, filePath, overwrite: true);
    }

    private void EnforceCapacity()
    {
        while (_entries.Count > MaxEntries)
        {
            int oldestUnpinnedIndex = -1;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                if (!_entries[i].IsPinned)
                {
                    oldestUnpinnedIndex = i;
                    break;
                }
            }

            if (oldestUnpinnedIndex < 0)
            {
                // All remaining items are pinned; never evict pinned entries.
                break;
            }

            _entries.RemoveAt(oldestUnpinnedIndex);
        }
    }
}
