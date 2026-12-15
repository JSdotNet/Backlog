using System.Diagnostics;
using System.Text.Json;

namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// The Lobes atlas's renderer, driven the way a reader drives it
/// (<c>.devbook/domain/brain/requirements.md#lobes-atlas</c>).
/// <para>
/// <see cref="LobesCameraScriptTests"/> runs the camera's step functions one at a
/// time. These run the whole renderer, <c>backlogLobesRender</c>, as
/// <c>components.js</c> ships it, in Node: a page with a fake clock and frame
/// queue, a canvas that records its pointer handlers, and a host that records the
/// calls back to .NET. The reader's hand presses, drags, lets go and scrolls
/// through those handlers, and the renderer's own <c>describe()</c> and
/// <c>locate()</c> hooks say where the camera and the marks went.
/// </para>
/// </summary>
public sealed class LobesRendererScriptTests
{
    [Fact]
    public void Dragging_across()
    {
        var result = Run("""
            // Given the brains at rest, and the mark nearest the eye
            render();
            advance(100);
            const near = camera().nearest;
            // When the reader drags to the right without letting go
            drag(600, 400, 5, 4, { release: false });
            advance(20);
            report({ before: near.x, after: locate(near.id).x });
            """);

        // Then that mark moved right with the hand
        Assert.True(result.Number("after") > result.Number("before"),
            $"The mark nearest the eye moved from x {result.Number("before")} to {result.Number("after")} on a drag to the right.");
    }

    [Fact]
    public void A_fling_slows_and_comes_to_rest_within_a_second_and_a_half()
    {
        var result = Run("""
            // Given the brains at rest
            render();
            advance(100);
            const atRest = camera().yaw;
            // When the reader flings them and lets time run on
            drag(600, 400, 30, 6);
            const released = camera();
            advance(300);
            const carried = camera();
            advance(1200);
            const rested = camera();
            advance(200);
            report({
                atRest,
                released: released.yaw,
                carried: carried.yaw,
                carriedSpeed: carried.velocity.yaw,
                restedSpeed: rested.velocity.yaw,
                restedYaw: rested.yaw,
                laterYaw: camera().yaw
            });
            """);

        // Then they keep turning after the release and are still within a second and a half
        var dragTurn = Math.Sign(result.Number("released") - result.Number("atRest"));
        Assert.NotEqual(0, dragTurn);
        // Still turning, the same way the drag turned, after the release.
        Assert.Equal(dragTurn, Math.Sign(result.Number("carried") - result.Number("released")));
        Assert.NotEqual(0, result.Number("carriedSpeed"));
        // At rest 1.5 s after letting go: no speed left, and the brains hold still.
        Assert.Equal(0, result.Number("restedSpeed"));
        Assert.Equal(result.Number("restedYaw"), result.Number("laterYaw"));
    }

    [Fact]
    public void A_click_is_no_fling()
    {
        var result = Run("""
            // Given the brains at rest, and the mark nearest the eye
            render();
            advance(100);
            const before = camera();
            const mark = before.nearest;
            // When the reader clicks that mark
            pointer('pointerdown', mark.x, mark.y);
            advance(50);
            pointer('pointerup', mark.x, mark.y);
            advance(300);
            const after = camera();
            report({
                mark: mark.id,
                moved: [after.yaw - before.yaw, after.pitch - before.pitch, after.zoom - before.zoom, after.velocity.yaw, after.velocity.pitch],
                picked: picked()
            });
            """);

        // Then the camera has not moved and the mark is picked
        Assert.All(result.Numbers("moved"), value => Assert.Equal(0, value));
        Assert.Equal([result.Text("mark")], result.Texts("picked"));
    }

    [Fact]
    public void Catching_a_spin()
    {
        var result = Run("""
            // Given the brains spinning from a fling
            render();
            advance(100);
            drag(600, 400, 30, 6);
            advance(100);
            const spinning = camera();
            const mark = spinning.nearest;
            // When the reader presses on a mark and lets go
            pointer('pointerdown', mark.x, mark.y);
            const caught = camera().yaw;
            advance(50);
            pointer('pointerup', mark.x, mark.y);
            advance(500);
            report({ spinningSpeed: spinning.velocity.yaw, caught, after: camera().yaw, speed: camera().velocity.yaw, picked: picked() });
            """);

        // Then the spin stops and nothing is picked
        Assert.NotEqual(0, result.Number("spinningSpeed"));
        // Stopped where the press found it, and nothing opened.
        Assert.Equal(result.Number("caught"), result.Number("after"));
        Assert.Equal(0, result.Number("speed"));
        Assert.Empty(result.Texts("picked"));
    }

