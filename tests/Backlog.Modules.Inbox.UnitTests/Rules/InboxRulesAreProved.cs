using Backlog.Modules.Inbox.DomainModels;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// The coverage gate (local ADR 0079 §4): fails while a rule the Inbox module declares — on
/// <see cref="InboxItem"/>, its attachments, its lists and groups, the capture intake or
/// Classification — has no <c>[ProofFact]</c> in this project.
/// </summary>
public sealed class InboxRulesAreProved() : RuleCoverageGate(typeof(InboxItem).Assembly);
