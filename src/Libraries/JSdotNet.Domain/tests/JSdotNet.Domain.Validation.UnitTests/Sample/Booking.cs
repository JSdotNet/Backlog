using System.ComponentModel.DataAnnotations;
using JSdotNet.Domain.Results;
using JSdotNet.Domain.Rules;
using Microsoft.Extensions.Validation;

namespace JSdotNet.Domain.Validation.UnitTests.Sample;

/// <summary>The rules a sample booking holds: a stay of one night or more, and a name nobody has taken.</summary>
public static class BookingRules
{
    public static readonly Guard<int> StayIsANightOrMore = Rule.Guard<int>(
        "sample.booking.stay-is-a-night-or-more",
        nights => nights >= 1,
        nights => $"A stay of {nights} nights is no stay.");
}

/// <summary>Maps the form's nights onto <see cref="BookingRules.StayIsANightOrMore"/>.</summary>
public sealed class StayIsANightOrMoreOnForm : RuleAdapter<BookingForm, int>
{
    protected override Guard<int> Guard => BookingRules.StayIsANightOrMore;

    protected override bool TryMap(BookingForm form, out int nights)
    {
        nights = form.Nights.GetValueOrDefault();
        return form.Nights is not null;
    }
}

/// <summary>A policy that needs a lookup, so no aggregate may hold it: the guest's name is free.</summary>
public sealed class NameIsFreeAttribute() : AsyncRuleValidationAttribute("sample.booking.name-is-free")
{
    public static readonly HashSet<string> Taken = new(StringComparer.OrdinalIgnoreCase) { "Ada" };

    protected override async ValueTask<Error?> CheckAsync(object? value, ValidationContext validationContext, CancellationToken cancellationToken)
    {
        await Task.Yield();
        return value is string name && Taken.Contains(name)
            ? Error.Conflict(RuleId, $"{name} is taken.")
            : null;
    }
}

[ValidatableType]
public sealed class BookingForm
{
    [Rule<StayIsANightOrMoreOnForm>]
    public int? Nights { get; set; }

    [NameIsFree]
    public string? Guest { get; set; }
}

/// <summary>Maps the command's nights onto <see cref="BookingRules.StayIsANightOrMore"/>.</summary>
public sealed class StayIsANightOrMoreOnCommand : RuleAdapter<BookStay, int>
{
    protected override Guard<int> Guard => BookingRules.StayIsANightOrMore;

    protected override bool TryMap(BookStay command, out int nights)
    {
        nights = command.Nights;
        return true;
    }
}

/// <summary>A command the handler pipeline validates before its handler runs.</summary>
[ValidatableType]
public sealed record BookStay
{
    [Required]
    public string? Guest { get; init; }

    // Range fails beside the rule, so the rule's error must be told from Range's.
    [Range(1, 30)]
    [Rule<StayIsANightOrMoreOnCommand>]
    public int Nights { get; init; }

    [GuestIsNotBlocked]
    public string? Note { get; init; }
}

/// <summary>A hand-written rule whose check answers under another code than its rule id.</summary>
public sealed class GuestIsNotBlockedAttribute() : RuleValidationAttribute("sample.booking.guest-is-not-blocked")
{
    protected override Error? Check(object? value, ValidationContext validationContext) =>
        value is "blocked" ? Error.Validation("some.other.code", "That guest is blocked.") : null;
}

/// <summary>A command holding stays: one nested, the rest in a collection, each validated in turn.</summary>
[ValidatableType]
public sealed record BookTrip
{
    public BookStay? FirstStay { get; init; }

    public IReadOnlyList<BookStay> LaterStays { get; init; } = [];
}
