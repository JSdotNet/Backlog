using System.Reflection;
using Backlog.Modules.DevPc.Adapters.ToolList;

namespace Backlog.Modules.DevPc.Adapters.UnitTests.DevPcs;

/// <summary>
/// Backlog's tools service: the list is changed in Dev PCs, so only one app writes it (local ADR
/// 0103 §8). The five acts that change the list are refused with the reason, and every other port
/// member reaches the service it wraps. The port is walked by reflection, so a member added to it
/// is sorted here without anybody adding a test for it.
/// </summary>
public sealed class ListChangedInDevPcsToolServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The members that write the list itself.</summary>
    private static readonly string[] ListEdits =
    [
        nameof(IDevToolService.CreateCatalogAsync),
        nameof(IDevToolService.CreateCatalogFromMachineAsync),
        nameof(IDevToolService.AddAsync),
        nameof(IDevToolService.RemoveAsync),
        nameof(IDevToolService.ImportAsync)
    ];

    public static TheoryData<string> PortMembers()
    {
        var members = new TheoryData<string>();
        foreach (var method in typeof(IDevToolService).GetMethods())
        {
            members.Add(method.Name);
        }

        return members;
    }

    [Fact]
    public async Task The_list_reads_as_not_editable_with_the_reason()
    {
        var service = new ListChangedInDevPcsToolService(Recording(out _));

        var catalog = await service.ListAsync(Ct);

        Assert.False(catalog.CanEditCatalog);
        Assert.Equal(ListChangedInDevPcsToolService.Reason, catalog.ReadOnlyReason);
        Assert.Contains("Dev PCs", catalog.ReadOnlyReason, StringComparison.Ordinal);
        Assert.Equal(@"C:\tools\ai-tools.json", catalog.CatalogPath);
    }

    [Theory]
    [MemberData(nameof(PortMembers))]
    public async Task Every_port_member_is_refused_when_it_edits_the_list_and_forwarded_otherwise(string member)
    {
        var inner = Recording(out var calls);
        var service = new ListChangedInDevPcsToolService(inner);
        var method = typeof(IDevToolService).GetMethod(member)!;
        var arguments = method.GetParameters().Select(ArgumentFor).ToArray();

        var answer = method.Invoke(service, arguments);
        if (answer is Task task) await task;

        if (ListEdits.Contains(member))
        {
            Assert.Empty(calls);
            var result = await (Task<DevToolActionResult>)answer!;
            Assert.Equal(new DevToolActionResult(false, ListChangedInDevPcsToolService.Reason), result);
        }
        else
        {
            Assert.Equal([member], calls);
        }
    }

    [Fact]
    public void Every_list_edit_is_a_port_member()
    {
        var names = typeof(IDevToolService).GetMethods().Select(method => method.Name).ToList();

        Assert.All(ListEdits, edit => Assert.Contains(edit, names));
    }

    private static object? ArgumentFor(ParameterInfo parameter) =>
        parameter.ParameterType switch
        {
            var type when type == typeof(CancellationToken) => Ct,
            var type when type == typeof(string) => "plugin:sample",
            var type when type == typeof(bool) => true,
            var type when type == typeof(Action) => (Action)(() => { }),
            var type when type == typeof(DevToolDraft) => new DevToolDraft(DevToolKind.Application, "Vendor.Tool"),
            _ => null
        };

    private static IDevToolService Recording(out List<string> calls)
    {
        var proxy = DispatchProxy.Create<IDevToolService, Recorder>();
        calls = ((Recorder)(object)proxy).Calls;
        return proxy;
    }

    /// <summary>Records which port member reached it and answers it as an editable host would.</summary>
    public class Recorder : DispatchProxy
    {
        public List<string> Calls { get; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls.Add(targetMethod!.Name);

            var type = targetMethod.ReturnType;
            if (type == typeof(Task<DevToolCatalog>))
            {
                return Task.FromResult(new DevToolCatalog([], "Showing tools.", CatalogExists: true, @"C:\tools\ai-tools.json", CanEditCatalog: true));
            }

            if (type == typeof(Task<DevToolActionResult>)) return Task.FromResult(DevToolActionResult.Ok("Done."));
            if (type == typeof(Task<DevToolLastRun?>)) return Task.FromResult<DevToolLastRun?>(null);
            if (type == typeof(Task)) return Task.CompletedTask;

            return null;
        }
    }
}
