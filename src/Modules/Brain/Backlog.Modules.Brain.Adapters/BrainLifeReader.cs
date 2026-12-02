using Backlog.Modules.Devbook.Contracts.Database;
using Backlog.Modules.Brain.Abstractions;

using Microsoft.Data.Sqlite;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// <see cref="IBrainLives"/> over the Brain's own database in the app's storage
/// (local ADR 0076 §1): the <c>life</c> the builder resolved for each note, read
/// once and held until the Brain's folder source says the folder moved or the
/// database was rebuilt.
/// <para>
/// A note the database does not hold — none built yet, or written since — takes
/// the life its lens folder or its folders give it
/// (<see cref="BrainLife.FromPath(string, IReadOnlyList{BrainLensFolder})"/>); its own field
/// is read at the next build. A database that will not answer reads as empty, the
/// way <see cref="BrainReviewDateReader"/> treats one.
/// </para>
/// </summary>
public sealed class BrainLifeReader : IBrainLives, IDisposable
{
    private readonly Func<string?> _brainRoot;
    private readonly Func<string, string?> _databaseFor;
    private readonly IBrainFolderSource? _source;
    private readonly Lock _gate = new();
    private IReadOnlyDictionary<string, string>? _lives;
    private IReadOnlyList<BrainLensFolder>? _lens;

    public BrainLifeReader(IBrainFolderSource source)
        : this(() => source.BrainRoot, BrainDatabaseLocation.ForBrainFolder, source)
    {
    }

    /// <param name="brainRoot">The Brain's folder as it stands.</param>
    /// <param name="databaseFor">Where that folder's database is.</param>
    /// <param name="source">What announces a moved folder or a rebuilt database;
    /// null holds the first read for good.</param>
    internal BrainLifeReader(Func<string?> brainRoot, Func<string, string?> databaseFor, IBrainFolderSource? source = null)
    {
        _brainRoot = brainRoot ?? throw new ArgumentNullException(nameof(brainRoot));
        _databaseFor = databaseFor ?? throw new ArgumentNullException(nameof(databaseFor));
        _source = source;
        if (_source is not null) _source.Changed += OnSourceChanged;
    }

    public event Action? Changed;

    public string? LifeOf(string notePath)
    {
        if (string.IsNullOrEmpty(notePath)) return null;

        var key = notePath.Replace('\\', '/');
        return Lives().TryGetValue(key, out var life) ? life : BrainLife.FromPath(key, Lens());
    }

    public void Dispose()
    {
        if (_source is not null) _source.Changed -= OnSourceChanged;
    }

    /// <summary>The lens folders the Brain's <c>CONVENTIONS.md</c> lists, read
    /// once and held until the folder source announces a change.</summary>
    private IReadOnlyList<BrainLensFolder> Lens()
    {
        lock (_gate)
        {
            return _lens ??= BrainConventions.ReadLens(_brainRoot());
        }
    }

    private IReadOnlyDictionary<string, string> Lives()
    {
        lock (_gate)
        {
            if (_lives is { } held) return held;

            // A failed read is not held: the next question tries again.
            var read = Read();
            if (read is not null) _lives = read;
            return read ?? Empty;
        }
    }

    /// <summary>The database's lives; empty with no Brain or no database yet,
    /// null when it would not answer.</summary>
    private IReadOnlyDictionary<string, string>? Read()
    {
        if (_brainRoot() is not { Length: > 0 } root) return Empty;

        try
        {
            using var database = DevbookDatabase.TryOpen(_databaseFor(root));
            return database?.Lives() ?? Empty;
        }
        catch (Exception exception) when (exception is SqliteException or IOException or UnauthorizedAccessException)
        {
            // Busy or replaced under the read: the folders answer this time.
            return null;
        }
    }

    private void OnSourceChanged()
    {
        lock (_gate)
        {
            _lives = null;
            _lens = null;
        }

        Changed?.Invoke();
    }

    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();
}
