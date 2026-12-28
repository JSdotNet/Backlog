using System.Reflection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// Which windows a page the desktop app serves reaches (local ADR 0098 §10). Every member of
/// <see cref="IShellWindows"/> is held to it, because one with a default body that the wrapper
/// leaves out compiles and answers for a host with no windows.
/// </summary>
public sealed class ServedShellWindowsTests
{
    private readonly CurrentShellWindow _current = new();
    private readonly IShellWindows _tab = DispatchProxy.Create<IShellWindows, Recorder>();
    private readonly IShellWindows _head = DispatchProxy.Create<IShellWindows, Recorder>();
    private readonly ServedShellWindows _windows;

    public ServedShellWindowsTests() => _windows = new ServedShellWindows(_tab, _head, _current);

    /// <summary>Every member, its accessors one by one.</summary>
    public static TheoryData<string> Members => [.. typeof(IShellWindows).GetMethods().Select(member => member.Name)];

    /// <summary>Every member but the question that decides which windows answer.</summary>
    public static TheoryData<string> TabMembers =>
        [.. typeof(IShellWindows).GetMethods().Select(member => member.Name).Where(name => name != nameof(IShellWindows.HasWindow))];

    [Theory]
    [MemberData(nameof(Members))]
    public void In_a_window_of_the_heads_every_member_is_the_heads(string member)
    {
        _current.Key = "window";

        var (arguments, answer) = Call(member);

        var call = Assert.Single(Recorded(_head).Calls);
        Assert.Equal(member, call.Member);
        Assert.Equal(arguments, call.Arguments);
        Assert.Equal(call.Answer, answer);
        Assert.Empty(Recorded(_tab).Calls);
    }

    [Theory]
    [MemberData(nameof(TabMembers))]
    public void In_a_browser_every_member_is_the_tabs(string member)
    {
        var (arguments, answer) = Call(member);

        var call = Assert.Single(Recorded(_tab).Calls);
        Assert.Equal(member, call.Member);
        Assert.Equal(arguments, call.Arguments);
        Assert.Equal(call.Answer, answer);
        Assert.Empty(Recorded(_head).Calls);
    }

    [Fact]
    public void Whether_a_key_names_a_window_is_the_heads_answer_before_the_page_is_in_one()
    {
        Assert.True(_windows.HasWindow("window"));
        Assert.Empty(Recorded(_tab).Calls);
    }

    [Fact]
    public void In_a_host_with_no_windows_no_key_names_one()
    {
        Assert.False(new ServedShellWindows(_tab, head: null, _current).HasWindow("window"));
    }

    /// <summary>A page's container disposes what it was handed, and the head's windows with it.</summary>
    [Fact]
    public void It_is_nothing_a_container_disposes()
    {
        Assert.False(typeof(IDisposable).IsAssignableFrom(typeof(ServedShellWindows)));
        Assert.False(typeof(IAsyncDisposable).IsAssignableFrom(typeof(ServedShellWindows)));
    }

    private (object?[] Arguments, object? Answer) Call(string member)
    {
        var method = typeof(IShellWindows).GetMethod(member)!;
        object?[] arguments = [.. method.GetParameters().Select(parameter => Sample(parameter.ParameterType))];
        return (arguments, method.Invoke(_windows, arguments));
    }

    private static Recorder Recorded(IShellWindows windows) => (Recorder)(object)windows;

    /// <summary>A value of <paramref name="type"/> that is not its default, so an argument left out shows.</summary>
    private static object? Sample(Type type) => type switch
    {
        _ when type == typeof(string) => Guid.NewGuid().ToString("N"),
        _ when type == typeof(bool) => true,
        _ when type == typeof(IReadOnlyDictionary<string, string>) => new Dictionary<string, string> { ["plan"] = "a" },
        _ when type == typeof(Action) => () => { },
        _ when type == typeof(Func<SurfaceRequest, Task>) => (SurfaceRequest _) => Task.CompletedTask,
        _ => throw new NotSupportedException($"No sample of {type}."),
    };

    /// <summary>Every call it was asked, each answered with what no default body answers.</summary>
    // Differs from RecordingShellWindows: records every member, those added later included.
    public class Recorder : DispatchProxy
    {
        public List<(string Member, object?[] Arguments, object? Answer)> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            object? answer = targetMethod!.ReturnType switch
            {
                var type when type == typeof(void) => null,
                var type when type == typeof(bool) => true,
                var type when type == typeof(Task<bool>) => new TaskCompletionSource<bool>().Task,
                var type when type == typeof(IDisposable) => new MemoryStream(),
                var type => throw new NotSupportedException($"No answer of {type}."),
            };
            Calls.Add((targetMethod.Name, args ?? [], answer));
            return answer;
        }
    }
}
