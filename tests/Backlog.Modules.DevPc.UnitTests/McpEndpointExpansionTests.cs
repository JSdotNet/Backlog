using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>
/// The catalog spells an HTTP entry the way a person pastes it out of a <c>.mcp.json</c>, and
/// something has to turn that into the strings a registration is made of.
///
/// <para>These are the facts that expander rests on. The load-bearing one: nothing is read off
/// this machine. The catalog is a hand-edited file in a synced folder, so a general
/// <c>${VAR}</c> expander would be a way to put any environment variable of the machine that
/// syncs it onto a command line, and this file asserts that it is not one. Backlog's own server,
/// whose port and helper are this machine's, is registered from Backlog's Settings
/// (local ADR 0103).</para>
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class McpEndpointExpansionTests
{
    /// <summary>A placeholder with a default is that default, which is the whole point of
    /// writing one: the literal, never the placeholder.</summary>
    [Fact]
    public void A_default_is_what_a_placeholder_takes()
    {
        var expanded = McpPlaceholders.Expand("http://127.0.0.1:${PORT:-5757}/mcp");

        Assert.Equal("http://127.0.0.1:5757/mcp", expanded.Text);
        Assert.True(expanded.Resolved);
    }

    /// <summary>
    /// The security fact this expander exists in this shape for.
    ///
    /// <para>The catalog is a hand-edited JSON file in a folder that syncs between
    /// machines, and a registration built from it becomes a command line. An
    /// expander that read <c>Environment.GetEnvironmentVariable</c> would let
    /// anything that file names — a key, a connection string, a password sitting
    /// in the user's environment — be lifted onto that command line and into the
    /// host's own config. So only the file's own defaults are used, and a real
    /// environment variable by the placeholder's name is set here to prove the
    /// difference is not accidental.</para>
    ///
    /// <para>The unrecognised placeholder is left literal and the row is failed by
    /// name. Never half-expanded and registered anyway: a URL still carrying
    /// <c>${</c> is not a URL.</para>
    /// </summary>
    [Fact]
    public void An_unknown_placeholder_is_never_read_from_the_environment()
    {
        const string Name = "SOMETHING_ELSE";
        const string Secret = "a-value-from-the-environment";

        var before = Environment.GetEnvironmentVariable(Name);
        Environment.SetEnvironmentVariable(Name, Secret);

        try
        {
            var expanded = McpPlaceholders.Expand("http://127.0.0.1:5757/${SOMETHING_ELSE}");

            Assert.DoesNotContain(Secret, expanded.Text, StringComparison.Ordinal);
            Assert.Equal("http://127.0.0.1:5757/${SOMETHING_ELSE}", expanded.Text);

            Assert.False(expanded.Resolved);
            Assert.Equal(Name, expanded.Unresolved);
            Assert.NotNull(expanded.Problem);
            Assert.Contains(Name, expanded.Problem, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Name, before);
        }
    }

    /// <summary>
    /// A name this build does not fill in, with a default written beside it, is
    /// that default.
    ///
    /// <para>Which is the one thing the paragraph above does <em>not</em> give
    /// away: the default is a literal out of the same file, and using it reads
    /// nothing off this machine. Refusing it made
    /// <c>${SOMETHING:-5757}</c> — a line out of somebody else's
    /// <c>.mcp.json</c>, which is the premise the whole syntax is accepted
    /// for — fail a row that had its own answer written into it.</para>
    /// </summary>
    [Fact]
    public void An_unknown_name_with_a_default_beside_it_is_that_default()
    {
        const string Name = "SOMETHING_ELSE";
        const string Secret = "a-value-from-the-environment";

        var before = Environment.GetEnvironmentVariable(Name);
        Environment.SetEnvironmentVariable(Name, Secret);

        try
        {
            var expanded = McpPlaceholders.Expand("http://127.0.0.1:${SOMETHING_ELSE:-5757}/mcp");

            Assert.Equal("http://127.0.0.1:5757/mcp", expanded.Text);
            Assert.True(expanded.Resolved);

            // And emphatically not the environment's, which is what a general
            // expander would have reached for the moment the name went unmatched.
            Assert.DoesNotContain(Secret, expanded.Text, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(Name, before);
        }
    }

    /// <summary>
    /// An empty default is not a resolution.
    ///
    /// <para><c>${PORT:-}</c> once produced <c>""</c> and called the expansion resolved — which describes the
    /// row as <c>http://127.0.0.1:/mcp</c>, reports no problem against it, and
    /// offers to register it. The pattern matches an empty default because
    /// <c>[^}]*</c> matches empty; what makes it not a value is read here rather
    /// than left to the caller, because every caller only looks at
    /// <see cref="McpExpansion.Resolved"/>.</para>
    /// </summary>
    [Theory]
    [InlineData("http://127.0.0.1:${PORT:-}/mcp")]
    [InlineData("http://127.0.0.1:${PORT:-   }/mcp")]
    public void An_empty_default_is_not_a_resolution(string url)
    {
        var expanded = McpPlaceholders.Expand(url);

        Assert.False(expanded.Resolved);
        Assert.Equal("PORT", expanded.Unresolved);
        Assert.NotNull(expanded.Problem);

        // Left exactly as the file spelled it, so nothing downstream can mistake
        // it for an address.
        Assert.Equal(url, expanded.Text);
    }

    /// <summary>Text with nothing to expand in it comes back as itself, which is
    /// every catalog entry written before any of this existed.</summary>
    [Fact]
    public void Text_with_no_placeholder_in_it_is_left_alone()
    {
        var expanded = McpPlaceholders.Expand("http://127.0.0.1:5757/mcp");

        Assert.Equal("http://127.0.0.1:5757/mcp", expanded.Text);
        Assert.True(expanded.Resolved);
    }

    /// <summary>
    /// The two environment tests above set a real, process-wide variable, which
    /// every class running beside them — and every child process one of those
    /// starts — would see appear and vanish. So this class runs alone, in a
    /// collection that is not parallelised with anything else.
    /// </summary>
    [Fact]
    public void This_class_runs_in_a_collection_that_is_never_parallelised()
    {
        var collection = typeof(McpEndpointExpansionTests).CustomAttributes
            .SingleOrDefault(a => a.AttributeType == typeof(CollectionAttribute));
        Assert.NotNull(collection);
        var name = Assert.IsType<string>(collection.ConstructorArguments.Single().Value);

        var definition = typeof(McpEndpointExpansionTests).Assembly.GetTypes()
            .SelectMany(t => t.CustomAttributes)
            .Single(a => a.AttributeType == typeof(CollectionDefinitionAttribute)
                && a.ConstructorArguments.Count == 1
                && Equals(a.ConstructorArguments[0].Value, name));

        Assert.Contains(definition.NamedArguments, a =>
            a.MemberName == nameof(CollectionDefinitionAttribute.DisableParallelization)
            && Equals(a.TypedValue.Value, true));
    }
}