    [Fact]
    public void Zooming_at_the_pointer()
    {
        var result = Run("""
            // Given the brains at rest, and a mark away from the centre
            render();
            advance(100);
            const mark = offCentreMark();
            // When the reader scrolls one notch in over that mark
            wheel(mark.x, mark.y, -100);
            advance(1000 / 60);
            const easing = camera().zoom;
            advance(600);
            const landed = locate(mark.id);
            report({ offCentre: Math.hypot(mark.x - 600, mark.y - 400), easing, zoom: camera().zoom, dx: landed.x - mark.x, dy: landed.y - mark.y });
            """);

        // Then the zoom eases to 1.08 and the mark stays under the pointer
        Assert.True(result.Number("offCentre") > 200, "The mark scrolled at is away from the centre.");
        // One notch in eases there over frames rather than jumping.
        Assert.InRange(result.Number("easing"), 1.0001, 1.0799);
        Assert.Equal(1.08, result.Number("zoom"), 6);
        Assert.InRange(Math.Abs(result.Number("dx")), 0, 1);
        Assert.InRange(Math.Abs(result.Number("dy")), 0, 1);
    }

    /// <summary>The foot that reads the zoom is the host's;
    /// <c>LobesAtlasTakeoverTests.At_the_limit</c> holds that 2.4 reads 240%.
    /// This holds that the renderer stays at 2.4 and that the last zoom it
    /// reported to the host is 2.4, so the foot keeps reading 240%.</summary>
    [Fact]
    public void At_the_limit()
    {
        var result = Run("""
            // Given the brains zoomed in as far as they go
            render();
            advance(100);
            for (let i = 0; i < 4; i++) wheel(700, 450, -400);
            advance(600);
            const atLimit = camera().zoom;
            // When the reader scrolls in further
            wheel(700, 450, -400);
            advance(600);
            const told = calls.filter((call) => call[0] === 'CameraMoved').at(-1);
            report({ atLimit, zoom: camera().zoom, heading: camera().target.zoom, told: told[3] });
            """);

        // Then the zoom holds at 2.4, and 2.4 is what the renderer last reports
        Assert.Equal(2.4, result.Number("atLimit"));
        Assert.Equal(2.4, result.Number("zoom"));
        Assert.Equal(2.4, result.Number("heading"));
        Assert.Equal(2.4, result.Number("told"));
    }

    [Fact]
    public void A_toggle_mid_turn()
    {
        var result = Run("""
            // Given the brains turning from a fling
            render();
            advance(100);
            drag(600, 400, 30, 6);
            advance(100);
            const turning = camera();
            // When a lobe is hidden mid-turn
            render({ hiddenLobes: [{ scope: 'brain', lobe: 'temporal' }], showLabels: false });
            const handedOver = camera();
            advance(100);
            report({
                marks: [turning.marks, handedOver.marks],
                yaw: [turning.yaw, handedOver.yaw],
                speed: [turning.velocity.yaw, handedOver.velocity.yaw],
                later: camera().yaw
            });
            """);

        // Then the hidden lobe's marks leave and the turn carries on without a jump
        var marks = result.Numbers("marks");
        Assert.True(marks[1] < marks[0], "The hidden region's marks left the map.");
        var yaw = result.Numbers("yaw");
        var speed = result.Numbers("speed");
        Assert.NotEqual(0, speed[0]);
        // No jump: the new render starts at the yaw and speed the old one had.
        Assert.Equal(yaw[0], yaw[1]);
        Assert.Equal(speed[0], speed[1]);
        Assert.Equal(Math.Sign(speed[0]), Math.Sign(result.Number("later") - yaw[1]));
    }

    [Fact]
    public void Reduced_motion()
    {
        var result = Run("""
            // Given the brains at rest under reduced motion
            reducedMotion = true;
            render();
            advance(100);
            const atRest = camera().yaw;
            // When the reader drags and lets go, scrolls, and switches layout
            drag(600, 400, 30, 6, { release: false });
            const held = camera().yaw;
            pointer('pointerup', 780, 400);
            advance(500);
            const released = camera();
            wheel(700, 450, -100);
            const scrolled = camera();
            render({ layout: 'repo' });
            const layout = camera();
            report({
                atRest,
                held,
                afterRelease: released.yaw,
                speed: released.velocity.yaw,
                zoom: [scrolled.zoom, scrolled.target.zoom],
                layout: [layout.yaw, layout.pitch, layout.zoom],
                home: [BACKLOG_LOBES_MOTION.home.yaw, BACKLOG_LOBES_MOTION.home.pitch, BACKLOG_LOBES_MOTION.home.zoom]
            });
            """);

        // Then the drag stops at the release, the scroll lands at once, and a new layout starts at home
        // The drag turns the brains while it lasts, and they stop at the release.
        Assert.NotEqual(result.Number("atRest"), result.Number("held"));
        Assert.Equal(result.Number("held"), result.Number("afterRelease"));
        Assert.Equal(0, result.Number("speed"));
        // The scroll is where it is heading on the same input, no frame between.
        var zoom = result.Numbers("zoom");
        Assert.Equal(1.08, zoom[0], 6);
        Assert.Equal(zoom[1], zoom[0]);
        // A new layout starts at its default view, not easing from the last one.
        Assert.Equal(result.Numbers("home"), result.Numbers("layout"));
    }

