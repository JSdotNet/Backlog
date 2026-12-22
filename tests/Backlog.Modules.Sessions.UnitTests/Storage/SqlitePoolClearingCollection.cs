using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
namespace Backlog.Modules.Sessions.UnitTests.Storage;

/// <summary>
/// Tests that call <c>SqliteConnection.ClearAllPools()</c>, which clears every
/// SQLite pool in the process. In Microsoft.Data.Sqlite 10.0.11 a clear can
/// dispose the handle of a connection another test is opening at that moment
/// (dotnet/efcore#38854, fixed by #39012 in no released package yet), so these
/// run with nothing else in flight. The Desktop UI suite's collection of the
/// same name says more; <c>ArchitectureTests</c> keeps every caller in one.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SqlitePoolClearingCollection
{
    public const string Name = "SQLite pool clearing";
}
