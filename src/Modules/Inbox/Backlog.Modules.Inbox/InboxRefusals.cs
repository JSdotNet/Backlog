using Backlog.Modules.Inbox.Abstractions;

namespace Backlog.Modules.Inbox;

/// <summary>
/// How a handler answers a step the <see cref="DomainModels.InboxItem"/> refused. The
/// aggregate codes each refusal by the rule that made it (local ADR 0079); a screen, an MCP
/// tool and the tests match the one published code, <c>inbox.item.invalid_transition</c>, so
/// the handler answers with that code and the aggregate's own words.
/// </summary>
internal static class InboxRefusals
{
    /// <summary>The result as it was when the step was taken, or the refusal under
    /// <see cref="InboxErrors.InvalidTransition"/> with the aggregate's message.</summary>
    public static Result AsInvalidTransition(this Result result) => result switch
    {
        Ok => result,
        Error refused => InboxErrors.InvalidTransition(refused.Message),
        Failure { Error: var refused } => InboxErrors.InvalidTransition(refused.Message),
    };

    /// <summary>The value the step answered, or the refusal under
    /// <see cref="InboxErrors.InvalidTransition"/> with the aggregate's message.</summary>
    public static Result<T> AsInvalidTransition<T>(this Result<T> result) => result switch
    {
        Ok<T> => result,
        Error refused => InboxErrors.InvalidTransition(refused.Message),
        Failure { Error: var refused } => InboxErrors.InvalidTransition(refused.Message),
    };

    /// <summary>A step the caller has already made sure the item allows: a refusal
    /// here is a defect in that check, not an outcome, and is thrown as one.</summary>
    public static void Expect(this Result result, string step)
    {
        _ = result switch
        {
            Ok => true,
            Error refused => throw new InvalidOperationException($"The item refused {step}, which its caller had checked it allows: {refused}"),
            Failure { Error: var refused } => throw new InvalidOperationException($"The item refused {step}, which its caller had checked it allows: {refused}"),
        };
    }

    /// <summary>The value of a step the caller has already made sure the item allows;
    /// a refusal is thrown as the defect it is.</summary>
    public static T Expect<T>(this Result<T> result, string step) => result switch
    {
        Ok<T> ok => ok.Value,
        Error refused => throw new InvalidOperationException($"The item refused {step}, which its caller had checked it allows: {refused}"),
        Failure { Error: var refused } => throw new InvalidOperationException($"The item refused {step}, which its caller had checked it allows: {refused}"),
    };
}
