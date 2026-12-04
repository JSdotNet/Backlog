using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Brain.Adapters.UnitTests.Rules;

// The coverage gates (local ADR 0079 §4): each fails while a rule its assembly declares has
// no [ProofFact] in this project. The Brain rules live in two assemblies — the published
// Abstractions, where the conventions, the life and the link edit are kept, and the
// adapters, whose corpus profile Devbook's builder reads the Brain under.

/// <summary>Every rule the Brain Abstractions declare — <see cref="BrainConventions"/>', <see cref="BrainLife"/>'s and <see cref="BrainNoteLinks"/>' — is proved.</summary>
public sealed class BrainAbstractionsRulesAreProved() : RuleCoverageGate(typeof(BrainConventions).Assembly);

/// <summary>Every rule the Brain adapters declare — <see cref="BrainCorpusProfile"/>'s — is proved.</summary>
public sealed class BrainAdaptersRulesAreProved() : RuleCoverageGate(typeof(BrainCorpusProfile).Assembly);
