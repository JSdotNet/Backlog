using JSdotNet.Domain.Results;
using JSdotNet.Domain.Validation.UnitTests.Sample;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace JSdotNet.Domain.Validation.UnitTests;

/// <summary>
/// <see cref="CommandValidator.ValidateAsync{T}"/> below the top level — a nested
/// <c>[ValidatableType]</c> member and a collection of them — and with a localizer registered.
/// </summary>
public sealed class CommandValidatorPathTests
{
    private const string StayRuleId = "sample.booking.stay-is-a-night-or-more";

    private static ServiceProvider Services() => new ServiceCollection().AddValidation().BuildServiceProvider();

    [Fact]
    public async Task A_failing_nested_member_is_keyed_by_its_path()
    {
        using var services = Services();
        var trip = new BookTrip { FirstStay = new BookStay { Guest = null, Nights = 2 } };

        var result = await CommandValidator.ValidateAsync(trip, services, TestContext.Current.CancellationToken);

        var error = Assert.Single(Assert.IsType<Failure>(result.Value).Errors);
        Assert.Equal("FirstStay.Guest", error.Code);
        Assert.Equal(ErrorType.Validation, error.Type);
    }

    [Fact]
    public async Task A_rule_failing_on_a_nested_member_keeps_its_rule_id()
    {
        using var services = Services();
        var trip = new BookTrip { FirstStay = new BookStay { Guest = "Grace", Nights = 0 } };

        var result = await CommandValidator.ValidateAsync(trip, services, TestContext.Current.CancellationToken);

        Assert.Equal(
            Error.Validation(StayRuleId, "A stay of 0 nights is no stay."),
            Assert.Single(Assert.IsType<Failure>(result.Value).Errors));
    }

    [Fact]
    public async Task A_failing_collection_element_is_keyed_by_its_indexed_path()
    {
        using var services = Services();
        var trip = new BookTrip
        {
            LaterStays = [new BookStay { Guest = "Grace", Nights = 1 }, new BookStay { Guest = null, Nights = 1 }],
        };

        var result = await CommandValidator.ValidateAsync(trip, services, TestContext.Current.CancellationToken);

        var error = Assert.Single(Assert.IsType<Failure>(result.Value).Errors);
        Assert.Equal("LaterStays[1].Guest", error.Code);
        Assert.Equal(ErrorType.Validation, error.Type);
    }

    [Fact]
    public async Task Rules_failing_on_two_collection_elements_each_keep_their_rule_id_and_message()
    {
        using var services = Services();
        var trip = new BookTrip
        {
            FirstStay = new BookStay { Guest = "Grace", Nights = 0 },
            LaterStays = [new BookStay { Guest = "Grace", Nights = 0 }, new BookStay { Guest = "Ada", Nights = 0 }],
        };

        var result = await CommandValidator.ValidateAsync(trip, services, TestContext.Current.CancellationToken);

        // Three members, three equal rule errors: each joined to its own element, none to Range's message.
        var errors = Assert.IsType<Failure>(result.Value).Errors;
        Assert.Equal(3, errors.Length);
        Assert.All(errors, error => Assert.Equal(Error.Validation(StayRuleId, "A stay of 0 nights is no stay."), error));
    }

    [Fact]
    public async Task Without_a_localizer_a_rule_failure_gives_the_rules_own_message()
    {
        using var services = Services();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 0 }, services, TestContext.Current.CancellationToken);

        Assert.Equal(
            Error.Validation(StayRuleId, "A stay of 0 nights is no stay."),
            Assert.Single(Assert.IsType<Failure>(result.Value).Errors));
    }

    [Fact]
    public async Task With_a_localizer_a_rule_failure_gives_the_translation_of_its_rule_id_and_keeps_the_id()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IStringLocalizerFactory>(new DutchLocalizerFactory())
            .AddValidation()
            .BuildServiceProvider();

        var result = await CommandValidator.ValidateAsync(
            new BookStay { Guest = "Grace", Nights = 0 }, services, TestContext.Current.CancellationToken);

        Assert.Equal(
            Error.Validation(StayRuleId, DutchLocalizer.StayIsANightOrMore),
            Assert.Single(Assert.IsType<Failure>(result.Value).Errors));
    }

    [Fact]
    public async Task With_a_localizer_that_has_no_translation_a_rule_failure_gives_the_rules_own_message()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IStringLocalizerFactory>(new DutchLocalizerFactory())
            .AddValidation()
            .BuildServiceProvider();
        var command = new BookStay { Guest = "Grace", Nights = 1, Note = "blocked" };

        var result = await CommandValidator.ValidateAsync(command, services, TestContext.Current.CancellationToken);

        Assert.Equal(
            Error.Validation("sample.booking.guest-is-not-blocked", "That guest is blocked."),
            Assert.Single(Assert.IsType<Failure>(result.Value).Errors));
    }

    private sealed class DutchLocalizerFactory : IStringLocalizerFactory
    {
        public IStringLocalizer Create(Type resourceSource) => new DutchLocalizer();

        public IStringLocalizer Create(string baseName, string location) => new DutchLocalizer();
    }

    // Translates the stay rule alone; every other key is not found, as a resource file missing it would be.
    private sealed class DutchLocalizer : IStringLocalizer
    {
        public const string StayIsANightOrMore = "Een verblijf van nul nachten is geen verblijf.";

        public LocalizedString this[string name] => Find(name);

        public LocalizedString this[string name, params object[] arguments] => Find(name);

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [Find(StayRuleId)];

        private static LocalizedString Find(string name) =>
            name == StayRuleId
                ? new LocalizedString(name, StayIsANightOrMore)
                : new LocalizedString(name, name, resourceNotFound: true);
    }
}
