using System.Text.RegularExpressions;

namespace Backlog.ArchitectureTests;

/// <summary>
/// The desktop head's Windows Hello step-up (local ADR 0093 §17) holds only while two lines of
/// <c>MauiProgram.cs</c> stay as they are: the consent every caller asks is
/// <c>RememberedUserConsent</c> over <c>WindowsHelloUserConsent</c>, so
/// <c>VerifyEveryTimeAsync</c> reaches Hello itself; and the WebView2 CDP port that would let a
/// script drive the window is opened in a Debug build only.
/// <para>
/// A text scan, because a MAUI head cannot be composed in a test process.
/// <c>RememberedUserConsentTests</c> prove what the decorator does; this proves the head
/// composes it.
/// </para>
/// </summary>
public sealed partial class DesktopStepUpCompositionTests
{
    private static readonly string MauiProgram =
        Path.Combine(Repository.Root.FullName, "src", "App", "Backlog.Desktop", "MauiProgram.cs");

    /// <summary>What opens WebView2's CDP port, or hands it browser arguments that could.</summary>
    private static readonly string[] DebuggingTerms =
        ["remote-debugging-port", "ConfigureWebView2RemoteDebugging", "WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS", "AdditionalBrowserArguments"];

    /// <summary>One registration across the app heads and their composition, and it is the
    /// head's: <c>TryAdd</c> keeps the first, so a second one composed earlier would win.</summary>
    [Fact]
    public void The_desktop_head_asks_Windows_Hello_through_the_remembered_consent()
    {
        var registrations = AppSources()
            .SelectMany(file => UserConsentRegistration().Matches(File.ReadAllText(file)).Select(_ => file))
            .ToList();

        Assert.Equal([MauiProgram], registrations);
        Assert.Matches(RememberedOverHello(), File.ReadAllText(MauiProgram));
    }

    [Fact]
    public void No_app_head_opens_a_remote_debugging_port_outside_a_Debug_build()
    {
        var files = AppSources().ToList();
        Assert.Contains(MauiProgram, files);

        var outsideDebug = files
            .SelectMany(file => LinesOutsideDebug(file)
                .Where(line => DebuggingTerms.Any(term => line.Text.Contains(term, StringComparison.OrdinalIgnoreCase)))
                .Select(line => $"{Path.GetRelativePath(Repository.Root.FullName, file)}:{line.Number}"))
            .ToList();
        var definesDebug = files
            .Where(file => File.ReadLines(file).Any(line => DefineDebug().IsMatch(line)))
            .Select(file => Path.GetRelativePath(Repository.Root.FullName, file))
            .ToList();

        Assert.True(
            outsideDebug.Count == 0,
            "A release build must expose no CDP port: a script driving the window through it could answer an "
            + "in-window Windows Hello check (local ADR 0093 §17). Keep these lines inside #if DEBUG:"
            + Environment.NewLine + string.Join(Environment.NewLine, outsideDebug));
        Assert.True(
            definesDebug.Count == 0,
            "#define DEBUG would open the port in a release build:"
            + Environment.NewLine + string.Join(Environment.NewLine, definesDebug));
        Assert.Contains(
            File.ReadLines(MauiProgram),
            line => line.Contains("--remote-debugging-port", StringComparison.Ordinal));
    }

    /// <summary>The C# sources of the app heads and their composition, build output left out.</summary>
    private static IEnumerable<string> AppSources() =>
        Directory.EnumerateFiles(Path.Combine(Repository.Root.FullName, "src", "App"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    /// <summary>The lines no enclosing branch limits to <c>DEBUG</c>. Each open
    /// <c>#if</c> keeps the condition its current branch runs under; <c>#else</c> negates it.</summary>
    private static IEnumerable<(int Number, string Text)> LinesOutsideDebug(string file)
    {
        var branches = new Stack<string>();
        var number = 0;

        foreach (var line in File.ReadLines(file))
        {
            number++;
            var directive = Directive().Match(line);
            if (!directive.Success)
            {
                if (!branches.Any(IsDebug)) yield return (number, line);
                continue;
            }

            var condition = Normalize(directive.Groups["condition"].Value);
            switch (directive.Groups["keyword"].Value)
            {
                case "if":
                    branches.Push(condition);
                    break;
                case "elif" when branches.Count > 0:
                    branches.Pop();
                    branches.Push(condition);
                    break;
                case "else" when branches.Count > 0:
                    var closed = branches.Pop();
                    branches.Push(closed.StartsWith('!') ? closed[1..] : "!" + closed);
                    break;
                case "endif" when branches.Count > 0:
                    branches.Pop();
                    break;
            }
        }
    }

    /// <summary>Whether a branch runs only where <c>DEBUG</c> is defined: <c>DEBUG</c> alone or
    /// as one side of an <c>&amp;&amp;</c>. Anything it cannot read counts as outside.</summary>
    private static bool IsDebug(string condition) =>
        !condition.Contains("||", StringComparison.Ordinal)
        && condition.Split("&&").Any(part => part == "DEBUG");

    /// <summary>The condition with its comment, parentheses and spaces taken out.</summary>
    private static string Normalize(string condition)
    {
        var comment = condition.IndexOf("//", StringComparison.Ordinal);
        if (comment >= 0) condition = condition[..comment];

        return string.Concat(condition.Where(c => c is not ('(' or ')') && !char.IsWhiteSpace(c)));
    }

    [GeneratedRegex(@"^\s*#\s*(?<keyword>if|elif|else|endif)\b(?<condition>.*)$")]
    private static partial Regex Directive();

    [GeneratedRegex(@"^\s*#\s*define\s+DEBUG\b")]
    private static partial Regex DefineDebug();

    [GeneratedRegex(@"Add\w*(<IUserConsent\b|\(\s*typeof\(\s*IUserConsent\s*\))")]
    private static partial Regex UserConsentRegistration();

    [GeneratedRegex(@"TryAddSingleton<IUserConsent>\(\s*sp\s*=>\s*new\s+RememberedUserConsent\(\s*new\s+WindowsHelloUserConsent\(")]
    private static partial Regex RememberedOverHello();
}
