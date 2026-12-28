using System.Diagnostics;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The press of a link to a place in the reading it is in — a footnote's mark, its way back,
/// a document in a folder overview — run rather than read: the shipped listener in Node, over
/// a small document whose workspace hides its overflow and whose readings scroll inside it.
/// </summary>
public sealed class InPageLinkScriptTests
{
    /// <summary>The press is answered here, so neither the browser nor Blazor's link handling
    /// follows it to another address, and only the reading moves.</summary>
    [Theory]
    [InlineData("mark", "reading 400")]
    [InlineData("back", "reading 60")]
    [InlineData("overview", "reading 700")]
    public void A_press_scrolls_the_reading_to_its_target_and_stays_at_the_address(string link, string expected)
    {
        var result = Run($$"""
            const mark = anchor('#fn-1');
            const back = anchor('#fnref-1');
            const overview = anchor('#design-file-tokens');
            const reading = scroller('reading', [
                node({ classes: ['folder-devbook__nav'], children: [overview] }),
                view([node({ id: 'fnref-1', top: 60, children: [mark] }), node({ id: 'fn-1', top: 400, children: [back] })]),
                node({ id: 'design-file-tokens', top: 700 })]);
            show(reading);
            const event = press({{link}});
            report(`${where(reading)} workspace ${workspace.scrollTop} prevented ${event.defaultPrevented}`);
            """);

        Assert.Equal($"{expected} workspace 0 prevented true", result);
    }

    /// <summary>The phone app and the storybook have no scroller of their own: the document
    /// scrolls, and the target lands below what the host keeps pinned at its top.</summary>
    [Theory]
    [InlineData("visible", "visible", "auto", 400)]
    [InlineData("visible", "visible", "24px", 376)]
    [InlineData("auto", "hidden", "auto", 400)]
    public void Where_the_document_itself_scrolls_a_press_scrolls_it_to_the_target(string root, string bodyOverflow, string pinned, int expected)
    {
        var result = Run($$"""
            page.overflowY = '{{root}}';
            body.overflowY = '{{bodyOverflow}}';
            page.scrollPaddingTop = '{{pinned}}';
            const mark = anchor('#fn-1');
            workspace.overflowY = undefined;
            show(view([mark, node({ id: 'fn-1', top: 400 })]));
            press(mark);
            report(`page ${page.scrollTop}`);
            """);

        Assert.Equal($"page {expected}", result);
    }

    /// <summary>The desktop hides the overflow of its page and its workspace, and a script can
    /// scroll both all the same: a reading too short to scroll moves neither.</summary>
    [Theory]
    [InlineData("hidden", "hidden")]
    [InlineData("visible", "hidden")]
    public void Where_the_page_hides_its_overflow_a_press_scrolls_neither_the_page_nor_the_workspace(string root, string bodyOverflow)
    {
        var result = Run($$"""
            page.overflowY = '{{root}}';
            body.overflowY = '{{bodyOverflow}}';
            const mark = anchor('#fn-1');
            show(view([mark, node({ id: 'fn-1', top: 400 })]));
            press(mark);
            report(`page ${page.scrollTop} workspace ${workspace.scrollTop} focus ${focused?.element.id}`);
            """);

        Assert.Equal("page 0 workspace 0 focus fn-1", result);
    }

    /// <summary>The notes can be drawn without the body they belong to.</summary>
    [Fact]
    public void The_way_back_from_notes_drawn_outside_a_reading_is_followed_too()
    {
        var result = Run("""
            const back = anchor('#fnref-1');
            const reading = scroller('reading', [node({ id: 'fnref-1', top: 60 }), node({ classes: ['md-footnotes'], children: [back] })]);
            show(reading);
            const event = press(back);
            report(`${where(reading)} prevented ${event.defaultPrevented}`);
            """);

        Assert.Equal("reading 60 prevented true", result);
    }

    /// <summary>A mark is a link in its reading wherever it is drawn, a view of its own parts
    /// included.</summary>
    [Fact]
    public void A_mark_drawn_outside_a_reading_is_followed_too()
    {
        var result = Run("""
            const mark = anchor('#fn-1');
            const reading = scroller('reading', [node({ tag: 'sup', id: 'fnref-1', classes: ['md-fnref'], children: [mark] }), node({ id: 'fn-1', top: 400 })]);
            show(reading);
            const event = press(mark);
            report(`${where(reading)} prevented ${event.defaultPrevented}`);
            """);

        Assert.Equal("reading 400 prevented true", result);
    }