    [Fact]
    public void Waiting_under_reduced_motion()
    {
        var result = Run("""
            // Given the brains at rest under reduced motion
            reducedMotion = true;
            render();
            advance(100);
            const start = camera().yaw;
            // When six seconds pass untouched
            advance(6000);
            report({ start, after: camera().yaw, idle: camera().idle });
            """);

        // Then they have not turned, and no idle spin has started
        Assert.Equal(result.Number("start"), result.Number("after"));
        Assert.False(result.Root.GetProperty("idle").GetBoolean());
    }

    private static Report Run(string body)
    {
        var output = RunNode($"{Page}\n\n{Renderer()}\n\n{body}");
        return new Report(JsonElement.Parse(output.Split('\n')[^1]));
    }

    private sealed record Report(JsonElement Root)
    {
        public double Number(string name) => Root.GetProperty(name).GetDouble();

        public double[] Numbers(string name) => [.. Root.GetProperty(name).EnumerateArray().Select(value => value.GetDouble())];

        public string Text(string name) => Root.GetProperty(name).GetString()!;

        public string[] Texts(string name) => [.. Root.GetProperty(name).EnumerateArray().Select(value => value.GetString()!)];
    }

    /// <summary>
    /// The page the renderer runs in, and the reader's hand. Time moves only when
    /// <c>advance</c> moves it, a 60 Hz frame at a time, so every run is the same.
    /// </summary>
    private const string Page = """
        let clock = 0;
        const performance = { now: () => clock };

        let nextHandle = 1;
        let frameQueue = new Map();
        const timers = new Map();
        const requestAnimationFrame = (callback) => { const handle = nextHandle++; frameQueue.set(handle, callback); return handle; };
        const cancelAnimationFrame = (handle) => { frameQueue.delete(handle); };
        const setTimeout = (callback, ms) => { const handle = nextHandle++; timers.set(handle, { at: clock + (ms || 0), callback }); return handle; };
        const clearTimeout = (handle) => { timers.delete(handle); };

        function advance(ms) {
            const end = clock + ms;
            while (clock < end) {
                clock = Math.min(end, clock + 1000 / 60);
                for (const [handle, timer] of [...timers]) {
                    if (timer.at <= clock) { timers.delete(handle); timer.callback(); }
                }
                const due = frameQueue;
                frameQueue = new Map();
                for (const callback of due.values()) callback(clock);
            }
        }

        let reducedMotion = false;
        const motionQuery = { get matches() { return reducedMotion; }, addEventListener() { }, removeEventListener() { } };
        const window = { devicePixelRatio: 1, matchMedia: () => motionQuery, addEventListener() { }, removeEventListener() { } };
        const getComputedStyle = () => ({ getPropertyValue: () => '' });
        class ResizeObserver { observe() { } disconnect() { } }

        // A 2D context that draws nothing and answers what the renderer measures.
        const context = new Proxy({}, {
            get(target, key) {
                if (key in target) return target[key];
                if (key === 'measureText') return (text) => ({ width: String(text).length * 7 });
                if (key === 'createLinearGradient' || key === 'createRadialGradient') return () => ({ addColorStop() { } });
                return () => { };
            }
        });

        const handlers = {};
        const canvas = {
            style: {},
            classList: { add() { }, remove() { } },
            isConnected: true,
            setAttribute() { },
            remove() { },
            getContext: () => context,
            getBoundingClientRect: () => ({ left: 0, top: 0, width: 1200, height: 800 }),
            setPointerCapture() { },
            hasPointerCapture: () => true,
            releasePointerCapture() { },
            addEventListener(type, handler) { handlers[type] = handler; },
            removeEventListener(type, handler) { if (handlers[type] === handler) delete handlers[type]; }
        };

        const document = {
            hidden: false,
            documentElement: {},
            createElement: (tag) => tag === 'canvas' ? canvas : { setAttribute() { } },
            addEventListener() { },
            removeEventListener() { }
        };

        const backlogDiagramInstances = new Map();
        const backlogGraphElement = () => ({ setAttribute() { } });
        const backlogAtlasPalette = () => ({ ink: '#F8F9FA', inkMuted: '#CED4DA', surface: '#202023', focus: '#F2C14E' });
        const host = { replaceChildren() { }, append() { } };

        const calls = [];
        const dotnet = { invokeMethodAsync: (name, ...args) => { calls.push([name, ...args]); return Promise.resolve(); } };
        const picked = () => calls.filter((call) => call[0] === 'NodePicked').map((call) => call[1]);

        function pointer(type, x, y) {
            handlers[type]({ button: 0, pointerId: 1, clientX: x, clientY: y, preventDefault() { } });
        }

        function wheel(x, y, deltaY) {
            handlers.wheel({ clientX: x, clientY: y, deltaY, deltaMode: 0, preventDefault() { } });
        }

        // A press, then `steps` moves `dx` pixels apart a frame each, then —
        // unless held — the release where the pointer is, while it still moves.
        function drag(x, y, dx, steps, { release = true } = {}) {
            pointer('pointerdown', x, y);
            for (let i = 1; i <= steps; i++) {
                advance(1000 / 60);
                pointer('pointermove', x + dx * i, y);
            }
            if (release) pointer('pointerup', x + dx * steps, y);
        }

        // A Brain of five regions and a stem hub, and a repository beside it,
        // drawn in the Brain's own layout.
        const lobes = ['frontal', 'temporal', 'parietal', 'occipital', 'cerebellum'];
        const marks = [{ id: 'hub:root', scope: 'brain', lobe: 'stem', kind: 'hub', label: 'Root' }];
        for (const lobe of lobes) {
            for (let i = 0; i < 8; i++) marks.push({ id: `${lobe}:${i}`, scope: 'brain', lobe, kind: 'note', label: `${lobe} ${i}` });
        }

        const model = (changes = {}) => ({
            layout: 'brain',
            scopes: [
                { key: 'brain', kind: 'brain', label: 'Brain', count: marks.length, regions: lobes.map((lobe) => ({ lobe, label: lobe, count: 8 })) },
                { key: 'repo', kind: 'devbook', label: 'Repo', count: 3, regions: [] }
            ],
            marks: [...marks, ...[0, 1, 2].map((i) => ({ id: `repo:${i}`, scope: 'repo', lobe: 'frontal', kind: 'chapter', label: `Chapter ${i}` }))],
            links: [{ source: 'hub:root', target: 'frontal:0', kind: 'link' }],
            showLabels: true,
            idleMotion: true,
            ...changes
        });

        const render = (changes) => backlogLobesRender(host, 'lobes', model(changes), dotnet);
        const camera = () => backlogDiagramInstances.get('lobes').describe();
        const locate = (markId) => backlogDiagramInstances.get('lobes').locate(markId);

        // The Brain mark drawn farthest from the canvas centre, still well inside it.
        function offCentreMark() {
            return marks.map((mark) => ({ id: mark.id, ...locate(mark.id) }))
                .filter((point) => Math.abs(point.x - 600) < 450 && Math.abs(point.y - 400) < 300)
                .sort((left, right) => Math.hypot(right.x - 600, right.y - 400) - Math.hypot(left.x - 600, left.y - 400))[0];
        }

        const report = (value) => console.log(JSON.stringify(value));
        """;

