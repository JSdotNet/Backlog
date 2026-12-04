; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
JSDOM001 | Design | Error | RuleIdAnalyzer, a rule id is <context>.<aggregate>.<rule> in kebab case, and unique
JSDOM002 | Design | Warning | VoidStateChangeAnalyzer, an entity's state change returns a Result
JSDOM003 | Design | Warning | ThrowAnalyzer, an entity throws only argument guards
