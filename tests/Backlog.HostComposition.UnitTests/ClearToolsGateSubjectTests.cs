using Backlog.Modules.Factory.Adapters.Gates;
using Backlog.Modules.Notifications.Adapters.Mcp;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// <c>clear_notifications</c> never closes a Factory gate's question, and Notifications names
/// that question's subject by its words, since it references no Factory code. The composition
/// sees both modules, so it holds the two spellings together: a Factory rename fails here rather
/// than letting the clear close a question a run's gate waits on.
/// </summary>
public sealed class ClearToolsGateSubjectTests
{
    [Fact]
    public void The_factory_gate_subject_clear_notifications_skips_is_the_one_the_factory_publishes_under()
    {
        Assert.Equal(NotificationGateNotices.Source, ClearTools.FactoryGateContext);
        Assert.Equal(NotificationGateNotices.SubjectType, ClearTools.FactoryGateSubjectType);
    }
}
