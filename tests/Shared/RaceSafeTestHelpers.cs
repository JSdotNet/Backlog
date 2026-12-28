using AngleSharp.Dom;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Backlog.Tests;

/// <summary>
/// Gestures, JS call reads and file reads for a test whose component is still busy when the test acts.
/// <para>
/// A pane or a calendar that loads on the thread pool keeps landing renders after the
/// first one a test waited for. Each render can redraw a control under a new event-handler
/// id. A control found on the test thread can then name a handler that is gone by the time a
/// separate event reaches the renderer, and bUnit throws <c>UnknownEventHandlerIdException</c>
/// or swallows the event. The synchronous <c>Click</c>, <c>Input</c> and <c>Change</c> also
/// return without the event's render, so a <c>Find</c> straight after one can read the markup
/// from before it.
/// </para>
/// <para>
/// The gestures here therefore find the control and dispatch to it in one turn of the
/// renderer, and await the handler. When one returns, the event has been handled and its
/// render has landed. This follows commits 2538f244 and 090eeff3.
/// </para>
/// <para>
/// Linked by the projects that render a busy pane rather than from
/// <c>tests/Directory.Build.props</c>, because it needs bUnit:
/// <c>Backlog.Desktop.UI.UnitTests</c> and <c>Backlog.Modules.Sessions.UnitTests</c>, whose
/// Sessions pane keeps landing renders from its sources' background raises, and
/// <c>Backlog.Mobile.UI.UnitTests</c>, whose capture sheet and
/// note editor redraw once more after a pick.
/// </para>
/// <para>
/// A file a component writes is read through <see cref="ReadOrNull"/> inside a
/// <c>Polling.WaitUntilAsync</c>, not inside a <c>WaitForAssertion</c>. bUnit re-checks a
/// <c>WaitForAssertion</c> only when the component renders, and a write need not be followed
/// by a render.
/// </para>
/// </summary>
internal static class RaceSafeTestHelpers
{
    /// <summary>Clicks the first element matching <paramref name="selector"/>.</summary>
    public static Task ClickAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).ClickAsync(new MouseEventArgs()));

    /// <summary>Clicks the element at <paramref name="index"/>, from zero, among those matching <paramref name="selector"/>.</summary>
    public static Task ClickAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector, int index)
        where TComponent : IComponent =>
        component.InvokeAsync(() => component.FindAll(selector)[index].ClickAsync(new MouseEventArgs()));

    /// <summary>Types <paramref name="text"/> into the first element matching <paramref name="selector"/>.</summary>
    public static Task InputAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector, string text)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).InputAsync(new ChangeEventArgs { Value = text }));

    /// <summary>Commits <paramref name="value"/> to the first element matching <paramref name="selector"/>.</summary>
    public static Task ChangeAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector, object value)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).ChangeAsync(new ChangeEventArgs { Value = value }));

    /// <summary>Presses <paramref name="key"/> on the first element matching <paramref name="selector"/>.</summary>
    public static Task KeyDownAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector, string key)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).KeyDownAsync(new KeyboardEventArgs { Key = key }));

    /// <summary>Submits the first form matching <paramref name="selector"/>.</summary>
    public static Task SubmitAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).SubmitAsync());

    /// <summary>Leaves the first element matching <paramref name="selector"/>.</summary>
    public static Task BlurAsync<TComponent>(this IRenderedComponent<TComponent> component, string selector)
        where TComponent : IComponent =>
        component.InvokeAsync(() => Find(component, selector).BlurAsync(new FocusEventArgs()));

    /// <summary>The JS calls recorded so far, as a copy that later calls do not change; only those
    /// to <paramref name="identifier"/>, in call order, when it is given.</summary>
    /// <remarks>bUnit records into a plain dictionary on the renderer's dispatcher. Enumerating
    /// <c>JSInterop.Invocations</c> on the test thread throws when a busy component makes a call
    /// meanwhile, so the copy is made on the dispatcher; a call from there runs inline.</remarks>
    public static IReadOnlyList<JSRuntimeInvocation> RecordedCalls(this BunitContext context, string? identifier = null) =>
        context.Renderer.Dispatcher.InvokeAsync(() => (JSRuntimeInvocation[])(identifier is null
            ? [.. context.JSInterop.Invocations]
            : [.. context.JSInterop.Invocations[identifier]])).GetAwaiter().GetResult();

    /// <summary>The file's text, or null while it is missing or held by the write that is
    /// replacing it. A poll reads null as "not yet".</summary>
    /// <remarks>Opened sharing write and delete, so the poll never fails the write it waits
    /// for: <c>File.Replace</c> is refused, as access denied, while any reader holds the file
    /// without sharing delete, and a save refused that way is not tried again.</remarks>
    public static string? ReadOrNull(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static IElement Find<TComponent>(IRenderedComponent<TComponent> component, string selector)
        where TComponent : IComponent =>
        component.Find(selector);
}
