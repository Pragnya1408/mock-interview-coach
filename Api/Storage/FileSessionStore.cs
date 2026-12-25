// Mock Interview Coach — local file session store (Week 3 fallback).
// One JSON file, whole-document read/write under a lock. Right-sized
// for one person practising a few times a day; Cosmos DB takes over
// when configured. The file lives under Api/data/ by default and is
// git-ignored — it contains her transcripts.

using System.Text.Json;

namespace MockInterviewCoach.Api;

public sealed class FileSessionStore : ISessionStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Kind => "local-file";

    public FileSessionStore(CoachConfig config, IWebHostEnvironment env)
    {
        _path = Path.IsPathRooted(config.DataFile)
            ? config.DataFile
            : Path.Combine(env.ContentRootPath, config.DataFile);
    }

    // Test-friendly constructor.
    public FileSessionStore(string path) => _path = path;

    private async Task<List<Drill>> LoadAsync(CancellationToken ct)
    {
        if (!File.Exists(_path)) return new List<Drill>();
        var text = await File.ReadAllTextAsync(_path, ct);
        if (string.IsNullOrWhiteSpace(text)) return new List<Drill>();
        return JsonSerializer.Deserialize<List<Drill>>(text, Json) ?? new List<Drill>();
    }

    private async Task PersistAsync(List<Drill> drills, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        // Write-then-move so a crash mid-write cannot corrupt the store.
        var tmp = _path + ".tmp";
        await File.WriteAllTextAsync(tmp, JsonSerializer.Serialize(drills, Json), ct);
        File.Move(tmp, _path, overwrite: true);
    }

    public async Task<Drill> CreateAsync(string mode, string[] questionIds, CancellationToken ct = default)
    {
        var drill = new Drill(
            Id: Guid.NewGuid().ToString("N")[..12],
            Mode: mode,
            QuestionIds: questionIds,
            Answers: new List<DrillAnswer>(),
            StartedAtUtc: DateTime.UtcNow);
        await _gate.WaitAsync(ct);
        try
        {
            var all = await LoadAsync(ct);
            all.Add(drill);
            await PersistAsync(all, ct);
        }
        finally { _gate.Release(); }
        return drill;
    }

    public async Task<Drill?> GetAsync(string id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { return (await LoadAsync(ct)).FirstOrDefault(d => d.Id == id); }
        finally { _gate.Release(); }
    }

    public async Task SaveAsync(Drill drill, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var all = await LoadAsync(ct);
            var i = all.FindIndex(d => d.Id == drill.Id);
            if (i >= 0) all[i] = drill; else all.Add(drill);
            await PersistAsync(all, ct);
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<Drill>> ListAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { return await LoadAsync(ct); }
        finally { _gate.Release(); }
    }

    public async Task<int> DeleteAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var count = (await LoadAsync(ct)).Count;
            await PersistAsync(new List<Drill>(), ct);
            return count;
        }
        finally { _gate.Release(); }
    }
}
