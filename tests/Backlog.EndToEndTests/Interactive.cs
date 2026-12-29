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
    /// way to a spinner — with its result still on its way.</summary>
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
    public static async Task SetPressedAsync(ILocator toggle, bool pressed, LocatorClickOptions? press = null)
    {
        var wanted = pressed ? "true" : "false";
        await toggle.WaitForAsync();
        if (await toggle.GetAttributeAsync("aria-pressed") == wanted) return;

        await toggle.ClickAsync(press);
        await Expect(toggle).ToHaveAttributeAsync("aria-pressed", wanted, new() { Timeout = (float)Patience.TotalMilliseconds });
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
