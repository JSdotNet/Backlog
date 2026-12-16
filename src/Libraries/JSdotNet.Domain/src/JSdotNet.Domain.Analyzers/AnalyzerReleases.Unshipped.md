; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
JSDOM001 | Design | Error | RuleIdAnalyzer, a rule id is <context>.<aggregate>.<rule> in kebab case, and unique
JSDOM002 | Design | Warning | VoidStateChangeAnalyzer, an entity's state change returns a Result
JSDOM003 | Design | Warning | ThrowAnalyzer, an entity throws only argument guards
JSDOM004 | Design | Error | ImmutabilityAnalyzer, an immutable aggregate has no set accessor
JSDOM005 | Design | Error | ImmutabilityAnalyzer, an immutable aggregate has no public or protected init accessor
JSDOM006 | Design | Error | ImmutabilityAnalyzer, an immutable aggregate's fields are readonly
JSDOM007 | Design | Error | ImmutabilityAnalyzer, an immutable aggregate holds no mutable collection
JSDOM008 | Design | Error | IdentityEqualityAnalyzer, an immutable aggregate is equal by its Id
