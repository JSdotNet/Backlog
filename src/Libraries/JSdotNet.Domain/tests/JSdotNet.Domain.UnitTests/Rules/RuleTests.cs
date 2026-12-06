using JSdotNet.Domain.Rules;

namespace JSdotNet.Domain.UnitTests.Rules;

/// <summary>A rule id is <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c> in kebab case, checked when the rule is declared.</summary>
public class RuleTests
{
    [Theory]
    [InlineData("work.task.status-lifecycle")]
    [InlineData("work.task.first-in-progress-stamps-start")]
    [InlineData("dev-pc.machine.key-routing")]
    [InlineData("sync.device2.token-v2")]
    public void Should_KeepTheId_When_ItIsThreeKebabCaseParts(string id)
    {
        Assert.Equal(id, Rule.Guard<int>(id, _ => true, "refused").Id);
        Assert.Equal(id, Rule.Effect(id).Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("work.task")]
    [InlineData("work.task.status.lifecycle")]
    [InlineData("Work.task.status-lifecycle")]
    [InlineData("work.task.statusLifecycle")]
    [InlineData("work.task.status_lifecycle")]
    [InlineData("work.task.status--lifecycle")]
    [InlineData("work.task.-status")]
    [InlineData("work.task.status-")]
    [InlineData("work..status")]
    [InlineData("work.task.2fa")]
    [InlineData(" work.task.status-lifecycle")]
    [InlineData("work.task.status-lifecycle\n")]
    public void Should_Throw_When_TheGuardIdIsNotARuleId(string id)
    {
        Assert.Throws<ArgumentException>(() => Rule.Guard<int>(id, _ => true, "refused"));
    }

    [Theory]
    [InlineData("work.task")]
    [InlineData("work.task.Status")]
    public void Should_Throw_When_TheEffectIdIsNotARuleId(string id)
    {
        Assert.Throws<ArgumentException>(() => Rule.Effect(id));
    }

    [Fact]
    public void Should_Throw_When_TheIdIsNull()
    {
        Assert.Throws<ArgumentNullException>(() => Rule.Guard<int>(null!, _ => true, "refused"));
        Assert.Throws<ArgumentNullException>(() => Rule.Effect(null!));
    }

    [Fact]
    public void Should_Throw_When_TheGuardHasNoPredicate()
    {
        Assert.Throws<ArgumentNullException>(() => Rule.Guard<int>("work.task.status-lifecycle", null!, "refused"));
    }

    [Fact]
    public void Should_Throw_When_TheGuardHasNoMessage()
    {
        Assert.Throws<ArgumentNullException>(() => Rule.Guard<int>("work.task.status-lifecycle", _ => true, (Func<int, string>)null!));
        Assert.ThrowsAny<ArgumentException>(() => Rule.Guard<int>("work.task.status-lifecycle", _ => true, " "));
    }
}