    /// <summary>The same mark can stand twice, once in a closed fold, which has no place to
    /// scroll to.</summary>
    [Fact]
    public void A_press_goes_past_a_target_in_a_closed_fold()
    {
        var result = Run("""
            const back = anchor('#fnref-1');
            const reading = scroller('reading', [
                node({ attrs: { hidden: '' }, children: [node({ id: 'fnref-1', top: 0 })] }),
                node({ id: 'fnref-1', top: 250 }),
                node({ classes: ['md-footnotes'], children: [back] })]);
            show(reading);
            press(back);
            report(where(reading));
            """);

        Assert.Equal("reading 250", result);
    }

    /// <summary>Two documents side by side may each have a first note.</summary>
    [Fact]
    public void A_press_goes_to_the_note_of_its_own_document_when_another_uses_the_same_label()
    {
        var result = Run("""
            const mark = anchor('#fn-1');
            const left = scroller('left', [view([node({ id: 'fnref-1', top: 10 }), node({ id: 'fn-1', top: 300 })])]);
            const right = scroller('right', [view([node({ id: 'fnref-1', top: 20, children: [mark] }), node({ id: 'fn-1', top: 500 })])]);
            show(left, right);
            press(mark);
            report(`${where(left)} ${where(right)}`);
            """);

        Assert.Equal("left 0 right 500", result);
    }

    /// <summary>One document may be drawn by several views, its notes in the last of them.</summary>
    [Fact]
    public void A_note_drawn_by_another_view_of_the_same_document_is_found()
    {
        var result = Run("""
            const mark = anchor('#fn-1');
            const left = scroller('left', [view([node({ id: 'fn-1', top: 300 })])]);
            const right = scroller('right', [view([mark]), view([node({ id: 'fn-1', top: 500 })])]);
            show(left, right);
            press(mark);
            report(`${where(left)} ${where(right)}`);
            """);

        Assert.Equal("left 0 right 500", result);
    }

    /// <summary>Focus follows the eye, without scrolling again, so Tab goes on from there.</summary>
    [Fact]
    public void A_press_moves_the_focus_to_the_target()
    {
        var result = Run("""
            const mark = anchor('#fn-1');
            show(scroller('reading', [view([mark, node({ id: 'fn-1', top: 400 })])]));
            press(mark);
            report(`${focused?.element.id} tabindex ${focused?.element.attrs.tabindex} preventScroll ${focused?.preventScroll}`);
            """);

        Assert.Equal("fn-1 tabindex -1 preventScroll true", result);
    }

    /// <summary>A link that names nothing on the page would otherwise leave it.</summary>
    [Fact]
    public void A_press_on_a_link_whose_target_is_not_drawn_stays_where_it_is()
    {
        var result = Run("""
            const mark = anchor('#fn-gone');
            const reading = scroller('reading', [view([mark, node({ id: 'fn-1', top: 400 })])]);
            show(reading);
            const event = press(mark);
            report(`${where(reading)} prevented ${event.defaultPrevented}`);
            """);

        Assert.Equal("reading 0 prevented true", result);
    }

    /// <summary>A link outside a reading may be meant to change the address, one with a target
    /// of its own asks for a window, and a press with a modifier asks the browser for one.</summary>
    [Theory]
    [InlineData("outside", "{}")]
    [InlineData("windowed", "{}")]
    [InlineData("inside", "{ ctrlKey: true }")]
    [InlineData("inside", "{ shiftKey: true }")]
    [InlineData("inside", "{ metaKey: true }")]
    [InlineData("inside", "{ button: 1 }")]
    public void Any_other_press_is_left_to_the_browser(string link, string how)
    {
        var result = Run($$"""
            const outside = anchor('#fn-1');
            const windowed = anchor('#fn-1', { target: '_blank' });
            const inside = anchor('#fn-1');
            const reading = scroller('reading', [outside, view([windowed, inside, node({ id: 'fn-1', top: 400 })])]);
            show(reading);
            const event = press({{link}}, {{how}});
            report(`${where(reading)} prevented ${event.defaultPrevented}`);
            """);

        Assert.Equal("reading 0 prevented false", result);
    }