    /// <summary>The renderer and everything it calls, from
    /// <c>BACKLOG_LOBES_CENTRES</c> up to the graph explorer after it, cut out of
    /// the script as it ships, with the golden angle the anatomy borrows.</summary>
    private static string Renderer()
    {
        var script = File.ReadAllText(RepositoryRoot.File("src", "Core", "Backlog.UI.Components", "wwwroot", "components.js"))
            .Replace("\r\n", "\n", StringComparison.Ordinal);

        const string from = "    const BACKLOG_LOBES_CENTRES = ";
        const string to = "    window.backlogGraphExplorer = {";
        const string golden = "    const BACKLOG_ATLAS_GOLDEN = ";

        var begin = script.IndexOf(from, StringComparison.Ordinal);
        Assert.True(begin >= 0, "components.js no longer declares BACKLOG_LOBES_CENTRES.");

        var end = script.IndexOf(to, begin, StringComparison.Ordinal);
        Assert.True(end > begin, "The graph explorer no longer follows the Lobes renderer in components.js.");

        var goldenAt = script.IndexOf(golden, StringComparison.Ordinal);
        Assert.True(goldenAt >= 0, "components.js no longer declares BACKLOG_ATLAS_GOLDEN.");

        return script[goldenAt..script.IndexOf('\n', goldenAt)] + "\n" + script[begin..end];
    }

    private static string RunNode(string harness)
    {
        var start = new ProcessStartInfo("node")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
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

            return output.Result.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        }
    }
}
