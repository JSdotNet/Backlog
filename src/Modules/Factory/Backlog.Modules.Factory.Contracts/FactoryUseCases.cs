namespace Backlog.Modules.Factory.Contracts;

/// <summary>What the Factory's use cases share.</summary>
public static class FactoryUseCases
{
    /// <summary>
    /// Why a Factory command begins no unit of work (local ADR 0086 §5): what a sequencer step, a
    /// gate's answer or an edit of a repository's factory changes is this device's own JSON file
    /// beside the repository - a run, a watch, a draft, an autonomy record - or a pull request, never
    /// <c>backlog.db</c>, so no transaction holds it.
    /// </summary>
    public const string AFileOfItsOwn =
        "A Factory write changes this device's own JSON files beside a repository - a sequenced run, a ship watch, a draft, an autonomy record - or opens a pull request; it writes nothing to backlog.db, so no transaction holds it.";
}
