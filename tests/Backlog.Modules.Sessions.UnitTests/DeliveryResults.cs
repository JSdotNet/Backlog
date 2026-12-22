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
namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>Reads a delivery-run operation's <see cref="Result"/> in a test.</summary>
internal static class DeliveryResults
{
    /// <summary>The value an operation answered with, for a test that expects it to succeed:
    /// the test fails, naming the case, when the operation was refused.</summary>
    public static async Task<T> OkAsync<T>(this Task<Result<T>> pending) =>
        Assert.IsType<Ok<T>>((await pending).Value).Value;

    /// <summary>The refusal an operation answered with, for a test that expects one.</summary>
    public static async Task<Error> RefusedAsync<T>(this Task<Result<T>> pending) =>
        Assert.IsType<Failure>((await Answered(pending)).Value).Error;

    /// <summary>The refusal an operation without a value answered with.</summary>
    public static async Task<Error> RefusedAsync(this Task<Result> pending) =>
        Assert.IsType<Failure>((await Answered(pending)).Value).Error;

    /// <summary>
    /// The answer, or an assertion failure where the operation threw instead. A rule's
    /// refusal is an answer, so an operation that throws where one was expected — as it may
    /// with the rule knocked out, past the point the rule guarded — failed the assertion a
    /// rule proof reads, rather than ending the test on an exception it cannot count.
    /// </summary>
    private static async Task<TAnswer> Answered<TAnswer>(Task<TAnswer> pending)
    {
        try
        {
            return await pending;
        }
        catch (Exception thrown) when (thrown is not OperationCanceledException)
        {
            Assert.Fail($"Expected a refusal; the operation threw {thrown.GetType().Name}: {thrown.Message}");
            throw;
        }
    }
}
