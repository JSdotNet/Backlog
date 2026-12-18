; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
JSRES001 | Design | Error | PayloadCastAnalyzer, a result's payload is never cast out of its Value
JSRES002 | Design | Error | SwitchStatementAnalyzer, a result is read with a switch expression, not a switch statement
