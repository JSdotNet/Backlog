// WorktreeLabelTests sets BACKLOG_WORKTREE for the whole process while its AppHost starts, so
// no other test in this assembly may run beside it and read, or set, the same variable.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]
