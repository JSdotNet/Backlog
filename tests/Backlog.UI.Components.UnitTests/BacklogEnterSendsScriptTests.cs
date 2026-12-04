using System.Diagnostics;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// <c>window.backlogEnterSends</c>, run rather than read: the half of a multi-line field's
/// Enter-sends that has to happen in the browser. The host's key handler sends; this keeps a
/// plain Enter from also writing a newline, and leaves Shift+Enter, an Enter that ends an IME
/// composition and every other key to the field. bUnit has no document, so these run the
/// script in Node against a stand-in field.
/// </summary>
public sealed class BacklogEnterSendsScriptTests
{
    [Theory]
    [InlineData("{ key: 'Enter' }", "prevented")]
    [InlineData("{ key: 'Enter', shiftKey: true }", "kept")]
    [InlineData("{ key: 'Enter', isComposing: true }", "kept")]
    [InlineData("{ key: 'a' }", "kept")]
    public void Only_a_plain_enter_is_kept_from_the_field(string key, string expected)
    {
        var result = Run($$"""
            window.backlogEnterSends('field');
            console.log(press({{key}}));
            """);

        Assert.Equal(expected, result);
    }

    /// <summary>Arming twice stacks no second listener, so a re-render's call is harmless.</summary>
    [Fact]
    public void Arming_the_same_field_again_adds_no_second_listener()
    {
        var result = Run("""
            window.backlogEnterSends('field');
            window.backlogEnterSends('field');
            window.backlogEnterSends('missing');
            console.log(field.listeners.length);
            """);

        Assert.Equal("1", result);
    }

    private static string Run(string body)
    {
        var harness = $$"""
            const window = {};
            const field = {
                dataset: {},
                listeners: [],
                addEventListener(type, listener) { if (type === 'keydown') this.listeners.push(listener); }
            };
            const document = { getElementById: id => id === 'field' ? field : null };
            const press = init => {
                const event = { shiftKey: false, isComposing: false, defaultPrevented: false, ...init };
                event.preventDefault = () => { event.defaultPrevented = true; };
                field.listeners.forEach(listener => listener(event));
                return event.defaultPrevented ? 'prevented' : 'kept';
            };

            {{ComponentsScript.Region("    window.backlogEnterSends = (id) => {", "    window.backlogCaptureFocus = (key) => {")}}

            {{body}}
            """;

        var start = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false
        };

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("node did not start");
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            Assert.Fail($"This test runs components.js and needs Node on the PATH: {exception.Message}");
            return string.Empty;
        }

        using (process)
        {
            process.StandardInput.Write(harness);
            process.StandardInput.Close();
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();

            Assert.True(process.WaitForExit(TimeSpan.FromSeconds(30)), "node did not finish in thirty seconds.");
            Assert.True(process.ExitCode == 0, $"node failed ({process.ExitCode}):\n{error.Result}");

            return output.Result.Trim();
        }
    }
}
