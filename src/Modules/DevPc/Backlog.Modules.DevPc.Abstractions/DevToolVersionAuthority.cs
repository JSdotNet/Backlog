using System;
using System.Collections.Generic;
using System.Linq;

namespace Backlog.Modules.DevPc.Abstractions;

/// <summary>The source a version column speaks for, which is not the command that read it.</summary>
/// <remarks>Term: .devbook/domain/dev-pc-management/domain.md#version-authority</remarks>
public enum DevToolVersionAuthority
{
    /// <summary>The default: nobody named a source, so the column compares with any other.</summary>
    Unattributed = 0,

    /// <summary>Claude's marketplace: the clone <c>plugin marketplace update</c>
    /// pulls, which is what <c>plugin list --json</c> answers out of and what
    /// <c>plugin update</c> installs from.</summary>
    ClaudeMarketplace,

    /// <summary>The plugin's source repository at its default branch, which is
    /// what <c>copilot plugin install</c> and <c>plugin update</c> pull.</summary>
    CopilotSource,

    /// <summary>The git mirror this host clones and pulls itself, for the
    /// <c>repository-skills</c> and <c>repository-canvases</c> kinds.</summary>
    RepositoryMirror
}
