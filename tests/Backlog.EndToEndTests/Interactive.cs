using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>
/// Acting on a Blazor Server page before and after it becomes interactive.
///
/// <para>Both harnesses prerender. The first HTML a page answers with is inert:
/// a value typed into it is replaced when the circuit attaches and renders the
/// component again, and a click on it goes nowhere. Nothing on the page marks the
/// moment it becomes interactive, so rather than guess a delay these helpers
/// repeat the act until the page shows it took, the way a person would press a
/// button again that did not respond.</para>
///
/// <para>A toggle is pressed once instead, since a second press undoes the first. The
/// caller waits for the harness's <c>WaitUntilInteractiveAsync</c> before it.</para>
/// </summary>
internal static class Interactive
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>Types into a field until the page reacts the way
    /// <paramref name="took"/> says it should.</summary>
    public static Task FillAsync(ILocator input, string value, Func<Task<bool>> took) =>
        RepeatAsync(() => input.FillAsync(value), took, $"typing '{value}' into {input}");

    /// <summary>Types into a field until the field keeps what was typed.</summary>
    public static Task FillAsync(ILocator input, string value) =>
        FillAsync(input, value, async () => await input.InputValueAsync() == value);

    /// <summary>Clicks until <paramref name="took"/> is visible. A target that went
    /// disabled or away is not clicked again: that is usually the first click
    /// having worked — "Send to Inbox" empties the draft it sent, "Register" gives
    /// way to a spinner — with its result still on its way. Not for a toggle, as
    /// <see cref="RepeatAsync"/>: <see cref="ClickOnceAsync"/> or the setters below press one.</summary>
    public static Task ClickAsync(ILocator target, ILocator took) =>
        RepeatAsync(
            async () =>
            {
                // IsEnabledAsync waits for an element that is not there; the
                // count does not.
                if (await target.CountAsync() > 0 && await target.IsEnabledAsync()) await target.ClickAsync();
            },
            () => took.IsVisibleAsync(),
            $"clicking {target}");

    /// <summary>Acts until <paramref name="took"/> holds, again after a second without it. Not for
    /// a toggle: a page that shows the first press late gets a second one, which undoes it.</summary>
    public static async Task RepeatAsync(Func<Task> act, Func<Task<bool>> took, string what)
    {
        var until = DateTime.UtcNow + Patience;
        while (true)
        {
            await act();
            for (var settle = 0; settle < 5; settle++)
            {
                await Task.Delay(200);
                if (await took()) return;
            }

            if (DateTime.UtcNow > until) throw new TimeoutException($"The page never reacted to {what}.");
        }
    }

    /// <summary>Presses a toggle once, unless it already reads as <paramref name="pressed"/> says,
    /// and waits until it does. The page has to be interactive, or the one press is lost.</summary>
    public static Task SetPressedAsync(ILocator toggle, bool pressed, LocatorClickOptions? press = null) =>
        SetStateAsync(toggle, toggle, "aria-pressed", pressed ? "true" : "false", press);

    /// <summary><see cref="SetPressedAsync"/> for a switch, which reads <c>aria-checked</c>.</summary>
    public static Task SetCheckedAsync(ILocator toggle, bool on) =>
        SetStateAsync(toggle, toggle, "aria-checked", on ? "true" : "false");

    /// <summary><see cref="SetPressedAsync"/> for a control that unfolds something, which reads
    /// <c>aria-expanded</c>.</summary>
    public static Task ExpandAsync(ILocator toggle) => SetStateAsync(toggle, toggle, "aria-expanded", "true");

    /// <summary>Presses <paramref name="control"/> once, unless <paramref name="shown"/>, the element
    /// that carries its state, already reads <paramref name="wanted"/>, and waits until it does. The
    /// page has to be interactive, or the one press is lost.</summary>
    public static async Task SetStateAsync(ILocator control, ILocator shown, string attribute, string wanted, LocatorClickOptions? press = null)
    {
        await shown.WaitForAsync();
        if (await shown.GetAttributeAsync(attribute) == wanted) return;

        await control.ClickAsync(press);
        await Expect(shown).ToHaveAttributeAsync(attribute, wanted, new() { Timeout = (float)Patience.TotalMilliseconds });
    }

    /// <summary>Clicks a toggle that carries no state of its own once, unless <paramref name="took"/>
    /// is already visible, and waits until it is. The page has to be interactive, or the one click is
    /// lost.</summary>
    public static async Task ClickOnceAsync(ILocator target, ILocator took)
    {
        if (await took.IsVisibleAsync()) return;

        await target.ClickAsync();
        await took.WaitForAsync(new LocatorWaitForOptions { Timeout = (float)Patience.TotalMilliseconds });
    }

    /// <summary>Presses the first of <paramref name="pressed"/> once and waits until their number
    /// changes, again until none is left. The page has to be interactive, and none also means none drawn:
    /// the caller waits for the group they stand in.</summary>
    public static async Task ReleaseAsync(ILocator pressed, LocatorClickOptions? press = null)
    {
        for (var left = await pressed.CountAsync(); left > 0; left = await pressed.CountAsync())
        {
            await pressed.First.ClickAsync(press);
            await Expect(pressed).Not.ToHaveCountAsync(left, new() { Timeout = (float)Patience.TotalMilliseconds });
        }
    }

    /// <summary>Polls until a condition holds — for state that arrives on its own
    /// schedule, such as an outbox flush, rather than because of an act.</summary>
    public static async Task EventuallyAsync(Func<Task<bool>> condition, TimeSpan within, string what)
    {
        var until = DateTime.UtcNow + within;
        while (!await condition())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException($"Timed out waiting for {what}.");
            await Task.Delay(500);
        }
    }
}