    /// <summary>
    /// A document just large enough for the script: elements with an id, classes, attributes
    /// and children, the selectors the script uses, scrollers whose content sits at fixed
    /// offsets inside a page that can overflow too, hidden as the desktop's unless a test says
    /// otherwise, and a press that runs the document's listeners, the capturing ones first.
    /// </summary>
    private static string Run(string steps)
    {
        var harness = $$"""
            let focused = null;
            class Element {}
            const node = ({ tag = 'div', id = '', classes = [], attrs = {}, children = [], top = 0, overflowY } = {}) => {
                const element = Object.assign(new Element(), {
                    tag, id, classes, attrs, children, top, overflowY, parentElement: null, scrollTop: 0,
                    scrollHeight: overflowY ? 100000 : 0, clientHeight: overflowY ? 500 : 0,
                    hasAttribute: name => name in attrs,
                    getAttribute: name => attrs[name] ?? null,
                    setAttribute(name, value) { attrs[name] = value; },
                    focus(options) { focused = { element, preventScroll: options?.preventScroll === true }; },
                    closest(selector) { for (let at = element; at; at = at.parentElement) if (matches(at, selector)) return at; return null; },
                    querySelectorAll: selector => descendants(element).filter(child => matches(child, selector)),
                    querySelector: selector => descendants(element).find(child => matches(child, selector)) ?? null,
                    getBoundingClientRect() {
                        if (element.overflowY) return { top: 100 };
                        let scroller = element.parentElement;
                        while (scroller && !scroller.overflowY) scroller = scroller.parentElement;
                        return { top: scroller && scroller !== body ? 100 + element.top - scroller.scrollTop : element.top - page.scrollTop };
                    }
                });
                children.forEach(child => { child.parentElement = element; });
                return element;
            };
            const descendants = element => element.children.flatMap(child => [child, ...descendants(child)]);

            // A comma-separated list of descendant selectors, each part a tag, classes,
            // attributes and :not([attribute]).
            const matches = (element, selector) => selector.split(',').some(chain => {
                const parts = chain.trim().split(/\s+/);
                if (!matchesOne(element, parts.pop())) return false;
                let at = element.parentElement;
                while (parts.length > 0) {
                    const part = parts.pop();
                    while (at && !matchesOne(at, part)) at = at.parentElement;
                    if (!at) return false;
                    at = at.parentElement;
                }
                return true;
            });
            const matchesOne = (element, selector) => {
                const value = name => name === 'id' ? element.id : element.attrs[name];
                let rest = selector.replace(/:not\(\[([\w-]+)\]\)/g, (_, name) => value(name) === undefined ? '' : '[never]');
                const tag = /^[a-z][a-z0-9]*/.exec(rest);
                if (tag && element.tag !== tag[0]) return false;
                rest = rest.replace(/\[([\w-]+)(?:(\^?=)"([^"]*)")?\]/g, (_, name, operator, wanted) => {
                    const found = value(name);
                    const holds = found !== undefined
                        && (operator === undefined || (operator === '=' ? found === wanted : found.startsWith(wanted)));
                    return holds ? '' : '.never';
                });
                return [...rest.matchAll(/\.([\w-]+)/g)].every(([, name]) => element.classes.includes(name));
            };

            const anchor = (href, attrs = {}) => node({ tag: 'a', attrs: { href, ...attrs } });
            const view = children => node({ classes: ['md-view'], children });
            const scroller = (name, children) => Object.assign(node({ overflowY: 'auto', children }), { name });
            const where = reading => `${reading.name} ${reading.scrollTop}`;

            const page = node({ overflowY: 'hidden' });
            const body = node({ overflowY: 'hidden' });
            const workspace = node({ overflowY: 'hidden' });
            const adopt = (parent, children) => { parent.children = children; children.forEach(child => { child.parentElement = parent; }); };
            adopt(body, [workspace]);
            const show = (...readings) => adopt(workspace, readings);

            const listeners = [];
            const window = {};
            const document = {
                body, documentElement: page, scrollingElement: page,
                addEventListener: (type, listener, capture) => { if (type === 'click') listeners.push({ listener, capture: capture === true }); }
            };
            const CSS = { escape: text => text };
            const getComputedStyle = element => ({ overflowY: element.overflowY ?? 'visible', paddingTop: '0px', scrollPaddingTop: element.scrollPaddingTop ?? 'auto' });

            {{LinkScript()}}

            const press = (target, how = {}) => {
                const event = {
                    target, button: 0, ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, defaultPrevented: false,
                    preventDefault() { event.defaultPrevented = true; }, ...how
                };
                listeners.toSorted((a, b) => Number(b.capture) - Number(a.capture)).forEach(({ listener }) => listener(event));
                return event;
            };
            const report = text => console.log(text);

            {{steps}}
            """;

        var start = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            StandardInputEncoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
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

    /// <summary>The reveals and the listeners after them, cut out of the script as it ships.</summary>
    private static string LinkScript() =>
        ComponentsScript.Region("    const headingFrames = ", "    window.backlogGuardTab = ");
}
