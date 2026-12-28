/*
    Browser behaviour owned by the shared component library, served from
    _content/Backlog.UI.Components/components.js. A host scripts this file before
    its own, so `window.backlogDiagrams` and friends already exist by the time an
    app extends them.

    Everything lives inside one IIFE: only the handful of `window.*` entry points
    below are shared, so a host script can declare whatever top-level names it
    likes without colliding with this file.
*/
(() => {
    'use strict';

    // Keyboard reordering has to carry the focus ring with the thing it moved;
    // after the list re-renders the element is a different node, so the caller
    // names it by id.
    //
    // Arriving in a field should be arriving ready to type, so a caller may ask
    // for the value to be selected as well: the first keystroke then replaces
    // what is there instead of being appended to it, which is what renaming means
    // everywhere else. Optional and off unless asked for, because the other
    // callers here focus buttons — select is something an input has and a button
    // does not, which is why it is called for rather than assumed.
    //
    // An element that is not there yet is waited for, a few frames and no more.
    // Callers ask from OnAfterRenderAsync for an element that render created, and
    // Blazor Server applies the render before the call arrives — but the desktop
    // head's WebView does not promise that order, so "+ New entry" opened its
    // title field and the call to focus it found nothing. Bounded, because a field
    // closed again before it arrived must not leave a frame loop running.
    const focusFrames = 10;

    window.backlogFocus = (id, select) => {
        const attempt = framesLeft => {
            const element = document.getElementById(id);
            if (!element) {
                if (framesLeft > 0) requestAnimationFrame(() => attempt(framesLeft - 1));
                return;
            }

            element.focus();
            if (select) element.select?.();
        };

        attempt(focusFrames);
    };

    // backlogFocus, but only for a focus that is lost: on nothing, on an element
    // already taken out of the page, or inside one of `heldBy` — a control the
    // render that asks is removing. A focus the reader has put somewhere else (an
    // outside click that closed a menu) is left where it is. Checked when the call
    // arrives, before the frames backlogFocus may wait for the element.
    window.backlogFocusIfLost = (id, ...heldBy) => {
        const focused = document.activeElement;
        const lost = !focused
            || focused === document.body
            || focused === document.documentElement
            || !focused.isConnected
            || heldBy.some((selector) => focused.closest?.(selector));

        if (lost) window.backlogFocus(id);
    };

    // A list opened on one row — the pull requests list from a task's card — has to
    // show that row, which may sit far down a long table. The nearest scroll
    // container is scrolled until the row is inside it, and nothing above that: the
    // reason is the one the tag picker's reveal below gives for not using
    // `scrollIntoView`, which also scrolls the `overflow: hidden` workspace. Waited
    // for a few frames, as backlogFocus waits, because the row arrives with the read.
    window.backlogRevealRow = (selector) => {
        const attempt = framesLeft => {
            const row = document.querySelector(selector);
            if (!row) {
                if (framesLeft > 0) requestAnimationFrame(() => attempt(framesLeft - 1));
                return;
            }

            let container = row.parentElement;
            while (container && container !== document.body) {
                const overflowY = getComputedStyle(container).overflowY;
                if (overflowY === 'auto' || overflowY === 'scroll') break;
                container = container.parentElement;
            }
            if (!container || container === document.body) return;

            // A row taller than the container — a Type lenses card — shows its
            // start, where its name is, rather than its end.
            const bounds = container.getBoundingClientRect();
            const box = row.getBoundingClientRect();
            if (box.top < bounds.top || box.height > bounds.height) container.scrollTop -= bounds.top - box.top;
            else if (box.bottom > bounds.bottom) container.scrollTop += box.bottom - bounds.bottom;
        };

        attempt(focusFrames);
    };

    // The heading a followed reference named — `#quality-goals` on a chapter
    // opened out of the atlas, a Brain note's chip or an entry — brought to the
    // top of the reading it is in. A rendered heading carries no id, so it is
    // found by its text, slugged by GitHub's rule as the devbook generator spells
    // it (HeadingAnchor.Of), the type mark a heading may lead with left
    // out: the anchor as written, then the anchor slugged too, so one typed as
    // the heading reads still lands — the reference resolver's order. The
    // generator slugs the source, so a heading holding a link slugs its target
    // there and only its words here; such a heading is not found.
    //
    // Looked for in the file the pane opened, where its file view says so —
    // a design or domain reading stacks several files — and anywhere in the
    // reading otherwise. Only the nearest container that actually scrolls moves,
    // for the reason backlogRevealRow gives — a file view that does not fill the
    // pane keeps its body's overflow but grows instead, and the section around it
    // is what scrolls — and the heading lands below that container's top padding. Waited for a few seconds, because the chapter's body
    // is read off disk after the pane selects it, then kept at the top for a
    // second more: a panel switches its path before the new body lands, so the
    // first match may be a heading of the same name in the file it is leaving,
    // and diagrams drawn above the heading push it down. The reader scrolling,
    // pressing a key or a pointer in the reading ends that at once. A scenario
    // part its page has marked is that page's to reveal, and the heading under
    // it is left alone. Once the reading settles, focus moves to the heading
    // without scrolling again, so a keyboard or screen reader user lands where the
    // reader's eye does — unless the reader moved first.
    //
    // A panel that resolves the heading itself — the AI and Design folders'
    // document view (DocumentDevbookView) — passes the heading's text as the
    // anchor and no path; the text slugged finds the same heading.
    //
    // A reading with no file view of the file — the Domain view's pages, which
    // draw a file's chapters as cards and sections rather than as its markdown —
    // heads them with the elements themselves, so there an h2 to h4 counts too.
    const headingFrames = 300;
    const pageHeadings = '[role="heading"], h2, h3, h4';
    const headingSettleFrames = 60;

    const headingSlug = text => text.toLowerCase().trim()
        .replace(/[^\p{L}\p{N}_\s-]/gu, '')
        .replace(/\s/g, '-');

    window.backlogRevealHeading = (scopeSelector, anchor, path) => {
        const written = (anchor ?? '').trim();
        if (!written) return;
        const wanted = [written.toLowerCase(), headingSlug(written)];
        const expected = (path ?? '').trim().toLowerCase();

        const textOf = heading => {
            const copy = heading.cloneNode(true);
            copy.querySelectorAll('[data-testid="markdown-chapter-type-mark"]').forEach(mark => mark.remove());
            return copy.textContent ?? '';
        };

        const opened = view => {
            const shown = (view.querySelector('.file-view__path')?.textContent ?? '').trim().toLowerCase();
            return expected.length > 0 && (shown === expected || shown.endsWith('/' + expected));
        };

        const find = scope => {
            const views = Array.from(scope.querySelectorAll('.file-view')).filter(opened);
            const headings = views.length > 0
                ? views.flatMap(view => Array.from(view.querySelectorAll('[role="heading"]')))
                : Array.from(scope.querySelectorAll(pageHeadings));
            const slugged = headings.map(heading => ({ heading, slug: headingSlug(textOf(heading)) }));
            for (const slug of wanted) {
                const match = slugged.find(entry => entry.slug === slug);
                if (match) return match.heading;
            }
            return null;
        };

        // A scenario part its page has marked is that page's to reveal.
        const taken = scope => scope.querySelector('[data-testid="devbook-scenario-part"][aria-current="true"]') !== null;

        revealWhenDrawn(scopeSelector, find, taken);
    };

    // The first of the named remarks in the order the reading draws them — the
    // Devbook menu's remark count, pressed — brought to the top of the reading as a
    // heading is. Named by id, so a remark in the file the reading is leaving is
    // never the one found.
    window.backlogRevealRemark = (scopeSelector, ids) => {
        if (!ids?.length) return;
        const cards = ids.map(id => `[data-testid="markdown-comment-body-${id}"]`).join(', ');
        revealWhenDrawn(scopeSelector, scope => scope.querySelector(cards), () => false);
    };

    // Brings an element to the top of the nearest container that actually scrolls,
    // and moves nothing above it. Where no container does, the document is what
    // scrolls on the phone and in the storybook, below what the host's
    // scroll-padding keeps for its pinned chrome. The desktop hides its page's
    // overflow, which a script could scroll all the same, so there nothing moves.
    const scrollToTopOfReading = element => {
        let container = element.parentElement;
        while (container && container !== document.body) {
            const overflowY = getComputedStyle(container).overflowY;
            if ((overflowY === 'auto' || overflowY === 'scroll') && container.scrollHeight > container.clientHeight) break;
            container = container.parentElement;
        }
        if (!container || container === document.body) {
            const page = document.scrollingElement;
            if (!page) return;

            // The viewport takes the root's overflow, and the body's where the root sets none.
            const root = getComputedStyle(document.documentElement).overflowY;
            const overflow = root === 'visible' ? getComputedStyle(document.body).overflowY : root;
            if (overflow === 'hidden' || overflow === 'clip') return;

            const pinned = parseFloat(getComputedStyle(page).scrollPaddingTop) || 0;
            page.scrollTop += element.getBoundingClientRect().top - pinned;
            return;
        }

        const inset = parseFloat(getComputedStyle(container).paddingTop) || 0;
        const offset = element.getBoundingClientRect().top - container.getBoundingClientRect().top - inset;
        if (Math.abs(offset) > 1) container.scrollTop += offset;
    };

    // Focus on an element that takes none by itself, without scrolling to it again.
    const focusInPlace = element => {
        if (!element.hasAttribute('tabindex')) element.setAttribute('tabindex', '-1');
        element.focus({ preventScroll: true });
    };

    // The waiting, settling and focus both reveals above share: find answers the
    // element in the scope or null, taken whether the scope is someone else's to scroll.
    const revealWhenDrawn = (scopeSelector, find, taken) => {
        let readerMoved = false;
        let watched = null;
        const moved = () => { readerMoved = true; };
        const readerEvents = ['wheel', 'touchstart', 'keydown', 'pointerdown'];
        const done = () => readerEvents.forEach(type => watched?.removeEventListener(type, moved));

        const attempt = (waitLeft, settleLeft, found) => {
            const scope = document.querySelector(scopeSelector);
            if (!scope || readerMoved || taken(scope)) return done();

            if (watched !== scope) {
                done();
                watched = scope;
                readerEvents.forEach(type => scope.addEventListener(type, moved, { passive: true }));
            }

            const heading = find(scope);
            if (heading) scrollToTopOfReading(heading);

            const settling = found || heading !== null;
            if (settling ? settleLeft > 0 : waitLeft > 0) {
                requestAnimationFrame(() => attempt(waitLeft - 1, settling ? settleLeft - 1 : settleLeft, settling));
            } else {
                done();
                if (heading) focusInPlace(heading);
            }
        };

        attempt(headingFrames, headingSettleFrames, false);
    };

    // A card the settings search found, brought into view when its link is
    // followed. The link names the card by its title, so the card's heading is
    // looked for on the page on screen — the settings page that is not hidden —
    // and the card is the nearest settings card, Brain card or titled block
    // around it. The nearest scroll container is scrolled until the card's top is
    // in view, for the reason backlogRevealRow gives, smoothly unless the reader
    // asked for reduced motion. Its border then lights in the focus colour for a
    // moment: the class is the stylesheet's, which keeps the light and drops the
    // fade under reduced motion. Waited for longer than a row, because a page
    // opened for the first time draws its cards after its own reads.
    const settingsCardFrames = 30;
    const settingsCardFoundMs = 1600;

    window.backlogRevealSettingsCard = (title) => {
        const wanted = (title ?? '').trim().toLowerCase();
        if (!wanted) return;

        const find = () => {
            const pages = document.querySelectorAll('.settings-frame__content > .setting:not([hidden])');
            for (const page of pages) {
                for (const heading of page.querySelectorAll('h2, h3, h4, h5, h6')) {
                    if (heading.textContent.trim().toLowerCase() === wanted) {
                        return heading.closest('.settings-card, .brain-card, .devbook-folders') ?? heading.parentElement;
                    }
                }
            }
            return null;
        };

        const attempt = framesLeft => {
            const card = find();
            if (!card) {
                if (framesLeft > 0) requestAnimationFrame(() => attempt(framesLeft - 1));
                return;
            }

            const reduced = !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
            let container = card.parentElement;
            while (container && container !== document.body) {
                const overflowY = getComputedStyle(container).overflowY;
                if (overflowY === 'auto' || overflowY === 'scroll') break;
                container = container.parentElement;
            }
            if (container && container !== document.body) {
                const offset = card.getBoundingClientRect().top - container.getBoundingClientRect().top;
                container.scrollTo({ top: container.scrollTop + offset - 16, behavior: reduced ? 'auto' : 'smooth' });
            } else {
                card.scrollIntoView({ block: 'start', behavior: reduced ? 'auto' : 'smooth' });
            }

            card.classList.remove('settings-card-found');
            void card.offsetWidth;
            card.classList.add('settings-card-found');
            setTimeout(() => card.classList.remove('settings-card-found'), settingsCardFoundMs);
        };

        attempt(settingsCardFrames);
    };

    // A card link to the page already on screen changes only the address's
    // fragment, and Blazor tells .NET nothing about a move within the page — so
    // the screen, which reveals the card on every other move, never hears of it.
    // That one case is answered here, from the link itself — where there is a
    // document to listen to: the script's own tests run it with a stand-in.
    document.addEventListener?.('click', event => {
        const link = event.target instanceof Element ? event.target.closest('a[data-settings-card]') : null;
        if (!link || event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey) return;

        const target = new URL(link.href, document.baseURI);
        if (target.pathname !== location.pathname) return;

        requestAnimationFrame(() => window.backlogRevealSettingsCard(link.dataset.settingsCard));
    });

    // A link to a place in the reading it is in: a footnote's mark, its way back, a
    // document in a folder overview. Every page has <base href="/">, so left alone
    // `#fn-1` is the address `/#fn-1`, and the window leaves what it shows. Taken in
    // the capture phase, because Blazor's own link handling stands back only from a
    // press already prevented. Ids repeat between documents on one page, so the target
    // is the one in the closest element around the link that holds it, past any in a
    // closed fold. A mark is taken wherever it is drawn, in a view of its own too.
    //
    // Only these links: elsewhere a `#` link may be meant to change the address, and
    // one with a target of its own asks for a window.
    const inPageLinks = '.md-fnref a[href^="#"]:not([target]), .md-view a[href^="#"]:not([target]), .md-footnotes a[href^="#"]:not([target]), .folder-devbook__nav a[href^="#"]:not([target])';

    document.addEventListener?.('click', event => {
        const link = event.target instanceof Element ? event.target.closest(inPageLinks) : null;
        if (!link || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;

        event.preventDefault();

        const id = link.getAttribute('href').slice(1);
        if (!id) return;

        const named = `[id="${CSS.escape(id)}"]`;
        let target = null;
        for (let around = link.parentElement; around && !target; around = around.parentElement) {
            target = [...around.querySelectorAll(named)].find(element => !element.closest('[hidden]'));
        }
        if (!target) return;

        scrollToTopOfReading(target);
        focusInPlace(target);
    }, true);

    // Tab inside a quick edit belongs to the list, not to the browser: it commits
    // the rename and opens the field on the next row, and a browser that also
    // moved the focus ring on would land it one control past the field that just
    // opened. Blazor's @onkeydown:preventDefault cannot do this — it is read when
    // the field renders, which is before anyone has pressed anything, so it would
    // have to be a constant, and a constant true swallows every keystroke typed
    // into the field. So the field is told here instead, by id, because it is a
    // new element every time the editor opens.
    //
    // Which is not the same answer for every field, hence the mode. A row's rename
    // owns Tab outright, both ways: forward hands the editor to the row below and
    // Shift+Tab to the row above, so neither may reach the browser. The list's add
    // field owns far less than that — it is a permanent control sitting in the tab
    // order, and Tab out of it while it is empty is how a reader leaves the list at
    // all. Suppressing that would strand them, so 'filled' takes only a forward Tab
    // and only while there is something to add.
    //
    // Deciding it here rather than per keystroke in C# is the whole point: by the
    // time a keydown has crossed to .NET the browser has already moved the focus
    // ring, so anything the component says afterwards is too late. The predicate is
    // the trimmed value because that is the same test the component applies to
    // decide whether it will handle the key — the two have to agree, or a field of
    // spaces would be one the browser was stopped from leaving and the component
    // declined to act on.
    //
    // The listener dies with the element, which is the whole reason there is no
    // matching release. Re-arming an element it is already on changes its mode
    // rather than stacking a second listener on it: the mode is read at keydown,
    // not captured at arm time.
    window.backlogGuardTab = (id, mode) => {
        const element = document.getElementById(id);
        if (!element) return;

        const armed = element.dataset.backlogTabGuard !== undefined;
        element.dataset.backlogTabGuard = mode === 'filled' ? 'filled' : 'always';

        if (armed) return;

        element.addEventListener('keydown', (event) => {
            if (event.key !== 'Tab') return;

            if (element.dataset.backlogTabGuard === 'filled'
                && (event.shiftKey || (element.value ?? '').trim().length === 0)) {
                return;
            }

            event.preventDefault();
        });
    };

    // A multi-line field whose plain Enter sends: Shift+Enter still starts a new line,
    // and an Enter that ends an IME composition is the composition's. The host's own
    // keydown handler does the sending; this only keeps the plain Enter from also
    // writing a newline into the field. A preventDefault bound in Razor would be
    // decided by state the previous key set, one key late, so the key is read here.
    // Armed once per element, like backlogGuardTab: the listener dies with it.
    window.backlogEnterSends = (id) => {
        const element = document.getElementById(id);
        if (!element || element.dataset.backlogEnterSends !== undefined) return;

        element.dataset.backlogEnterSends = '';
        element.addEventListener('keydown', (event) => {
            if (event.key !== 'Enter' || event.shiftKey || event.isComposing) return;

            event.preventDefault();
        });
    };

    /*
        Hold the focus inside a region while it is open, and return it once it
        closes.

        `backlogFocusTrap` says both at once because for a region that stays in the
        tree they are one promise: a reader sent into a drawer has to be able to get
        out of it the way they came, and a trap that forgets where the focus was is
        a trap in the unkind sense. The element that had focus when the trap arms is
        the element it is returned to, unless the caller names one — a host that
        knows the row a sheet was opened from can say so, and that survives the row
        being re-rendered underneath.

        The halves are also callable apart, as `backlogCaptureFocus` /
        `backlogRestoreFocus` and `backlogContainFocus` /
        `backlogReleaseFocusContainment`, for a region whose two lifetimes do not
        line up — a dialog that removes itself on close being the case that forces
        it.

        Tab cycles rather than being merely blocked. `backlogGuardTab` above stops a
        Tab from leaving a field; this one wraps it to the other end of the region,
        which is what a dialog does and what a guard cannot express.

        Tabbables are read at keydown, not at arm time. The sheet's contents change
        as the reader pages through records, and a list captured on open would send
        Tab to an element that has gone.
    */
    const backlogFocusTrapListeners = new Map();
    const backlogFocusReturns = new Map();

    /*
        Where the focus came from, and how to give it back.

        Every overlay owes this: closing a modal or a drawer must return the focus
        to the control that opened it. An `ElementReference` cannot express it —
        the trigger is somebody else's element, usually in another component, and
        may not be rendered any more by the time the overlay closes. So the
        browser's own `activeElement` is read at open time and held here against
        the overlay's id.

        Kept apart from the containment below because the two do not always end
        together: `Modal` renders nothing at all while closed, so the region it
        contained is gone by the time the focus has to go back, and only a record
        held here by id can still say where back is.
    */
    window.backlogCaptureFocus = (key) => {
        const previous = document.activeElement;

        // The body is not a trigger. Restoring to it is what the browser does on
        // its own anyway, and recording it would make "nothing was focused"
        // indistinguishable from a real control.
        if (previous instanceof HTMLElement && previous !== document.body) {
            backlogFocusReturns.set(key, previous);
        } else {
            backlogFocusReturns.delete(key);
        }
    };

    /*
        `restoreToId` beats the captured element whenever it is given and still in
        the document: a host that knows which control opened the overlay can name
        it, and a name survives that control being re-rendered while the overlay
        was up, which a captured node does not. Neither one being there any more
        is not an error — the focus simply stays where the browser left it.

        `regionId` names the overlay itself, for an overlay still in the document
        on close: a reader who clicked somewhere else entirely is left where they
        are rather than yanked back. An overlay that removes itself on close has
        no region to name, and then only a loose focus — the body, where the
        browser drops it when the focused element is torn out — is taken back.
    */
    window.backlogRestoreFocus = (key, restoreToId, regionId) => {
        const captured = backlogFocusReturns.get(key);
        backlogFocusReturns.delete(key);

        const named = restoreToId ? document.getElementById(restoreToId) : null;
        const target = named ?? captured;
        if (!(target instanceof HTMLElement) || !target.isConnected) return false;

        const active = document.activeElement;
        const loose = !active || active === document.body || active === document.documentElement;
        const region = regionId ? document.getElementById(regionId) : null;
        if (!loose && !(region && region.contains(active))) return false;

        target.focus();
        return true;
    };

    const backlogFocusTrapSelector = [
        'a[href]',
        'button:not([disabled])',
        'input:not([disabled]):not([type="hidden"])',
        'select:not([disabled])',
        'textarea:not([disabled])',
        '[tabindex]:not([tabindex="-1"])'
    ].join(',');

    function backlogTabbablesIn(element) {
        return [...element.querySelectorAll(backlogFocusTrapSelector)].filter((candidate) => {
            if (candidate.hasAttribute('inert') || candidate.closest('[inert]')) return false;
            if (candidate.getAttribute('aria-hidden') === 'true') return false;

            // `visibility: hidden` still has boxes, so the rect test below cannot see
            // it — and focus() on one does nothing. Ask directly.
            if (getComputedStyle(candidate).visibility === 'hidden') return false;

            // offsetParent is null for display:none, and for position:fixed — which a
            // sheet is — so fall back to the box before believing it.
            return candidate.offsetParent !== null || candidate.getClientRects().length > 0;
        });
    }

    /*
        Tab containment on its own, without the giving-back.

        The two halves of a trap have different lifetimes for an overlay that
        renders nothing while closed. `Modal` is one: by the time it notices it
        has closed, its dialog element is already out of the document, so the
        containment has to be let go by id alone while the giving-back still
        works off the record above. A sheet, which stays in the tree, wants both
        at once and gets them from `backlogFocusTrap` below.
    */
    window.backlogContainFocus = (id) => {
        const element = document.getElementById(id);
        if (!element) return;

        // Re-arm rather than refuse. A release that could not get through — a
        // dropped circuit, a node already torn out — would otherwise leave an
        // entry behind that turns every later open into a silent no-op, and a
        // dialog that claims a containment it does not have is the trap this
        // exists to prevent. Arming twice over is the same cheap swap.
        if (backlogFocusTrapListeners.has(id)) window.backlogReleaseFocusContainment(id);

        const onKeyDown = (event) => {
            if (event.key !== 'Tab') return;

            // Nothing inside to hold the focus. Pinning Tab to the region itself
            // would be a keyboard trap with no way out at all, and the dialogs that
            // empty themselves are the very ones that switch Escape off while they
            // are busy — so Tab is left to the browser and the reader can walk out.
            const tabbables = backlogTabbablesIn(element);
            if (tabbables.length === 0) return;

            const first = tabbables[0];
            const last = tabbables[tabbables.length - 1];
            const active = document.activeElement;

            // Focus sitting on the region itself counts as before the first: that is
            // where it lands when the region opens, and Tab from there must go in.
            if (event.shiftKey && (active === first || active === element)) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && active === last) {
                event.preventDefault();
                first.focus();
            }
        };

        element.addEventListener('keydown', onKeyDown);
        backlogFocusTrapListeners.set(id, () => element.removeEventListener('keydown', onKeyDown));

        // Move the focus in only if it is not already inside — a host that focused
        // its own control first should keep it.
        //
        // Two frames late, and that is not superstition. A sheet is `visibility:
        // hidden` until the render that opens it, and `focus()` on a hidden element
        // does nothing at all — silently, with no error. Arming happens in the same
        // tick as the class flip, so focusing immediately lands nowhere and the
        // reader is left outside a dialog that has already trapped the Tab key.
        // One frame gets the style recalculated; the second is the paint.
        if (!element.contains(document.activeElement)) {
            requestAnimationFrame(() => requestAnimationFrame(() => {
                if (!backlogFocusTrapListeners.has(id)) return;
                if (element.contains(document.activeElement)) return;

                const tabbables = backlogTabbablesIn(element);
                (tabbables[0] ?? element).focus();
            }));
        }
    };

    /*
        Releasing by id rather than by element, because the caller that needs this
        half on its own has no element to hand: the listener was added
        to a node that has since been torn out, and removing it from that node —
        or not — makes no difference to a document that has dropped it. What
        does matter is that the map entry goes, so nothing is left claiming the
        id is still contained.
    */
    window.backlogReleaseFocusContainment = (id) => {
        backlogFocusTrapListeners.get(id)?.();
        backlogFocusTrapListeners.delete(id);
    };

    /*
        Escape, for a region that closes on it, wherever the focus is.

        The region's own keydown handler hears only a key pressed inside it, and
        the focus is not always there: a sheet opened with the pointer — a node on
        the Devbook's atlas canvas, a row of its index — leaves it on what was
        pressed until the deferred move above lands, and a reader can click back
        onto the canvas with the sheet still open. An Escape pressed there went to
        the surface behind the sheet instead, and a surface that closes on Escape
        closed with the sheet on the one press.

        So while the region is open, an Escape that starts outside it is taken in
        the capture phase, before Blazor's own listeners or the shell's document
        listener can hear it, and handed to the region as its own: the focus moves
        in and the key is pressed again there, where the region's handler closes it
        and ends the walk. A key inside the region, or inside a dialog of its own
        over it, is left alone.
    */
    const backlogEscapeHolders = new Map();

    function backlogHoldEscape(id, region) {
        backlogReleaseEscape(id);

        const onKeyDown = (event) => {
            if (event.key !== 'Escape' || event.defaultPrevented) return;

            const target = event.target;
            if (target && typeof region.contains === 'function' && region.contains(target)) return;
            if (target && typeof target.closest === 'function' && target.closest('dialog[open], [role="dialog"][aria-modal="true"]:not([inert])')) return;

            event.preventDefault();
            event.stopPropagation();

            region.focus({ preventScroll: true });
            region.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true }));
        };

        window.addEventListener('keydown', onKeyDown, true);
        backlogEscapeHolders.set(id, () => window.removeEventListener('keydown', onKeyDown, true));
    }

    function backlogReleaseEscape(id) {
        backlogEscapeHolders.get(id)?.();
        backlogEscapeHolders.delete(id);
    }

    /*
        The phone's Back key, for whatever is open over the page.

        A sheet or a dialog opens without a navigation, so the WebView's history
        does not know it is there: Android's Back went one page back — from the
        Inbox with a capture open to whichever tab came before — and left the sheet
        to be torn down with the page. The Android head asks this first, and only
        when it answers false does Back walk the history.

        The topmost open layer is a native `dialog` when one is open: it is shown
        in the top layer, above every sheet wherever it sits in the document, and
        a dialog opened from a dialog comes after it. With none, it is the last
        drawn sheet. A layer is drawn when it has a box, is not `visibility:
        hidden`, and sits under no `inert` ancestor — a closed sheet stays in the
        document, hidden and inert. It is handed Escape, the
        key every one of them already closes on, so Back closes it by the same path
        and with the same guards: a sheet that will not close on an unsaved edit
        stays open, and so does a dialog that has switched Escape off. Either way
        Back is consumed: leaving the page under an open modal is what it must not
        do. The key goes to the focus when it is inside the layer, else to the
        layer's own keyed panel — a `Modal`'s keys are held by the panel inside its
        native `dialog`, which a key dispatched on the `dialog` itself never reaches.
    */
    function backlogIsDrawn(element) {
        if (element.getClientRects().length === 0) return false;
        if (element.closest('[inert]')) return false;
        return getComputedStyle(element).visibility !== 'hidden';
    }

    window.backlogBack = () => {
        const last = (selector) => Array.from(document.querySelectorAll(selector)).filter(backlogIsDrawn).pop();
        const layer = last('dialog[open]') ?? last('[role="dialog"][aria-modal="true"]');
        if (!layer) return false;

        const active = document.activeElement;
        const target = active && layer.contains(active)
            ? active
            : (layer instanceof HTMLDialogElement ? layer.querySelector('[tabindex="-1"]') : null) ?? layer;

        target.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', code: 'Escape', bubbles: true, cancelable: true }));
        return true;
    };

    /*
        `ownsEscape` is the region closing on Escape — a detail sheet does unless
        its host says otherwise — and holds Escape for it as described above.
    */
    window.backlogFocusTrap = (id, restoreToId, ownsEscape) => {
        const element = document.getElementById(id);
        if (!element) return;
        if (element.dataset.backlogFocusTrap !== undefined) return;

        element.dataset.backlogFocusTrap = 'armed';
        element.dataset.backlogFocusReturn = restoreToId ?? '';

        window.backlogCaptureFocus(id);
        window.backlogContainFocus(id);
        if (ownsEscape) backlogHoldEscape(id, element);
    };

    window.backlogReleaseFocusTrap = (id) => {
        const element = document.getElementById(id);

        // Read the named return before clearing the attribute that holds it. That
        // attribute is the only place it is kept, so clearing first loses it.
        const named = element?.dataset?.backlogFocusReturn || null;

        if (element) {
            delete element.dataset.backlogFocusTrap;
            delete element.dataset.backlogFocusReturn;
        }

        backlogReleaseEscape(id);
        window.backlogReleaseFocusContainment(id);
        window.backlogRestoreFocus(id, named, id);
    };

    /*
        The top layer, for `Modal`.

        A dialog has to cover the window wherever its host renders it, and an
        inline `position: fixed` backdrop cannot promise that: a pane with
        `container-type`, a transform or a filter becomes its containing block and
        stacking context, so the backdrop is clipped to the pane and painted under
        its neighbour. A `dialog` shown with `showModal()` is lifted into the top
        layer, which none of those reach, and a dialog opened from a dialog stacks
        above it in open order.

        The native element is only a carrier, and Escape is not its to act on:
        `Modal` owns Escape, some dialogs switch it off while they are busy, and a
        native close behind Blazor's back would leave the component believing it
        is still open. So the Escape keydown is cancelled on the layer — a
        cancelled keydown never becomes a close request at all, which a refused
        `cancel` alone does not promise: Chrome honours that refusal only once per
        user activation. Cancelled, not stopped: the keydown still bubbles on to
        Blazor, whose handler is what closes the dialog. The `cancel` refusal
        stays as the backstop for a close request from anywhere else.

        Modal renders the layer already `open`, so a page whose script never ran
        still shows the dialog — in place, which beats not at all. `showModal()`
        throws on an open dialog, so it is closed first and shown again here.

        Both of those move the focus: the close drops it, and showModal() puts it
        on the first control it finds, which is nobody's choice. So the focus is
        settled here too, in the same step, where nothing can land in between. An
        element its own content focused before the layer was shown — the first row
        of a menu — gets it back; otherwise it goes to the panel named by
        `panelId`. Says whether it landed, so the caller knows to place it.
    */
    const backlogModalLayers = new Map();

    /*
        A modal blankets everything below it in the top layer, the toast tray
        included, however high its z-index. An element marked
        `data-backlog-top-layer` is lifted back above each modal as it opens: a
        manual popover, hidden and shown again because only a fresh
        `showPopover()` moves it to the top. The attribute is added here rather
        than rendered, because a popover nobody has shown is `display: none`, and
        a tray must not depend on this script to be seen at all. A browser without
        popovers keeps the tray where it was. When the last modal closes the
        element is let down again — popover hidden, attribute removed — so the
        page places it as it did before any modal opened.
    */
    function backlogRaiseTopLayerElements() {
        document.querySelectorAll('[data-backlog-top-layer]').forEach((element) => {
            if (typeof element.showPopover !== 'function') return;

            try {
                if (!element.hasAttribute('popover')) element.setAttribute('popover', 'manual');
                if (element.matches(':popover-open')) element.hidePopover();
                element.showPopover();
            } catch {
                // A tray torn out mid-call, or one the browser will not promote:
                // it stays where it was, which is no worse than before.
            }
        });
    }

    function backlogLowerTopLayerElements() {
        document.querySelectorAll('[data-backlog-top-layer]').forEach((element) => {
            if (typeof element.hidePopover !== 'function' || !element.hasAttribute('popover')) return;

            try {
                if (element.matches(':popover-open')) element.hidePopover();
                element.removeAttribute('popover');
            } catch {
                // Torn out mid-call: nothing left to place.
            }
        });
    }

    window.backlogShowModalLayer = (id, panelId) => {
        const layer = document.getElementById(id);
        if (!(layer instanceof HTMLDialogElement)) return false;

        // Read before the layer is closed and shown again, while it still says what
        // the content did rather than what showModal() did.
        const active = document.activeElement;
        const held = active && active !== layer && layer.contains(active) ? active : null;

        if (!backlogModalLayers.has(id)) {
            const onKeyDown = (event) => {
                if (event.key === 'Escape') event.preventDefault();
            };
            const onCancel = (event) => event.preventDefault();

            layer.addEventListener('keydown', onKeyDown);
            layer.addEventListener('cancel', onCancel);
            backlogModalLayers.set(id, () => {
                layer.removeEventListener('keydown', onKeyDown);
                layer.removeEventListener('cancel', onCancel);
            });
        }

        if (layer.open) layer.close();

        // A disconnected element, or a browser without the top layer, refuses
        // showModal(). Open in place then: a dialog drawn where its host is beats
        // one never drawn at all.
        try {
            layer.showModal();
            backlogRaiseTopLayerElements();
        } catch {
            layer.setAttribute('open', '');
        }

        held?.focus();
        if (held && document.activeElement === held) return true;

        const panel = panelId ? document.getElementById(panelId) : null;
        panel?.focus();
        return !!panel && document.activeElement === panel;
    };

    // Tolerates the layer being gone already, which is the usual case: Blazor
    // removes it in the render that closes the dialog, and removal takes it out of
    // the top layer on its own.
    window.backlogCloseModalLayer = (id) => {
        backlogModalLayers.get(id)?.();
        backlogModalLayers.delete(id);

        const layer = document.getElementById(id);
        if (layer instanceof HTMLDialogElement && layer.open) layer.close();

        if (!document.querySelector('.modal-layer:modal')) backlogLowerTopLayerElements();
    };

    /*
        Whether the focus is inside the element a selector names: the question a
        field group asks when it saves on leaving, such as an address typed in
        parts. Nowhere — the body, after a click on a spot nothing can focus — is
        not inside, so that click saves the group. backlogFocusOutside below folds
        nowhere into staying, which suits a region a reader is still using and not
        a group of fields. A window losing the focus keeps the element focused, so
        it still reads as inside.
    */
    window.backlogFocusWithin = (selector) => {
        const element = document.querySelector(selector);
        const focused = document.activeElement;
        return !!element && !!focused && element.contains(focused);
    };

    /*
        Whether the focus has landed outside every one of several named regions.

        Several rather than one, because "outside" is not always one element's
        worth of DOM: a resizable split's own separator sits between its two
        halves rather than inside either, and a reader dragging it — or tabbing
        onto it — has not left the pane on the other side of it. The caller
        passes every element a focus landing there should still count as staying
        put, as CSS selectors rather than plain ids so a stable data-testid can
        be reused instead of minting a matching id for every element this needs
        to name. A selector may match many elements — every row's copy button,
        say — and each of them counts.

        The question a `focusout` handler actually has is "did the reader leave
        this region, or only move about inside it", and Blazor's FocusEventArgs
        cannot answer it: it carries `Type` and nothing else, so the
        `relatedTarget` the DOM event holds never reaches C#. Rather than smuggle
        the target across, the caller asks afterwards where the focus ended up.

        Afterwards is the point. A `focusout` fires before the next element is
        focused, so `activeElement` mid-transfer is the body; by the time this
        interop call runs the browser has finished the transfer in the task that
        raised the event, so the answer is the settled one rather than the
        transitional one — which also makes it right for a focus the handler
        itself moved.

        Nowhere is deliberately not somewhere else. The focus is on the body
        after the element holding it was removed — closing a date picker does
        exactly that — and after the window itself loses focus. Neither is the
        reader moving on, and a caller acting on it would tear down the surface
        they are in the middle of using.
    */
    window.backlogFocusOutside = (...selectors) => {
        const elements = selectors.flatMap((selector) => Array.from(document.querySelectorAll(selector)));
        if (elements.length === 0) return false;

        const focused = document.activeElement;
        if (!focused || focused === document.body || focused === document.documentElement) return false;

        return !elements.some((element) => element.contains(focused));
    };

    /*
        Ctrl/Cmd+Z, Ctrl/Cmd+Shift+Z and Ctrl+Y for a surface that keeps its own
        undo history (`.devbook/design/interaction-guidelines.md#undo-and-history`).

        On the document rather than on the surface, because the key most often
        arrives with focus on <body>: a row just deleted, a picker just closed, a
        drop just made all leave the focus nowhere. So an owner hears the key when
        the focus is inside its element or on nothing at all.

        Never from a text field: there the browser's own undo already takes back
        the keystrokes, and stealing the key would leave typing with no undo.
        Never past a dialog, which owns the keyboard first, and never a key some
        other handler already took.

        Keyed by the owner's element id, so a surface's registration is its own
        and a second surface cannot take it out.
    */
    window.backlogUndoKeys = (() => {
        const owners = new Map();

        const nonText = new Set(['checkbox', 'radio', 'button', 'submit', 'reset', 'range', 'color', 'file', 'image']);
        const isTextField = (element) => {
            if (!(element instanceof HTMLElement)) return false;
            if (element.isContentEditable) return true;
            if (element instanceof HTMLTextAreaElement || element instanceof HTMLSelectElement) return true;
            return element instanceof HTMLInputElement && !nonText.has(element.type);
        };

        const actionFor = (event) => {
            if (!(event.ctrlKey || event.metaKey) || event.altKey) return null;
            const key = event.key.toLowerCase();
            if (key === 'z') return event.shiftKey ? 'RedoFromKeyboardAsync' : 'UndoFromKeyboardAsync';
            if (key === 'y' && event.ctrlKey && !event.shiftKey) return 'RedoFromKeyboardAsync';
            return null;
        };

        document.addEventListener('keydown', (event) => {
            if (event.defaultPrevented || owners.size === 0) return;

            const action = actionFor(event);
            if (!action || isTextField(event.target)) return;
            if (document.querySelector('[aria-modal="true"], dialog[open]')) return;

            const nowhere = event.target === document.body || event.target === document.documentElement;
            for (const [id, owner] of owners) {
                const element = document.getElementById(id);
                if (!element || !(nowhere || element.contains(event.target))) continue;

                event.preventDefault();
                owner.invokeMethodAsync(action);
                return;
            }
        });

        return {
            register: (id, dotnet) => { owners.set(id, dotnet); },
            unregister: (id) => { owners.delete(id); }
        };
    })();

    // Copying is the browser's job, and the browser is allowed to refuse: the
    // async clipboard needs a secure context and a permission the host WebView
    // may not have granted. The execCommand path is the fallback for exactly
    // that case — deprecated, but it is what still works in a WebView2 without
    // clipboard-write. Either way the caller is told whether it worked, so the
    // UI can say so instead of claiming a copy that never happened.
    /*
        Markdown editing that acts on the selection.

        This is the "rich text" half of a markdown editor, and it stops exactly
        where a WYSIWYG would begin: the text stays markdown, the textarea stays
        the truth, and a toolbar button is a text edit you could have typed. That
        keeps every promise the read view already makes — the source is what is
        saved, what is diffed, and what the parser sees — and it keeps the one
        thing a contenteditable surface cannot: a body half-typed in a syntax
        nobody has closed yet still round-trips exactly.

        Selection lives in the browser and nowhere else, so all of it is here.
        C# hears the finished text.
    */
    const backlogMarkdownSurface = (container) =>
        container instanceof HTMLTextAreaElement ? container : container?.querySelector('textarea');

    // Wrapping is a toggle: pressing bold on text that is already bold takes it
    // off, because the alternative is `****text****` and a reader who has to
    // count asterisks.
    const backlogWrapSelection = (value, start, end, marker) => {
        const selected = value.slice(start, end);
        const before = value.slice(0, start);
        const after = value.slice(end);
        const width = marker.length;

        if (selected.startsWith(marker) && selected.endsWith(marker) && selected.length >= width * 2) {
            const inner = selected.slice(width, -width);
            return { value: before + inner + after, start, end: start + inner.length };
        }

        if (before.endsWith(marker) && after.startsWith(marker)) {
            return {
                value: before.slice(0, -width) + selected + after.slice(width),
                start: start - width,
                end: end - width
            };
        }

        return {
            value: `${before}${marker}${selected}${marker}${after}`,
            start: start + width,
            end: end + width
        };
    };

    // A line prefix applies to every line the selection touches, including the
    // one the caret merely sits on. Applied to all of them or removed from all
    // of them — a half-marked block is nobody's intent.
    const backlogPrefixLines = (value, start, end, prefix) => {
        const lineStart = value.lastIndexOf('\n', start - 1) + 1;
        const lineEndIndex = value.indexOf('\n', end);
        const lineEnd = lineEndIndex === -1 ? value.length : lineEndIndex;

        const block = value.slice(lineStart, lineEnd);
        const lines = block.split('\n');
        // An ordered list renumbers rather than repeating "1." down the block.
        const ordered = prefix === '1. ';
        const marked = (line) => (ordered ? /^\d+[.)]\s/.test(line) : line.startsWith(prefix));
        const allMarked = lines.every((line) => line.trim().length === 0 || marked(line));

        const next = lines
            .map((line, index) => {
                if (line.trim().length === 0) return line;
                if (allMarked) return line.replace(ordered ? /^\d+[.)]\s/ : prefix, '');
                return (ordered ? `${index + 1}. ` : prefix) + line;
            })
            .join('\n');

        return {
            value: value.slice(0, lineStart) + next + value.slice(lineEnd),
            start: lineStart,
            end: lineStart + next.length
        };
    };

    // One entry per live editor, so the scroll listener can be taken off again
    // when the component goes away.
    const backlogMarkdownWatchers = new Map();

    window.backlogMarkdownEditor = {
        /*
            Keeps the highlight layer showing the same part of the text the
            textarea is showing. The layer never scrolls itself — it is told
            where the textarea got to — because two boxes scrolling on their own
            drift apart by exactly as much as the reader scrolls.
        */
        watch(container, id) {
            const textarea = backlogMarkdownSurface(container);
            const layer = container?.querySelector('.markdown-editor__highlight');
            if (!textarea || !layer) return;

            this.unwatch(id);

            const sync = () => {
                layer.scrollTop = textarea.scrollTop;
                layer.scrollLeft = textarea.scrollLeft;
            };

            textarea.addEventListener('scroll', sync, { passive: true });
            // Typing at the bottom scrolls the textarea without a scroll event
            // in every browser, so the input is worth listening to as well.
            textarea.addEventListener('input', sync);
            backlogMarkdownWatchers.set(id, () => {
                textarea.removeEventListener('scroll', sync);
                textarea.removeEventListener('input', sync);
            });

            sync();
        },

        unwatch(id) {
            const remove = backlogMarkdownWatchers.get(id);
            remove?.();
            backlogMarkdownWatchers.delete(id);
        },

        /*
            Applies one action to the textarea inside `container` and returns the
            text afterwards. The element is mutated here rather than waiting for a
            round trip, so the caret never visibly jumps to the end and back; C#
            stores the same string, which means Blazor's diff finds nothing to
            write and leaves the selection alone.
        */
        apply(container, action, argument) {
            const textarea = backlogMarkdownSurface(container);
            if (!textarea) return null;

            const value = textarea.value ?? '';
            const start = textarea.selectionStart ?? value.length;
            const end = textarea.selectionEnd ?? start;

            let result;
            switch (action) {
                case 'bold': result = backlogWrapSelection(value, start, end, '**'); break;
                case 'italic': result = backlogWrapSelection(value, start, end, '*'); break;
                case 'strike': result = backlogWrapSelection(value, start, end, '~~'); break;
                case 'code': result = backlogWrapSelection(value, start, end, '`'); break;
                case 'heading': result = backlogPrefixLines(value, start, end, '# '); break;
                case 'quote': result = backlogPrefixLines(value, start, end, '> '); break;
                case 'bullet': result = backlogPrefixLines(value, start, end, '- '); break;
                case 'ordered': result = backlogPrefixLines(value, start, end, '1. '); break;
                case 'task': result = backlogPrefixLines(value, start, end, '- [ ] '); break;
                case 'link': {
                    const text = value.slice(start, end) || 'link text';
                    const url = argument || 'https://';
                    const replacement = `[${text}](${url})`;
                    result = {
                        value: value.slice(0, start) + replacement + value.slice(end),
                        // Land on the URL: the text was already chosen, the URL
                        // never is.
                        start: start + text.length + 3,
                        end: start + text.length + 3 + url.length
                    };
                    break;
                }
                default:
                    return null;
            }

            textarea.value = result.value;
            textarea.setSelectionRange(result.start, result.end);
            textarea.focus();

            return result.value;
        }
    };

    /*
        The live editor's edges: where a key or a click stops being the
        textarea's, or a control's, and becomes the document's.

        Blazor cannot decide either. Whether ArrowUp leaves the box depends on
        where the caret is, and a key can only be kept from the textarea by a
        handler that runs before the browser acts on it — a preventDefault bound
        to component state is one key late. Whether a click opens a block depends
        on what it landed on, and a Blazor click says nothing about that. So both
        are read here, at the moment they happen, and only the decision crosses
        to C#:

        - ArrowUp with the caret on the first line, ArrowDown on the last, no
          selection: the neighbouring block opens. At the first or last block
          nothing opens, and the caret goes where the key would have taken it.
        - Backspace at the very start, Delete at the very end: the box grows
          over the neighbour, so the next key removes the line break.
        - Escape: the block closes, and focus stays on it.
        - A click, Enter or Space on a rendered block opens it — on the block
          itself, never on a control inside it.
        - Ctrl+Z, Ctrl+Shift+Z and Ctrl+Y (Cmd on a Mac), in the box or on a
          focused block: the document's undo and redo, never the textarea's.

        Apart from those, a modified key is never taken — Shift extends a selection, and the
        others belong to the platform.

        Nothing here stops an event. Blazor, its router and every dismiss
        listener hear events on the document, so a stop on the way up is a stop
        for all of them, the control's own handler included. The block's handlers
        in C# stand down instead, for as long as this is watching — which is what
        `watch` returning true tells them.

        One listener on the editor rather than one on the textarea, because the
        textarea comes and goes with every block opened and a listener on it
        would go with it.
    */
    const backlogMarkdownLiveWatchers = new Map();

    // What a click or a key inside a rendered block belongs to when it lands on
    // one of these: the control, not the block. A table's scroll region takes a
    // tab stop too, but it is part of the table, so a bare tabindex is not here.
    const backlogMarkdownLiveControls = [
        'a[href]', 'button', 'input', 'select', 'textarea', 'summary', 'label', 'iframe',
        '[contenteditable]', '[role="button"]', '[role="checkbox"]', '[role="link"]',
        '[role="switch"]', '[role="tab"]', '[role="menuitem"]'
    ].join(', ');

    // How long a move may keep the box's keys before they are given back. A
    // move ends when its focus lands; this is only for one whose focus never
    // does — a render the circuit lost.
    const backlogMarkdownLiveMoveLimit = 1000;

    window.backlogMarkdownLive = {
        watch(root, dotnet, id) {
            if (!root || !dotnet) return false;

            this.unwatch(id);

            const isSource = (element) =>
                element instanceof HTMLTextAreaElement
                && element.classList.contains('markdown-live__input')
                && root.contains(element);

            const blockOf = (element) => {
                const block = element?.closest?.('[data-live-block]');
                return block && root.contains(block) ? block : null;
            };

            const onControl = (element, block) => {
                const control = element?.closest?.(backlogMarkdownLiveControls);
                return !!control && control !== block && block.contains(control);
            };

            const call = (method, ...args) =>
                dotnet.invokeMethodAsync(method, ...args).catch(() => undefined);

            /*
                A move is a call that puts the box somewhere else: a step, a join,
                a block opened, Escape, an undo or a redo. Until its render has
                landed and focus is in the new place, the box on screen is still
                the moved block's — so a key typed into it now would be raised as
                the moved block's text and spliced over the new block's lines. Its
                keys are kept from it until the move ends, and focus leaving it is
                not the reader leaving: the render took it away.

                Kept, not lost. A reader who presses ArrowDown and goes straight on
                typing means the text for the block below, so the printable keys
                and Enter are held, and when the move ends they go into the box it
                landed in, at the caret, as one input. When nothing moved — the
                call answered false, or the backstop ran out — they go back into
                the box they were typed in. A paste, a drop or an IME composition
                mid-move is still refused: it is not keys, and replaying it is not
                ours to do.
            */
            let moving = false;
            let moveTimer = 0;
            let held = '';
            let heldIn = null;

            const release = (into) => {
                const text = held;
                const from = heldIn;
                held = '';
                heldIn = null;
                if (!text) return;

                const box = [into, from, root.querySelector('textarea.markdown-live__input')].find(isSource);
                if (!box) return;

                box.setRangeText(text, box.selectionStart ?? 0, box.selectionEnd ?? 0, 'end');
                box.dispatchEvent(new Event('input', { bubbles: true }));
            };

            const settle = (into) => {
                clearTimeout(moveTimer);
                moving = false;
                release(into);
            };

            /*
                One move at a time. While one is in flight nothing starts another:
                the keys that would are held or dropped above, and a click is
                ignored below. So the buffer always belongs to the newest move,
                and only that move's own end lets it go — the focus its render
                asks for, its own false answer, or the backstop. A second move
                that released the buffer on its way in would write it into the
                old block's box, still on screen, and splice that block's text
                over the region the first move had already opened.

                `stay` is where the caret goes when nothing moved — where the key
                would have taken it in one textarea. It is applied before the held
                keys go back in, and measured on the box as it is then, so they
                land after it rather than where the caret stood before the key.
            */
            let generation = 0;

            const move = (method, args = [], stay = null) => {
                if (moving) return Promise.resolve(undefined);

                const mine = ++generation;
                moving = true;
                moveTimer = setTimeout(() => settle(), backlogMarkdownLiveMoveLimit);

                return call(method, ...args).then((changed) => {
                    if (changed !== true && moving && mine === generation) {
                        const box = [heldIn, root.querySelector('textarea.markdown-live__input')].find(isSource);
                        if (box && stay) stay(box);
                        settle();
                    }

                    return changed;
                });
            };

            const open = (block) => move('ActivateAsync', [Number(block.dataset.liveBlock)]);

            // Which history command a key is, if any: Ctrl+Z or Cmd+Z undoes,
            // Ctrl+Shift+Z, Cmd+Shift+Z and Ctrl+Y redo.
            const historyFor = (event) => {
                if (!(event.ctrlKey || event.metaKey) || event.altKey) return null;

                const key = event.key.toLowerCase();
                if (key === 'z') return event.shiftKey ? 'RedoAsync' : 'UndoAsync';
                if (key === 'y' && event.ctrlKey && !event.shiftKey) return 'RedoAsync';
                return null;
            };

            const onKeyDown = (event) => {
                if (event.defaultPrevented || event.isComposing) return;

                const target = event.target;
                const modified = event.altKey || event.ctrlKey || event.metaKey || event.shiftKey;
                const ours = isSource(target) || blockOf(target) === target;

                // The document's undo, from the box or from a focused block. The
                // textarea's own would take back only what was typed since the
                // box last opened, and never what a tick or another block did.
                const history = historyFor(event);
                if (history && ours) {
                    event.preventDefault();
                    if (!moving) move(history);
                    return;
                }

                if (moving && ours) {
                    event.preventDefault();

                    // AltGr reports Ctrl and Alt together on Windows, and is how
                    // half of Europe types @, { and €: a character, not a chord.
                    const altGraph = event.ctrlKey && event.altKey && !event.metaKey;
                    const printable = [...event.key].length === 1 && !event.metaKey && (altGraph || (!event.ctrlKey && !event.altKey));
                    if (printable || event.key === 'Enter') held += printable ? event.key : '\n';
                    else if (event.key === 'Backspace') held = [...held].slice(0, -1).join('');
                    if (isSource(target)) heldIn = target;
                    return;
                }

                if (!isSource(target)) {
                    const block = blockOf(target);
                    if (block === target && !modified && (event.key === 'Enter' || event.key === ' ')) {
                        // Space would scroll the page; on a block it opens it.
                        event.preventDefault();
                        open(block);
                    }
                    return;
                }

                if (modified) return;

                const value = target.value ?? '';
                const start = target.selectionStart ?? 0;
                const end = target.selectionEnd ?? start;
                const collapsed = start === end;

                switch (event.key) {
                    case 'ArrowUp': {
                        const firstLine = start === 0 || value.lastIndexOf('\n', start - 1) === -1;
                        if (!collapsed || !firstLine) return;

                        event.preventDefault();
                        move('StepAsync', [-1], (box) => box.setSelectionRange(0, 0));
                        return;
                    }

                    case 'ArrowDown': {
                        if (!collapsed || value.indexOf('\n', end) !== -1) return;

                        event.preventDefault();
                        move('StepAsync', [1], (box) => box.setSelectionRange(box.value.length, box.value.length));
                        return;
                    }

                    case 'Backspace':
                        if (!collapsed || start !== 0) return;
                        event.preventDefault();
                        move('JoinAsync', [-1]);
                        return;

                    case 'Delete':
                        if (!collapsed || end !== value.length) return;
                        event.preventDefault();
                        move('JoinAsync', [1]);
                        return;

                    case 'Escape':
                        event.preventDefault();
                        move('LeaveAsync');
                        return;

                    default:
                        return;
                }
            };

            // What the keys above cannot catch. The browser's own undo and redo —
            // the Edit menu, the context menu — are the document's too. A paste,
            // a drop or an IME composition arriving in the moved block's box
            // mid-move is refused.
            const onBeforeInput = (event) => {
                if (!isSource(event.target)) return;

                if (event.inputType === 'historyUndo' || event.inputType === 'historyRedo') {
                    event.preventDefault();
                    if (!moving) move(event.inputType === 'historyUndo' ? 'UndoAsync' : 'RedoAsync');
                    return;
                }

                if (moving) event.preventDefault();
            };

            // A click opens the block it landed in, unless it landed on a control
            // in it, or ended a drag that selected some of the block's text — the
            // reader was copying, not editing.
            // Never mid-move: the click would start a second move while the first
            // still holds keys for a box the reader has not seen yet. Ignored, not
            // queued — the index it carries is from a render the move is about to
            // replace — so a click in that window is one to make again.
            const onClick = (event) => {
                if (moving) return;
                if (event.defaultPrevented || event.button !== 0) return;

                const block = blockOf(event.target);
                if (!block || onControl(event.target, block)) return;

                const selection = window.getSelection?.();
                if (selection && !selection.isCollapsed && block.contains(selection.anchorNode)) return;

                open(block);
            };

            /*
                Focus leaving the editor closes the open block, from wherever in
                the editor it leaves — the box, or a rendered block Tab reached
                first. Read a turn later, when the browser has settled where focus
                went: a click on another block moves it to that block, inside the
                editor, and that block's click opens it.
            */
            const onFocusOut = () => {
                setTimeout(() => {
                    if (moving || !root.isConnected) return;
                    if (root.contains(document.activeElement)) return;

                    call('CloseAsync');
                }, 0);
            };

            /*
                Tab onto another rendered block closes the open one: the caret has
                left it, and the block it left is read again as what it
                now is. Only for keyboard focus — a press moves focus to the block
                too, on its way to the click that opens it, and the click already
                closes the open block first.
            */
            const onFocusIn = (event) => {
                if (moving) return;

                const block = blockOf(event.target);
                if (block === event.target && block.matches(':focus-visible')) call('CloseAsync');
            };

            root.addEventListener('keydown', onKeyDown);
            root.addEventListener('beforeinput', onBeforeInput);
            root.addEventListener('click', onClick);
            root.addEventListener('focusout', onFocusOut);
            root.addEventListener('focusin', onFocusIn);
            backlogMarkdownLiveWatchers.set(id, {
                settle,
                dispose: () => {
                    settle();
                    root.removeEventListener('keydown', onKeyDown);
                    root.removeEventListener('beforeinput', onBeforeInput);
                    root.removeEventListener('click', onClick);
                    root.removeEventListener('focusout', onFocusOut);
                    root.removeEventListener('focusin', onFocusIn);
                }
            });

            return true;
        },

        unwatch(id) {
            backlogMarkdownLiveWatchers.get(id)?.dispose();
            backlogMarkdownLiveWatchers.delete(id);
        },

        // Into the element `id` — the source box, with the caret at `caret`, or
        // a rendered block, or, given `task`, that many checkboxes into the block
        // — and the end of the move that put it there, for the editor `owner`:
        // the keys held during the move go in at the caret. Waited for a few
        // frames the way backlogFocus waits, because the element arrives with
        // the render that asked for it.
        focus(id, caret, owner, task) {
            const done = (into) => backlogMarkdownLiveWatchers.get(owner)?.settle(into);

            const attempt = (framesLeft) => {
                const element = document.getElementById(id);
                if (!element) {
                    if (framesLeft > 0) requestAnimationFrame(() => attempt(framesLeft - 1));
                    else done();
                    return;
                }

                // A tick's checkbox, drawn anew with its list: the block when the
                // checkbox is not there, so focus stays in the editor either way.
                const target = Number.isInteger(task)
                    ? element.querySelectorAll('button.md-check')[task] ?? element
                    : element;

                target.focus();

                if (target === element && typeof element.setSelectionRange === 'function') {
                    const length = (element.value ?? '').length;
                    const at = Math.max(0, Math.min(caret ?? length, length));
                    element.setSelectionRange(at, at);
                }

                done(element);
            };

            attempt(focusFrames);
        }
    };

    // The text the reader has selected inside `element`, or null when nothing is
    // selected or the selection starts outside it — the line a Brain note's
    // Create task takes as its title.
    window.backlogSelectedText = (element) => {
        const selection = window.getSelection?.();
        if (!element || !selection || selection.isCollapsed || selection.rangeCount === 0) return null;
        if (!element.contains(selection.anchorNode)) return null;

        const text = selection.toString();
        return text && text.trim().length > 0 ? text : null;
    };

    window.backlogClipboard = {
        copy: async (text) => {
            const value = text ?? '';

            if (navigator.clipboard && window.isSecureContext) {
                try {
                    await navigator.clipboard.writeText(value);
                    return true;
                } catch {
                    // Fall through to the legacy path.
                }
            }

            const staging = document.createElement('textarea');
            staging.value = value;
            // Off-screen rather than hidden: the selection has to be real, and
            // display:none elements cannot be selected.
            staging.setAttribute('readonly', '');
            staging.setAttribute('aria-hidden', 'true');
            staging.style.position = 'fixed';
            staging.style.top = '-1000px';
            staging.style.opacity = '0';
            document.body.appendChild(staging);

            try {
                staging.select();
                return document.execCommand('copy');
            } catch {
                return false;
            } finally {
                staging.remove();
            }
        },

        // The same copy carrying HTML beside the text, so a table pastes as a
        // table into PowerPoint or a mail and as tab-separated lines anywhere
        // else. ClipboardItem first; where the async clipboard refuses, a copy
        // event sets both formats on the legacy path, which a staged textarea
        // cannot — it would hand over the text alone.
        copyRich: async (html, text) => {
            const markup = html ?? '';
            const value = text ?? '';

            if (navigator.clipboard && window.isSecureContext && typeof ClipboardItem === 'function') {
                try {
                    await navigator.clipboard.write([new ClipboardItem({
                        'text/html': new Blob([markup], { type: 'text/html' }),
                        'text/plain': new Blob([value], { type: 'text/plain' })
                    })]);
                    return true;
                } catch {
                    // Fall through to the legacy path.
                }
            }

            const onCopy = (event) => {
                event.clipboardData.setData('text/html', markup);
                event.clipboardData.setData('text/plain', value);
                event.preventDefault();
            };

            // execCommand('copy') raises the copy event only with a selection to
            // copy, so one is staged off-screen as copy() does.
            const staging = document.createElement('textarea');
            staging.value = value || ' ';
            staging.setAttribute('readonly', '');
            staging.setAttribute('aria-hidden', 'true');
            staging.style.position = 'fixed';
            staging.style.top = '-1000px';
            staging.style.opacity = '0';
            document.body.appendChild(staging);
            document.addEventListener('copy', onCopy);

            try {
                staging.select();
                return document.execCommand('copy');
            } catch {
                return false;
            } finally {
                document.removeEventListener('copy', onCopy);
                staging.remove();
            }
        }
    };

    // Reordering a task row is a pointer gesture, not an HTML5 drag.
    //
    // Native drag was the obvious implementation and it is unusable in one of the
    // heads this library ships to. The desktop head renders these components in a
    // WebView2 hosted by WinUI3 (MAUI's BlazorWebView on Windows), and there the
    // native drag session is aborted by the platform about five milliseconds after
    // it opens: `dragstart` fires, `pointercancel` follows, `dragend` arrives
    // immediately, and no `dragover` or `drop` is ever delivered. Measured on the
    // running app over its WebView2 debugging port, ten gestures out of ten.
    //
    // That leaves nothing for a native-drag implementation to hook: the events that
    // say where the row is going never happen, and the pointer stream that could
    // have answered instead is cancelled by the drag that is about to die. Both
    // halves of the gesture have to come from pointer events, so the row is no
    // longer `draggable` at all and this drives the same C# state machine —
    // PointerDragStart, PointerDragOver, PointerDragEnd — that the drag events used
    // to. One implementation for every host, because a second one kept only for the
    // hosts where native drag happens to work would be a second one to get wrong.
    //
    // Here rather than in a host's own script, because TaskListView owns the whole
    // gesture: a host that had to supply this would be a host that has to know the
    // list reorders at all.
    //
    // Two gestures share it. A press on the row or on its grip and then a move
    // reorders the row; a press on the row's link handle and then a move makes the
    // row wait for whichever row it is dropped on. Which of the two it is comes
    // entirely from where the press landed and is fixed for the rest of the drag —
    // the reason for that is on `taskRowFromPoint`, and it is the one thing in here
    // not to redesign without reading it.
    //
    // It is the library's one pointer reorder, not the task list's alone. Any list can
    // take part without a line of script of its own: it registers under its
    // `data-list-owner` id through `backlogListReorder` — `taskListDrag` is the same
    // object, the name the task list and the board have always called — marks each
    // item `data-reorder-item="<id>"` with `data-draggable="true"`, and gives it a
    // `data-reorder-grip`. Such an item is picked up by its grip alone, by any pointer,
    // and drives the same four entry points a task row does — PointerDragStart,
    // PointerDragOver, PointerDragEnd, PointerDragCancel — with the threshold, the
    // click grace, the edge scroll and Escape it shares with them. The Goals board is
    // the first. A task row or card never wears these attributes, so nothing about its
    // gesture changes.
    //
    // What a drop on another item of the same owner means is the list's own, never
    // this script's: the hit test reports any `data-reorder-item` of the owner, draggable
    // or not. The Goals board uses that to carry a No goal row onto a goal card, which it
    // reads as an attach rather than a reorder — no second gesture, no line of script.
    const taskListRefs = new Map();

    window.backlogListReorder = {
        register(ownerId, dotNetRef) {
            taskListRefs.set(ownerId, dotNetRef);
        },
        unregister(ownerId) {
            taskListRefs.delete(ownerId);
        }
    };

    window.taskListDrag = window.backlogListReorder;

    // How far the pointer travels before a press becomes a drag. Without a
    // threshold every click on a row would open and close a drag, and a click is
    // how a row is selected — so the gesture has to prove it is a move first.
    const TASK_DRAG_THRESHOLD_PX = 4;

    // How long after a drag a click is swallowed. The pointerup that ends a drag is
    // followed by a click on whatever is under it, and that click would select a
    // row the reader was only dropping onto.
    const TASK_DRAG_CLICK_GRACE_MS = 300;

    // Everything inside a row that owns its own press. The row's title button is
    // deliberately absent: dragging a row by its title is the gesture people
    // actually make, and it stays a click when the pointer does not travel.
    //
    // The row's two handles — the grip and the link handle — are absent for the
    // opposite reason. They are nothing but press origins, so the press is always
    // the drag's; the pointerdown listener exempts them before it consults this.
    const TASK_DRAG_EXCLUDED =
        '.task-item__check, .task-item__edit, .task-item__delete, .task-item__copy,' +
        '.task-item__badges, .task-item__actions, .task-item__fold, .task-item__rename,' +
        // A board card's badge slot is the row's, on the row's terms: links to
        // follow, never a place to pick the card up from.
        '.task-card__badges,' +
        // Its copy button is the row's copy button: a press there copies.
        '.task-card__copy,' +
        // The whole gutter and not just the input inside it. The box is padded
        // out to a comfortable target, and a press landing on that padding would
        // start dragging the row a reader was trying to tick.
        '.task-item__gutter,' +
        // A tag that filters is a control, and a press on a control is a press on
        // that control. Only the button form is named: an inert tag is text on the
        // row like the title is, and text on the row is draggable.
        'button.tag-chip__label,' +
        // A web address in a title is followed by a click, so the press on it
        // is the address's: dragging the row from there would turn following a
        // link into moving the row a reader only meant to leave.
        '[data-title-url],' +
        'input, textarea, select, a[href]';

    let taskDrag = null;
    let taskDragClickBlockedUntil = 0;

    // `landed` is what the drop is waiting on — the PointerDragEnd call, whose
    // answer is the board with the card in its new place — and absent for every
    // way a gesture ends without one, which puts a lifted card back where it was.
    function endTaskDrag(landed) {
        // Before the drag is forgotten, because clearing the line needs to know
        // which list's overlay to clear. Every way a gesture can end comes through
        // here — dropped, cancelled, Escape, the window losing focus — so there is
        // one place the line has to be taken away and it is this one.
        taskLinkClear();
        dragScrollRelease(taskDrag);
        if (taskDrag) boardLiftSettle(taskDrag, landed);

        taskDrag = null;
    }

    // ----- The card in the reader's hand ----------------------------------
    //
    // A board drag lifts the card: a copy of it, `.task-card--lifted`, follows
    // the pointer while the card itself stays faded in its column, and the slot
    // in the column under the pointer opens to the card's height. On release the
    // copy glides into the card's new place — or back into its old one, when the
    // drop was refused, cancelled or made off the board — and goes. The task
    // list's drag shows the order a drop would make; a board's columns have no
    // order to preview, so what they show instead is the card on its way.
    //
    // Here, for the reason the link line is: a position per frame is geometry,
    // and a circuit round trip per frame would leave the card trailing the hand.
    // What the drop means is still TaskBoard's, read off the DOM it renders.
    //
    // The copy is on the document body rather than inside the board, because the
    // board's children are Blazor's to diff and a node it did not render is one
    // it can trip over. It is stripped of ids, test ids and its task id, and
    // hidden from assistive technology: it is a picture of the card, not a card.
    //
    // Under prefers-reduced-motion the copy still follows the pointer — that is
    // the reader's own hand, not an animation — but it is not tilted, the slot
    // does not grow, and on release the copy is simply taken away.
    function boardReducedMotion() {
        return !!window.matchMedia?.('(prefers-reduced-motion: reduce)').matches;
    }

    function boardLiftStart(drag) {
        const card = drag.row;
        const box = card.getBoundingClientRect();
        const copy = card.cloneNode(true);

        for (const node of [copy, ...copy.querySelectorAll('*')]) {
            node.removeAttribute('id');
            node.removeAttribute('data-testid');
            node.removeAttribute('tabindex');
        }

        copy.removeAttribute('data-task-id');
        copy.removeAttribute('data-draggable');
        copy.removeAttribute('aria-current');
        copy.removeAttribute('aria-label');
        copy.classList.remove('task-card--dragging', 'task-card--selected');
        copy.classList.add('task-card--lifted');
        copy.setAttribute('aria-hidden', 'true');
        copy.inert = true;
        copy.style.width = `${box.width}px`;

        drag.lift = {
            element: copy,
            offsetX: drag.startX - box.left,
            offsetY: drag.startY - box.top
        };

        boardLiftMove(drag);
        document.body.appendChild(copy);

        drag.sideways?.style.setProperty('--task-board-lift-height', `${box.height}px`);
    }

    function boardLiftMove(drag) {
        const lift = drag.lift;
        if (!lift) return;

        lift.element.style.setProperty('--lift-x', `${drag.x - lift.offsetX}px`);
        lift.element.style.setProperty('--lift-y', `${drag.y - lift.offsetY}px`);
    }

    // The card the copy settles onto: the task's card in the column it was
    // dropped on, when the drop put it there, else wherever the task's card is
    // now — the column it came from, for a drop that wrote nothing.
    function boardLandingCard(drag) {
        const board = drag.sideways;
        if (!board || !board.isConnected) return null;

        const id = CSS.escape(drag.taskId);
        const column = drag.lastOverId
            ? board.querySelector(`[data-board-column="${CSS.escape(drag.lastOverId)}"]`)
            : null;

        return column?.querySelector(`.task-card[data-task-id="${id}"]`)
            ?? board.querySelector(`.task-card[data-task-id="${id}"]`);
    }

    async function boardLiftSettle(drag, landed) {
        const lift = drag.lift;
        drag.lift = null;
        drag.sideways?.style.removeProperty('--task-board-lift-height');
        if (!lift) return;

        const copy = lift.element;

        if (boardReducedMotion()) {
            copy.remove();
            return;
        }

        // Never longer than a beat: a circuit that is reconnecting can leave the
        // call pending, and the copy must not hang over the board meanwhile.
        try {
            await Promise.race([landed, new Promise(resolve => setTimeout(resolve, 600))]);
        } catch {
            // The circuit is gone; settling onto whatever is left is still right.
        }

        // Two frames: the render that answers the drop lands after the call
        // returns, and the card has to be in its new column to be measured there.
        await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));

        const card = boardLandingCard(drag);
        if (!card) {
            copy.remove();
            return;
        }

        // Its column scrolls its own cards, so the card may have landed below
        // the column's fold; bring it into view so the copy settles somewhere
        // the reader can see.
        card.scrollIntoView({ block: 'nearest', inline: 'nearest' });

        const box = card.getBoundingClientRect();
        card.classList.add('task-card--landing');
        copy.classList.add('task-card--settling');
        copy.style.width = `${box.width}px`;
        copy.style.setProperty('--lift-x', `${box.left}px`);
        copy.style.setProperty('--lift-y', `${box.top}px`);

        let done = false;
        const finish = () => {
            if (done) return;
            done = true;
            copy.remove();
            card.classList.remove('task-card--landing');
        };

        copy.addEventListener('transitionend', finish, { once: true });
        // A transition that never runs — the copy already in place, a tab in the
        // background — sends no transitionend, and the card must not stay hidden.
        setTimeout(finish, 400);
    }

    // ----- Scrolling the list from its edges ------------------------------
    //
    // A row can only be dropped where the pointer can reach, and the pointer
    // cannot reach past the edge of the container the list scrolls in. So while
    // a drag is in flight and the pointer sits inside a band along that
    // container's top or bottom edge, the container is scrolled toward that
    // edge — faster the deeper into the band, and never faster than the cap.
    // `interaction-guidelines.md#autoscroll` asks for exactly this, at a bounded
    // speed.
    //
    // A frame loop rather than work done on pointermove, for the same reason the
    // link line is one: a reader who parks the pointer at the edge produces no
    // further events, and parking it there is precisely how they ask for the list
    // to keep going. The loop runs for the length of an active drag and costs one
    // rectangle a frame while the pointer is nowhere near an edge; it stops with
    // the gesture, through `endTaskDrag`, so every way a drag can end ends this
    // too.
    //
    // Scrolling moves the rows under a pointer that has not moved, so each frame
    // that scrolled asks again which row is under it and reports that on the same
    // terms a pointermove would — `taskReportOver`, which is the one path to C#
    // for that question. The preview and the armed row therefore follow the scroll
    // rather than freezing on the row that was under the pointer when it stopped.
    //
    // Nothing here is decorative, so there is no reduced-motion branch to take:
    // `accessibility.md` keeps autoscroll working under `prefers-reduced-motion`
    // and only forbids motion added on top of it, and none is.
    //
    // One loop for every pointer drag in the library, not one per gesture. The
    // month calendar's drag (further down, in the second half of this file) has
    // the same problem — a day scrolled out of view is a day it cannot drop on —
    // and two loops would be two sets of bands and caps to keep level. So the
    // loop serves whichever drag was handed to it, through `dragScrollFollow`
    // here and `window.backlogDragAutoscroll` for the calendar, and asks that drag
    // only for what any drag has: whether it is under way, where the pointer last
    // was, an element to find the scroller from, a sideways scroller if it has
    // one, and what to do once something moved under the pointer. One drag at a
    // time, since there is one pointer; handing it a second replaces the first.

    // How deep the band at each edge is, in px. Wide enough that a pointer aimed
    // at the last visible row lands in it without hunting for the edge itself.
    const TASK_DRAG_SCROLL_EDGE_PX = 48;

    // The fastest the list moves, in px per frame — reached only with the pointer
    // on the edge itself. Bounded because a list that flies past the row the
    // reader wanted is a list they have to drag back.
    const TASK_DRAG_SCROLL_MAX_PX = 14;

    let taskScrollFrame = 0;

    // The drag the loop is serving, or null. Its shape: `active`, `x`, `y`,
    // `anchor` (the element the vertical scroller is found from), `scroller`
    // (filled in on first use), `sideways` (an element that scrolls sideways, or
    // null) and `onScrolled()`.
    let dragScrollTarget = null;

    // Serve this drag from the next frame on, until it is released.
    function dragScrollFollow(drag) {
        dragScrollTarget = drag;
        taskScrollTick();
    }

    // Stop serving this drag. A different one is left alone: each gesture's end
    // releases only itself, so the end of one never stops the loop under another.
    function dragScrollRelease(drag) {
        if (!drag || dragScrollTarget !== drag) return;

        dragScrollTarget = null;
        taskScrollStop();
    }

    // The element that scrolls the list: the row's nearest ancestor that both
    // says it scrolls and currently has something to scroll. Found from the row
    // rather than named, because this library does not know which host pane the
    // list sits in — the desktop pane's body, the storybook page, a mobile
    // sheet — and a container that clips without scrolling is not one to move.
    // Nothing found means the document itself scrolls, or nothing does; the
    // scrolling element with the viewport as its box covers both, since a page
    // with nothing to scroll simply refuses the scrollTop.
    function taskScrollerFor(row) {
        for (let node = row.parentElement; node && node !== document.documentElement; node = node.parentElement) {
            const overflow = getComputedStyle(node).overflowY;
            if ((overflow === 'auto' || overflow === 'scroll') && node.scrollHeight > node.clientHeight) {
                return node;
            }
        }

        return document.scrollingElement ?? document.documentElement;
    }

    // The box the edge bands are measured against. The viewport for the document
    // — its own rect is the page, not the window — and the element's rect for
    // anything else.
    function taskScrollerBox(scroller) {
        return scroller === document.scrollingElement || scroller === document.documentElement
            ? { top: 0, bottom: window.innerHeight }
            : scroller.getBoundingClientRect();
    }

    // One sideways step of a drag's sideways scroller — a board's own, when a
    // card is being dragged on one; true when it moved.
    function taskSidewaysScrollStep(board, x) {
        if (!board || board.scrollWidth <= board.clientWidth) return false;

        const box = board.getBoundingClientRect();

        let ratio = 0;
        if (x < box.left + TASK_DRAG_SCROLL_EDGE_PX) {
            ratio = -Math.min(1, (box.left + TASK_DRAG_SCROLL_EDGE_PX - x) / TASK_DRAG_SCROLL_EDGE_PX);
        } else if (x > box.right - TASK_DRAG_SCROLL_EDGE_PX) {
            ratio = Math.min(1, (x - (box.right - TASK_DRAG_SCROLL_EDGE_PX)) / TASK_DRAG_SCROLL_EDGE_PX);
        }

        if (ratio === 0) return false;

        const before = board.scrollLeft;
        board.scrollLeft = before + Math.round(ratio * TASK_DRAG_SCROLL_MAX_PX);

        return board.scrollLeft !== before;
    }

    function taskScrollTick() {
        if (taskScrollFrame) return;

        taskScrollFrame = requestAnimationFrame(() => {
            taskScrollFrame = 0;
            taskScrollStep();
        });
    }

    function taskScrollStop() {
        if (taskScrollFrame) {
            cancelAnimationFrame(taskScrollFrame);
            taskScrollFrame = 0;
        }
    }

    function taskScrollStep() {
        const drag = dragScrollTarget;
        if (!drag || !drag.active) return;

        // Next frame first, ahead of every early return: the pointer can enter a
        // band without moving, because the rows scroll under it.
        taskScrollTick();

        // A drag that says where its vertical scroller is under the pointer asks
        // every frame — a board, whose columns each scroll their own cards — and
        // any other finds it once, from its anchor.
        const scroller = drag.scrollerAt?.(drag) ?? (drag.scroller ??= taskScrollerFor(drag.anchor));
        const box = taskScrollerBox(scroller);
        const y = drag.y;

        // How far into a band the pointer is, as a fraction — negative for the
        // top band, positive for the bottom, zero between them. Linear with depth
        // so that the edge of the band is a nudge and the edge of the container
        // is the cap; the cap is what keeps it bounded.
        let ratio = 0;
        if (y < box.top + TASK_DRAG_SCROLL_EDGE_PX) {
            ratio = -Math.min(1, (box.top + TASK_DRAG_SCROLL_EDGE_PX - y) / TASK_DRAG_SCROLL_EDGE_PX);
        } else if (y > box.bottom - TASK_DRAG_SCROLL_EDGE_PX) {
            ratio = Math.min(1, (y - (box.bottom - TASK_DRAG_SCROLL_EDGE_PX)) / TASK_DRAG_SCROLL_EDGE_PX);
        }

        // A board scrolls sideways as well: its columns run off the right of the
        // pane once the detail panel narrows it, and a column out of reach is a
        // drop the reader cannot make. The same bands and the same cap, along the
        // board's own left and right edges.
        const sideways = drag.sideways ? taskSidewaysScrollStep(drag.sideways, drag.x) : false;

        if (ratio === 0) {
            if (sideways) drag.onScrolled();
            return;
        }

        const before = scroller.scrollTop;
        scroller.scrollTop = before + Math.round(ratio * TASK_DRAG_SCROLL_MAX_PX);

        // At the end already, so nothing moved and nothing under the pointer
        // changed. Not a reason to stop the loop: the reader may come back.
        if (scroller.scrollTop === before && !sideways) return;

        drag.onScrolled();
    }

    // The calendar's drag lives in the second half of this file, outside this
    // scope, and borrows the loop through here rather than running its own.
    window.backlogDragAutoscroll = {
        follow: dragScrollFollow,
        release: dragScrollRelease
    };

    // Which row the pointer is over, and only that. What the drop is going to
    // mean was settled when the press landed — see `taskDrag.link` — so nothing
    // about where the pointer is now can change it, and this question has one
    // answer again.
    //
    // Do not put a mode question in here: a drop zone hit-tested per move makes
    // reorder and link oscillate as the preview reflows the list under the pointer.
    //
    // One caller, the pointermove that reports to C#. Anything else that needs to know
    // which row a link drag is about reads `--link-armed` off the DOM C# rendered, so
    // the line and the armed row cannot disagree. This is a hit test, not a source of meaning.
    function taskRowFromPoint(x, y) {
        const element = document.elementFromPoint(x, y);
        return element instanceof Element ? element.closest('.task-item[data-task-id]') : null;
    }

    // A generic list's answer to the same question: which `data-reorder-item` of the
    // list the drag started in the pointer is over, or null. A hit test and nothing
    // more; what a drop there means is the list's.
    function reorderItemFromPoint(x, y) {
        const element = document.elementFromPoint(x, y);
        const item = element instanceof Element ? element.closest('[data-reorder-item]') : null;

        return item && item.closest('[data-list-owner]')?.getAttribute('data-list-owner') === taskDrag.ownerId
            ? item.getAttribute('data-reorder-item')
            : null;
    }

    // The board's answer to the same question: which column the pointer is over.
    // A hit test and nothing more, on the same terms as the row's above — what a
    // drop on that column would mean is TaskBoard's to say.
    function taskBoardColumnFromPoint(x, y) {
        const element = document.elementFromPoint(x, y);
        const column = element instanceof Element ? element.closest('[data-board-column]') : null;

        // Only a column of the board the card was picked up on: two boards on one
        // page are two drags' worth of columns, and only one is this drag's.
        return column && column.closest('[data-list-owner]')?.getAttribute('data-list-owner') === taskDrag.ownerId
            ? column.getAttribute('data-board-column')
            : null;
    }

    // ----- The line a link drag draws ---------------------------------------
    //
    // From the handle the row was picked up by to wherever the pointer is, so that
    // the gesture looks like drawing a dependency rather than only tinting two
    // rows.
    //
    // Here rather than in C# because it is a per-frame value. The row under the
    // pointer already costs one circuit round trip each time it changes, which is
    // a handful for a whole gesture; a curve following the cursor would cost one
    // per frame on top of that, and on a remote circuit the line would trail the
    // hand by however far the round trip is.
    //
    // So the split is: geometry is this file's, meaning is C#'s. Both halves of
    // the meaning — which row the line ends on, and what a drop on it would do —
    // are read off the classes C# has already put on the rows: `--link-armed` for
    // the row the drop will land on, `--link-target` or `--link-refused` for
    // whether it will be written, from `TaskListView.RefusalFor`. Neither is
    // worked out again here. "Which row is this drop about" and "may these two
    // rows be linked" each have one implementation, so the line cannot point at a
    // row the drop will ignore, and cannot offer a link the drop then refuses —
    // which would be the worst versions of this available.
    //
    // What it draws into is rendered by TaskListView, keyed by the same list id
    // the drag callbacks are, and exists only while a link drag is in flight.
    // Four attributes and a class; no element is created or destroyed here, so
    // there is nothing to leak and nothing to tear down.

    // The endpoint mark's radius, in px. The only size in here, and not a token
    // because it is this mark's geometry rather than a step on a scale.
    const TASK_LINK_DOT_R = 4;

    let taskLinkFrame = 0;
    let taskLinkX = 0;
    let taskLinkY = 0;

    // Where the pointer is, which is the only thing a move event has to say about
    // the line now. The frame loop below does the drawing.
    function taskLinkQueue(x, y) {
        taskLinkX = x;
        taskLinkY = y;
        taskLinkTick();
    }

    // One paint per frame for as long as a link drag lasts — a loop rather than a
    // repaint per pointermove, and that is a correctness requirement rather than a
    // flourish. The row the line snaps to is published by C#, so it changes on a
    // render and not on an input event: a reader who crosses into a row and then
    // holds still produces no further pointermove, and a line repainted only on
    // one would still be reaching for the cursor while the row under it had
    // already lit up. That disagreement is the defect this loop exists to close,
    // so the line asks again every frame instead of waiting to be told.
    //
    // It coalesces — a fast mouse delivers several moves inside one frame, and each
    // of them would otherwise measure the handle and rewrite a curve nobody sees. The
    // loop costs no round trips: it reads DOM C# has already rendered. A frame with
    // no overlay yet simply draws nothing and comes back.
    //
    // It stops with the gesture. `taskLinkClear` cancels the pending frame, and a
    // draw that runs once the drag has gone finds nothing to draw and schedules
    // nothing further.
    function taskLinkTick() {
        if (taskLinkFrame) return;

        taskLinkFrame = requestAnimationFrame(() => {
            taskLinkFrame = 0;
            taskLinkDraw();
        });
    }

    // The overlay for the list this drag belongs to. By list id rather than by
    // "the one on the page": two lists can be showing the same tasks, and the line
    // belongs to the one whose handle was pressed.
    function taskLinkOverlay() {
        return taskDrag && taskDrag.ownerId
            ? document.querySelector(`svg.task-list__link-line[data-link-line="${taskDrag.ownerId}"]`)
            : null;
    }

    // Taking the line away, here rather than by waiting for the render that
    // removes the overlay. A circuit that has gone away never sends that render,
    // and a line still drawn across the page with no drag behind it is the one
    // outcome this must not have.
    function taskLinkClear() {
        if (taskLinkFrame) {
            cancelAnimationFrame(taskLinkFrame);
            taskLinkFrame = 0;
        }

        const overlay = taskLinkOverlay();
        if (!overlay) return;

        overlay.classList.remove('task-list__link-line--valid', 'task-list__link-line--refused');
        overlay.querySelector('.task-list__link-line-path')?.setAttribute('d', '');
        overlay.querySelector('.task-list__link-line-dot')?.setAttribute('r', '0');
    }

    function taskLinkDraw() {
        if (!taskDrag || !taskDrag.link || !taskDrag.active) return;

        // Whatever this frame ends up drawing, there is a frame after it: the
        // answer can change with the pointer standing still. Asked for here, ahead
        // of everything that can return early, so that no missing element can end
        // the loop while the drag is still in flight.
        taskLinkTick();

        // A render behind the press that started the drag, so the first frame or
        // two of every link drag genuinely has nowhere to draw. There will be a
        // frame that has one, and a drag that never gets one — a list with no
        // OnLink, whose PointerLinkStart is dropped — draws nothing for the length
        // of the gesture and stops with it.
        const overlay = taskLinkOverlay();
        if (!overlay) return;

        const path = overlay.querySelector('.task-list__link-line-path');
        const dot = overlay.querySelector('.task-list__link-line-dot');
        if (!path || !dot) return;

        // The overlay's own box, which turns viewport coordinates into the svg's
        // user units. Measured rather than assumed to be the viewport: `position:
        // fixed` is relative to the viewport only until some ancestor has a
        // transform, and subtracting the box is right either way.
        const box = overlay.getBoundingClientRect();

        // The handle, found through the row rather than by id: the rows are keyed,
        // so the row element survives the re-renders a drag causes, and a task id
        // is the host's string rather than something to build a selector out of. A
        // row whose handle has gone falls back to the row, which is where it was.
        const handle = taskDrag.row.querySelector('.task-item__link') ?? taskDrag.row;
        const from = handle.getBoundingClientRect();

        const startX = from.left + from.width / 2 - box.left;
        const startY = from.top + from.height / 2 - box.top;

        // Where the line ends: the row C# has armed, and never a row this file
        // worked out for itself.
        //
        // This hit-tested the pointer here and skipped the dragged row, which is
        // the rule `DragOver` follows — one rule with two implementations, and they
        // disagreed the moment either side went stale. A reader could hold a row's
        // handle, cross a second row in transit, come back and release on the row
        // in their hand, and the line went quiet while the second row stayed lit,
        // because C# was still holding the last row it had been told about. The
        // line moves with the hand, so the line is what the reader believes — and
        // the drop wrote the row the line had already stopped pointing at.
        //
        // Reading the class instead makes the snapped row and the row the drop
        // lands on the same row by construction: `task-item--link-armed` is worn by
        // exactly the row `TaskListView._over` names. A quiet line is a drop that
        // writes nothing; a snapped line is a drop that writes the link it is
        // pointing at. There is no third possibility to get wrong.
        //
        // This is the second defect in this feature caused by re-deriving meaning
        // from where the pointer is — the first is on `taskRowFromPoint`, which
        // was a mode question asked of the pointer, and this was a target question
        // asked of it. Both times two answers existed and the reader saw whichever
        // one the release frame happened to hold. Pointer position is this file's
        // for one purpose only: the line's free end while it is snapped to nothing.
        //
        // Scoped to this drag's list, because two lists can be showing the same
        // tasks and only one of them is being dragged in.
        const snap = document.querySelector(
            `[data-list-owner="${taskDrag.ownerId}"] .task-item--link-armed`);

        // The whole of the legality question, asked of the row rather than
        // answered again here. A row wearing neither class — the frame before the
        // round trip lands, or a row in some other list — leaves the line quiet,
        // which is honest: nothing has said yet that a drop there would do
        // anything.
        overlay.classList.toggle(
            'task-list__link-line--valid',
            !!snap && snap.classList.contains('task-item--link-target'));

        overlay.classList.toggle(
            'task-list__link-line--refused',
            !!snap && snap.classList.contains('task-item--link-refused'));

        let endX = taskLinkX - box.left;
        let endY = taskLinkY - box.top;

        if (snap) {
            const to = snap.getBoundingClientRect();

            // The row's centre, so the line arrives at the row rather than at the
            // pixel the pointer happens to be on: crossing a row anywhere gives the
            // reader the same picture of what they are aiming at. The centre rather
            // than an edge because the target of a link is the whole row — an edge
            // reads as a position in the list, which is what the other drop means —
            // and because a centre needs no answer to which edge leads, so a row
            // that reads right-to-left needs no special case.
            endX = to.left + to.width / 2 - box.left;
            endY = to.top + to.height / 2 - box.top;
        }

        // A cubic with horizontal control points: it leaves the handle sideways and
        // arrives at the row sideways, which is what makes it read as a cable
        // between two rows rather than as an arrow at one of them.
        const midX = (startX + endX) / 2;

        path.setAttribute('d', `M ${startX} ${startY} C ${midX} ${startY}, ${midX} ${endY}, ${endX} ${endY}`);

        // The dot marks a row the line has snapped to and nothing else: off a row
        // the end of the line is the cursor, and the cursor does not need a second
        // mark drawn under it.
        dot.setAttribute('cx', String(endX));
        dot.setAttribute('cy', String(endY));
        dot.setAttribute('r', snap ? String(TASK_LINK_DOT_R) : '0');
    }

    // A web address drawn inside a control — a task title is the button that
    // opens its row, so the address in it cannot be an anchor — is opened from
    // here when a pointer clicks it (TaskTitleText draws it with data-title-url).
    // TASK_DRAG_EXCLUDED above keeps the press on it from starting a drag.
    //
    // A native listener and not a call from .NET, because a browser lets a page
    // open a window only while the click that asked for it is still running: a
    // round trip through a Blazor Server circuit first can outlast that, and the
    // popup blocker drops the window without a word. A new window is the request
    // every host already routes the way it routes an `<a target="_blank">`: a
    // browser opens a tab, and the desktop head's WebView hands it to the system
    // browser.
    //
    // Opening is all this does. Keeping the row, the card and the rename button
    // from hearing the click is Blazor's `@onclick:stopPropagation` on the span,
    // which ends Blazor's own walk; the native event still reaches this listener.
    // The scheme is checked again here, whatever drew the attribute, because what
    // it opens is a window.
    document.addEventListener('click', (event) => {
        if (event.button !== 0) return;

        const span = event.target instanceof Element ? event.target.closest('[data-title-url]') : null;
        if (!span) return;

        const url = span.getAttribute('data-title-url');
        if (!url || !/^https?:\/\//i.test(url)) return;

        window.open(url, '_blank', 'noopener,noreferrer');
    });

    // A right-click on a row asks for its menu, and asking must not move the
    // focus. The browser's default for a mousedown is to focus the nearest
    // focusable thing under the pointer — the row's own Open button — which is a
    // focusout from wherever the reader was, and a host that closes a pane when
    // the focus leaves it (the desktop pane's open entry) would close it on the
    // way to a menu that is very likely about that entry. The default is refused
    // here, at the press, because by the time the contextmenu event arrives the
    // host has already been told the focus left. A text field keeps its press:
    // its own menu, with Paste on it, is the one a right-click there wants.
    document.addEventListener('mousedown', (event) => {
        if (event.button !== 2) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.closest('.task-item[data-task-id]')) return;
        if (target.closest('input, textarea, [contenteditable="true"]')) return;

        event.preventDefault();
    });

    document.addEventListener('pointerdown', (event) => {
        // The primary button only. A right-click opens a menu and a middle-click is
        // not a gesture this list claims.
        if (event.button !== 0 || !event.isPrimary) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target) return;

        // A generic list's item, by its grip — see the note on `backlogListReorder`. Its
        // own branch, ahead of everything the task rows ask, so a task row's press is
        // decided by the task rows' own rules alone.
        const reorderGrip = target.closest('[data-reorder-grip]');
        if (reorderGrip) {
            const item = reorderGrip.closest('[data-reorder-item][data-draggable="true"]');
            const itemOwner = item?.closest('[data-list-owner]')?.getAttribute('data-list-owner');
            const itemRef = itemOwner ? taskListRefs.get(itemOwner) ?? null : null;
            const itemId = item?.getAttribute('data-reorder-item');
            if (!item || !itemRef || !itemId) return;

            taskDrag = {
                ref: itemRef,
                taskId: itemId,
                ownerId: itemOwner,
                row: item,
                startX: event.clientX,
                startY: event.clientY,
                pointerId: event.pointerId,
                active: false,
                link: false,
                board: false,
                // What it is over is an item of its own list — see `taskReportOver`.
                item: true,
                lastOverId: null,
                x: event.clientX,
                y: event.clientY,
                scroller: null,
                anchor: item,
                sideways: null,
                scrollerAt: null,
                onScrolled: () => {
                    if (taskDrag) taskReportOver(taskDrag.x, taskDrag.y);
                },
                lift: null
            };
            return;
        }

        // Which of the two gestures this press is starting, decided here and
        // recorded for the rest of it. The link handle is its own element on the
        // row, so "where did the press land" is the whole of the question.
        const onLinkHandle = !!target.closest('.task-item__link');
        const onGrip = !onLinkHandle && !!target.closest('.task-item__grip');

        // A link drag starts from a handle the row carries whether or not the list
        // reorders at all — a list whose order is not the reader's to choose can
        // still be a list whose chain is. A reorder drag needs a row that can be
        // picked up, which is what data-draggable says.
        //
        // A board card is picked up on the same terms as a row — TaskBoard says
        // which cards may move with the same attribute — and the same rules
        // follow it: its controls keep their press, and a finger scrolls the
        // board rather than taking a card, since a card has no grip to start from.
        const row = onLinkHandle
            ? target.closest('.task-item[data-task-id]')
            : target.closest('.task-item[data-draggable="true"], .task-card[data-draggable="true"]');
        if (!row) return;

        // A control inside the row keeps its own press, unless the press is on one
        // of the row's handles — they are nothing but handles and sit inside the
        // row with the controls.
        if (!onGrip && !onLinkHandle && target.closest(TASK_DRAG_EXCLUDED)) return;

        // Touch and pen drag from a handle only. A finger pressing anywhere else on
        // a row is how the list is scrolled, and taking that over would make a long
        // list unreadable to get a row moved. The link handle is a press origin on
        // the same terms as the grip, so it is the second place a finger may start.
        if (event.pointerType !== 'mouse' && !onGrip && !onLinkHandle) return;

        const ownerId = row.closest('[data-list-owner]')?.getAttribute('data-list-owner');
        const ref = ownerId ? taskListRefs.get(ownerId) ?? null : null;
        const taskId = row.getAttribute('data-task-id');
        if (!ref || !taskId) return;

        taskDrag = {
            ref,
            taskId,
            // Which list, and which element. Both are for the line a link drag
            // draws: the overlay is found by the list id, and the handle it starts
            // from is found inside this row rather than by a selector built out of
            // a task id the host minted.
            ownerId,
            row,
            startX: event.clientX,
            startY: event.clientY,
            pointerId: event.pointerId,
            active: false,
            // What the gesture is. Written once, from where the press landed, and
            // read but never written for the rest of the drag: the mode is not
            // something the pointer's later travels get a vote on.
            link: onLinkHandle,
            // A card on a board rather than a row in a list: what it is over is a
            // column, not a row — see `taskReportOver`.
            board: row.classList.contains('task-card'),
            lastOverId: null,
            // Where the pointer last was, for the frames between events: the
            // edge scroll reads them while the pointer holds still. The scroller
            // is looked up on first use rather than here, because a press that
            // never becomes a drag should not pay for a walk up the tree.
            x: event.clientX,
            y: event.clientY,
            scroller: null,
            // What the edge-scroll loop asks of any drag it serves — see
            // `dragScrollTarget`. A board scrolls sideways as well as down.
            anchor: row,
            sideways: row.classList.contains('task-card') ? row.closest('.task-board') : null,
            // A board's columns each scroll their own cards, so the scroller to
            // move is the one under the pointer, not the one the card came from.
            scrollerAt: row.classList.contains('task-card') ? boardScrollerAt : null,
            onScrolled: () => {
                if (taskDrag) taskReportOver(taskDrag.x, taskDrag.y);
            },
            // The lifted copy of a board card, once the press is a drag.
            lift: null
        };
    });

    // The vertical scroller under the pointer during a board drag: the card stack
    // of the column there, when it has cards to scroll, and otherwise whatever
    // the board itself sits in — a board in a box with no height is scrolled by
    // that box, and its columns never scroll.
    function boardScrollerAt(drag) {
        if (!drag.sideways) return null;

        const element = document.elementFromPoint(drag.x, drag.y);
        const column = element instanceof Element ? element.closest('[data-board-column]') : null;
        const cards = column && drag.sideways.contains(column) ? column.querySelector('.task-board__cards') : null;

        if (cards && cards.scrollHeight > cards.clientHeight) return cards;

        return drag.boardScroller ??= taskScrollerFor(drag.sideways);
    }

    // Which row the pointer is over, reported to C# only when the answer changes.
    // A pointer crossing a list produces a move event per frame, and each one is
    // a round trip to C# — the row under the pointer is what the drop needs, not
    // how often it was asked. Two callers: the pointermove below, and the frame
    // loop that scrolls the list from its edges, since scrolling changes the
    // answer without a move. One function so that the memo is one memo — a
    // second copy of it would let the two report the same row twice, or let one
    // miss a change the other had already swallowed.
    //
    // Null is one of the answers, and reporting it is the whole point: silence
    // would leave C# holding the last row crossed, and a link released over empty
    // space would write a dependency on it. So "over no
    // row" is a value here rather than the absence of one, and the memo
    // stores it like any other — leaving a list reports once, coming back
    // reports once, and holding still off it reports nothing at all.
    //
    // Nullable through the existing call rather than a second `PointerDragOut`
    // one, because "which row is the pointer over" is one question with one
    // answer and one place it is answered. A second entry point would be a
    // second thing to keep in step with this one, and — worse — would let a
    // cached script report entering a row while never reporting leaving one.
    // A script that never sends null still reports every row it enters.
    //
    // The dragged row is still reported by id. C# knows which row it handed
    // out and turns it into "no target" itself, so the rule that a link cannot
    // land on its own payload has one owner — see `TaskListView.DragOver`.
    //
    // A board drag asks the same question of columns: which `data-board-column`
    // the pointer is over, or null off every column. Which columns would take the
    // card is TaskBoard's to say, on the same split the link line keeps —
    // geometry here, meaning in C#.
    function taskReportOver(x, y) {
        const overId = taskDrag.item
            ? reorderItemFromPoint(x, y)
            : taskDrag.board
                ? taskBoardColumnFromPoint(x, y)
                : taskRowFromPoint(x, y)?.getAttribute('data-task-id') ?? null;
        if (overId === taskDrag.lastOverId) return;

        taskDrag.lastOverId = overId;
        taskDrag.ref.invokeMethodAsync('PointerDragOver', overId).catch(() => {
        });
    }

    document.addEventListener('pointermove', (event) => {
        if (!taskDrag || event.pointerId !== taskDrag.pointerId) return;

        taskDrag.x = event.clientX;
        taskDrag.y = event.clientY;

        if (!taskDrag.active) {
            const travelled = Math.hypot(event.clientX - taskDrag.startX, event.clientY - taskDrag.startY);
            if (travelled < TASK_DRAG_THRESHOLD_PX) return;

            taskDrag.active = true;

            // A card's travel before the board refuses a selection — the
            // round trip that marks it dragging — has already started one across
            // the cards it crossed. A row's title is one line and its list paints
            // little; a card is a block of text, so the start is taken back here.
            if (taskDrag.board) window.getSelection()?.removeAllRanges();

            // A card leaves the board's surface for the reader's hand.
            if (taskDrag.board) boardLiftStart(taskDrag);

            // From here until the gesture ends, the list scrolls itself when the
            // pointer nears an edge. Started with the drag rather than on entering
            // a band, so that the rows scrolling under a still pointer are seen.
            dragScrollFollow(taskDrag);

            // Two entry points rather than one with a mode argument, so the mode
            // is structural: there is no way to start a link drag except by having
            // pressed the link handle, and no way for anything later in the
            // gesture to change its mind. It also degrades the right way — a stale
            // copy of this script simply never links, rather than failing the
            // invoke and taking reordering down with it.
            const start = taskDrag.link ? 'PointerLinkStart' : 'PointerDragStart';

            taskDrag.ref.invokeMethodAsync(start, taskDrag.taskId).catch(() => {
                // The circuit can already be gone (navigation, disposal).
                endTaskDrag();
            });
        }

        // The line, if this drag is drawing one. The line follows the pointer
        // within a row as well as between them, so it is queued whether or not
        // the row under the pointer has changed.
        if (taskDrag.link) taskLinkQueue(event.clientX, event.clientY);

        boardLiftMove(taskDrag);

        taskReportOver(event.clientX, event.clientY);
    });

    document.addEventListener('pointerup', (event) => {
        if (!taskDrag || event.pointerId !== taskDrag.pointerId) return;

        const { ref, active } = taskDrag;

        // Never travelled, so it was a click: the row keeps it, and nothing was
        // started that needs settling.
        if (!active) {
            endTaskDrag();
            return;
        }

        taskDragClickBlockedUntil = performance.now() + TASK_DRAG_CLICK_GRACE_MS;

        // The drop's answer is what a lifted card settles onto, so the call is
        // made first and handed to the end of the gesture.
        const landed = ref.invokeMethodAsync('PointerDragEnd').catch(() => {
        });

        endTaskDrag(landed);
    });

    // The gesture was taken away rather than finished — the platform cancelling the
    // pointer, or the window losing it. The row goes back where it was, because a
    // drag nobody released is not a drop.
    const cancelTaskDrag = () => {
        if (!taskDrag) return;

        const { ref, active } = taskDrag;
        endTaskDrag();

        if (active) {
            ref.invokeMethodAsync('PointerDragCancel').catch(() => {
            });
        }
    };

    document.addEventListener('pointercancel', cancelTaskDrag);
    window.addEventListener('blur', cancelTaskDrag);

    // Escape abandons a drag in flight, the way it abandons every other thing in
    // this product that can be put down.
    //
    // A drag can be in flight while the caret sits in one of the list's two text
    // fields, and those fields contain the key: a rename and the composer stop
    // keydown so that a host's Escape is never the same press as abandoning a
    // title (see TaskItem.OnRenameKeyAsync). That containment does not reach this
    // listener. Blazor's :stopPropagation ends Blazor's own walk to the @onkeydown
    // handlers above the field; it never calls the event's stopPropagation, the
    // way :preventDefault does call its opposite number. A document listener is
    // not on that walk, so it hears the key in either phase.
    //
    // Capture, then, because running before the rest is the right place for a
    // gesture's way out — not because the bubble would miss it.
    document.addEventListener(
        'keydown',
        (event) => {
            if (event.key === 'Escape') cancelTaskDrag();
        },
        true
    );

    // The click that follows the pointerup that ended a drag. It would land on the
    // row the drop was aimed at and select it, which is a second thing happening
    // because of one gesture.
    document.addEventListener(
        'click',
        (event) => {
            if (performance.now() >= taskDragClickBlockedUntil) return;

            taskDragClickBlockedUntil = 0;
            event.preventDefault();
            event.stopPropagation();
        },
        true
    );

    // The keys the tag picker takes for itself. Up/Down walk its list and would
    // otherwise scroll whatever the popup sits in; Enter takes an option and would
    // otherwise submit a surrounding form; Escape closes the list. Whether a key
    // keeps its default has to be decided synchronously, at the keydown, and the
    // server cannot do that: by the time TagMultiSelect's handler has run and
    // rendered anything back, the default has already happened. Its old
    // `@onkeydown:preventDefault` flag proved exactly that — rendered after the
    // handler, it applied to the key *after* the one that set it, so the arrow was
    // never stopped and the letter typed next was eaten. So the decision lives
    // here, by class, on every picker at once — and on Combobox's input, whose keys
    // are the same four for the same reasons. The same reasoning as
    // backlogGuardTab above, minus the id: a picker's input is never re-minted.
    //
    // Only the default is refused. The event keeps bubbling: TasksPane's bulk bar
    // builds on exactly that — the picker prevents Escape's default and lets it
    // propagate, and the pane draws its own boundary around the group — so a
    // stopPropagation here would quietly change a contract a host has already
    // written its keyboard handling against.
    const TAG_SELECT_SWALLOWED_KEYS = new Set(['ArrowDown', 'ArrowUp', 'Enter', 'Escape']);

    document.addEventListener('keydown', (event) => {
        if (!TAG_SELECT_SWALLOWED_KEYS.has(event.key)) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('.tag-select__input, .combobox__input')) return;

        event.preventDefault();
    });

    // The keys the single-select rows take for themselves: MenuList's items and
    // the compare surface's ChangeScopePicker and ChangedFileList rows. Up/Down,
    // Home and End move the cursor and would otherwise scroll the page; Enter and
    // Space select from the keydown handler and would otherwise fire the button's
    // click as a second selection. The same reasoning as the tag picker's keys
    // above: an `@onkeydown:preventDefault` flag armed from a handler applies to
    // the key after the one that set it. And
    // the same contract: only the default is refused, the event keeps bubbling to
    // the hosts — ContextMenu, the Inbox bars — that listen above the list.
    const ROW_SWALLOWED_KEYS = new Set(['ArrowDown', 'ArrowUp', 'Home', 'End', ' ', 'Enter']);

    document.addEventListener('keydown', (event) => {
        if (!ROW_SWALLOWED_KEYS.has(event.key)) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('.changed-file, .change-scope__row, .menu-list__item')) return;

        event.preventDefault();
    });

    // The keys a graph atlas's index takes for itself. The arrows, Home and End
    // move to another row and would otherwise scroll the index, which scrolls
    // itself; Space chooses the row and would otherwise scroll it by a screen.
    // The same reasoning and contract as the row keys above: refused at the
    // keydown because a state-bound `@onkeydown:preventDefault` is one key late,
    // only the default, and the event keeps bubbling — to the index's own handler
    // and to the hosts above it. Enter has no default on a row and is left alone.
    const GRAPH_ATLAS_INDEX_SWALLOWED_KEYS = new Set(['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Home', 'End', ' ']);

    document.addEventListener('keydown', (event) => {
        if (!GRAPH_ATLAS_INDEX_SWALLOWED_KEYS.has(event.key)) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('[role="listbox"] > .graph-atlas-index__option')) return;

        event.preventDefault();
    });

    // The keys a RadioGroup choice moves the selection with. Without this they
    // also scroll the nearest scroll container — End checks the last choice and
    // throws the container to its bottom. The same reasoning and contract as
    // the row keys above: refused at the keydown because a state-bound
    // `@onkeydown:preventDefault` is one key late, only the default, the event
    // keeps bubbling. Matched on role rather than class, because a host replaces
    // the group's classes through its hooks. Space and Enter are left alone: a
    // choice is a button, and its native click is what checks it.
    const RADIO_SWALLOWED_KEYS = new Set(['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Home', 'End']);

    document.addEventListener('keydown', (event) => {
        if (!RADIO_SWALLOWED_KEYS.has(event.key)) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('[role="radiogroup"] > [role="radio"]')) return;

        event.preventDefault();
    });

    // The arrows on the devbook sync direction's picker. Each one states a
    // direction from the keydown; left alone it would also scroll the pane the
    // picker sits in. The same reasoning and contract as the radio keys above:
    // refused at the keydown because a state-bound `@onkeydown:preventDefault` is
    // one key late, only the default, the event keeps bubbling. Matched on the
    // picker's marker, so its menu — rendered beside it, not inside — keeps the row
    // keys' own refusal. A key held with a modifier is not the picker's: Alt+Left
    // is the browser's Back.
    const ARROW_PAD_SWALLOWED_KEYS = new Set(['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight']);

    document.addEventListener('keydown', (event) => {
        if (!ARROW_PAD_SWALLOWED_KEYS.has(event.key)) return;
        if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('[data-arrow-pad] > button')) return;

        event.preventDefault();
    });

    // The keys a Tabs strip moves between its tabs with. A strip narrower than its
    // tabs scrolls, and left alone each arrow would also scroll it 40 px — not as
    // far as the tab it moved to, so the last tab stayed cut off — and End would
    // throw it to its end. The same reasoning and contract as the radio keys above:
    // refused at the keydown because a state-bound `@onkeydown:preventDefault` is
    // one key late, only the default, the event keeps bubbling to Tabs' handler.
    // Matched on the strip's marker, because a host replaces its classes. A key
    // held with a modifier is not the strip's: Alt+Left is the browser's Back.
    const TABS_SWALLOWED_KEYS = new Set(['ArrowLeft', 'ArrowRight', 'Home', 'End']);
    const ROVING_TAB = '[data-roving-tabs] > [role="tab"]';

    document.addEventListener('keydown', (event) => {
        if (!TABS_SWALLOWED_KEYS.has(event.key)) return;
        if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches(ROVING_TAB)) return;

        event.preventDefault();
    });

    // A roving group of buttons: an element marked `data-roving-buttons` whose
    // direct-child buttons are one tab stop, the keys moving it among them. The
    // contract, for any host:
    //   - the host renders the group's starting stop (tabindex="0" on one button,
    //     "-1" on the rest) and keeps writing the same values on every render, so a
    //     re-render never takes back a stop moved here;
    //   - the arrows step and wrap, Home and End go to either end, a disabled button
    //     is skipped, and the button reached becomes the only tabindex="0" and takes
    //     the focus — here, synchronously, because a server handler sees each key
    //     with the stop as it was when the key left and drops quick presses;
    //   - each key's default is refused, so the arrows do not scroll the page and
    //     Home and End do not throw it to an end; Enter and Space are left to the
    //     button's own click; a key held with a modifier is not the group's;
    //   - a group left with no enabled stop — its stop button removed or disabled by
    //     a re-render — gets its first enabled button back as the stop, and one left
    //     with two keeps the focused one, else the first.
    // The Technology Clusters map is one host: each cluster is a group of its
    // open-layer button and its dots.
    const ROVING_BUTTONS_GROUP = '[data-roving-buttons]';
    const ROVING_BUTTONS_KEYS = new Set(['ArrowDown', 'ArrowUp', 'ArrowLeft', 'ArrowRight', 'Home', 'End']);

    const rovingButtons = group => Array.from(group.children)
        .filter(child => child.matches('button') && !child.disabled);

    const restoreRovingStop = group => {
        const buttons = rovingButtons(group);
        const stops = buttons.filter(button => button.tabIndex === 0);
        if (buttons.length === 0 || stops.length === 1) return;

        const keep = stops.find(button => button === document.activeElement) ?? stops[0] ?? buttons[0];
        buttons.forEach(button => { button.tabIndex = button === keep ? 0 : -1; });
    };

    // Checked at most once a frame after the page changes — one query, which finds
    // nothing on a page without a group — so a re-render that removed or disabled a
    // group's stop is caught before the reader can Tab past a group that has none.
    let rovingCheckPending = false;
    const restoreRovingStops = () => {
        rovingCheckPending = false;
        document.querySelectorAll(ROVING_BUTTONS_GROUP).forEach(restoreRovingStop);
    };
    const rovingObserver = new MutationObserver(() => {
        if (rovingCheckPending) return;
        rovingCheckPending = true;
        requestAnimationFrame(restoreRovingStops);
    });
    rovingObserver.observe(document.documentElement, {
        childList: true,
        subtree: true,
        attributes: true,
        attributeFilter: ['disabled'],
    });

    document.addEventListener('keydown', (event) => {
        if (!ROVING_BUTTONS_KEYS.has(event.key)) return;
        if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches(`${ROVING_BUTTONS_GROUP} > button`)) return;

        event.preventDefault();

        const buttons = rovingButtons(target.parentElement);
        const from = buttons.indexOf(target);
        if (from < 0) return;

        const count = buttons.length;
        const to = event.key === 'Home' ? 0
            : event.key === 'End' ? count - 1
            : event.key === 'ArrowRight' || event.key === 'ArrowDown' ? (from + 1) % count
            : (from - 1 + count) % count;

        buttons.forEach((button, index) => { button.tabIndex = index === to ? 0 : -1; });
        buttons[to].focus();
    });

    // A tab that takes the focus is shown whole in a strip that scrolls. The
    // browser's own reveal on focus leaves a tab that is already partly in view
    // where it is, which at phone width cut the last tab off by most of its width.
    // Only the strip is scrolled — never scrollIntoView, which would also move
    // every scrolling ancestor up to the workspace — and only as far as the tab
    // needs. The strip is the nearest ancestor that scrolls sideways: the tablist
    // itself on the Technology page, the row around it where a host puts a link
    // beside the tabs and scrolls the row (the dashboard, the tools pane).
    // Focusin rather than the arrow keys, so Tab back into the strip and a host's
    // FocusTab are covered too.
    const scrollsSideways = (element) => {
        if (element.scrollWidth <= element.clientWidth) return false;

        const overflow = getComputedStyle(element).overflowX;
        return overflow === 'auto' || overflow === 'scroll';
    };

    document.addEventListener('focusin', (event) => {
        const tab = event.target instanceof Element ? event.target : null;
        if (!tab || !tab.matches(ROVING_TAB)) return;

        let strip = tab.parentElement;
        while (strip && strip !== document.body && !scrollsSideways(strip)) strip = strip.parentElement;
        if (!strip || strip === document.body) return;

        const view = strip.getBoundingClientRect();
        const box = tab.getBoundingClientRect();
        const left = view.left + strip.clientLeft;
        const right = left + strip.clientWidth;

        if (box.left < left) strip.scrollLeft -= left - box.left;
        else if (box.right > right) strip.scrollLeft += box.right - right;
    });

    // Where a menu opened from a button sits: under the button's left edge, as
    // [x, y] in viewport pixels for ContextMenu's fixed position. Enter or Space on
    // a button is a click with no pointer, clientX/clientY 0, so the click's own
    // position would put the menu in the window's corner. Null for an element
    // that is gone, and the caller keeps the pointer's position. With `end`, under
    // the button's right edge instead, for ContextMenu's AlignEnd. The element may
    // be passed by its id, for a host whose button component hands out no reference.
    window.backlogAnchorBelow = (element, end) => {
        if (typeof element === 'string') element = document.getElementById(element);
        if (!(element instanceof Element) || !element.isConnected) return null;

        const box = element.getBoundingClientRect();
        return [end ? box.right : box.left, box.bottom];
    };

    // Space on a focused TaskCard. The card opens on Space from its keydown
    // handler, as a button would, but it is an <article> and not a button, so the
    // browser still takes Space as "scroll the page" — and in a Board column that
    // scrolls, the column jumps a screen while the task opens. Refused here, at
    // the keydown, for the reason the rows above are: a state-bound
    // `@onkeydown:preventDefault` is applied to the key after the one that set it.
    // Only on the card itself — a key on a link or a tag inside it is that
    // control's — and only the default: the event still bubbles to the card's own
    // handler, which is what opens it.
    document.addEventListener('keydown', (event) => {
        if (event.key !== ' ' && event.key !== 'Spacebar') return;

        const target = event.target instanceof Element ? event.target : null;
        if (!target || !target.matches('.task-card[tabindex="0"]')) return;

        event.preventDefault();
    });

    // Single-letter shortcuts over a pane — the Inbox's j/k/a/d/l/r/b/s/n/w/g/t/x/u today.
    // A letter is a shortcut only where it cannot be typing, and that has to be
    // decided here, at the keydown, for the reason the tag picker's keys are: a
    // server-side `@onkeydown:preventDefault` is rendered after the handler that
    // wanted it, so it lets the first key type and eats the next. So the pane
    // registers its element id and a .NET reference, and this listener decides
    // synchronously whether the key is the pane's before anything is typed.
    //
    // A key is left alone when it lands in a field — an input, a textarea, a
    // select, anything editable — or anywhere inside an open dialog, when a
    // modifier is held (Ctrl+A and friends belong to the platform), while an IME
    // is composing, and when the focus is somewhere outside the pane: a key
    // pressed while another pane or the side menu of the shell holds the focus is
    // that region's. The body counts as the pane's only when the pane was the
    // last place the reader pressed or focused — a decision that removes the
    // focused button leaves the focus on the body, and the next key is still
    // meant for the pane; but the Inbox can share the screen with the Tasks list,
    // and an `a` meant for nothing there must not archive an inbox item.
    //
    // Escape is passed on without its default refused: it has none worth
    // stopping, and a pane handler may still want to hear it bubble.
    const shortcutPanes = new Map();
    const SHORTCUT_PANE_KEYS = new Set(['j', 'k', 'a', 'd', 'l', 'r', 'b', 's', 'n', 'w', 'e', 'g', 't', 'x', 'u', 'U', '?', 'Escape']);
    const TYPING_TARGETS = 'input, textarea, select, [contenteditable]:not([contenteditable="false"]), [role="dialog"], dialog';
    let lastShortcutPane = null;

    window.backlogPaneShortcuts = {
        register(paneId, dotNetRef) { shortcutPanes.set(paneId, dotNetRef); },
        unregister(paneId) {
            shortcutPanes.delete(paneId);
            if (lastShortcutPane === paneId) lastShortcutPane = null;
        }
    };

    const rememberShortcutPane = (event) => {
        if (shortcutPanes.size === 0) return;
        const target = event.target instanceof Node ? event.target : null;
        lastShortcutPane = null;
        for (const paneId of shortcutPanes.keys()) {
            if (target && document.getElementById(paneId)?.contains(target)) lastShortcutPane = paneId;
        }
    };

    document.addEventListener('focusin', rememberShortcutPane, true);
    document.addEventListener('pointerdown', rememberShortcutPane, true);

    document.addEventListener('keydown', (event) => {
        if (shortcutPanes.size === 0 || !SHORTCUT_PANE_KEYS.has(event.key)) return;
        if (event.ctrlKey || event.altKey || event.metaKey || event.isComposing) return;

        const target = event.target instanceof Element ? event.target : null;
        if (target && target.closest(TYPING_TARGETS)) return;
        if (document.querySelector('[aria-modal="true"]')) return;

        const active = document.activeElement;
        for (const [paneId, dotNetRef] of shortcutPanes) {
            const pane = document.getElementById(paneId);
            if (!pane || pane.getClientRects().length === 0) continue;
            const inPane = active && active !== document.body
                ? pane.contains(active)
                : lastShortcutPane === paneId;
            if (!inPane) continue;

            if (event.key !== 'Escape') event.preventDefault();
            dotNetRef.invokeMethodAsync('OnShortcutAsync', event.key).catch(() => { });
            return;
        }
    });

    // Window-wide Ctrl shortcuts — the Brain journal's Ctrl+J quick jot today. Unlike
    // the pane letters above, one of these is heard wherever the focus is, a field
    // included, because Ctrl+<letter> is never typing; the registered component
    // decides what it opens. Decided here, at the keydown, so the browser's own
    // binding for the key (Ctrl+J opens the downloads list) is refused before it
    // acts. Only Ctrl (or Cmd) and the letter: with Shift or Alt the key stays the
    // platform's. A key nobody registered is left alone.
    const ctrlShortcuts = new Map();

    window.backlogCtrlShortcuts = {
        register(key, dotNetRef) { ctrlShortcuts.set(String(key).toLowerCase(), dotNetRef); },
        unregister(key) { ctrlShortcuts.delete(String(key).toLowerCase()); }
    };

    document.addEventListener('keydown', (event) => {
        if (ctrlShortcuts.size === 0) return;
        if (!(event.ctrlKey || event.metaKey) || event.altKey || event.shiftKey || event.isComposing) return;

        const dotNetRef = ctrlShortcuts.get(String(event.key).toLowerCase());
        if (!dotNetRef) return;

        event.preventDefault();
        dotNetRef.invokeMethodAsync('OnCtrlShortcutAsync', String(event.key).toLowerCase()).catch(() => { });
    });

    // The picker's open list is positioned under its control and is as tall as
    // fourteen rem of options. The control is often the last thing in a column
    // that scrolls — the inbox's detail, an entry's editor — and a popup that
    // opens past that column's bottom edge is drawn into its overflow, which the
    // column clips: the reader sees one option and a scrollbar. Scrolling the
    // column the moment the list is rendered is what a reader would do by hand,
    // and a list that already fits moves nothing.
    //
    // The nearest scroll container only, and not `scrollIntoView`: that walks
    // every ancestor and scrolls `overflow: hidden` boxes too — the workspace is
    // one — and a hidden box a popup has scrolled has no scrollbar to put it
    // back. With no scroll container above the list there is nothing to do; an
    // absolute box past the bottom of a page is reachable by the page's own
    // scrollbar already.
    //
    // A DOM observer rather than interop from the component: the list is rendered
    // a server round-trip after the focus that opens it, so the component would
    // have to call back after every render to know when to ask, and the picker
    // deliberately has no interop of its own. This watches every subtree
    // mutation on the page and does nothing on all but the one it is for, which
    // is cheap: the check is one class test per added element.
    // Combobox's list is the same popup in the same columns — the detail panel's
    // Planned hours sits near the bottom of one — so it is revealed the same way.
    const REVEALED_LIST_CLASSES = ['tag-select__list', 'combobox__list'];

    const revealTagSelectList = (list) => {
        let container = list.parentElement;
        while (container && container !== document.body) {
            const overflowY = getComputedStyle(container).overflowY;
            if (overflowY === 'auto' || overflowY === 'scroll') break;
            container = container.parentElement;
        }
        if (!container || container === document.body) return;

        const overshoot = list.getBoundingClientRect().bottom - container.getBoundingClientRect().bottom;
        if (overshoot > 0) container.scrollTop += overshoot;
    };

    new MutationObserver((records) => {
        for (const record of records) {
            for (const node of record.addedNodes) {
                if (node instanceof Element && REVEALED_LIST_CLASSES.some(name => node.classList.contains(name))) {
                    revealTagSelectList(node);
                }
            }
        }
    }).observe(document.documentElement, { childList: true, subtree: true });

    // The backlog's tag strip is one row that clips whole chips off its end, and
    // the "More" toggle beside it is only worth drawing while it does. Where a chip
    // wrapped is layout, so this marks the strip with `data-overflowing` and the
    // CSS hides the toggle otherwise. An attribute rather than a class: Blazor
    // rewrites the strip's class whenever a tag is picked, and would wipe one.
    //
    // Measured when the strip is resized (the column was dragged, the window
    // moved) and when anything inside it changes (a tag came or went, a count
    // grew a digit) — the strip's own box stays one row high through the second,
    // so a ResizeObserver alone would never hear it.
    const TAG_STRIP_SELECTOR = '.filter-group--tags';
    const tagStrips = new WeakSet();

    //
    // A pressed first chip — a pressed plan, which the state puts first whether
    // "Open in Tasks" showed it or the reader pressed it — also gets its own width
    // reserved, as `--tag-strip-lead`: the strip has a row of its own on the Tasks
    // bar, but shares it with the More toggle, and a column narrower than the pair
    // would clip the one chip that says why the list is short. Reserved, the strip
    // keeps that chip whole.
    //
    // The first child is not always the chip itself: a host may fuse a pressed chip
    // with a control of its own in one wrapper (the Tasks bar pairs a pressed plan
    // with its copy), and then the wrapper is the flex item. Pressed is read off the
    // child or the toggle directly inside it, and the width reserved is the child's,
    // so the whole pair stays on screen rather than the chip without its copy.
    const isPressedLead = (child) => child?.getAttribute('aria-pressed') === 'true'
        || child?.querySelector(':scope > [aria-pressed="true"]') != null;

    const measureTagStrip = (strip) => {
        const chips = strip.children;
        const wrapped = chips.length > 1 && chips[chips.length - 1].offsetTop > chips[0].offsetTop;
        strip.toggleAttribute('data-overflowing', wrapped);

        const lead = isPressedLead(chips[0]) ? chips[0].offsetWidth : 0;
        if (lead > 0) strip.style.setProperty('--tag-strip-lead', `${lead}px`);
        else strip.style.removeProperty('--tag-strip-lead');
    };

    // Hands the focus back to a tag chip a press moved — into the pressed plan's pair
    // at the front, or back out of it to wherever it sorts. Not backlogFocus: the
    // strip is one row cut by overflow, and a plain focus() on a chip that sorts past
    // that row scrolls the strip to it, losing the first row with nothing to scroll
    // it back. So the focus never scrolls, and a chip the reader cannot see — clipped
    // past the row, or hidden with the rest of the unpicked strip at a narrow width —
    // does not take it; the More toggle does, since it is the way to that chip, and
    // where More is not drawn either the focus is left where it was.
    //
    // The strip is put back on its first row before anything is measured. A chip
    // reached by Tab may have scrolled it already, and a strip left scrolled shows
    // the lead pair as clipped — the press would then hand the focus to More, and
    // the next Space would open the strip instead of letting go of the plan.
    window.backlogFocusTagChip = (id) => {
        const visible = (element) => {
            if (element.getClientRects().length === 0) return false;

            const strip = element.closest(TAG_STRIP_SELECTOR);
            if (!strip) return true;

            const box = strip.getBoundingClientRect();
            const own = element.getBoundingClientRect();
            return own.top >= box.top - 1 && own.bottom <= box.bottom + 1;
        };

        const attempt = (framesLeft) => {
            const chip = document.getElementById(id);
            if (!chip) {
                if (framesLeft > 0) requestAnimationFrame(() => attempt(framesLeft - 1));
                return;
            }

            const strip = chip.closest(TAG_STRIP_SELECTOR);
            if (strip) strip.scrollTop = 0;

            if (visible(chip)) {
                chip.focus({ preventScroll: true });
                return;
            }

            const more = strip?.id ? document.querySelector(`[aria-controls="${strip.id}"]`) : null;
            if (more && more.getClientRects().length > 0) more.focus({ preventScroll: true });
        };

        attempt(focusFrames);
    };

    const tagStripResize = new ResizeObserver((entries) => {
        for (const entry of entries) measureTagStrip(entry.target);
    });

    const watchTagStrips = () => {
        for (const strip of document.querySelectorAll(TAG_STRIP_SELECTOR)) {
            if (!tagStrips.has(strip)) {
                tagStrips.add(strip);
                tagStripResize.observe(strip);
            }
            measureTagStrip(strip);
        }
    };

    new MutationObserver((records) => {
        for (const record of records) {
            const target = record.target instanceof Element ? record.target : record.target.parentElement;
            if (target?.closest(TAG_STRIP_SELECTOR)
                || [...record.addedNodes].some((node) => node instanceof Element
                    && (node.matches(TAG_STRIP_SELECTOR) || node.querySelector(TAG_STRIP_SELECTOR)))) {
                watchTagStrips();
                return;
            }
        }
    }).observe(document.documentElement, {
        childList: true,
        subtree: true,
        characterData: true,
        // A chip pressed in place changes no node, only its aria-pressed.
        attributes: true,
        attributeFilter: ['aria-pressed'],
    });

    // A SplitPane is resized by dragging its separator. Pointer capture and the live
    // width both belong in the browser; C# only hears the settled value, so a drag
    // costs one interop call instead of one per frame.
    const BACKLOG_PANE_MIN_REM = 24;
    const BACKLOG_PANE_ABSOLUTE_MAX_REM = 200;
    // Any SplitPane the library renders.
    const BACKLOG_PANE_LAYOUT_SELECTOR = '[data-pane-split]';

    /**
     * Who to tell when a drag settles, one entry per resizable layout.
     *
     * This was a single owner, and a single owner is why a page could only ever
     * have one draggable pane: the second layout to register replaced the first,
     * and every drag reported its width to whichever component happened to be in
     * the variable.
     *
     * Keyed by the layout's `data-pane-owner`, which the component mints, so the
     * drag settles to the layout it was actually performed on.
     */
    const backlogPaneOwners = new Map();

    function backlogOwnerKey(layout) {
        return layout.getAttribute('data-pane-owner');
    }

    /**
     * The owner for one layout, and never a fallback to somebody else's.
     *
     * A layout that names an owner and has not registered one is mid-render or
     * disposed, and reporting its width to another owner is the exact cross-talk
     * the key was added to stop.
     */
    function backlogPaneOwnerFor(layout) {
        return backlogPaneOwners.get(backlogOwnerKey(layout)) ?? null;
    }

    function backlogLayoutForKey(key) {
        return document.querySelector(`[data-pane-owner="${key}"]`);
    }

    function backlogRootFontSize() {
        return parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
    }

    /**
     * Whether the split stacks its panes, so the drag reads the pointer's Y and
     * measures the layout's height. A layout that says nothing is side by side.
     */
    function backlogPaneVertical(layout) {
        return layout.getAttribute('data-pane-orientation') === 'vertical';
    }

    // The floor a drag stops at: the one the split names (SplitPane names its
    // MinRem on either orientation), else the 24rem fallback.
    function backlogPaneMinRem(layout) {
        const named = parseFloat(layout.getAttribute('data-pane-min') ?? '');
        return Number.isFinite(named) ? named : BACKLOG_PANE_MIN_REM;
    }

    // The pane may take everything its companion does not strictly need, so the
    // real ceiling is the layout's width (its height, stacked), not a fixed number
    // of rem.
    function backlogPaneMaxRem(layout) {
        const rem = backlogRootFontSize();
        const styles = getComputedStyle(layout);
        const vertical = backlogPaneVertical(layout);
        const companionMinRem = vertical
            ? parseFloat(styles.getPropertyValue('--pane-min-height')) || 10
            : parseFloat(styles.getPropertyValue('--pane-min-width')) || 22;
        const gapRem = ((parseFloat(vertical ? styles.rowGap : styles.columnGap) || 0) * 2) / rem;
        const extent = vertical ? layout.clientHeight : layout.clientWidth;
        const available = (extent / rem) - companionMinRem - gapRem - 1;
        const floor = backlogPaneMinRem(layout);

        return Math.min(BACKLOG_PANE_ABSOLUTE_MAX_REM, Math.max(floor, Math.round(available * 2) / 2));
    }

    /**
     * Which edge the resized pane is anchored to.
     *
     * A SplitPane's bound value is the width of whichever pane its Anchor names:
     * an end-anchored pane's width is the distance from the pointer to the
     * layout's right edge, and a start-anchored one measures from the left edge
     * instead. Measuring both the same way made the separator run backwards:
     * dragging right narrowed the pane it was supposed to widen. A layout that
     * says nothing is end-anchored.
     */
    function backlogPaneAnchor(layout) {
        return layout.getAttribute('data-pane-anchor') === 'start' ? 'start' : 'end';
    }

    // The fixed pane's size at the pointer: its width beside, its height stacked,
    // measured from the edge the anchor names.
    function backlogPaneSizeAt(layout, pointer) {
        const box = layout.getBoundingClientRect();
        const start = backlogPaneAnchor(layout) === 'start';
        const distance = backlogPaneVertical(layout)
            ? (start ? pointer.clientY - box.top : box.bottom - pointer.clientY)
            : (start ? pointer.clientX - box.left : box.right - pointer.clientX);
        const rem = distance / backlogRootFontSize();

        return Math.min(backlogPaneMaxRem(layout), Math.max(backlogPaneMinRem(layout), Math.round(rem * 2) / 2));
    }

    // How wide each split's pane may get, measured per owner because two splits on
    // one page do not have the same room: a split nested inside another may only
    // take what its own box has left. A layout that is not mounted has nothing to
    // measure, and the loop carries on to the next owner either way.
    function backlogReportPaneBounds() {
        for (const key of backlogPaneOwners.keys()) backlogReportPaneBound(key);
    }

    // The ceiling each split was last told.
    const backlogPaneReported = new Map();

    // The splits whose ceiling changed during the drag in progress, or null when there
    // is none. Dragging an outer edge moves an inner split's ceiling on nearly every
    // frame, so its report waits for the release.
    let backlogPaneHeld = null;

    function backlogReleasePaneBounds() {
        const held = backlogPaneHeld ?? [];
        backlogPaneHeld = null;
        for (const key of held) backlogReportChangedPaneBound(key);
    }

    // One split's ceiling, or null for one with nobody to tell or no size along its
    // axis yet. That one is not laid out — its host's column has not been sized, or is
    // hidden — and its measurement would be its own minimum, which the component would
    // then hold the pane to. It is told nothing until it has a size.
    function backlogPaneCeiling(key) {
        const layout = backlogLayoutForKey(key);
        if (!layout || !backlogPaneOwners.has(key)) return null;
        if ((backlogPaneVertical(layout) ? layout.clientHeight : layout.clientWidth) === 0) return null;

        return backlogPaneMaxRem(layout);
    }

    function backlogReportPaneBound(key) {
        if (backlogPaneHeld) {
            backlogPaneHeld.add(key);
            return;
        }

        const owner = backlogPaneOwners.get(key);
        const ceiling = backlogPaneCeiling(key);
        if (ceiling === null) return;

        backlogPaneReported.set(key, ceiling);
        owner.invokeMethodAsync('SetSidePaneMaxWidthAsync', ceiling);
    }

    function backlogReportChangedPaneBound(key) {
        if (backlogPaneCeiling(key) !== backlogPaneReported.get(key)) backlogReportPaneBound(key);
    }

    /**
     * A stacked split's height comes from the column it sits in, and that column
     * changes with no window resize: a map shown or hidden beside it, a host laid out
     * after the first render. So each stacked split is watched on its own box. So is
     * a side-by-side split inside another split, whose room changes when the outer
     * edge is dragged or its pane folded. Any other side-by-side split's room follows
     * the window, and stays measured on its resize. The observer also fires once on
     * observe, after layout, which is the first size a split not laid out at
     * initialize gets, and reports only a changed ceiling.
     */
    const backlogPaneObservers = new Map();

    function backlogObservePane(key) {
        backlogPaneObservers.get(key)?.disconnect();
        backlogPaneObservers.delete(key);

        const layout = backlogLayoutForKey(key);
        if (!layout || typeof ResizeObserver !== 'function') return;
        if (!backlogPaneVertical(layout) && !layout.parentElement?.closest(BACKLOG_PANE_LAYOUT_SELECTOR)) return;

        const observer = new ResizeObserver(() => backlogReportChangedPaneBound(key));
        observer.observe(layout);
        backlogPaneObservers.set(key, observer);
    }

    window.backlogPaneResizer = {
        /**
         * @param owner the .NET object to report settled widths to.
         * @param key the layout's `data-pane-owner`.
         */
        initialize(owner, key) {
            backlogPaneOwners.set(key, owner);
            backlogObservePane(key);
            backlogReportPaneBounds();
        },
        dispose(key) {
            backlogPaneObservers.get(key)?.disconnect();
            backlogPaneObservers.delete(key);
            backlogPaneReported.delete(key);
            backlogPaneOwners.delete(key);
        }
    };

    // The keys a separator handles have their default refused here, at the keydown,
    // and no others: refusing Tab and Shift+Tab would hold the focus on the
    // separator, and a refusal bound to .NET state is a key late. The sets are the keys SplitPane.OnKeyDownAsync acts
    // on, per axis: the arrows along it, and the page and end keys in both.
    const BACKLOG_PANE_KEYS = {
        horizontal: new Set(['ArrowLeft', 'ArrowRight', 'PageUp', 'PageDown', 'Home', 'End']),
        vertical: new Set(['ArrowUp', 'ArrowDown', 'PageUp', 'PageDown', 'Home', 'End'])
    };

    document.addEventListener('keydown', (event) => {
        const handle = event.target instanceof Element ? event.target.closest('[data-pane-resizer]') : null;
        const layout = handle?.closest(BACKLOG_PANE_LAYOUT_SELECTOR);
        if (!layout) return;

        const axis = backlogPaneVertical(layout) ? 'vertical' : 'horizontal';
        if (BACKLOG_PANE_KEYS[axis].has(event.key)) event.preventDefault();
    });

    // An open PopoverButton's outside click, heard on the window rather than by its
    // backdrop. The backdrop is `position: fixed; inset: 0`, which is the whole
    // window only while no ancestor is a containing block for it — and a query
    // container is one, so inside the Tasks list column the backdrop covered the
    // column and a click in the entry beside it reached whatever it landed on.
    //
    // Capture on the window runs before any handler in the page, Blazor's
    // included. A pointer press that starts outside the component is taken there
    // — its down, up and click never reach the page, and the click's default
    // (a link's navigation) is cancelled — and the click closes the panel: the
    // contract's "an outside click only closes". Focus still moves where the press
    // put it, since nothing cancels the pointer's own default. A press inside the
    // component, the backdrop among it, is left alone: the backdrop's own click
    // closes the panel as before. A click with no press before it is a key's, which
    // the backdrop never caught either, so it is let through.
    //
    // Only a primary press arms the watch, and anything that means its click is not
    // coming disarms it — a cancelled pointer (a touch pan), a context menu (Ctrl
    // and a press on a Mac), a drag, a key. Left armed, the next Enter on a control
    // outside would be taken for the click and swallowed.
    const backlogPopoverWatches = new Map();

    window.backlogPopoverOutside = {
        watch(id, root, dotnet, method) {
            this.unwatch(id);
            if (!root || !dotnet) return;

            let armed = false;
            const outside = (event) => event.target instanceof Node && !root.contains(event.target);
            const onPress = (event) => {
                armed = event.button === 0 && outside(event);
                if (armed) event.stopPropagation();
            };
            const onRest = (event) => {
                if (armed) event.stopPropagation();
            };
            const onDisarm = () => {
                armed = false;
            };
            const onClick = (event) => {
                if (!armed) return;
                armed = false;
                event.preventDefault();
                event.stopPropagation();
                dotnet.invokeMethodAsync(method).catch(() => undefined);
            };

            const listeners = [
                ['pointerdown', onPress],
                ['mousedown', onRest],
                ['pointerup', onRest],
                ['mouseup', onRest],
                ['click', onClick],
                ['pointercancel', onDisarm],
                ['contextmenu', onDisarm],
                ['dragstart', onDisarm],
                ['keydown', onDisarm],
            ];
            for (const [name, listener] of listeners) window.addEventListener(name, listener, true);
            backlogPopoverWatches.set(id, () => {
                for (const [name, listener] of listeners) window.removeEventListener(name, listener, true);
            });
        },
        unwatch(id) {
            backlogPopoverWatches.get(id)?.();
            backlogPopoverWatches.delete(id);
        }
    };

    // Whether an element is at or under a width, told to .NET when that answer
    // changes and never otherwise. For a layout a container query cannot do: a
    // query restyles an element but never moves it to another parent, so a host
    // that draws a different shape on a narrow column — the Tasks bar folding Source
    // and Type into one Filter menu below the 48rem step its stylesheet keys on —
    // has to hear the crossing and render it. The threshold is the host's, in rem,
    // the same number as its query's, so the two flip together. A box of no width
    // is not on screen (a takeover hid it) and says nothing either way.
    const backlogWidthWatches = new Map();

    window.backlogWidthWatch = {
        watch(id, element, dotnet, method, thresholdRem) {
            this.unwatch(id);
            if (!element || !dotnet || typeof ResizeObserver !== 'function') return;

            let reported = null;
            const observer = new ResizeObserver((entries) => {
                const width = entries[entries.length - 1].contentRect.width;
                if (width <= 0) return;

                const narrow = width <= thresholdRem * backlogRootFontSize();
                if (narrow === reported) return;

                reported = narrow;
                dotnet.invokeMethodAsync(method, narrow).catch(() => undefined);
            });

            observer.observe(element);
            backlogWidthWatches.set(id, observer);
        },
        unwatch(id) {
            backlogWidthWatches.get(id)?.disconnect();
            backlogWidthWatches.delete(id);
        }
    };

    // A window drag fires resize many times a frame, and each report costs an
    // interop call and a style read per layout. Reporting once per frame is as
    // current as anything on screen can be. Only the listener waits for the
    // frame: initialize above reports at once, because its caller acts on the
    // answer in the same render.
    let backlogPaneBoundsFrame = 0;

    function backlogSchedulePaneBounds() {
        if (backlogPaneBoundsFrame) return;

        backlogPaneBoundsFrame = requestAnimationFrame(() => {
            backlogPaneBoundsFrame = 0;
            backlogReportPaneBounds();
        });
    }

    window.addEventListener('resize', backlogSchedulePaneBounds);

    document.addEventListener('pointerdown', (event) => {
        if (event.button !== 0) return;

        const handle = event.target instanceof Element ? event.target.closest('[data-pane-resizer]') : null;
        if (!handle) return;

        const layout = handle.closest(BACKLOG_PANE_LAYOUT_SELECTOR);
        if (!layout) return;

        // A layout with nobody listening is not this drag's to settle. Looked up
        // per layout rather than globally, which is what lets two resizable panes
        // share a document: the width goes to the component that drew this
        // separator, not to whichever one registered first.
        const owner = backlogPaneOwnerFor(layout);
        if (!owner) return;

        event.preventDefault();
        handle.focus();
        // The rows modifier gives a stacked drag the row-resize cursor.
        const rows = backlogPaneVertical(layout);
        document.body.classList.add('is-resizing-pane');
        handle.setAttribute('data-pane-resizing', '');
        backlogPaneHeld ??= new Set();
        document.body.classList.toggle('is-resizing-pane--rows', rows);

        let size = backlogPaneSizeAt(layout, event);

        const onMove = (move) => {
            size = backlogPaneSizeAt(layout, move);
            layout.style.setProperty('--split-pane-fixed', `${size}rem`);
            handle.setAttribute('aria-valuenow', String(size));
        };

        const onUp = () => {
            document.removeEventListener('pointermove', onMove);
            document.removeEventListener('pointerup', onUp);
            document.removeEventListener('pointercancel', onUp);
            document.body.classList.remove('is-resizing-pane', 'is-resizing-pane--rows');
            handle.removeAttribute('data-pane-resizing');
            // Before the width, which the component holds to the ceiling it knows.
            backlogReleasePaneBounds();
            owner.invokeMethodAsync('SetSidePaneWidthAsync', size);
        };

        document.addEventListener('pointermove', onMove);
        document.addEventListener('pointerup', onUp);
        document.addEventListener('pointercancel', onUp);
    });

    const backlogDiagramInstances = new Map();

    // The drawing libraries are large and are not needed until a diagram is on
    // screen, so they load on demand. Mermaid ships with the library, pinned, under
    // wwwroot/lib/mermaid/ (its README says which version and how to move it), so a
    // diagram draws with no network and does not change under releases nobody
    // made. A host that serves its own copy sets
    // window.backlogDiagramLibrarySources before components.js runs; the entries
    // there replace the ones below and are tried in order.
    //
    // Resolved against this script's own URL rather than the page's: a host with
    // a non-root <base href> would otherwise send the import somewhere else.
    // currentScript is only set while this file is first evaluated, so it is read
    // here and not when a diagram asks for the library.
    const backlogComponentsScriptUrl = document.currentScript?.src
        || new URL('_content/Backlog.UI.Components/components.js', document.baseURI).href;

    const backlogDiagramLibrarySources = {
        mermaid: [new URL('lib/mermaid/mermaid.esm.min.mjs', backlogComponentsScriptUrl).href],
        ...(window.backlogDiagramLibrarySources ?? {})
    };

    let backlogMermaidPromise;

    function backlogEscapeHtml(value) {
        return String(value ?? '')
            .replaceAll('&', '&amp;')
            .replaceAll('<', '&lt;')
            .replaceAll('>', '&gt;')
            .replaceAll('"', '&quot;')
            .replaceAll("'", '&#39;');
    }

    async function backlogLoadScript(url) {
        if (document.querySelector(`script[data-backlog-diagram-src="${url}"]`)) return;

        await new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = url;
            script.async = true;
            script.dataset.backlogDiagramSrc = url;
            script.onload = resolve;
            script.onerror = () => reject(new Error(`Could not load ${url}`));
            document.head.appendChild(script);
        });
    }

    /**
     * Mermaid's palette, expressed in the product's tokens.
     *
     * Read off the live document rather than hard-coded, so a change to
     * components.css moves the diagrams with it and there is no second copy of
     * the palette to keep in step. Mermaid needs concrete colours — it cannot
     * take var() — so the values are resolved once, at initialize time.
     */
    function backlogMermaidTheme() {
        const styles = getComputedStyle(document.documentElement);
        const token = (name, fallback) => styles.getPropertyValue(name).trim() || fallback;

        const page = token('--color-background', '#121214');
        const surface = token('--color-background-alt', '#202023');
        const raised = token('--color-background-raised', '#353539');
        const ink = token('--color-text-primary', '#F8F9FA');
        const muted = token('--color-text-secondary', '#B9BDC1');
        const strong = token('--color-border-strong', '#737379');
        const border = token('--color-border', '#545459');

        return {
            darkMode: true,
            background: page,
            fontFamily: token('--font-family-base', 'sans-serif'),
            fontSize: '14px',

            // The cards, lines and labels the Domain view draws its own flows with
            // (.domain-flow__box, __line, __label): a raised card in a strong
            // border, a muted line, a muted label on the page. Mermaid is the only
            // renderer of a fence (local ADR 0091 §1), so this is how a chapter's
            // diagram and the figure drawn from the same chapter look alike.
            primaryColor: raised,
            primaryTextColor: ink,
            primaryBorderColor: strong,

            secondaryColor: raised,
            secondaryTextColor: ink,
            secondaryBorderColor: strong,
            tertiaryColor: surface,
            tertiaryTextColor: ink,
            tertiaryBorderColor: strong,

            mainBkg: raised,
            secondBkg: raised,
            lineColor: muted,
            textColor: ink,
            nodeBorder: strong,
            clusterBkg: page,
            clusterBorder: border,
            titleColor: ink,
            edgeLabelBackground: page,

            // Sequence diagrams name almost everything separately.
            actorBkg: raised,
            actorBorder: strong,
            actorTextColor: ink,
            actorLineColor: border,
            signalColor: muted,
            signalTextColor: muted,
            labelBoxBkgColor: raised,
            labelBoxBorderColor: border,
            labelTextColor: ink,
            loopTextColor: muted,
            activationBkgColor: surface,
            activationBorderColor: strong,
            noteBkgColor: raised,
            noteTextColor: muted,
            noteBorderColor: border,
            sequenceNumberColor: page
        };
    }

    /**
     * What the theme variables cannot say: the corners, the weights and the
     * dashes the Domain view's figures and the C4 views share. Written into each
     * drawing's own style, so var() reaches the live tokens, and before Mermaid
     * measures the labels, so a weight changes the size of the card it is in.
     *
     * The C4 rules restate the one grey Mermaid writes on every relationship,
     * as an attribute a rule outranks, in the C4 views' line and label colours.
     */
    const backlogMermaidThemeCss = `
        .node rect, .node .basic.label-container { rx: 10px; ry: 10px; stroke-width: 1px; }
        .node polygon, .node circle, .node path { stroke-width: 1px; }
        .node .nodeLabel { font-weight: 600; }
        .flowchart-link, .transition, .relation { stroke-width: 1.5px; }
        .edgeLabel, .edgeLabel p, .edgeLabel span { color: var(--color-text-secondary); font-size: 12px; }
        .edgeLabel p { padding: 0 4px; }
        .edgeLabel rect { opacity: 1; }
        .edgeLabel .label rect { fill: var(--color-background); }
        .edgeLabel .label span, .labelBkg { background: var(--color-background); }
        .edgeTerminals foreignObject { overflow: visible; }
        .edgeTerminals p { padding: 0; line-height: 1; }
        .cluster rect { rx: 10px; ry: 10px; fill: none; stroke-dasharray: 6 5; }
        .cluster-label, .cluster-label span { color: var(--color-text-secondary); font-weight: 600; }
        rect.actor { rx: 10px; ry: 10px; stroke-width: 1px; }
        text.actor > tspan { font-weight: 600; }
        .actor-line { stroke-width: 1px; stroke-dasharray: 4 4; }
        .messageLine0, .messageLine1 { stroke-width: 1.5px; }
        .note { rx: 8px; ry: 8px; }
        .loopLine { stroke-dasharray: none; stroke-width: 1px; }
        .statediagram-state rect.basic { rx: 10px; ry: 10px; }
        &[aria-roledescription="c4"] text { font-family: var(--font-family-base) !important; }
        line[stroke="#444444"], path[stroke="#444444"] { stroke: var(--chart-axis); }
        text[fill="#444444"] { fill: var(--chart-ink-muted); }
    `;

    // Elements inside a C4 fence are coloured by configuration rather than by the
    // theme, one pair per kind, in the three tiers the C4 views draw: the subject
    // strongest, a person quiet in a full-strength border, and what is outside with
    // no fill at all.
    //
    // Mermaid writes these as fill and stroke attributes, and an attribute takes
    // no var(), so each token is resolved to the colour it computes to — the ramp
    // is a color-mix() of the primary and the chart surface.
    function backlogMermaidC4Config() {
        const probe = document.createElement('span');
        probe.style.display = 'none';
        document.body.appendChild(probe);
        const resolve = (value) => {
            if (!value.startsWith('var(')) return value;
            probe.style.color = value;
            return getComputedStyle(probe).color || value;
        };

        const colours = {};
        const tier = (kinds, fill, stroke) => {
            for (const kind of kinds) {
                colours[`${kind}_bg_color`] = resolve(fill);
                colours[`${kind}_border_color`] = resolve(stroke);
            }
        };

        const shapes = (kind) => [kind, `${kind}_db`, `${kind}_queue`];
        tier(['person'], 'var(--chart-track)', 'var(--chart-ramp-4)');
        tier(shapes('system'), 'var(--chart-ramp-2)', 'var(--chart-ramp-4)');
        tier([...shapes('container'), ...shapes('component')], 'var(--chart-ramp-3)', 'var(--chart-ramp-4)');
        tier(['external_person',
            ...shapes('external_system'),
            ...shapes('external_container'),
            ...shapes('external_component')], 'none', 'var(--chart-axis)');

        probe.remove();
        return colours;
    }

    // How many times the library has been asked for. Only a failure asks again.
    let backlogMermaidAttempts = 0;

    // The URL to import a source from on a given attempt. The browser's module
    // map records a module URL whose fetch failed and answers every later import
    // of that URL with the same failure, without fetching it again, so a retry
    // under the same URL could never succeed before a reload. A retry therefore
    // imports the entry under a query of its own. The first attempt keeps the
    // plain URL, so a page that never fails loads one module. Only the query
    // changes, so a retry still reads the same file under lib/mermaid/. The
    // chunks the entry imports resolve against its path and carry no query: a
    // retry fetches the entry and every chunk not yet fetched, and a chunk whose
    // own fetch failed stays failed until a reload.
    function backlogMermaidAttemptUrl(source, attempt) {
        if (!attempt) return source;

        const url = new URL(source, document.baseURI);
        url.searchParams.set('retry', String(attempt));
        return url.href;
    }

    async function backlogLoadMermaid() {
        if (window.mermaid) return window.mermaid;
        if (!backlogMermaidPromise) {
            const attempt = backlogMermaidAttempts++;
            const loading = (async () => {
                for (const source of backlogDiagramLibrarySources.mermaid) {
                    try {
                        const module = await import(backlogMermaidAttemptUrl(source, attempt));
                        const mermaid = module.default ?? module.mermaid ?? window.mermaid;
                        if (mermaid) {
                            mermaid.initialize({
                                startOnLoad: false,
                                // 'base' plus themeVariables, not 'dark'. The dark
                                // theme is mermaid's own grey-and-lavender palette,
                                // which made every diagram look like a screenshot
                                // from another product dropped into the page. Base
                                // is the only theme that takes overrides.
                                theme: 'base',
                                themeVariables: backlogMermaidTheme(),
                                themeCSS: backlogMermaidThemeCss,
                                // Straight runs with a rounded turn, as the Domain
                                // view's flowchart draws its links.
                                flowchart: { curve: 'rounded' },
                                // Sequence text takes its size from configuration and
                                // not from the theme: written inline, so no rule reaches it.
                                sequence: { actorFontSize: 14, messageFontSize: 13, noteFontSize: 12 },
                                c4: backlogMermaidC4Config(),
                                securityLevel: 'strict',
                                deterministicIds: true,
                                // We report parse failures ourselves through the
                                // source fallback; mermaid's own error graphic would
                                // be a second, uglier answer to the same question.
                                suppressErrorRendering: true
                            });
                            return mermaid;
                        }
                    } catch {
                        // Try the next source; the UI shows source fallback if every source fails.
                    }
                }

                throw new Error('Mermaid renderer unavailable.');
            })();

            // A load that failed is forgotten, so the next diagram tries again.
            // Cached, the rejection lasted the rest of the session: one failed
            // import and no diagram drew again, whatever changed after it. The
            // callers still see this attempt fail and show the source instead.
            backlogMermaidPromise = loading;
            loading.catch(() => {
                if (backlogMermaidPromise === loading) backlogMermaidPromise = undefined;
            });
        }

        return backlogMermaidPromise;
    }

    // The message and nothing else: a diagram carries no source disclosure, so
    // the fallback points the reader at nothing that is not there.
    function backlogRenderDiagramError(element, message) {
        element.innerHTML = `<div class="diagram-view__fallback" role="note">${backlogEscapeHtml(message)}</div>`;
    }

    // mermaid.render() works in a scratch element it appends to <body>. It removes
    // that element on success, but on a parse error it draws its own "Syntax error"
    // graphic there and leaves it behind. Without this cleanup a half-typed diagram
    // in an entry parks a bomb icon at the bottom of the page, next to our own
    // fallback that already reported the error properly.
    //
    // The rendered SVG carries `${id}-svg` too, so anything still inside our own
    // container is the real diagram and must survive; only strays outside it go.
    function backlogRemoveMermaidScratchNodes(element, id) {
        for (const candidate of [`d${id}-svg`, `${id}-svg`]) {
            const node = document.getElementById(candidate);
            if (node && !element.contains(node)) {
                node.remove();
            }
        }
    }

    // GraphView's default renderer. It knows nothing about any particular graph:
    // nodes and edges in, a readable list out. A host that wants a real layout
    // registers its own function and points GraphView's JsFunction at it.
    function backlogRenderGenericGraph(element, id, data) {
        const nodes = Array.isArray(data?.nodes) ? data.nodes : [];
        const edges = Array.isArray(data?.edges) ? data.edges : [];

        backlogDiagramInstances.get(id)?.destroy?.();
        backlogDiagramInstances.delete(id);

        if (nodes.length === 0) {
            element.innerHTML = '<p class="tech-graph__status" role="status">No graph nodes are available.</p>';
            return;
        }

        const labelOf = (node) => backlogEscapeHtml(node?.label ?? node?.name ?? node?.id ?? '');
        const nodeMarkup = nodes
            .map((node) => `<li class="diagram-view__node">${labelOf(node)}</li>`)
            .join('');
        const edgeMarkup = edges
            .map((edge) => {
                const from = backlogEscapeHtml(edge?.source ?? edge?.from ?? '');
                const to = backlogEscapeHtml(edge?.target ?? edge?.to ?? '');
                return `<li>${from} &rarr; ${to}</li>`;
            })
            .join('');

        element.innerHTML =
            `<ul class="diagram-view__nodes">${nodeMarkup}</ul>` +
            (edgeMarkup ? `<ul class="diagram-view__nodes">${edgeMarkup}</ul>` : '');
    }

    /*
        Graph explorer: a switchable, zoomable, pannable view over node/edge data.

        Everything it knows arrives as data. It draws groups, it does not decide
        what a group means: the caller names the views, orders the groups and
        picks the colours, and the three layouts below only say where boxes go.
        `lanes` is a column per group, `spine` is a central column of group nodes
        with their members branching off it, and `cluster` scatters each group
        around an anchor bubble and draws the edges between them.
    */
    const BACKLOG_GRAPH_ZOOM_LEVELS = [0.5, 0.67, 0.85, 1, 1.25, 1.5];
    const BACKLOG_GRAPH_DEFAULT_ZOOM_INDEX = 3;
    // Anchor positions for `cluster`, in percent of the map. A caller with more
    // groups than anchors wraps around them, which is why they are spread out.
    const BACKLOG_GRAPH_CLUSTER_ANCHORS = [
        { x: 23, y: 30 },
        { x: 56, y: 24 },
        { x: 79, y: 54 },
        { x: 50, y: 70 },
        { x: 25, y: 70 },
        { x: 44, y: 45 }
    ];

    function backlogGraphElement(tagName, className, text) {
        const element = document.createElement(tagName);
        if (className) element.className = className;
        if (text !== undefined) element.textContent = text;
        return element;
    }

    // Statuses are the caller's words, so they can be anything; a class name
    // cannot. Only the modifier is slugged — the visible text stays as given.
    function backlogGraphSlug(value) {
        const slug = String(value ?? '').trim().toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '');
        return slug || 'unknown';
    }

    function backlogRenderGraphExplorer(element, id, model) {
        const nodes = Array.isArray(model?.nodes) ? model.nodes : [];
        const edges = Array.isArray(model?.edges) ? model.edges : [];

        backlogDiagramInstances.get(id)?.destroy?.();
        backlogDiagramInstances.delete(id);

        if (nodes.length === 0) {
            const message = model?.emptyMessage ?? 'No graph nodes are available.';
            element.innerHTML = `<p class="tech-graph__status" role="status">${backlogEscapeHtml(message)}</p>`;
            return;
        }

        element.replaceChildren();

        const itemNoun = model?.itemNoun ?? 'items';
        const noSummaryText = model?.noSummaryText ?? 'No summary yet.';
        const selectionHint = model?.selectionHint ?? 'Select a card to spotlight direct neighbours.';
        const statusColors = model?.statusColors ?? {};
        const defaultStatusColor = model?.defaultStatusColor ?? null;
        const statusColor = (status) => statusColors[String(status ?? '').trim().toLowerCase()] ?? defaultStatusColor;

        const nodeById = new Map(nodes.map((node) => [node.id, node]));
        const incoming = new Map();
        const outgoing = new Map();
        for (const node of nodes) {
            incoming.set(node.id, []);
            outgoing.set(node.id, []);
        }

        for (const edge of edges) {
            if (!incoming.has(edge.source) || !outgoing.has(edge.target)) continue;
            incoming.get(edge.source).push(edge.target);
            outgoing.get(edge.target).push(edge.source);
        }

        // A caller that says nothing about views still gets one: every node in a
        // single lane, which is the least surprising thing to draw.
        const views = Array.isArray(model?.views) && model.views.length > 0
            ? model.views
            : [{ id: 'all', label: 'All', layout: 'lanes', groups: [{ key: 'all', label: 'All', nodeIds: nodes.map((node) => node.id) }] }];

        const groupsOf = (view) => (Array.isArray(view?.groups) ? view.groups : []).map((group) => ({
            ...group,
            nodes: (Array.isArray(group.nodeIds) ? group.nodeIds : []).map((nodeId) => nodeById.get(nodeId)).filter(Boolean)
        }));

        const visualizer = backlogGraphElement('div', 'graph-explorer');
        const toolbar = backlogGraphElement('div', 'graph-explorer__toolbar');
        const tabs = backlogGraphElement('div', 'graph-explorer__tabs');
        tabs.setAttribute('role', 'tablist');
        tabs.setAttribute('aria-label', model?.viewsLabel ?? 'Graph views');
        let zoomIndex = BACKLOG_GRAPH_DEFAULT_ZOOM_INDEX;

        const legend = backlogGraphElement('div', 'graph-explorer__legend');
        for (const item of Array.isArray(model?.legend) ? model.legend : []) {
            const swatch = backlogGraphElement('span', `graph-explorer__legend-item graph-explorer__legend-item--${backlogGraphSlug(item.key)}`);
            swatch.textContent = item.label ?? item.key ?? '';
            const color = item.color ?? statusColor(item.key);
            if (color) swatch.style.setProperty('--graph-explorer-legend-color', color);
            legend.appendChild(swatch);
        }

        let activeView = views.some((view) => view.id === model?.defaultViewId) ? model.defaultViewId : views[0].id;
        let selectedId = null;

        const hint = backlogGraphElement('p', 'graph-explorer__hint');
        const viewport = backlogGraphElement('div', 'graph-explorer__viewport');
        const content = backlogGraphElement('div', 'graph-explorer__content');
        const zoomControls = backlogGraphElement('div', 'graph-explorer__zoom');
        zoomControls.setAttribute('aria-label', model?.zoomLabel ?? 'Zoom graph');
        viewport.appendChild(content);
        toolbar.append(tabs, zoomControls, legend);
        visualizer.append(toolbar, hint, viewport);
        element.appendChild(visualizer);

        const listeners = [];
        const viewListeners = [];
        const cardById = new Map();
        const relatedIds = () => new Set([
            selectedId,
            ...(incoming.get(selectedId) ?? []),
            ...(outgoing.get(selectedId) ?? [])
        ].filter(Boolean));

        const applySelectionState = () => {
            const highlighted = selectedId ? relatedIds() : null;
            for (const [cardId, card] of cardById) {
                card.classList.toggle('graph-explorer__card--selected', cardId === selectedId);
                card.classList.toggle('graph-explorer__card--muted', Boolean(highlighted) && !highlighted.has(cardId));
                card.setAttribute('aria-pressed', cardId === selectedId ? 'true' : 'false');
            }
        };

        const applySelection = (nodeId) => {
            selectedId = selectedId === nodeId ? null : nodeId;
            applySelectionState();
        };

        const relationText = (node) => {
            const dependencies = typeof node.dependencies === 'number' ? node.dependencies : (incoming.get(node.id) ?? []).length;
            const dependents = typeof node.dependents === 'number' ? node.dependents : (outgoing.get(node.id) ?? []).length;
            return `${dependencies} dependencies / ${dependents} dependents`;
        };

        const makeCard = (node, density = 'normal') => {
            const status = node.status ?? '';
            const card = backlogGraphElement('button', `graph-explorer__card graph-explorer__card--${backlogGraphSlug(status)} graph-explorer__card--${density}`);
            card.type = 'button';
            card.dataset.nodeId = node.id;
            const color = statusColor(status);
            if (color) card.style.setProperty('--graph-explorer-status-color', color);
            card.title = node.description || node.label;
            card.setAttribute('aria-pressed', node.id === selectedId ? 'true' : 'false');

            const title = backlogGraphElement('span', 'graph-explorer__card-title', node.label);
            const meta = backlogGraphElement('span', 'graph-explorer__card-meta');
            if (node.kind) meta.appendChild(backlogGraphElement('span', 'graph-explorer__pill', node.kind));
            if (status) meta.appendChild(backlogGraphElement('span', 'graph-explorer__pill graph-explorer__pill--status', status));
            const summary = backlogGraphElement('span', 'graph-explorer__card-summary', node.description || noSummaryText);
            const relation = backlogGraphElement('span', 'graph-explorer__card-relations', relationText(node));
            card.append(title, meta, summary, relation);

            const onClick = () => applySelection(node.id);
            card.addEventListener('click', onClick);
            viewListeners.push(() => card.removeEventListener('click', onClick));
            cardById.set(node.id, card);
            return card;
        };

        const makeGroupHeader = (title, count) => {
            const header = backlogGraphElement('header', 'graph-explorer__lane-header');
            header.appendChild(backlogGraphElement('h4', null, title));
            header.appendChild(backlogGraphElement('span', 'graph-explorer__lane-count', String(count)));
            return header;
        };

        const renderLanesLayout = (view) => {
            const canvas = backlogGraphElement('div', 'graph-explorer__canvas graph-explorer__canvas--lanes');
            for (const group of groupsOf(view)) {
                const lane = backlogGraphElement('section', 'graph-explorer__lane');
                lane.setAttribute('aria-label', `${group.label} ${itemNoun}`);
                lane.appendChild(makeGroupHeader(group.label, group.nodes.length));
                for (const node of group.nodes) lane.appendChild(makeCard(node));
                canvas.appendChild(lane);
            }

            return canvas;
        };

        const renderSpineLayout = (view) => {
            const spine = backlogGraphElement('div', 'graph-explorer__spine');
            groupsOf(view).forEach((group, index) => {
                const section = backlogGraphElement('section', 'graph-explorer__spine-section');
                section.setAttribute('aria-label', group.label);
                const left = backlogGraphElement('div', 'graph-explorer__branch graph-explorer__branch--left');
                const center = backlogGraphElement('div', 'graph-explorer__area-node');
                const color = statusColor(group.nodes[0]?.status);
                if (color) center.style.setProperty('--graph-explorer-status-color', color);
                center.appendChild(backlogGraphElement('span', 'graph-explorer__area-index', String(index + 1)));
                center.appendChild(backlogGraphElement('strong', null, group.label));
                center.appendChild(backlogGraphElement('span', null, `${group.nodes.length} ${itemNoun}`));
                const right = backlogGraphElement('div', 'graph-explorer__branch graph-explorer__branch--right');

                group.nodes.forEach((node, nodeIndex) => {
                    const card = makeCard(node, 'compact');
                    const branch = nodeIndex % 2 === 0 ? left : right;
                    branch.appendChild(card);
                });

                section.append(left, center, right);
                spine.appendChild(section);
            });

            return spine;
        };

        const makeClusterNode = (node, x, y) => {
            const status = node.status ?? '';
            const nodeButton = backlogGraphElement('button', `graph-explorer__cloud-node graph-explorer__card--${backlogGraphSlug(status)}`);
            nodeButton.type = 'button';
            nodeButton.dataset.nodeId = node.id;
            nodeButton.style.left = `${x}%`;
            nodeButton.style.top = `${y}%`;
            const color = statusColor(status);
            if (color) nodeButton.style.setProperty('--graph-explorer-status-color', color);
            nodeButton.title = `${node.label}: ${node.description || noSummaryText}`;
            nodeButton.setAttribute('aria-label', [node.label, status, node.kind].filter(Boolean).join(', '));
            nodeButton.setAttribute('aria-pressed', node.id === selectedId ? 'true' : 'false');
            nodeButton.appendChild(backlogGraphElement('span', null, node.label));

            const onClick = () => applySelection(node.id);
            nodeButton.addEventListener('click', onClick);
            viewListeners.push(() => nodeButton.removeEventListener('click', onClick));
            cardById.set(node.id, nodeButton);
            return nodeButton;
        };

        const renderClusterLayout = (view) => {
            const cloud = backlogGraphElement('div', 'graph-explorer__cloud-map');
            cloud.setAttribute('role', 'group');
            cloud.setAttribute('aria-label', view.ariaLabel ?? 'Clustered map with links. Drag the map to pan, or focus it and use arrow keys.');
            cloud.tabIndex = 0;
            const scene = backlogGraphElement('div', 'graph-explorer__cloud-scene');
            const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
            svg.setAttribute('class', 'graph-explorer__cloud-links');
            svg.setAttribute('viewBox', '0 0 100 100');
            svg.setAttribute('preserveAspectRatio', 'none');
            const nodeLayer = backlogGraphElement('div', 'graph-explorer__cloud-nodes');
            const pan = { x: 0, y: 0, dragging: false, pointerId: null, startX: 0, startY: 0, originX: 0, originY: 0 };
            const applyCloudPan = () => {
                scene.style.transform = `translate(${pan.x}px, ${pan.y}px)`;
            };
            const moveCloudPan = (deltaX, deltaY) => {
                pan.x += deltaX;
                pan.y += deltaY;
                applyCloudPan();
            };
            const groups = groupsOf(view);
            const anchors = Array.isArray(view.anchors) && view.anchors.length > 0 ? view.anchors : BACKLOG_GRAPH_CLUSTER_ANCHORS;
            const positions = new Map();

            const addLine = (className, x1, y1, x2, y2) => {
                const line = document.createElementNS('http://www.w3.org/2000/svg', 'line');
                line.setAttribute('class', className);
                line.setAttribute('x1', x1.toFixed(2));
                line.setAttribute('y1', y1.toFixed(2));
                line.setAttribute('x2', x2.toFixed(2));
                line.setAttribute('y2', y2.toFixed(2));
                svg.appendChild(line);
            };

            groups.forEach((group, groupIndex) => {
                const center = anchors[groupIndex % anchors.length];
                const hub = backlogGraphElement('div', 'graph-explorer__cloud-hub');
                hub.style.left = `${center.x}%`;
                hub.style.top = `${center.y}%`;
                hub.textContent = group.label;
                nodeLayer.appendChild(hub);

                group.nodes.forEach((node, nodeIndex) => {
                    const angle = (Math.PI * 2 * nodeIndex / Math.max(group.nodes.length, 1)) + (groupIndex * 0.45);
                    const radius = 9 + Math.min(12, group.nodes.length * 0.42) + ((nodeIndex % 3) * 2.2);
                    const x = Math.min(96, Math.max(4, center.x + Math.cos(angle) * radius));
                    const y = Math.min(94, Math.max(6, center.y + Math.sin(angle) * radius));
                    positions.set(node.id, { x, y });
                    addLine('graph-explorer__cloud-link graph-explorer__cloud-link--spoke', center.x, center.y, x, y);
                    nodeLayer.appendChild(makeClusterNode(node, x, y));
                });
            });

            for (const edge of edges) {
                const source = positions.get(edge.source);
                const target = positions.get(edge.target);
                if (!source || !target) continue;
                addLine('graph-explorer__cloud-link graph-explorer__cloud-link--dependency', source.x, source.y, target.x, target.y);
            }

            const onPointerDown = (event) => {
                if (event.button !== 0 || event.target.closest('.graph-explorer__cloud-node')) return;
                pan.dragging = true;
                pan.pointerId = event.pointerId;
                pan.startX = event.clientX;
                pan.startY = event.clientY;
                pan.originX = pan.x;
                pan.originY = pan.y;
                cloud.classList.add('graph-explorer__cloud-map--dragging');
                cloud.setPointerCapture(event.pointerId);
                event.preventDefault();
            };
            const onPointerMove = (event) => {
                if (!pan.dragging || event.pointerId !== pan.pointerId) return;
                pan.x = pan.originX + event.clientX - pan.startX;
                pan.y = pan.originY + event.clientY - pan.startY;
                applyCloudPan();
            };
            const endDrag = (event) => {
                if (!pan.dragging || event.pointerId !== pan.pointerId) return;
                pan.dragging = false;
                pan.pointerId = null;
                cloud.classList.remove('graph-explorer__cloud-map--dragging');
                if (cloud.hasPointerCapture(event.pointerId)) cloud.releasePointerCapture(event.pointerId);
            };
            const onKeyDown = (event) => {
                const panStep = event.shiftKey ? 72 : 24;
                if (event.key === 'ArrowLeft') moveCloudPan(panStep, 0);
                else if (event.key === 'ArrowRight') moveCloudPan(-panStep, 0);
                else if (event.key === 'ArrowUp') moveCloudPan(0, panStep);
                else if (event.key === 'ArrowDown') moveCloudPan(0, -panStep);
                else if (event.key === 'Home') {
                    pan.x = 0;
                    pan.y = 0;
                    applyCloudPan();
                }
                else return;
                event.preventDefault();
            };
            for (const [eventName, handler] of [['pointerdown', onPointerDown], ['pointermove', onPointerMove], ['pointerup', endDrag], ['pointercancel', endDrag], ['keydown', onKeyDown]]) {
                cloud.addEventListener(eventName, handler);
                viewListeners.push(() => cloud.removeEventListener(eventName, handler));
            }

            scene.append(svg, nodeLayer);
            cloud.appendChild(scene);
            return cloud;
        };

        const removeCardListeners = () => {
            while (viewListeners.length > 0) viewListeners.pop()?.();
        };

        const applyZoomState = () => {
            const zoom = BACKLOG_GRAPH_ZOOM_LEVELS[zoomIndex];
            content.style.transform = `scale(${zoom})`;
            content.style.transformOrigin = 'top left';
            content.style.marginRight = `${Math.round((zoom - 1) * 100)}%`;
            content.style.marginBottom = `${Math.round((zoom - 1) * 100)}%`;
            for (const button of zoomControls.querySelectorAll('[data-zoom-action]')) {
                button.disabled = (button.dataset.zoomAction === 'out' && zoomIndex === 0) || (button.dataset.zoomAction === 'in' && zoomIndex === BACKLOG_GRAPH_ZOOM_LEVELS.length - 1);
            }
            const value = zoomControls.querySelector('.graph-explorer__zoom-value');
            if (value) value.textContent = `${Math.round(zoom * 100)}%`;
        };

        const changeZoom = (action) => {
            if (action === 'out') zoomIndex = Math.max(0, zoomIndex - 1);
            if (action === 'in') zoomIndex = Math.min(BACKLOG_GRAPH_ZOOM_LEVELS.length - 1, zoomIndex + 1);
            if (action === 'reset') zoomIndex = BACKLOG_GRAPH_DEFAULT_ZOOM_INDEX;
            applyZoomState();
        };

        const renderActiveView = () => {
            removeCardListeners();
            cardById.clear();
            content.replaceChildren();
            const definition = views.find((view) => view.id === activeView) ?? views[0];
            hint.textContent = [definition.hint, selectionHint].filter(Boolean).join(' ');
            content.id = `${id}-${definition.id}-view`;
            content.dataset.view = definition.id;
            content.dataset.layout = definition.layout ?? 'lanes';
            content.appendChild(
                definition.layout === 'cluster'
                    ? renderClusterLayout(definition)
                    : definition.layout === 'spine'
                        ? renderSpineLayout(definition)
                        : renderLanesLayout(definition)
            );
            applySelectionState();
            applyZoomState();
        };

        const zoomOut = backlogGraphElement('button', 'graph-explorer__zoom-button', '-');
        zoomOut.type = 'button';
        zoomOut.dataset.zoomAction = 'out';
        zoomOut.setAttribute('aria-label', 'Zoom out');
        const zoomValue = backlogGraphElement('span', 'graph-explorer__zoom-value', '100%');
        const zoomReset = backlogGraphElement('button', 'graph-explorer__zoom-button', 'Reset');
        zoomReset.type = 'button';
        zoomReset.dataset.zoomAction = 'reset';
        zoomReset.setAttribute('aria-label', 'Reset zoom');
        const zoomIn = backlogGraphElement('button', 'graph-explorer__zoom-button', '+');
        zoomIn.type = 'button';
        zoomIn.dataset.zoomAction = 'in';
        zoomIn.setAttribute('aria-label', 'Zoom in');
        zoomControls.append(zoomOut, zoomValue, zoomReset, zoomIn);
        for (const button of [zoomOut, zoomReset, zoomIn]) {
            const onClick = () => changeZoom(button.dataset.zoomAction);
            button.addEventListener('click', onClick);
            listeners.push(() => button.removeEventListener('click', onClick));
        }

        for (const view of views) {
            const tab = backlogGraphElement('button', 'graph-explorer__tab', view.label ?? view.id);
            tab.type = 'button';
            tab.dataset.view = view.id;
            tab.setAttribute('role', 'tab');
            tab.setAttribute('aria-controls', `${id}-${view.id}-view`);
            const onClick = () => {
                activeView = view.id;
                for (const button of tabs.querySelectorAll('.graph-explorer__tab')) {
                    const isSelected = button.dataset.view === activeView;
                    button.classList.toggle('graph-explorer__tab--active', isSelected);
                    button.setAttribute('aria-selected', isSelected ? 'true' : 'false');
                }
                renderActiveView();
            };
            tab.addEventListener('click', onClick);
            listeners.push(() => tab.removeEventListener('click', onClick));
            tabs.appendChild(tab);
        }

        const selectedTab = tabs.querySelector(`[data-view="${activeView}"]`);
        selectedTab?.classList.add('graph-explorer__tab--active');
        selectedTab?.setAttribute('aria-selected', 'true');
        for (const tab of tabs.querySelectorAll('.graph-explorer__tab:not(.graph-explorer__tab--active)')) tab.setAttribute('aria-selected', 'false');

        // Registered in the diagram registry so `backlogDiagrams.dispose` — the one
        // teardown call every diagram component makes — finds this too.
        backlogDiagramInstances.set(id, {
            destroy() {
                removeCardListeners();
                for (const remove of listeners) remove();
            }
        });

        renderActiveView();
    }


    /*
        The Devbook atlas: a graph drawn as a place rather than a chart.

        Nodes sit in three dimensions, clustered by group, and the picture is a
        perspective projection of that onto a canvas. Depth is the point — it is
        what lets sixty-odd nodes and a hundred and forty edges read as a shape
        instead of a hairball, and it is why the layout is 3D even though the
        surface is 2D.

        No WebGL and no graph library. Sixty nodes painted with gradients and
        quadratic curves is nothing for a 2D context, and a local-first desktop app
        should not need a CDN or a bundled engine to draw its own technology stack.
        The trade is real — no shaders, so the glow is a radial gradient — and it
        buys a renderer that cannot fail to load.

        The layout is deterministic. Every position comes from the node's ordinal
        and its group's index through a Fibonacci distribution, never from a random
        number, so the same graph draws the same picture twice. That is what makes
        a screenshot of it worth comparing.

        Selection is not decided here. A pick is reported to .NET and the highlight
        is set when .NET says so, because the sheet, the list and this canvas have
        to agree and only one of them can be the one that knows.
    */

    // Reference geometry. The radius curve is log so that the difference between
    // one dependent and four is visible, which is where most of the graph lives —
    // a linear scale spends its whole range on the two or three hubs.
    const BACKLOG_ATLAS_FOV = 50;
    const BACKLOG_ATLAS_MIN_RADIUS = 2.2;
    const BACKLOG_ATLAS_RADIUS_SPAN = 6.5;
    const BACKLOG_ATLAS_WORLD = 150;
    const BACKLOG_ATLAS_MIN_DISTANCE = 180;
    const BACKLOG_ATLAS_MAX_DISTANCE = 620;
    const BACKLOG_ATLAS_GOLDEN = Math.PI * (3 - Math.sqrt(5));

    // Every colour is read off the root at render time rather than written here.
    // The fallbacks are the token values as `.devbook/design/color-scheme.md` states them,
    // and exist only for a context with no stylesheet attached yet.
    const BACKLOG_ATLAS_TOKENS = {
        ready: ['--chart-ramp-1', '#6B5A2B'],
        draft: ['--chart-ramp-2', '#8C7433'],
        blocked: ['--chart-ramp-3', '#C39B3F'],
        active: ['--chart-ramp-4', '#F2C14E'],
        done: ['--chart-ramp-4', '#F2C14E'],
        archived: ['--chart-track', '#3A3527'],
        unknown: ['--chart-track', '#3A3527'],
        edge: ['--chart-grid', '#545459'],
        ink: ['--chart-ink', '#F8F9FA'],
        inkMuted: ['--chart-ink-muted', '#CED4DA'],
        surface: ['--chart-surface', '#202023'],
        focus: ['--color-border-focus', '#F2C14E']
    };

    function backlogAtlasPalette() {
        const styles = getComputedStyle(document.documentElement);
        const palette = {};

        for (const [name, pair] of Object.entries(BACKLOG_ATLAS_TOKENS)) {
            palette[name] = (styles.getPropertyValue(pair[0]) || '').trim() || pair[1];
        }

        return palette;
    }

    function backlogAtlasTone(palette, node) {
        return palette[node.toneSlug] ?? palette.unknown;
    }

    /*
        Points spread evenly over a sphere, by index.

        The golden angle is what makes this even without being regular: a lattice
        would put nodes in visible rows that mean nothing, and a random scatter
        would clump and would not survive a reload. Deterministic and even is
        exactly what a layout wants.
    */
    function backlogAtlasSpherePoint(index, count, radius) {
        if (count <= 1) return { x: 0, y: 0, z: 0 };

        const y = 1 - (index / (count - 1)) * 2;
        const ring = Math.sqrt(Math.max(0, 1 - y * y));
        const theta = BACKLOG_ATLAS_GOLDEN * index;

        return {
            x: Math.cos(theta) * ring * radius,
            y: y * radius,
            z: Math.sin(theta) * ring * radius
        };
    }

    /*
        Where each group sits, and how big a ball its members fill.

        Groups are placed on a sphere of their own so no cluster hides behind
        another, and a cluster's radius grows with the square root of its size so a
        layer with thirty technologies is denser than one with four rather than
        swallowing the map.

        Boundary nodes — chapters in other devbook folders — go to the middle and
        to the back. They are not part of the stack; they are what it leans on from
        outside, and putting them behind everything says that without a legend.
    */
    function backlogAtlasClusters(model) {
        const groups = new Map();

        for (const node of model.nodes) {
            const key = node.group || 'Unassigned';
            if (!groups.has(key)) {
                groups.set(key, { key, label: key, index: node.groupIndex ?? groups.size, nodes: [] });
            }

            groups.get(key).nodes.push(node);
        }

        const ordered = [...groups.values()].sort((left, right) => left.index - right.index);
        const placed = ordered.filter((group) => group.index >= 0);

        for (const group of ordered) {
            group.radius = 26 + Math.sqrt(group.nodes.length) * 13;

            if (group.index < 0) {
                group.center = { x: 0, y: 0, z: -BACKLOG_ATLAS_WORLD * 1.15 };
                continue;
            }

            const seat = placed.indexOf(group);
            group.center = backlogAtlasSpherePoint(seat, Math.max(placed.length, 2), BACKLOG_ATLAS_WORLD);
        }

        return ordered;
    }

    function backlogAtlasLayout(model) {
        const clusters = backlogAtlasClusters(model);
        const maxInDegree = model.nodes.reduce((most, node) => Math.max(most, node.inDegree || 0), 0);
        const scale = Math.log1p(Math.max(maxInDegree, 1));
        const points = [];

        for (const cluster of clusters) {
            // Ordinal, not array position: document order is a fact about the
            // knowledge and survives a node being added above this one.
            const members = [...cluster.nodes].sort((left, right) => (left.ordinal ?? 0) - (right.ordinal ?? 0));

            members.forEach((node, seat) => {
                const offset = backlogAtlasSpherePoint(seat, Math.max(members.length, 2), cluster.radius);
                const radius = BACKLOG_ATLAS_MIN_RADIUS
                    + (scale > 0 ? Math.log1p(node.inDegree || 0) / scale : 0) * BACKLOG_ATLAS_RADIUS_SPAN;

                points.push({
                    node,
                    cluster,
                    radius,
                    x: cluster.center.x + offset.x,
                    y: cluster.center.y + offset.y,
                    z: cluster.center.z + offset.z
                });
            });
        }

        const byId = new Map(points.map((point) => [point.node.id, point]));
        const links = [];

        for (const edge of model.edges ?? []) {
            const from = byId.get(edge.source);
            const to = byId.get(edge.target);
            if (!from || !to) continue;

            // A curve, not a chord. Straight lines between sixty points in a ball
            // all cross the middle and the middle becomes a smear; bowing each one
            // outward keeps them readable as separate edges. The bow is derived
            // from the endpoints, so it never moves on its own.
            const midX = (from.x + to.x) / 2;
            const midY = (from.y + to.y) / 2;
            const midZ = (from.z + to.z) / 2;
            const span = Math.hypot(to.x - from.x, to.y - from.y, to.z - from.z);
            const lift = 1 + (span / (BACKLOG_ATLAS_WORLD * 5));

            links.push({
                from,
                to,
                control: { x: midX * lift, y: midY * lift, z: midZ * lift },
                // Both optional and both the host's: words drawn on the edge (the
                // Brain atlas writes a repo: link's alias there), and a dash for a
                // link the host says cannot be followed.
                label: typeof edge.label === 'string' && edge.label.length > 0 ? edge.label : null,
                dashed: edge.dashed === true
            });
        }

        return { clusters, points, byId, links };
    }

    function backlogAtlasProject(point, view) {
        const cosYaw = Math.cos(view.yaw);
        const sinYaw = Math.sin(view.yaw);
        const cosPitch = Math.cos(view.pitch);
        const sinPitch = Math.sin(view.pitch);

        const dx = point.x - view.target.x;
        const dy = point.y - view.target.y;
        const dz = point.z - view.target.z;

        const rx = dx * cosYaw - dz * sinYaw;
        const rz = dx * sinYaw + dz * cosYaw;
        const ry = dy * cosPitch - rz * sinPitch;
        const depth = dy * sinPitch + rz * cosPitch + view.distance;

        // Behind the eye, or on it. Reported rather than clamped: a caller that
        // drew it anyway would get a point mirrored through the origin.
        if (depth <= 1) return null;

        const k = view.focal / depth;
        return { x: view.width / 2 + rx * k, y: view.height / 2 - ry * k, depth, scale: k };
    }

    function backlogAtlasRender(element, id, model, dotnet) {
        backlogDiagramInstances.get(id)?.destroy?.();
        element.replaceChildren();

        const nodes = Array.isArray(model?.nodes) ? model.nodes : [];
        if (nodes.length === 0) {
            const empty = backlogGraphElement('p', 'graph-atlas__status', model?.emptyMessage ?? 'No atlas nodes are available.');
            empty.setAttribute('role', 'status');
            element.append(empty);
            return;
        }

        const canvas = document.createElement('canvas');
        canvas.className = 'graph-atlas__surface';
        // The picture is not the control. The list beside it is, so this is kept
        // off the accessibility tree entirely rather than given a label that would
        // announce sixty technologies as one unnavigable blob.
        canvas.setAttribute('aria-hidden', 'true');
        canvas.tabIndex = -1;
        element.append(canvas);

        const context = canvas.getContext('2d');
        if (!context) {
            const failed = backlogGraphElement('p', 'graph-atlas__status', 'The atlas could not be drawn here.');
            failed.setAttribute('role', 'status');
            element.append(failed);
            return;
        }

        const layout = backlogAtlasLayout(model);
        let palette = backlogAtlasPalette();
        const reduceMotion = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null;

        const view = {
            yaw: 0.6,
            pitch: 0.25,
            distance: 420,
            target: { x: 0, y: 0, z: 0 },
            desired: { x: 0, y: 0, z: 0 },
            width: 0,
            height: 0,
            focal: 0
        };

        let selectedId = null;
        let hoveredId = null;
        let neighbours = new Set();
        let frame = 0;
        let painted = [];

        const adjacency = new Map();
        for (const link of layout.links) {
            if (!adjacency.has(link.from.node.id)) adjacency.set(link.from.node.id, new Set());
            if (!adjacency.has(link.to.node.id)) adjacency.set(link.to.node.id, new Set());
            adjacency.get(link.from.node.id).add(link.to.node.id);
            adjacency.get(link.to.node.id).add(link.from.node.id);
        }

        function resize() {
            const ratio = window.devicePixelRatio || 1;
            const box = canvas.getBoundingClientRect();
            const width = Math.max(1, Math.round(box.width));
            const height = Math.max(1, Math.round(box.height));

            // The backing store is sized in device pixels and the context scaled to
            // match, or the whole atlas is soft at the 125% and 150% Windows uses by
            // default — which is most of the machines this runs on.
            canvas.width = Math.round(width * ratio);
            canvas.height = Math.round(height * ratio);
            context.setTransform(ratio, 0, 0, ratio, 0, 0);

            view.width = width;
            view.height = height;
            view.focal = (height / 2) / Math.tan((BACKLOG_ATLAS_FOV * Math.PI / 180) / 2);
            schedule();
        }

        function schedule() {
            if (frame) return;
            frame = requestAnimationFrame(() => {
                frame = 0;
                draw();
            });
        }

        function settleTarget() {
            const dx = view.desired.x - view.target.x;
            const dy = view.desired.y - view.target.y;
            const dz = view.desired.z - view.target.z;

            if (Math.hypot(dx, dy, dz) < 0.35) {
                view.target.x = view.desired.x;
                view.target.y = view.desired.y;
                view.target.z = view.desired.z;
                return false;
            }

            // Reduced motion moves the camera without animating it. The rule is that
            // the motion goes, not that the function does — the reader still arrives.
            if (reduceMotion && reduceMotion.matches) {
                view.target.x = view.desired.x;
                view.target.y = view.desired.y;
                view.target.z = view.desired.z;
                return false;
            }

            view.target.x += dx * 0.14;
            view.target.y += dy * 0.14;
            view.target.z += dz * 0.14;
            return true;
        }

        // A node's radius is a world quantity, so it is projected like every other
        // world quantity — scale already carries the perspective divide. Applying a
        // second constant factor on top of it, as an early draft did, paints every
        // node hundreds of pixels across and the map is one flat blob.
        function nodeSize(point) {
            return Math.max(1.6, point.radius * point.projected.scale);
        }

        function draw() {
            const moving = settleTarget();
            context.clearRect(0, 0, view.width, view.height);

            for (const point of layout.points) {
                point.projected = backlogAtlasProject(point, view);
            }

            drawLinks();

            painted = layout.points
                .filter((point) => point.projected)
                .sort((left, right) => right.projected.depth - left.projected.depth);

            for (const point of painted) {
                drawNode(point);
            }

            // Node labels first, so an edge's label can step around them rather
            // than sit over one; both read the boxes already drawn.
            const taken = drawLabels();
            drawLinkLabels((getComputedStyle(document.documentElement).getPropertyValue('--font-family-base') || '').trim()
                || 'system-ui, sans-serif', taken);

            if (moving) schedule();
        }

        function emphasis(nodeId) {
            if (!selectedId) return 1;
            if (nodeId === selectedId) return 1;
            return neighbours.has(nodeId) ? 0.72 : 0.16;
        }

        function drawLinks() {
            context.lineCap = 'round';

            for (const link of layout.links) {
                const from = link.from.projected;
                const to = link.to.projected;
                if (!from || !to) continue;

                const control = backlogAtlasProject(link.control, view);
                if (!control) continue;

                const lit = selectedId
                    && (link.from.node.id === selectedId || link.to.node.id === selectedId);
                const strength = selectedId ? (lit ? 0.85 : 0.07) : 0.26;

                context.globalAlpha = link.dashed ? Math.min(1, strength * 1.6) : strength;
                context.strokeStyle = lit ? palette.focus : palette.edge;
                context.lineWidth = Math.max(0.5, (lit ? 2.2 : 1.2) * ((from.scale + to.scale) / 2));
                // The dash scales with the line so it still reads as a dash up
                // close and does not smear into a solid line far away.
                context.setLineDash(link.dashed ? [Math.max(2, context.lineWidth * 3), Math.max(2, context.lineWidth * 2.5)] : []);
                context.beginPath();
                context.moveTo(from.x, from.y);
                context.quadraticCurveTo(control.x, control.y, to.x, to.y);
                context.stroke();
            }

            context.setLineDash([]);
            context.globalAlpha = 1;
        }

        /*
            The words a host put on an edge, at the middle of its curve: the point
            at t = 0.5 of the quadratic, which is where the eye looks for a label.
            Drawn after the nodes and their labels, and only for an edge that is
            not dimmed by a selection elsewhere — a label on a line the reader is
            told to ignore is noise.

            In a dense or flat layout the middle of a curve can fall on a node's
            own label, or on another edge's, and two words drawn over each other
            say neither. So the middle is only the first seat tried: further along
            the curve each way, then just above and below it. An edge whose every
            seat is taken goes unlabelled — the node labels are what the reader
            navigates by, so they win.
        */
        const BACKLOG_ATLAS_LINK_LABEL_SEATS = [
            { t: 0.5, dy: 0 },
            { t: 0.35, dy: 0 },
            { t: 0.65, dy: 0 },
            { t: 0.5, dy: -16 },
            { t: 0.5, dy: 16 },
            { t: 0.25, dy: 0 },
            { t: 0.75, dy: 0 }
        ];

        function backlogAtlasBoxesMeet(left, right) {
            return left.x < right.x + right.width
                && right.x < left.x + left.width
                && left.y < right.y + right.height
                && right.y < left.y + left.height;
        }

        function drawLinkLabels(font, taken) {
            context.font = '400 11px ' + font;
            context.textAlign = 'center';
            context.textBaseline = 'middle';

            for (const link of layout.links) {
                if (!link.label) continue;

                const from = link.from.projected;
                const to = link.to.projected;
                if (!from || !to) continue;

                const control = backlogAtlasProject(link.control, view);
                if (!control) continue;

                const lit = selectedId
                    && (link.from.node.id === selectedId || link.to.node.id === selectedId);
                if (selectedId && !lit) continue;

                const width = context.measureText(link.label).width;
                let seat = null;

                for (const candidate of BACKLOG_ATLAS_LINK_LABEL_SEATS) {
                    const u = 1 - candidate.t;
                    const x = u * u * from.x + 2 * u * candidate.t * control.x + candidate.t * candidate.t * to.x;
                    const y = u * u * from.y + 2 * u * candidate.t * control.y + candidate.t * candidate.t * to.y + candidate.dy;
                    const box = { x: x - width / 2 - 4, y: y - 8, width: width + 8, height: 16 };

                    if (!taken.some((other) => backlogAtlasBoxesMeet(box, other))) {
                        seat = { x, y, box };
                        break;
                    }
                }

                if (!seat) continue;
                taken.push(seat.box);

                context.fillStyle = palette.surface;
                context.globalAlpha = 0.8;
                context.beginPath();
                context.roundRect(seat.box.x, seat.box.y, seat.box.width, seat.box.height, 3);
                context.fill();

                context.globalAlpha = lit ? 1 : 0.85;
                context.fillStyle = lit ? palette.ink : palette.inkMuted;
                context.fillText(link.label, seat.x, seat.y);
            }

            context.globalAlpha = 1;
        }

        function drawNode(point) {
            const projected = point.projected;
            const size = nodeSize(point);
            const tone = backlogAtlasTone(palette, point.node);
            const alpha = emphasis(point.node.id);
            const selected = point.node.id === selectedId;
            const hovered = point.node.id === hoveredId;

            // The glow is what gives a flat context depth: a node near the eye
            // spills further than one behind it, so the eye reads the order before
            // it reads the sizes.
            const halo = context.createRadialGradient(projected.x, projected.y, size * 0.2, projected.x, projected.y, size * 2.6);
            halo.addColorStop(0, tone);
            halo.addColorStop(1, 'transparent');
            // Hover lifts the glow and nothing else — enough to say "this is the one
            // under the pointer", not enough to be mistaken for a state.
            context.globalAlpha = alpha * (selected ? 0.5 : hovered ? 0.34 : 0.22);
            context.fillStyle = halo;
            context.beginPath();
            context.arc(projected.x, projected.y, size * 2.6, 0, Math.PI * 2);
            context.fill();

            context.globalAlpha = alpha;

            // Shape carries what one hue cannot. `hold` is a square and a retired or
            // unrecognised status is a hollow ring, so the ladder stays legible
            // without relying on where a tone sits on the ramp.
            const slug = point.node.toneSlug;
            context.fillStyle = tone;
            context.strokeStyle = tone;
            context.lineWidth = Math.max(1, size * 0.34);
            context.beginPath();

            if (slug === 'blocked') {
                context.rect(projected.x - size, projected.y - size, size * 2, size * 2);
                context.fill();
            } else if (slug === 'archived' || !slug) {
                context.arc(projected.x, projected.y, size, 0, Math.PI * 2);
                context.stroke();
            } else {
                context.arc(projected.x, projected.y, size, 0, Math.PI * 2);
                context.fill();
            }

            // The ring is what selection looks like, and only selection. Hover wore
            // the same ring, so moving the pointer across the map read as picking
            // everything it passed over — and the one node that actually was
            // selected stopped standing out.
            if (selected) {
                context.globalAlpha = 1;
                context.strokeStyle = palette.focus;
                context.lineWidth = Math.max(1.2, size * 0.24);
                context.beginPath();
                context.arc(projected.x, projected.y, size * 1.9, 0, Math.PI * 2);
                context.stroke();
            }

            context.globalAlpha = 1;
        }

        /*
            Labels for the few nodes big enough to earn one, plus whatever is
            selected or hovered.

            Labelling everything is how a graph becomes unreadable — sixty
            overlapping words say less than none. The threshold is on the projected
            size, so what is named changes as the reader moves closer, which is the
            behaviour a map has.
        */
        function drawLabels() {
            const font = (getComputedStyle(document.documentElement).getPropertyValue('--font-family-base') || '').trim()
                || 'system-ui, sans-serif';
            const drawn = [];

            // Every label pill drawn, and every node dot, as the boxes an edge's
            // label must stay clear of (drawLinkLabels).
            const boxes = painted.map((point) => {
                const size = nodeSize(point);
                return { x: point.projected.x - size, y: point.projected.y - size, width: size * 2, height: size * 2 };
            });

            for (let index = painted.length - 1; index >= 0; index--) {
                const point = painted[index];
                const projected = point.projected;
                const size = nodeSize(point);
                const selected = point.node.id === selectedId;
                const hovered = point.node.id === hoveredId;

                if (!selected && !hovered && size < 7) continue;
                if (selectedId && !selected && !neighbours.has(point.node.id)) continue;

                const y = projected.y - size - 7;
                let clash = false;

                for (const seat of drawn) {
                    if (Math.abs(seat.y - y) < 13 && Math.abs(seat.x - projected.x) < 78) {
                        clash = true;
                        break;
                    }
                }

                if (clash) continue;
                drawn.push({ x: projected.x, y });

                context.font = (selected ? '600 13px ' : '400 12px ') + font;
                context.textAlign = 'center';
                context.textBaseline = 'bottom';

                // A pill behind the word rather than a stroke around it: a wash of
                // the surface colour reads as the label sitting on the map, and an
                // outline reads as a mistake.
                const width = context.measureText(point.node.label).width;
                context.fillStyle = palette.surface;
                context.globalAlpha = selected ? 0.92 : 0.72;
                context.beginPath();
                context.roundRect(projected.x - width / 2 - 6, y - 15, width + 12, 18, 4);
                context.fill();

                context.globalAlpha = 1;
                context.fillStyle = selected ? palette.ink : palette.inkMuted;
                context.fillText(point.node.label, projected.x, y);
                boxes.push({ x: projected.x - width / 2 - 6, y: y - 15, width: width + 12, height: 18 });
            }

            context.globalAlpha = 1;
            return boxes;
        }

        function pick(clientX, clientY) {
            const box = canvas.getBoundingClientRect();
            const x = clientX - box.left;
            const y = clientY - box.top;

            // `painted` runs far to near, so the last match is the one nearest the
            // eye — which is the one the reader believes they clicked.
            let hit = null;

            for (const point of painted) {
                if (!point.projected) continue;

                // Generously: the drawn node is small, and a pointer target that
                // matches the ink exactly is one nobody can hit.
                const reach = Math.max(nodeSize(point) * 1.8, 11);
                if (Math.hypot(point.projected.x - x, point.projected.y - y) <= reach) hit = point;
            }

            return hit;
        }

        function applySelection(nodeId) {
            selectedId = nodeId || null;
            neighbours = selectedId ? (adjacency.get(selectedId) ?? new Set()) : new Set();

            const point = selectedId ? layout.byId.get(selectedId) : null;
            view.desired = point ? { x: point.x, y: point.y, z: point.z } : { x: 0, y: 0, z: 0 };
            schedule();
        }

        const listeners = [];

        function on(target, type, handler, options) {
            target.addEventListener(type, handler, options);
            listeners.push(() => target.removeEventListener(type, handler, options));
        }

        let dragging = false;
        let dragged = false;
        let lastX = 0;
        let lastY = 0;

        on(canvas, 'pointerdown', (event) => {
            if (event.button !== 0) return;
            dragging = true;
            dragged = false;
            lastX = event.clientX;
            lastY = event.clientY;
            canvas.setPointerCapture(event.pointerId);
            canvas.classList.add('graph-atlas__surface--dragging');
        });

        on(canvas, 'pointermove', (event) => {
            if (!dragging) {
                const hit = pick(event.clientX, event.clientY);
                const next = hit ? hit.node.id : null;

                // Only on an actual change. Repainting per pointermove is how a
                // cheap scene becomes an expensive one.
                if (next !== hoveredId) {
                    hoveredId = next;
                    canvas.style.cursor = next ? 'pointer' : '';
                    schedule();
                }

                return;
            }

            const dx = event.clientX - lastX;
            const dy = event.clientY - lastY;
            if (Math.abs(dx) + Math.abs(dy) > 3) dragged = true;
            lastX = event.clientX;
            lastY = event.clientY;

            view.yaw += dx * 0.006;
            // Stopped short of the poles, where the projection degenerates and the
            // map appears to flip.
            view.pitch = Math.max(-1.35, Math.min(1.35, view.pitch + dy * 0.006));
            schedule();
        });

        function endDrag(event) {
            if (!dragging) return;
            dragging = false;
            canvas.classList.remove('graph-atlas__surface--dragging');
            if (canvas.hasPointerCapture && canvas.hasPointerCapture(event.pointerId)) {
                canvas.releasePointerCapture(event.pointerId);
            }
        }

        on(canvas, 'pointerup', (event) => {
            const wasDragging = dragging;
            const moved = dragged;
            endDrag(event);

            if (!wasDragging || moved) return;

            const hit = pick(event.clientX, event.clientY);
            // Clicking the selected node clears it, which is how a reader closes the
            // sheet without going looking for the button.
            const next = hit ? (hit.node.id === selectedId ? null : hit.node.id) : null;

            if (dotnet && dotnet.invokeMethodAsync) dotnet.invokeMethodAsync('NodePicked', next);
        });

        on(canvas, 'pointercancel', endDrag);

        /*
            Zoom is a ratio, not a subtraction.

            A fixed step in world units moves the camera by a constant distance,
            which is a huge jump when you are already close and barely anything when
            you are far out — so the same notch of the wheel does two different
            things depending on where you happen to be. Multiplying keeps every
            notch the same *apparent* amount of movement.

            The delta is normalised first because a wheel reports in three different
            units: pixels, lines and pages. Trusting deltaY raw makes a mouse that
            reports lines zoom about forty times slower than a trackpad.
        */
        on(canvas, 'wheel', (event) => {
            event.preventDefault();

            const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? view.height : 1;
            // Clamped so one flick of a high-resolution trackpad cannot cross the
            // whole range in a single event.
            const notches = Math.max(-4, Math.min(4, (event.deltaY * unit) / 100));

            view.distance = Math.max(
                BACKLOG_ATLAS_MIN_DISTANCE,
                Math.min(BACKLOG_ATLAS_MAX_DISTANCE, view.distance * Math.pow(1.18, notches)));
            schedule();
        }, { passive: false });

        // WebView2 drops the drawing context on resume and on a display change, with
        // no error anywhere. Telling .NET is what gets the model handed over again.
        on(canvas, 'contextlost', (event) => {
            event.preventDefault();
            if (dotnet && dotnet.invokeMethodAsync) dotnet.invokeMethodAsync('RendererLost');
        });

        const observer = new ResizeObserver(() => resize());
        observer.observe(canvas);
        listeners.push(() => observer.disconnect());

        // The palette is read off the root, so a stylesheet arriving late would
        // otherwise leave the picture painted in the fallbacks until something asked
        // it to look again.
        const repaint = () => {
            palette = backlogAtlasPalette();
            schedule();
        };

        on(window, 'focus', repaint);

        backlogDiagramInstances.set(id, {
            select(nodeId) {
                applySelection(nodeId);
            },
            destroy() {
                if (frame) cancelAnimationFrame(frame);
                frame = 0;
                for (const remove of listeners) remove();
                listeners.length = 0;
            }
        });

        resize();
    }

    window.backlogGraphAtlas = {
        render(element, id, model, dotnet) {
            backlogAtlasRender(element, id, model, dotnet);
        },
        select(id, nodeId) {
            const instance = backlogDiagramInstances.get(id);
            if (instance && instance.select) instance.select(nodeId || null);
        }
    };

    /*
        The Lobes atlas: scopes drawn as brains.

        The same renderer family as the atlas above — a 2D context, a perspective
        projection, no library — with a different reading of the model. Here a
        node is a mark in one region of one scope's brain, and the region decides
        the shape it packs into: Frontal and Temporal dense, Parietal, Occipital
        and Cerebellum loose clouds, the Brain stem and the repository hubs a few
        ringed hubs, and a faint dust of points tracing the brain's outline.

        Every position is derived from the mark's id, never from a shared random
        sequence, so a mark keeps its seat when another is added and the same
        model draws the same picture twice.

        Every colour is a design token read off the root at render time
        (`.devbook/design/color-scheme.md`): the Brain wears cool tones round its
        accent, `color-band-2`; a devbook wears gold; a ghost wears the muted ink.
        A token that is not there yet falls back to the atlas palette above, so
        nothing here writes a colour of its own.

        The canvas is `aria-hidden` and untabbable, exactly as the atlas's is: the
        index beside it is the control, and a pick is reported to .NET, which
        decides what is selected and says so through `select`.
    */

    // The brain's anatomy, in world units with y pointing down the screen. Each
    // region's centre sits inside an ellipsoid shell whose radii are below.
    const BACKLOG_LOBES_CENTRES = {
        frontal: [-40, -110, 240],
        parietal: [20, -200, -40],
        temporal: [-200, 40, 80],
        occipital: [280, -10, -270],
        cerebellum: [130, 190, -200],
        stem: [30, 300, 0]
    };

    const BACKLOG_LOBES_SHELL = { x: 340, y: 290, z: 430, lift: -20 };

    // How a region packs: dense regions are a tight gaussian, clouds a loose
    // ball whose radius grows with how much is in it. `reference` is the count
    // the radius is tuned at.
    const BACKLOG_LOBES_PACKING = {
        frontal: { shape: 'dense', spread: 42, reference: 94, glow: 0.4 },
        temporal: { shape: 'dense', spread: 26, reference: 31, glow: 0.4, pair: [[-20, 10, 20], [120, -50, -50]] },
        parietal: { shape: 'cloud', spread: 180, reference: 420, glow: 0.07 },
        occipital: { shape: 'cloud', spread: 80, reference: 60, glow: 0.07 },
        cerebellum: { shape: 'cloud', spread: 155, reference: 210, glow: 0.07 },
        stem: { shape: 'cloud', spread: 60, reference: 20, glow: 0.07 }
    };

    // Tokens per scope kind and region. Cool for the Brain round its accent,
    // gold for a devbook, the muted ink for a ghost. No other band hue: the
    // band set marks a repository's identity, and a third hue on the map would
    // read as one more repository.
    const BACKLOG_LOBES_TOKENS = {
        brain: {
            frontal: '--color-band-2',
            parietal: '--color-band-2',
            temporal: '--color-text-primary',
            occipital: '--color-band-2',
            cerebellum: '--color-text-secondary',
            stem: '--color-text-primary',
            dust: '--color-border-strong',
            accent: '--color-band-2'
        },
        devbook: {
            frontal: '--color-primary',
            parietal: '--color-primary-light',
            temporal: '--color-primary-dark',
            occipital: '--color-primary-light',
            cerebellum: '--color-primary-dark',
            stem: '--color-text-primary',
            dust: '--color-primary-dark',
            accent: '--color-primary'
        },
        ghost: {
            frontal: '--color-text-secondary',
            parietal: '--color-text-secondary',
            temporal: '--color-text-secondary',
            occipital: '--color-text-secondary',
            cerebellum: '--color-text-secondary',
            stem: '--color-text-secondary',
            accent: '--color-text-secondary'
        },
        ink: '--color-text-primary',
        inkMuted: '--color-text-secondary',
        surface: '--chart-surface',
        focus: '--color-border-focus'
    };

    const BACKLOG_LOBES_DUST = { brain: 170, devbook: 120 };
    const BACKLOG_LOBES_PERSPECTIVE = 1500;
    const BACKLOG_LOBES_SATELLITE = [520, -300, 160];

    // The camera a reader left each atlas at, per layout, so a region toggle —
    // which hands over a new model and so a new render — does not snap the view
    // back. A new layout starts from the default view, as switching scope should.
    const backlogLobesCameras = new Map();

    function backlogLobesPalette() {
        const styles = getComputedStyle(document.documentElement);
        const fallback = backlogAtlasPalette();
        const read = (name, otherwise) => (styles.getPropertyValue(name) || '').trim() || otherwise;
        const palette = {
            ink: read(BACKLOG_LOBES_TOKENS.ink, fallback.ink),
            inkMuted: read(BACKLOG_LOBES_TOKENS.inkMuted, fallback.inkMuted),
            surface: read(BACKLOG_LOBES_TOKENS.surface, fallback.surface),
            focus: read(BACKLOG_LOBES_TOKENS.focus, fallback.focus),
            font: read('--font-family-mono', read('--font-family-base', 'monospace'))
        };

        for (const kind of ['brain', 'devbook', 'ghost']) {
            palette[kind] = {};
            for (const [region, token] of Object.entries(BACKLOG_LOBES_TOKENS[kind])) {
                palette[kind][region] = read(token, fallback.inkMuted);
            }
        }

        return palette;
    }

    // A colour at an opacity, for gradient stops, which take no globalAlpha. Hex
    // and rgb() are what the tokens resolve to; anything else is used as is.
    function backlogLobesAlpha(color, alpha) {
        const value = String(color).trim();
        let match = /^#([0-9a-f]{3}|[0-9a-f]{6})$/i.exec(value);
        if (match) {
            let hex = match[1];
            if (hex.length === 3) hex = hex.split('').map((digit) => digit + digit).join('');
            const n = parseInt(hex, 16);
            return `rgba(${(n >> 16) & 255}, ${(n >> 8) & 255}, ${n & 255}, ${alpha})`;
        }

        match = /^rgba?\(\s*([\d.]+)[\s,]+([\d.]+)[\s,]+([\d.]+)/i.exec(value);
        return match ? `rgba(${match[1]}, ${match[2]}, ${match[3]}, ${alpha})` : value;
    }

    function backlogLobesBoxesMeet(left, right) {
        return left.x < right.x + right.width
            && right.x < left.x + left.width
            && left.y < right.y + right.height
            && right.y < left.y + left.height;
    }

    // A seeded generator per string: the same id always yields the same
    // sequence, which is what keeps a mark in its seat.
    function backlogLobesRandom(seed) {
        let a = 2166136261;
        for (let i = 0; i < seed.length; i++) {
            a ^= seed.charCodeAt(i);
            a = Math.imul(a, 16777619);
        }

        return () => {
            a = (a + 0x6D2B79F5) | 0;
            let t = Math.imul(a ^ (a >>> 15), 1 | a);
            t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
            return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
        };
    }

    function backlogLobesShellPoint(random) {
        const u = random() * Math.PI * 2;
        const v = Math.acos(random() * 2 - 1);
        const k = 1 + (random() - 0.5) * 0.12;
        return {
            x: Math.sin(v) * Math.cos(u) * BACKLOG_LOBES_SHELL.x * k,
            y: Math.cos(v) * BACKLOG_LOBES_SHELL.y * k + BACKLOG_LOBES_SHELL.lift,
            z: Math.sin(v) * Math.sin(u) * BACKLOG_LOBES_SHELL.z * k
        };
    }

    // The edge of the shell as the camera sees it at `yaw` and `pitch`, in
    // world units: an ellipse with radii `rx` and `ry`, turned by `rotation`
    // radians, the shape a ghost scope draws in place of dust. Seen without
    // perspective the shell's silhouette is the ellipse whose matrix is
    // P·diag(x², y², z²)·Pᵀ, P the two screen rows of the turn project() makes;
    // its axes are that matrix's eigenvectors, the radii the roots of their
    // eigenvalues. The axis nearer the screen's x is rx.
    function backlogLobesOutline(yaw, pitch) {
        const a = BACKLOG_LOBES_SHELL.x * BACKLOG_LOBES_SHELL.x;
        const b = BACKLOG_LOBES_SHELL.y * BACKLOG_LOBES_SHELL.y;
        const c = BACKLOG_LOBES_SHELL.z * BACKLOG_LOBES_SHELL.z;
        const cy = Math.cos(yaw);
        const sy = Math.sin(yaw);
        const cp = Math.cos(pitch);
        const sp = Math.sin(pitch);

        // Screen x is (cy, 0, sy)·world; screen y is (sy·sp, cp, −cy·sp)·world.
        const xx = a * cy * cy + c * sy * sy;
        const yy = a * sy * sy * sp * sp + b * cp * cp + c * cy * cy * sp * sp;
        const xy = (a - c) * cy * sy * sp;

        const d = xx - yy;
        const rotation = d === 0 ? (xy === 0 ? 0 : Math.sign(xy) * Math.PI / 4) : 0.5 * Math.atan(2 * xy / d);
        const cr = Math.cos(rotation);
        const sr = Math.sin(rotation);

        return {
            rx: Math.sqrt(Math.max(0, xx * cr * cr + 2 * xy * cr * sr + yy * sr * sr)),
            ry: Math.sqrt(Math.max(0, xx * sr * sr - 2 * xy * cr * sr + yy * cr * cr)),
            rotation
        };
    }

    function backlogLobesBall(random, radius) {
        for (;;) {
            const x = random() * 2 - 1;
            const y = random() * 2 - 1;
            const z = random() * 2 - 1;
            if (x * x + y * y + z * z <= 1) return [x * radius, y * radius, z * radius];
        }
    }

    /*
        Where every mark sits inside its own scope's brain, before the scope is
        placed and scaled by the layout. Hubs spiral out from their region's
        centre; dense regions are a gaussian; clouds a ball with a brighter core;
        dust lies on the shell.
    */
    function backlogLobesAnatomy(model) {
        const marks = Array.isArray(model?.marks) ? model.marks : [];
        const links = Array.isArray(model?.links) ? model.links : [];
        const degree = new Map();

        for (const link of links) {
            degree.set(link.source, (degree.get(link.source) || 0) + 1);
            degree.set(link.target, (degree.get(link.target) || 0) + 1);
        }

        const groups = new Map();
        for (const mark of marks) {
            const key = mark.scope + '\u0000' + mark.lobe;
            if (!groups.has(key)) groups.set(key, []);
            groups.get(key).push(mark);
        }

        const points = [];

        for (const members of groups.values()) {
            const lobe = members[0].lobe;
            const ordered = [...members].sort((left, right) => (left.id < right.id ? -1 : left.id > right.id ? 1 : 0));

            if (lobe === 'dust') {
                for (const mark of ordered) {
                    points.push({ mark, ...backlogLobesShellPoint(backlogLobesRandom(mark.id)), glow: false });
                }

                continue;
            }

            const centre = BACKLOG_LOBES_CENTRES[lobe] || BACKLOG_LOBES_CENTRES.parietal;
            const packing = BACKLOG_LOBES_PACKING[lobe] || BACKLOG_LOBES_PACKING.parietal;
            const items = ordered.filter((mark) => mark.kind !== 'hub');
            const hubs = ordered.filter((mark) => mark.kind === 'hub');

            // The marks most linked glow, a share per region — the ones a reader
            // is likeliest to be looking for.
            const glowing = new Set([...items]
                .sort((left, right) => (degree.get(right.id) || 0) - (degree.get(left.id) || 0))
                .slice(0, Math.round(items.length * packing.glow))
                .map((mark) => mark.id));

            // A region's hubs — the Brain stem's area roots and conventions, a
            // devbook's convention and reading-order roots, Occipital's repository
            // hubs — lie on a golden spiral round its centre, each a little lower
            // than the last. Both the spread and the drop grow with the square root
            // of the hub's place, so a Brain's nine area roots or a devbook's twenty
            // reading-order roots stay a compact cluster rather than a column running
            // off the bottom of the canvas, and the design's two or three hubs keep
            // their short staircase. Both are capped, so a stem of sixty still sits
            // inside the brain's width.
            hubs.forEach((mark, index) => {
                const angle = index * BACKLOG_ATLAS_GOLDEN;
                const step = Math.sqrt(index);
                const radius = Math.min(36 * step, 200);
                points.push({
                    mark,
                    x: centre[0] + Math.cos(angle) * radius,
                    y: centre[1] + Math.min(12 * step, 80),
                    z: centre[2] + Math.sin(angle) * radius,
                    glow: false
                });
            });

            const count = Math.max(items.length, 1);

            for (const mark of items) {
                const random = backlogLobesRandom(mark.id);
                const glow = glowing.has(mark.id);
                let x;
                let y;
                let z;

                if (packing.shape === 'dense') {
                    const gauss = () => (random() + random() + random() + random() - 2) / 1.15;
                    const spread = Math.max(16, packing.spread * Math.cbrt(count / packing.reference));
                    const offset = packing.pair ? packing.pair[random() < 0.6 ? 0 : 1] : [0, 0, 0];
                    x = centre[0] + offset[0] + gauss() * spread;
                    y = centre[1] + offset[1] + gauss() * spread * (packing.pair ? 0.8 : 1);
                    z = centre[2] + offset[2] + gauss() * spread;
                } else {
                    const radius = Math.max(40, packing.spread * Math.cbrt(count / packing.reference));
                    const v = backlogLobesBall(random, glow ? radius * 0.3 : radius);
                    x = centre[0] + v[0];
                    y = centre[1] + v[1] * 0.85;
                    z = centre[2] + v[2];
                }

                points.push({ mark, x, y, z, glow });
            }
        }

        return points;
    }

    /*
        Where each scope's brain sits and how big it is. In All the first Brain
        scope is centred and scaled down and every other scope is a smaller brain
        seated round it, sized by how much it holds; in a scope's own layout that
        scope alone is drawn at full size.
    */
    function backlogLobesSeats(model) {
        const scopes = Array.isArray(model?.scopes) ? model.scopes : [];
        const layout = model?.layout || 'all';
        const seats = new Map();

        if (layout !== 'all') {
            if (scopes.some((scope) => scope.key === layout)) seats.set(layout, { offset: [0, 0, 0], scale: 1 });
            return seats;
        }

        const hidden = new Set(model.hiddenScopes || []);
        const centre = scopes.find((scope) => scope.kind === 'brain');
        const around = scopes.filter((scope) => scope !== centre);
        const largest = around.reduce((most, scope) => Math.max(most, scope.count || 0), 1);

        if (centre && !hidden.has(centre.key)) seats.set(centre.key, { offset: [0, 0, 60], scale: 0.62 });

        around.forEach((scope, index) => {
            if (hidden.has(scope.key)) return;
            // Seats are given out by list position, hidden or not, so hiding one
            // scope never moves another.
            const angle = Math.PI + (index * Math.PI * 2) / Math.max(around.length, 1) + 0.25;
            const scale = scope.kind === 'ghost' ? 0.28 : 0.28 + 0.16 * Math.sqrt((scope.count || 0) / largest);
            seats.set(scope.key, {
                offset: [Math.cos(angle) * 460, Math.sin(angle) * 260 + 40, -80 - (index % 2) * 100],
                scale
            });
        });

        return seats;
    }

    // How the Lobes camera moves, in one place. The design draws a still mock,
    // so these are chosen here: the durations mirror the motion tokens
    // (interaction-guidelines.md#motion-and-reduced-motion) because a canvas
    // cannot read a CSS transition, and every rate is per 16.67 ms frame so the
    // feel does not change with the display's refresh rate.
    const BACKLOG_LOBES_MOTION = {
        frameMs: 1000 / 60,
        // The longest step one frame integrates: a frame after a stall moves the
        // camera as far as a short one would, not a jump.
        maxStepMs: 64,
        // The share of the remaining distance yaw and pitch close per frame — the
        // other atlas's settle rate — and zoom and pan, which settle in about
        // transition-base (250 ms) so a wheel notch lands before the next.
        turnLerp: 0.14,
        zoomLerp: 0.32,
        turnEpsilon: 1e-4,
        zoomEpsilon: 1e-4,
        panEpsilon: 0.1,
        // Drag: radians per CSS pixel, and the tilt stopped short of the poles.
        dragGain: 0.008,
        pitchLimit: 1.3,
        // Inertia: the moves of the last 80 ms make the fling, its speed kept by
        // this much each frame (a time constant near 200 ms) until it is below
        // the stop speed. A press on a spin faster than the catch speed only
        // stops it.
        flingWindowMs: 80,
        flingMaxSpeed: 0.006,
        damping: 0.92,
        stopSpeed: 0.0005,
        catchSpeed: 0.002,
        // Idle: about a turn in 100 s, starting after four quiet seconds and
        // ramping in over transition-slow (350 ms) so it never starts with a jerk.
        idleSpeed: 0.06,
        idleDelayMs: 4000,
        idleRampMs: 350,
        // A new layout eases from the last view to its default over
        // transition-page (500 ms), on the ease-in-out curve.
        scopeMs: 500,
        easeInOut: [0.4, 0, 0.2, 1],
        zoomMin: 0.5,
        zoomMax: 2.4,
        home: { yaw: -0.7, pitch: -0.2, zoom: 1, panX: 0, panY: 0 }
    };

    // One frame's step of `current` toward `target`, the same distance in total
    // whether it is taken in one long frame or two short ones; close enough is
    // there, so an easing ends rather than creeping.
    function backlogLobesEase(current, target, dtMs, lerp, epsilon) {
        const kept = Math.pow(1 - lerp, dtMs / BACKLOG_LOBES_MOTION.frameMs);
        const next = target + (current - target) * kept;
        return Math.abs(target - next) < epsilon ? target : next;
    }

    // A fling's speed (radians per ms) after `dtMs` more of damping; zero once
    // it is slower than the stop speed.
    function backlogLobesDamp(speed, dtMs) {
        const frame = BACKLOG_LOBES_MOTION.frameMs;
        const next = speed * Math.pow(BACKLOG_LOBES_MOTION.damping, dtMs / frame);
        return Math.abs(next) * frame < BACKLOG_LOBES_MOTION.stopSpeed ? 0 : next;
    }

    // A CSS cubic-bezier(x1, y1, x2, y2) timing function, solved for x by a few
    // Newton steps and a bisection fallback: the canvas mirrors the token's
    // numbers rather than reading its curve.
    function backlogLobesBezier(x1, y1, x2, y2) {
        const axis = (a, b, t) => ((1 - 3 * b + 3 * a) * t + (3 * b - 6 * a)) * t * t + 3 * a * t;
        const slope = (a, b, t) => 3 * (1 - 3 * b + 3 * a) * t * t + 2 * (3 * b - 6 * a) * t + 3 * a;

        return (x) => {
            if (x <= 0) return 0;
            if (x >= 1) return 1;

            let t = x;
            for (let i = 0; i < 8; i++) {
                const error = axis(x1, x2, t) - x;
                if (Math.abs(error) < 1e-6) return axis(y1, y2, t);
                const d = slope(x1, x2, t);
                if (Math.abs(d) < 1e-6) break;
                t -= error / d;
            }

            let low = 0;
            let high = 1;
            t = x;
            for (let i = 0; i < 30; i++) {
                const value = axis(x1, x2, t);
                if (Math.abs(value - x) < 1e-6) break;
                if (value < x) low = t;
                else high = t;
                t = (low + high) / 2;
            }

            return axis(y1, y2, t);
        };
    }

    const backlogLobesEaseInOut = backlogLobesBezier(...BACKLOG_LOBES_MOTION.easeInOut);

    // How much of the idle speed applies `sinceInputMs` after the last input:
    // none before the delay, then up to all of it over the ramp.
    function backlogLobesIdleRamp(sinceInputMs) {
        const motion = BACKLOG_LOBES_MOTION;
        if (!(sinceInputMs >= motion.idleDelayMs)) return 0;
        return backlogLobesEaseInOut(Math.min(1, (sinceInputMs - motion.idleDelayMs) / motion.idleRampMs));
    }

    // The last input a re-rendered atlas carries on from. A camera kept while
    // the reader had paused the idle turn, now handed over with it on again,
    // counts the resume as input: the turn waits its delay and eases in rather
    // than starting at full speed. Anything else keeps the input it remembers.
    function backlogLobesResumedInput(saved, idleMotion, now) {
        if (saved?.idleMotion === false && idleMotion) return now;
        return saved?.lastInput ?? now;
    }

    // `angle` moved by whole turns to the one nearest `toward`, so easing to a
    // view never spins the long way round after an idle rotation wound it up.
    function backlogLobesNearestTurn(angle, toward) {
        const turn = Math.PI * 2;
        return angle - Math.round((angle - toward) / turn) * turn;
    }

    // The pan that keeps the point `cursor` pixels from the canvas centre under
    // the cursor when the zoom is multiplied by `ratio`.
    function backlogLobesAnchorPan(pan, cursor, ratio) {
        return cursor - (cursor - pan) * ratio;
    }

    // How far the scene centre may be panned from the canvas centre: nowhere at
    // zoom 1 or less, out to the canvas edge from zoom 2 — the most a zoom
    // anchored anywhere on the canvas needs, so the centre never leaves it.
    function backlogLobesPanLimit(half, zoom) {
        return half * Math.min(1, Math.max(0, zoom - 1));
    }

    // The shortest gap between two camera reports to the host.
    const BACKLOG_LOBES_CAMERA_REPORT_MS = 60;

    function backlogLobesRender(element, id, model, dotnet) {
        backlogDiagramInstances.get(id)?.destroy?.();
        element.replaceChildren();

        const marks = Array.isArray(model?.marks) ? model.marks : [];
        if (marks.length === 0) {
            const empty = backlogGraphElement('p', 'graph-atlas__status', model?.emptyMessage ?? 'Nothing to draw.');
            empty.setAttribute('role', 'status');
            element.append(empty);
            return;
        }

        const canvas = document.createElement('canvas');
        canvas.className = 'graph-atlas__surface graph-atlas__surface--lobes';
        // The picture, not the control: the index beside it is the control.
        canvas.setAttribute('aria-hidden', 'true');
        canvas.tabIndex = -1;
        element.append(canvas);

        const context = canvas.getContext('2d');
        if (!context) {
            const failed = backlogGraphElement('p', 'graph-atlas__status', 'The atlas could not be drawn here.');
            failed.setAttribute('role', 'status');
            element.append(failed);
            return;
        }

        const layoutKey = model.layout || 'all';
        const all = layoutKey === 'all';
        const scopes = new Map((model.scopes || []).map((scope) => [scope.key, scope]));
        const seats = backlogLobesSeats(model);
        const hiddenLobes = new Set((model.hiddenLobes || []).map((region) => region.scope + '\u0000' + region.lobe));
        const hiddenAllLobes = new Set((model.hiddenAllLobes || []).map((region) => region.scope + '\u0000' + region.lobe));
        const showLabels = model.showLabels !== false;
        let palette = backlogLobesPalette();

        // What is drawn: a mark whose scope has a seat, and whose region is not
        // hidden — by the reader in a scope's own layout, or in All by the
        // host's own list (a devbook's technology until its toggle is on). A
        // link or a pick only ever reaches a drawn mark, through byId below.
        const drawn = (mark) => seats.has(mark.scope)
            && !(all ? hiddenAllLobes : hiddenLobes).has(mark.scope + '\u0000' + mark.lobe);

        const points = backlogLobesAnatomy(model).filter((point) => drawn(point.mark));

        // Everything hidden, or a layout naming no scope: a sentence, not a blank
        // canvas. Showing a scope or a region again hands over a new model.
        if (points.length === 0) {
            canvas.remove();
            const none = backlogGraphElement('p', 'graph-atlas__status', model?.emptyMessage ?? 'Nothing to draw.');
            none.setAttribute('role', 'status');
            element.append(none);
            return;
        }
        const byId = new Map(points.map((point) => [point.mark.id, point]));

        // The outline dust of each drawn brain: decoration, so a fixed count per
        // scope seeded by its key, never picked. A ghost has no index to dust
        // its brain with, so it is drawn as one dashed outline instead.
        const dust = [];
        const outlines = [];
        for (const [key] of seats) {
            const scope = scopes.get(key);
            const kind = scope?.kind || 'devbook';
            if (kind === 'ghost') {
                outlines.push(key);
                continue;
            }

            const random = backlogLobesRandom('dust:' + key);
            for (let i = 0; i < (BACKLOG_LOBES_DUST[kind] || 120); i++) {
                dust.push({ scope: key, kind, ...backlogLobesShellPoint(random) });
            }
        }

        const scopeSatellite = !all ? scopes.get(layoutKey) : null;
        const satellite = scopeSatellite && scopeSatellite.kind !== 'brain' && scopeSatellite.satelliteLabel
            ? { label: scopeSatellite.satelliteLabel }
            : null;

        const links = [];
        const satelliteLinks = [];
        for (const link of model.links || []) {
            const from = byId.get(link.source);
            const to = byId.get(link.target);

            if (from && to) {
                links.push({ from, to, kind: link.kind, dashed: link.dashed === true });
                continue;
            }

            // A bundle from a Brain hub into the scope drawn alone is redrawn from
            // the satellite hub beside it.
            if (satellite && link.kind === 'bundle' && to && !from) {
                satelliteLinks.push({ to, dashed: link.dashed === true });
            }
        }

        const adjacency = new Map();
        for (const link of links) {
            for (const [a, b] of [[link.from, link.to], [link.to, link.from]]) {
                if (!adjacency.has(a.mark.id)) adjacency.set(a.mark.id, new Set());
                adjacency.get(a.mark.id).add(b.mark.id);
            }
        }

        const motion = BACKLOG_LOBES_MOTION;
        const home = motion.home;
        const idleMotion = model.idleMotion !== false;
        const motionQuery = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null;
        // Read live: the rule is that the decoration goes, not the function —
        // drag still turns the brain, and zoom and scope still arrive, at once.
        const reduced = () => !!(motionQuery && motionQuery.matches);

        const cameraOf = (from) => ({
            yaw: from?.yaw ?? home.yaw,
            pitch: from?.pitch ?? home.pitch,
            zoom: from?.zoom ?? home.zoom,
            panX: from?.panX ?? 0,
            panY: from?.panY ?? 0
        });

        // The camera has where it is (view) and where it is going (target); each
        // frame closes the gap. A fling carries velocity in radians per ms, and
        // the idle turn waits on the time of the last input.
        const saved = backlogLobesCameras.get(id);
        const now0 = performance.now();
        let view;
        let target;
        let velocity = { yaw: 0, pitch: 0 };
        let lastInput = now0;
        let tween = null;

        if (saved && saved.layout === layoutKey) {
            // The same layout handed over again — a region or Labels toggle — so
            // the camera carries on as it was, mid-spin included.
            view = cameraOf(saved);
            target = cameraOf(saved.target ?? saved);
            velocity = { yaw: saved.velocity?.yaw ?? 0, pitch: saved.velocity?.pitch ?? 0 };
            lastInput = backlogLobesResumedInput(saved, idleMotion, now0);
            if (reduced()) {
                velocity = { yaw: 0, pitch: 0 };
                view = { ...target };
            }

            // Pause and resume hand over a model and nothing else moves, so no
            // frame calls remember(): the kept camera is told now, or the next
            // hand-over would not know the turn was held.
            saved.idleMotion = idleMotion;
            saved.lastInput = lastInput;
        } else if (saved && !reduced()) {
            // A new layout: from the view the last one was left at, eased home.
            const from = cameraOf(saved);
            from.yaw = backlogLobesNearestTurn(from.yaw, home.yaw);
            view = { ...from };
            target = { ...home };
            tween = { from, to: { ...home }, start: now0, duration: motion.scopeMs };
        } else {
            view = { ...home };
            target = { ...home };
        }

        view.width = 0;
        view.height = 0;
        view.fit = 1;

        let selectedId = null;
        let hoveredId = null;
        let frame = 0;
        let frames = 0;
        let lastTick = 0;
        let shown = false;
        let destroyed = false;
        let idleTimer = 0;
        let painted = [];

        function project(seat, x, y, z) {
            const wx = seat.offset[0] + x * seat.scale;
            const wy = seat.offset[1] + y * seat.scale;
            const wz = seat.offset[2] + z * seat.scale;
            const cy = Math.cos(view.yaw);
            const sy = Math.sin(view.yaw);
            const cp = Math.cos(view.pitch);
            const sp = Math.sin(view.pitch);
            const x1 = wx * cy + wz * sy;
            const z1 = -wx * sy + wz * cy;
            const y2 = wy * cp - z1 * sp;
            const z2 = wy * sp + z1 * cp;
            const s = BACKLOG_LOBES_PERSPECTIVE / (BACKLOG_LOBES_PERSPECTIVE + z2) * view.zoom * view.fit;
            return { x: view.width / 2 + view.panX + x1 * s, y: view.height / 2 + view.panY + y2 * s, z: z2, s };
        }

        const world = { offset: [0, 0, 0], scale: 1 };

        function resize() {
            const ratio = window.devicePixelRatio || 1;
            const box = canvas.getBoundingClientRect();

            // A canvas with no size — hidden by display:none, or not laid out yet —
            // draws nothing and runs no frames until it has one again.
            shown = box.width > 0 && box.height > 0;
            if (!shown) {
                stopFrames();
                return;
            }

            const width = Math.max(1, Math.round(box.width));
            const height = Math.max(1, Math.round(box.height));

            canvas.width = Math.round(width * ratio);
            canvas.height = Math.round(height * ratio);
            context.setTransform(ratio, 0, 0, ratio, 0, 0);

            view.width = width;
            view.height = height;
            // The anatomy is tuned on a 1200 by 800 stage; a smaller one draws the
            // same picture smaller rather than cropping it.
            view.fit = Math.min(width / 1200, height / 800);
            clampPan();
            schedule();
        }

        // Frames run only while something moves — an easing, a fling, the idle
        // turn — on a canvas that is shown, connected and in a visible document;
        // a still camera draws one frame per change and stops.
        function canRun() {
            return !destroyed && shown && canvas.isConnected && !document.hidden;
        }

        function schedule() {
            if (frame || !canRun()) return;
            frame = requestAnimationFrame(tick);
        }

        function stopFrames() {
            if (frame) cancelAnimationFrame(frame);
            frame = 0;
            lastTick = 0;
        }

        function tick(now) {
            frame = 0;
            if (!canRun()) {
                lastTick = 0;
                return;
            }

            const dt = lastTick ? Math.min(Math.max(now - lastTick, 0), motion.maxStepMs) : motion.frameMs;
            lastTick = now;

            if (step(now, dt)) {
                // Marks moving under a still pointer change what it is over.
                if (pointer.inside && !dragging) hover(pointer.x, pointer.y);
                remember();
            }

            draw();
            frames++;

            if (moving(now)) {
                schedule();
            } else {
                lastTick = 0;
                armIdle(now);
            }
        }

        // The share of the idle speed that applies now; none while anything else
        // holds the camera or the reader is pointing at a mark.
        function idleShare(now) {
            if (!idleMotion || reduced() || dragging || hoveredId !== null || tween) return 0;
            if (velocity.yaw || velocity.pitch) return 0;
            return backlogLobesIdleRamp(now - lastInput);
        }

        function settled() {
            return view.yaw === target.yaw && view.pitch === target.pitch && view.zoom === target.zoom
                && view.panX === target.panX && view.panY === target.panY;
        }

        function moving(now) {
            return !!tween || (!dragging && (velocity.yaw !== 0 || velocity.pitch !== 0)) || !settled() || idleShare(now) > 0;
        }

        // When the idle turn is due but nothing else moves, a timer wakes the
        // frames at its start rather than a loop waiting for it.
        function armIdle(now) {
            if (idleTimer) clearTimeout(idleTimer);
            idleTimer = 0;
            if (!idleMotion || reduced() || dragging || hoveredId !== null) return;
            const wait = motion.idleDelayMs - (now - lastInput);
            if (wait > 0) idleTimer = setTimeout(() => { idleTimer = 0; schedule(); }, wait + 5);
        }

        // Input: the idle turn stops on this frame and waits its delay again.
        function touched() {
            lastInput = performance.now();
            if (idleTimer) clearTimeout(idleTimer);
            idleTimer = 0;
        }

        // An easing in progress stops where it is, so input takes over from the
        // picture on screen rather than from where it was heading.
        function holdTween() {
            if (!tween) return;
            tween = null;
            target = { yaw: view.yaw, pitch: view.pitch, zoom: view.zoom, panX: view.panX, panY: view.panY };
        }

        function clampPan() {
            const limitX = backlogLobesPanLimit(view.width / 2, target.zoom);
            const limitY = backlogLobesPanLimit(view.height / 2, target.zoom);
            target.panX = Math.max(-limitX, Math.min(limitX, target.panX));
            target.panY = Math.max(-limitY, Math.min(limitY, target.panY));
            if (reduced()) {
                view.panX = target.panX;
                view.panY = target.panY;
            }
        }

        // One frame of camera motion; whether anything moved.
        function step(now, dt) {
            let moved = false;

            if (tween) {
                const t = Math.min(1, (now - tween.start) / tween.duration);
                const e = backlogLobesEaseInOut(t);
                for (const key of ['yaw', 'pitch', 'zoom', 'panX', 'panY']) {
                    view[key] = tween.from[key] + (tween.to[key] - tween.from[key]) * e;
                    target[key] = view[key];
                }

                if (t >= 1) {
                    tween = null;
                    for (const key of ['yaw', 'pitch', 'zoom', 'panX', 'panY']) view[key] = target[key] = home[key];
                }

                moved = true;
            } else {
                if (!dragging && (velocity.yaw || velocity.pitch)) {
                    view.yaw += velocity.yaw * dt;
                    target.yaw = view.yaw;

                    const pitch = view.pitch + velocity.pitch * dt;
                    const clamped = Math.max(-motion.pitchLimit, Math.min(motion.pitchLimit, pitch));
                    // A fling dies against the pole rather than pressing on it.
                    if (clamped !== pitch) velocity.pitch = 0;
                    view.pitch = clamped;
                    target.pitch = clamped;

                    velocity.yaw = backlogLobesDamp(velocity.yaw, dt);
                    velocity.pitch = backlogLobesDamp(velocity.pitch, dt);
                    moved = true;
                }

                const instant = reduced();
                const channels = [
                    ['yaw', motion.turnLerp, motion.turnEpsilon],
                    ['pitch', motion.turnLerp, motion.turnEpsilon],
                    ['zoom', motion.zoomLerp, motion.zoomEpsilon],
                    ['panX', motion.zoomLerp, motion.panEpsilon],
                    ['panY', motion.zoomLerp, motion.panEpsilon]
                ];
                for (const [key, lerp, epsilon] of channels) {
                    if (view[key] === target[key]) continue;
                    view[key] = instant ? target[key] : backlogLobesEase(view[key], target[key], dt, lerp, epsilon);
                    moved = true;
                }
            }

            const share = idleShare(now);
            if (share > 0) {
                const turn = (motion.idleSpeed / 1000) * dt * share;
                view.yaw += turn;
                target.yaw += turn;
                moved = true;
            }

            return moved;
        }

        function colourOf(mark) {
            const kind = scopes.get(mark.scope)?.kind || 'devbook';
            return (palette[kind] || palette.devbook)[mark.lobe] || palette.inkMuted;
        }

        function draw() {
            context.clearRect(0, 0, view.width, view.height);

            for (const point of points) {
                point.projected = project(seats.get(point.mark.scope), point.x, point.y, point.z);
            }

            const satellitePoint = satellite ? project(world, ...BACKLOG_LOBES_SATELLITE) : null;
            taken = [];

            drawDust();
            drawOutlines();
            drawLinks(satellitePoint);

            painted = points.slice().sort((left, right) => right.projected.z - left.projected.z);

            for (const point of painted) {
                drawMark(point);
            }

            if (satellitePoint) drawSatellite(satellitePoint);
            if (showLabels) drawLabels(satellitePoint);
            else drawPointedLabels();
        }

        function drawDust() {
            for (const grain of dust) {
                const q = project(seats.get(grain.scope), grain.x, grain.y, grain.z);
                context.globalAlpha = Math.max(0.1, 0.42 - q.z / 1600);
                context.fillStyle = (palette[grain.kind] || palette.devbook).dust;
                context.fillRect(q.x - 0.8, q.y - 0.8, 1.6, 1.6);
            }

            context.globalAlpha = 1;
        }

        // A ghost scope's brain: the shell's silhouette round its centre, dashed
        // in the ghost's muted ink. The outline is the shell seen without
        // perspective, scaled by the perspective at its centre — close enough at
        // the camera's distance, and it keeps one ellipse per scope.
        function drawOutlines() {
            if (outlines.length === 0) return;
            const shape = backlogLobesOutline(view.yaw, view.pitch);

            context.save();
            context.strokeStyle = backlogLobesAlpha(palette.ghost.accent, 0.65);
            context.lineWidth = 1;

            for (const key of outlines) {
                const seat = seats.get(key);
                const c = project(seat, 0, BACKLOG_LOBES_SHELL.lift, 0);
                const k = seat.scale * c.s;
                const dash = Math.max(0.55, seat.scale);
                context.setLineDash([5 * dash, 5 * dash]);
                context.beginPath();
                context.ellipse(c.x, c.y, shape.rx * k, shape.ry * k, shape.rotation, 0, Math.PI * 2);
                context.stroke();
            }

            context.setLineDash([]);
            context.restore();
        }

        function emphasis(markId) {
            if (!selectedId || markId === selectedId) return 1;
            return adjacency.get(selectedId)?.has(markId) ? 0.85 : 0.35;
        }

        function drawLinks(satellitePoint) {
            context.lineWidth = 1;

            for (const link of links) {
                const a = link.from.projected;
                const b = link.to.projected;
                const lit = selectedId && (link.from.mark.id === selectedId || link.to.mark.id === selectedId);
                drawLine(a, b, link.kind, link.dashed, lit);
            }

            if (satellitePoint) {
                for (const link of satelliteLinks) {
                    drawLine(satellitePoint, link.to.projected, 'bundle', link.dashed, selectedId === link.to.mark.id);
                }
            }

            context.setLineDash([]);
            context.globalAlpha = 1;
        }

        function drawLine(a, b, kind, dashed, lit) {
            context.globalAlpha = selectedId && !lit ? 0.3 : 1;

            if (dashed) {
                context.strokeStyle = backlogLobesAlpha(palette.inkMuted, 0.55);
                context.setLineDash([5, 5]);
            } else {
                const gradient = context.createLinearGradient(a.x, a.y, b.x, b.y);
                if (kind === 'bundle') {
                    // Teal into gold: from the Brain's hub to a devbook's chapter.
                    gradient.addColorStop(0, backlogLobesAlpha(palette.brain.accent, lit ? 0.9 : 0.45));
                    gradient.addColorStop(1, backlogLobesAlpha(palette.devbook.accent, lit ? 0.8 : 0.35));
                } else {
                    gradient.addColorStop(0, backlogLobesAlpha(palette.ink, lit ? 0.7 : 0.28));
                    gradient.addColorStop(1, backlogLobesAlpha(palette.ink, lit ? 0.5 : 0.08));
                }

                context.strokeStyle = gradient;
                context.setLineDash([]);
            }

            context.lineWidth = lit ? 1.6 : 1;
            context.beginPath();
            context.moveTo(a.x, a.y);
            context.lineTo(b.x, b.y);
            context.stroke();
        }

        // A mark's drawn radius: nearer marks are larger, through the projected
        // scale, and a scope drawn small still keeps a legible mark.
        function markRadius(point) {
            const seat = seats.get(point.mark.scope);
            const k = point.projected.s * Math.max(0.55, seat.scale) / Math.max(view.fit, 0.01) * Math.max(view.fit, 0.45);
            // Hubs and ghost rings keep a floor: below it a ring stops reading as
            // one, and a dashed outline becomes a speck.
            if (point.mark.kind === 'hub') return Math.max(all ? 2.5 : 3.5, 4.5 * k);
            if (point.mark.kind === 'ghost') return Math.max(all ? 3.5 : 4.5, 4 * k);
            if (point.mark.lobe === 'dust') return Math.max(0.9, 1.1 * k);
            if (point.glow) return 3.25 * k;
            return Math.max(0.8, 1.8 * k);
        }

        function drawMark(point) {
            const q = point.projected;
            const mark = point.mark;
            const r = markRadius(point);
            const colour = colourOf(mark);
            // Nearer is brighter as well as larger.
            const near = Math.min(1, Math.max(0.35, 0.72 - q.z / 900));
            const alpha = emphasis(mark.id);

            context.save();

            if (mark.kind === 'hub') {
                context.globalAlpha = alpha;
                context.shadowColor = colour;
                context.shadowBlur = 16 * (r / 4.5);
                context.fillStyle = colour;
                context.beginPath();
                context.arc(q.x, q.y, r, 0, Math.PI * 2);
                context.fill();
                context.shadowBlur = 0;

                // The ring: a gap in the surface colour, then a pale ring — dashed
                // when the hub's links cannot be followed here.
                context.strokeStyle = palette.surface;
                context.lineWidth = r * 0.66;
                context.beginPath();
                context.arc(q.x, q.y, r * 1.33, 0, Math.PI * 2);
                context.stroke();

                context.strokeStyle = backlogLobesAlpha(palette.ink, 0.75);
                context.lineWidth = Math.max(1, r * 0.33);
                context.setLineDash(mark.dashed ? [3, 3] : []);
                context.beginPath();
                context.arc(q.x, q.y, r * (mark.dashed ? 2.1 : 1.83), 0, Math.PI * 2);
                context.stroke();
            } else if (mark.kind === 'ghost') {
                context.globalAlpha = alpha;
                context.fillStyle = backlogLobesAlpha(palette.surface, 0.7);
                context.strokeStyle = colour;
                context.lineWidth = 1.5;
                context.setLineDash([3, 2.5]);
                context.beginPath();
                context.arc(q.x, q.y, r, 0, Math.PI * 2);
                context.fill();
                context.stroke();
            } else if (point.glow) {
                context.globalAlpha = near * alpha;
                const gradient = context.createRadialGradient(q.x, q.y, 0, q.x, q.y, r);
                gradient.addColorStop(0, palette.ink);
                gradient.addColorStop(0.55, colour);
                gradient.addColorStop(1, colour);
                context.shadowColor = colour;
                context.shadowBlur = 3 * r;
                context.fillStyle = gradient;
                context.beginPath();
                context.arc(q.x, q.y, r, 0, Math.PI * 2);
                context.fill();
            } else {
                context.globalAlpha = (mark.lobe === 'dust' ? 0.55 : near * 0.9) * alpha;
                context.fillStyle = colour;
                context.beginPath();
                context.arc(q.x, q.y, r, 0, Math.PI * 2);
                context.fill();
            }

            if (mark.id === selectedId) {
                context.globalAlpha = 1;
                context.shadowBlur = 0;
                context.setLineDash([]);
                context.strokeStyle = palette.focus;
                context.lineWidth = 2;
                context.beginPath();
                context.arc(q.x, q.y, Math.max(7, r * 2.4), 0, Math.PI * 2);
                context.stroke();
            }

            context.restore();
        }

        function drawSatellite(q) {
            const accent = palette.brain.accent;
            context.save();
            context.shadowColor = accent;
            context.shadowBlur = 18;
            context.fillStyle = accent;
            context.beginPath();
            context.arc(q.x, q.y, 6, 0, Math.PI * 2);
            context.fill();
            context.shadowBlur = 0;
            context.strokeStyle = palette.surface;
            context.lineWidth = 4;
            context.beginPath();
            context.arc(q.x, q.y, 8, 0, Math.PI * 2);
            context.stroke();
            context.strokeStyle = backlogLobesAlpha(accent, 0.8);
            context.lineWidth = 1.5;
            context.beginPath();
            context.arc(q.x, q.y, 10.75, 0, Math.PI * 2);
            context.stroke();
            context.restore();
        }

        // Words on the map, with a halo of the surface colour so they read over
        // the marks behind them.
        // The boxes of the words already on the map this frame. A label that
        // would land on one steps below or above it, and one with no free seat is
        // left off — two words drawn over each other say neither.
        let taken = [];

        function tag(text, x, y, colour, weight, size) {
            context.font = `${weight} ${size}px ${palette.font}`;
            const width = context.measureText(text).width;
            let seat = null;

            for (const dy of [0, 14, -14, 28, -28]) {
                const box = { x: x + 10, y: y + dy - 8, width: width + 8, height: 16 };
                if (!taken.some((other) => backlogLobesBoxesMeet(box, other))) {
                    seat = { y: y + dy, box };
                    break;
                }
            }

            if (!seat) return;
            taken.push(seat.box);
            context.textAlign = 'left';
            context.textBaseline = 'middle';
            context.lineJoin = 'round';
            context.strokeStyle = backlogLobesAlpha(palette.surface, 0.85);
            context.lineWidth = 4;
            context.strokeText(text, x + 14, seat.y);
            context.fillStyle = colour;
            context.fillText(text, x + 14, seat.y);
        }

        function drawLabels(satellitePoint) {
            context.save();
            context.globalAlpha = 1;

            if (all) {
                for (const [key, seat] of seats) {
                    const scope = scopes.get(key);
                    if (!scope) continue;
                    const q = project(world, seat.offset[0], seat.offset[1] - 330 * seat.scale, seat.offset[2]);
                    // Each tag carries its count; a ghost, which has none, says why.
                    const text = scope.label + (typeof scope.count === 'number' ? ' · ' + scope.count : scope.status ? ' · ' + scope.status : '');
                    tag(text, q.x - 14, q.y, (palette[scope.kind] || palette.devbook).accent, 600, 12);
                }
            } else {
                const scope = scopes.get(layoutKey);
                const seat = seats.get(layoutKey);
                for (const region of scope?.regions || []) {
                    if (hiddenLobes.has(layoutKey + '\u0000' + region.lobe)) continue;
                    const centre = BACKLOG_LOBES_CENTRES[region.lobe];
                    if (!centre || !seat) continue;
                    const q = project(seat, centre[0], centre[1], centre[2]);
                    const colour = (palette[scope.kind] || palette.devbook)[region.lobe];
                    tag(`${String(region.label).toUpperCase()} · ${region.count}`, q.x, q.y, colour, 600, 11);
                }

                for (const point of painted) {
                    if (point.mark.kind === 'hub') tag(point.mark.label, point.projected.x, point.projected.y, palette.ink, 500, 11);
                }

                if (satellitePoint) tag(satellite.label, satellitePoint.x, satellitePoint.y, palette.brain.accent, 600, 11);
            }

            drawPointedLabels();
            context.restore();
        }

        // The selected and the hovered mark are named whether labels are on or not.
        function drawPointedLabels() {
            for (const markId of new Set([selectedId, hoveredId])) {
                const point = markId ? byId.get(markId) : null;
                if (!point || !point.projected) continue;
                if (showLabels && point.mark.kind === 'hub' && !all) continue;
                tag(point.mark.label, point.projected.x, point.projected.y, palette.ink, markId === selectedId ? 600 : 500, 12);
            }
        }

        function pick(clientX, clientY) {
            const box = canvas.getBoundingClientRect();
            const x = clientX - box.left;
            const y = clientY - box.top;
            let hit = null;
            let best = Infinity;

            // Nearest wins, and among equals the one nearest the eye: `painted`
            // runs far to near.
            for (const point of painted) {
                const reach = Math.max(markRadius(point) * 1.8, 9);
                const distance = Math.hypot(point.projected.x - x, point.projected.y - y);
                if (distance <= reach && distance <= best) {
                    best = distance;
                    hit = point;
                }
            }

            return hit;
        }

        const listeners = [];

        function on(target, type, handler, options) {
            target.addEventListener(type, handler, options);
            listeners.push(() => target.removeEventListener(type, handler, options));
        }

        function remember() {
            backlogLobesCameras.delete(id);
            // The motion goes with the position, so a toggle mid-spin keeps
            // spinning; an easing home in progress is kept as where it is going.
            backlogLobesCameras.set(id, {
                layout: layoutKey,
                yaw: view.yaw,
                pitch: view.pitch,
                zoom: view.zoom,
                panX: view.panX,
                panY: view.panY,
                target: { ...(tween ? tween.to : target) },
                velocity: { ...velocity },
                lastInput,
                idleMotion
            });
            // Every mounted atlas has an id of its own, so the oldest are let go
            // rather than kept for atlases long since closed.
            while (backlogLobesCameras.size > 16) backlogLobesCameras.delete(backlogLobesCameras.keys().next().value);
            report();
        }

        // The camera told to the host, so the zoom level and the orientation
        // marker it draws follow the drag and the wheel. At most one call per
        // stretch of BACKLOG_LOBES_CAMERA_REPORT_MS, the last position always
        // sent: a call per pointer move would queue renders faster than they
        // land.
        let reportTimer = 0;
        let reportedAt = 0;

        function sendCamera() {
            reportTimer = 0;
            reportedAt = performance.now();
            if (dotnet && dotnet.invokeMethodAsync) {
                dotnet.invokeMethodAsync('CameraMoved', view.yaw, view.pitch, view.zoom).catch(() => { });
            }
        }

        function report() {
            if (reportTimer) return;
            const wait = Math.max(0, BACKLOG_LOBES_CAMERA_REPORT_MS - (performance.now() - reportedAt));
            reportTimer = setTimeout(sendCamera, wait);
        }

        let dragging = false;
        let dragged = false;
        let caught = false;
        let lastX = 0;
        let lastY = 0;
        let lastMoveAt = 0;
        // The drag's recent moves — how far each turned the camera and over how
        // long — from which a release makes its fling.
        let flingSamples = [];
        // Where the pointer is over the canvas, so a frame that moves the marks
        // can re-pick what it is over.
        const pointer = { inside: false, x: 0, y: 0 };

        function hover(clientX, clientY) {
            const hit = pick(clientX, clientY);
            const next = hit ? hit.mark.id : null;
            if (next === hoveredId) return;

            // Pointing at a mark holds the idle turn; leaving it starts the wait.
            if (hoveredId !== null && next === null) touched();
            hoveredId = next;
            canvas.style.cursor = next ? 'pointer' : '';
            schedule();
        }

        on(canvas, 'pointerdown', (event) => {
            if (event.button !== 0) return;
            const now = performance.now();
            touched();
            holdTween();

            // A press on a spin stops it; a press on a fast one does only that.
            caught = Math.max(Math.abs(velocity.yaw), Math.abs(velocity.pitch)) > motion.catchSpeed / motion.frameMs;
            velocity = { yaw: 0, pitch: 0 };
            target.yaw = view.yaw;
            target.pitch = view.pitch;

            dragging = true;
            dragged = false;
            lastX = event.clientX;
            lastY = event.clientY;
            lastMoveAt = now;
            flingSamples = [];
            canvas.setPointerCapture(event.pointerId);
            canvas.classList.add('graph-atlas__surface--dragging');
            remember();
            schedule();
        });

        on(canvas, 'pointermove', (event) => {
            pointer.inside = true;
            pointer.x = event.clientX;
            pointer.y = event.clientY;

            if (!dragging) {
                hover(event.clientX, event.clientY);
                return;
            }

            const now = performance.now();
            touched();

            // A press is a click until the pointer has travelled more than 3 px
            // from where it went down, however slowly. Until then the camera
            // holds still, and lastX/lastY stay at the press point, so the first
            // turn applies the whole travel once: none lost, none doubled.
            if (!dragged) {
                if (Math.abs(event.clientX - lastX) + Math.abs(event.clientY - lastY) <= 3) return;
                dragged = true;
            }

            const dx = event.clientX - lastX;
            const dy = event.clientY - lastY;
            lastX = event.clientX;
            lastY = event.clientY;

            // Drag rotates the brain as if held: the near face follows the pointer
            // across and up and down alike, tilted short of the poles. It moves
            // one to one, under reduced motion too.
            const yaw = -dx * motion.dragGain;
            const pitch = Math.max(-motion.pitchLimit, Math.min(motion.pitchLimit, view.pitch + dy * motion.dragGain));
            const turned = { yaw, pitch: pitch - view.pitch, ms: Math.max(1, now - lastMoveAt), at: now };
            lastMoveAt = now;

            view.yaw += yaw;
            view.pitch = pitch;
            target.yaw = view.yaw;
            target.pitch = view.pitch;

            flingSamples.push(turned);
            while (flingSamples.length && now - flingSamples[0].at > motion.flingWindowMs) flingSamples.shift();

            remember();
            schedule();
        });

        // The speed the drag was turning at as it let go: the moves of the last
        // window, none at all when the pointer had stopped before it lifted.
        function flingAt(now) {
            const recent = flingSamples.filter((sample) => now - sample.at <= motion.flingWindowMs);
            if (recent.length === 0) return { yaw: 0, pitch: 0 };

            const ms = recent.reduce((sum, sample) => sum + sample.ms, 0);
            const limit = motion.flingMaxSpeed;
            const speed = (key) => Math.max(-limit, Math.min(limit, recent.reduce((sum, sample) => sum + sample[key], 0) / ms));
            return { yaw: speed('yaw'), pitch: speed('pitch') };
        }

        function endDrag(event) {
            if (!dragging) return;
            dragging = false;
            canvas.classList.remove('graph-atlas__surface--dragging');
            if (canvas.hasPointerCapture && canvas.hasPointerCapture(event.pointerId)) {
                canvas.releasePointerCapture(event.pointerId);
            }

            touched();
            schedule();
        }

        on(canvas, 'pointerup', (event) => {
            const wasDragging = dragging;
            const moved = dragged;
            const stopped = caught;
            caught = false;
            endDrag(event);
            if (!wasDragging) return;

            if (moved) {
                // Let go while moving, the brain keeps turning and slows; under
                // reduced motion it stays where the drag left it.
                velocity = reduced() ? { yaw: 0, pitch: 0 } : flingAt(performance.now());
                flingSamples = [];
                remember();
                schedule();
                return;
            }

            if (stopped) return;

            const hit = pick(event.clientX, event.clientY);
            const next = hit ? (hit.mark.id === selectedId ? null : hit.mark.id) : null;
            if (dotnet && dotnet.invokeMethodAsync) dotnet.invokeMethodAsync('NodePicked', next);
        });

        on(canvas, 'pointercancel', (event) => {
            caught = false;
            flingSamples = [];
            endDrag(event);
        });

        on(canvas, 'pointerleave', () => {
            pointer.inside = false;
            if (dragging || hoveredId === null) return;
            hoveredId = null;
            canvas.style.cursor = '';
            touched();
            schedule();
        });

        // The wheel zooms by a ratio per notch, the delta normalised across the
        // three units a wheel reports in, as the atlas above does. It moves the
        // zoom the camera is heading for, with the pan that keeps the point under
        // the cursor where it is; the frames carry the camera there.
        on(canvas, 'wheel', (event) => {
            event.preventDefault();
            touched();
            holdTween();

            const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? view.height : 1;
            const notches = Math.max(-4, Math.min(4, (event.deltaY * unit) / 100));
            const zoom = Math.max(motion.zoomMin, Math.min(motion.zoomMax, target.zoom * Math.pow(1 / 1.08, notches)));
            const ratio = zoom / target.zoom;

            const box = canvas.getBoundingClientRect();
            target.panX = backlogLobesAnchorPan(target.panX, event.clientX - box.left - view.width / 2, ratio);
            target.panY = backlogLobesAnchorPan(target.panY, event.clientY - box.top - view.height / 2, ratio);
            target.zoom = zoom;
            clampPan();

            if (reduced()) {
                view.zoom = target.zoom;
                view.panX = target.panX;
                view.panY = target.panY;
            }

            remember();
            schedule();
        }, { passive: false });

        on(canvas, 'contextlost', (event) => {
            event.preventDefault();
            if (dotnet && dotnet.invokeMethodAsync) dotnet.invokeMethodAsync('RendererLost');
        });

        const observer = new ResizeObserver(() => resize());
        observer.observe(canvas);
        listeners.push(() => observer.disconnect());

        on(window, 'focus', () => {
            palette = backlogLobesPalette();
            schedule();
        });

        // A hidden document runs no frames; shown again, it picks up where the
        // camera is without integrating the time it was away.
        on(document, 'visibilitychange', () => {
            if (document.hidden) stopFrames();
            else schedule();
        });

        if (motionQuery) {
            const changed = () => {
                if (reduced()) {
                    // Turned on mid-motion: everything arrives now.
                    velocity = { yaw: 0, pitch: 0 };
                    if (tween) {
                        target = { ...tween.to };
                        tween = null;
                    }

                    for (const key of ['yaw', 'pitch', 'zoom', 'panX', 'panY']) view[key] = target[key];
                    if (idleTimer) clearTimeout(idleTimer);
                    idleTimer = 0;
                } else {
                    touched();
                }

                remember();
                schedule();
            };

            if (motionQuery.addEventListener) on(motionQuery, 'change', changed);
            else if (motionQuery.addListener) {
                motionQuery.addListener(changed);
                listeners.push(() => motionQuery.removeListener(changed));
            }
        }

        backlogDiagramInstances.set(id, {
            select(markId) {
                selectedId = markId || null;
                schedule();
            },
            // For a test or a trace: what the camera is at, where it is heading,
            // whether frames are running, and what is on the map — with the mark
            // nearest the eye, so a test can see which way a drag carries it.
            describe() {
                const now = performance.now();
                const nearest = painted.length ? painted[painted.length - 1] : null;
                return {
                    layout: layoutKey,
                    yaw: view.yaw,
                    pitch: view.pitch,
                    zoom: view.zoom,
                    pan: { x: view.panX, y: view.panY },
                    target: { yaw: target.yaw, pitch: target.pitch, zoom: target.zoom, pan: { x: target.panX, y: target.panY } },
                    velocity: { yaw: velocity.yaw, pitch: velocity.pitch },
                    animating: frame !== 0,
                    frames,
                    idle: idleShare(now) > 0,
                    idleMotion,
                    reducedMotion: reduced(),
                    nearest: nearest && nearest.projected
                        ? { id: nearest.mark.id, x: nearest.projected.x, y: nearest.projected.y, z: nearest.projected.z }
                        : null,
                    marks: points.length,
                    links: links.length + satelliteLinks.length,
                    outlines: outlines.length,
                    satellite: !!satellite,
                    selected: selectedId
                };
            },
            // Where a mark is drawn now, in CSS pixels from the canvas's corner.
            locate(markId) {
                const point = byId.get(markId);
                return point && point.projected ? { x: point.projected.x, y: point.projected.y, z: point.projected.z } : null;
            },
            destroy() {
                destroyed = true;
                stopFrames();
                if (reportTimer) clearTimeout(reportTimer);
                reportTimer = 0;
                if (idleTimer) clearTimeout(idleTimer);
                idleTimer = 0;
                for (const remove of listeners) remove();
                listeners.length = 0;
            }
        });

        resize();
        // The camera this layout starts at — its default, or the one it was left
        // at — so the host's marker matches the picture from the first frame.
        sendCamera();
    }

    // The lobes drawing, beside the atlas: GraphAtlas hosts it by naming
    // `backlogLobesAtlas.render` as its JsFunction, and selection reaches it
    // through `backlogGraphAtlas.select`, which finds the instance by id.
    window.backlogLobesAtlas = {
        render(element, id, model, dotnet) {
            backlogLobesRender(element, id, model, dotnet);
        },
        describe(id) {
            return backlogDiagramInstances.get(id)?.describe?.() ?? null;
        }
    };

    window.backlogGraphExplorer = {
        render(element, id, model) {
            backlogRenderGraphExplorer(element, id, model);
        },

        dispose(id) {
            const instance = backlogDiagramInstances.get(id);
            instance?.destroy?.();
            backlogDiagramInstances.delete(id);
        }
    };

    // Merged, not assigned. app.js attaches its own renderers to this object, and
    // an outright assignment here would drop them if the load order ever flipped.
    window.backlogDiagrams = Object.assign(window.backlogDiagrams ?? {}, {
        // Exposed so a host's own renderer can register a teardown against the
        // same id `dispose` is called with, and reuse the loaders and escaping.
        instances: backlogDiagramInstances,
        escapeHtml: backlogEscapeHtml,
        renderError: backlogRenderDiagramError,

        async render(element, id, language, source) {
            const normalized = String(language ?? '').trim().toLowerCase();
            if (normalized !== 'mermaid' && normalized !== 'mmd') {
                backlogRenderDiagramError(element, `${language ?? 'Diagram'} rendering is not configured yet.`);
                return;
            }

            element.innerHTML = '<p class="diagram-view__status" role="status">Rendering Mermaid diagram...</p>';

            try {
                const mermaid = await backlogLoadMermaid();
                const result = await mermaid.render(`${id}-svg`, source);
                element.innerHTML = result.svg;
                result.bindFunctions?.(element);
            } catch (error) {
                backlogRenderDiagramError(element, error instanceof Error ? error.message : 'Mermaid rendering failed.');
            } finally {
                backlogRemoveMermaidScratchNodes(element, id);
            }
        },

        /*
            Takes a frame's stage to the whole screen, and back: the native
            Fullscreen API, requested on the stage around the frame rather than on
            the frame, because only the element in the top layer and its descendants
            are painted, so the way back out has to be in there with the frame.
        */
        async toggleFullscreen(element) {
            if (!element) return false;

            if (document.fullscreenElement === element) {
                await document.exitFullscreen();
                return false;
            }

            // `navigationUI: 'hide'` asks for the diagram and nothing else; a browser
            // that will not honour it still goes fullscreen, which is the part that
            // matters.
            await element.requestFullscreen({ navigationUI: 'hide' });
            return true;
        },

        renderGraph(element, id, data) {
            backlogRenderGenericGraph(element, id, data);
        },

        dispose(id) {
            const instance = backlogDiagramInstances.get(id);
            instance?.destroy?.();
            backlogDiagramInstances.delete(id);
        }
    });
    /*
        Click demos, the host half of devbook's demo address contract
        (devbook.demo.address@1).

        The document goes into the frame as it is, with no theme pinned on it: a
        demo is a picture of the product, so it keeps its own look. The frame is sandboxed
        into an opaque origin, which makes messages the only channel and means a
        message is trusted by where it came from, not by what it says: only one
        whose source is this frame's window counts. A version newer than this
        reader's is ignored, as the contract asks.

        .NET decides what to send and when; this only carries demo:ready up and
        demo:goto down. The demo posts to "*" because it cannot name an opaque
        parent, and this posts to "*" for the same reason in the other direction.
    */
    const backlogDemoFrames = new Map();

    window.backlogDemos = {
        load(frame, id, html, reference) {
            this.dispose(id);
            if (!frame) return;

            const listener = (event) => {
                if (event.source !== frame.contentWindow) return;
                const message = event.data;
                if (!message || typeof message !== 'object' || typeof message.type !== 'string') return;
                if (typeof message.v === 'number' && message.v > 1) return;

                if (message.type === 'demo:ready') {
                    reference.invokeMethodAsync('OnDemoReady').catch(() => { });
                }
            };

            window.addEventListener('message', listener);
            backlogDemoFrames.set(id, { frame, listener });
            frame.srcdoc = html;
        },

        goto(id, address) {
            const target = backlogDemoFrames.get(id)?.frame.contentWindow;
            target?.postMessage({ type: 'demo:goto', v: 1, address }, '*');
        },

        dispose(id) {
            const entry = backlogDemoFrames.get(id);
            if (!entry) return;
            window.removeEventListener('message', entry.listener);
            backlogDemoFrames.delete(id);
        }
    };
    /*
        Roadmap timeline drag.

        The bars are Blazor's; only the pointer is JS's. This listens on the
        timeline once and works out, from the distance travelled, how many whole
        weeks and how many rows the gesture amounts to — then tells .NET, but
        only when that answer changes.

        That "only when it changes" is the whole design. A pointermove fires per
        frame, and forwarding every one of them over a server circuit would make
        the bar lag the pointer by a round trip each. Rounding to the week the
        drag has actually reached collapses a hundred moves into three or four
        calls, and the preview .NET draws is the snapped position the drop will
        commit to — so what the reader sees while dragging is what they get.

        Nothing here knows what a week is worth in pixels. That arrives from
        .NET in rem, because the rem is what the geometry is stated in, and it
        is converted here at the moment of the drag so a reader who has zoomed
        their text still moves a bar one week per week's width on their screen.
    */
    /*
        How many column lines an edge dragged from edgeRem to pointerRem has
        crossed, signed: the line nearest the pointer, counted from the edge
        the way RoadmapChange.Step counts back — only lines strictly past the
        edge, so an edge between two lines reaches the nearer one first.
    */
    const backlogRoadmapLinesCrossed = (lines, edgeRem, pointerRem) => {
        const near = 0.01;
        let nearest = lines[0];
        for (const line of lines) {
            if (Math.abs(line - pointerRem) < Math.abs(nearest - pointerRem)) nearest = line;
        }

        if (Math.abs(nearest - edgeRem) < near) return 0;

        return nearest > edgeRem
            ? lines.filter((line) => line > edgeRem + near && line <= nearest + near).length
            : -lines.filter((line) => line < edgeRem - near && line >= nearest - near).length;
    };

    const backlogRoadmapTimelines = new Map();
    const backlogRoadmapScrollers = new Map();

    window.backlogRoadmapTimeline = {
        attach(element, id, reference, options) {
            if (!element) return;

            this.dispose(id);

            const weekRem = Number(options?.weekRem) || 1;
            const rowRem = Number(options?.rowRem) || 1;
            const drag = { active: false, pointerId: null, target: null, startX: 0, startY: 0, weekRem, steps: 0, rows: 0 };

            const reset = () => {
                if (drag.target && drag.pointerId !== null && drag.target.hasPointerCapture?.(drag.pointerId)) {
                    drag.target.releasePointerCapture(drag.pointerId);
                }
                drag.active = false;
                drag.pointerId = null;
                drag.target = null;
                element.classList.remove('roadmap-timeline--dragging');
            };

            /*
                The dependency gesture: the handle past a bar's end, pulled onto
                whatever should wait for it. Nothing is drawn by Blazor while it runs —
                a line under the pointer is feedback, not state — so the draft line and
                the target outline live here, and the host is told once, on drop.
            */
            const link = { active: false, pointerId: null, grip: null, fromId: null, line: null, svg: null, target: null };

            const nodeAt = (x, y) => {
                const hit = document.elementFromPoint(x, y);
                const node = hit?.closest?.('[data-roadmap-bar], [data-roadmap-node]');
                return node && element.contains(node) ? node : null;
            };

            const nodeId = (node) => node?.dataset.roadmapBar ?? node?.dataset.roadmapNode ?? null;

            const markTarget = (node) => {
                if (link.target === node) return;
                link.target?.classList.remove('roadmap-bar--link-target', 'roadmap-milestone--link-target');
                link.target = node;
                if (!node || nodeId(node) === link.fromId) return;
                node.classList.add(node.dataset.roadmapBar ? 'roadmap-bar--link-target' : 'roadmap-milestone--link-target');
            };

            const drawTo = (x, y) => {
                const box = element.getBoundingClientRect();
                link.line.setAttribute('x2', String(x - box.left));
                link.line.setAttribute('y2', String(y - box.top));
            };

            const endLink = () => {
                if (link.grip && link.pointerId !== null && link.grip.hasPointerCapture?.(link.pointerId)) {
                    link.grip.releasePointerCapture(link.pointerId);
                }
                link.grip?.removeAttribute('data-roadmap-linking');
                markTarget(null);
                link.svg?.remove();
                link.active = false;
                link.pointerId = null;
                link.grip = null;
                link.fromId = null;
                link.line = null;
                link.svg = null;
                element.classList.remove('roadmap-timeline--linking');
            };

            const beginLink = (event, grip, bar) => {
                const box = element.getBoundingClientRect();
                const from = grip.getBoundingClientRect();
                const svgNs = 'http://www.w3.org/2000/svg';

                link.svg = document.createElementNS(svgNs, 'svg');
                link.svg.setAttribute('class', 'roadmap-timeline__link-draft');
                link.svg.setAttribute('aria-hidden', 'true');
                link.line = document.createElementNS(svgNs, 'line');
                link.line.setAttribute('x1', String(from.left + from.width / 2 - box.left));
                link.line.setAttribute('y1', String(from.top + from.height / 2 - box.top));
                link.svg.appendChild(link.line);
                element.appendChild(link.svg);

                link.active = true;
                link.pointerId = event.pointerId;
                link.grip = grip;
                link.fromId = bar.dataset.roadmapBar;
                grip.setAttribute('data-roadmap-linking', 'true');
                grip.setPointerCapture?.(event.pointerId);
                element.classList.add('roadmap-timeline--linking');

                drawTo(event.clientX, event.clientY);
                event.preventDefault();
            };

            /*
                The add-in-place drag: pressed on an empty place on a row and pulled
                along it. Like the link draft, the outline under the pointer is
                feedback, not state, so it lives here; but where it is drawn is asked
                of .NET, which snaps it to the weeks the release will propose — so the
                outline is never a span the dialog then disagrees with. One question is
                in flight at a time and the latest point wins, which keeps a fast drag
                from queueing a round trip per frame.

                It only becomes a drag once the pointer has travelled: a press that
                stays put is the first half of a click or a double-click, and those
                keep meaning what they meant. A finger is left to scroll the chart.
            */
            const draw = { pending: false, active: false, pointerId: null, row: null, rowId: null, startX: 0, fromRem: 0, toRem: 0, ghost: null, label: null, inFlight: false, queued: false, run: 0 };

            const remAlong = (row, clientX) => (clientX - row.getBoundingClientRect().left) / backlogRootFontSize();

            const endDraw = () => {
                if (draw.row && draw.pointerId !== null && draw.row.hasPointerCapture?.(draw.pointerId)) {
                    draw.row.releasePointerCapture(draw.pointerId);
                }
                draw.ghost?.remove();
                draw.pending = false;
                draw.active = false;
                draw.pointerId = null;
                draw.row = null;
                draw.rowId = null;
                draw.ghost = null;
                draw.label = null;
                draw.queued = false;
                draw.run += 1;
                element.classList.remove('roadmap-timeline--drawing');
            };

            const paintDraft = (draft) => {
                if (!draw.ghost) return;
                draw.ghost.hidden = !draft;
                if (!draft) return;
                draw.ghost.style.left = `${draft.leftRem}rem`;
                draw.ghost.style.width = `${draft.widthRem}rem`;
                draw.label.textContent = draft.label;
            };

            const askForDraft = () => {
                if (draw.inFlight) {
                    draw.queued = true;
                    return;
                }

                const run = draw.run;
                draw.inFlight = true;
                reference.invokeMethodAsync('SlotDrawPreview', draw.rowId, draw.fromRem, draw.toRem)
                    .then((draft) => { if (run === draw.run) paintDraft(draft); })
                    .catch(() => { })
                    .finally(() => {
                        draw.inFlight = false;
                        if (run === draw.run && draw.queued) {
                            draw.queued = false;
                            askForDraft();
                        }
                    });
            };

            const beginDraw = () => {
                draw.active = true;
                element.classList.add('roadmap-timeline--drawing');

                draw.ghost = document.createElement('div');
                draw.ghost.className = 'roadmap-timeline__draft-bar';
                draw.ghost.setAttribute('aria-hidden', 'true');
                draw.ghost.hidden = true;
                draw.label = document.createElement('span');
                draw.label.className = 'roadmap-timeline__draft-label';
                draw.ghost.appendChild(draw.label);
                draw.row.appendChild(draw.ghost);
            };

            const pressEmptyRow = (event) => {
                if (event.pointerType === 'touch') return;
                if (event.target.closest?.('[data-roadmap-bar], [data-roadmap-node], button, a, input, select, textarea')) return;

                const row = event.target.closest?.('[data-roadmap-slot]');
                if (!row || !element.contains(row) || !row.dataset.roadmapSlot) return;

                draw.pending = true;
                draw.pointerId = event.pointerId;
                draw.row = row;
                draw.rowId = row.dataset.roadmapSlot;
                draw.startX = event.clientX;
                draw.fromRem = remAlong(row, event.clientX);
                draw.toRem = draw.fromRem;
                row.setPointerCapture?.(event.pointerId);

                // Otherwise the press starts a text selection that the drag then
                // stretches across every label it passes. Click and double-click
                // still arrive: they are not the mouse events this suppresses.
                event.preventDefault();
            };

            const onPointerDown = (event) => {
                // Secondary buttons open menus; a drag started on one would run
                // under a context menu the reader is trying to read.
                if (event.button !== 0 || drag.active || link.active || draw.active) return;

                // A press that never came back up here — released over a dialog, say — is
                // not still waiting to become a drag.
                if (draw.pending) endDraw();

                const grip = event.target.closest('[data-roadmap-grip]');
                if (!grip || !element.contains(grip)) {
                    pressEmptyRow(event);
                    return;
                }

                const bar = grip.closest('[data-roadmap-bar]');
                if (!bar) return;

                // Before the lock check: a bar nobody may move can still be waited for.
                if (grip.dataset.roadmapGrip === 'link') {
                    beginLink(event, grip, bar);
                    return;
                }

                // A locked bar yields its end grip alone, and only when it says so: started
                // work has a start that is a fact and an end the reader may pin.
                if (bar.dataset.roadmapLocked === 'true'
                    && !(bar.dataset.roadmapEndResizable === 'true' && grip.dataset.roadmapGrip === 'end')) return;

                drag.active = true;
                drag.pointerId = event.pointerId;
                drag.target = grip;
                drag.startX = event.clientX;
                drag.startY = event.clientY;
                // Read per grip: on a graduated axis a week is wider near today
                // than a year out, so the grip says what a week is where it sits.
                drag.weekRem = Number(grip.dataset.roadmapWeekRem) || weekRem;
                // An edge on a graduated axis snaps to the columns it is ruled
                // with — a day near today, a month a quarter out — so it counts
                // the lines it crosses instead of weeks. The track lists where
                // they are drawn; a plain axis lists none and keeps the week.
                const snaps = grip.dataset.roadmapGrip !== 'move' ? element.dataset.roadmapSnaps : null;
                drag.snaps = snaps ? snaps.split(' ').map(Number) : null;
                drag.edgeRem = Number(grip.dataset.roadmapEdgeRem) || 0;
                drag.steps = 0;
                drag.rows = 0;

                grip.setPointerCapture?.(event.pointerId);
                element.classList.add('roadmap-timeline--dragging');

                // The browser's own text selection and native image drag both
                // fight a pointer drag, and both leave the reader holding a
                // ghost of the label instead of the bar.
                event.preventDefault();

                reference.invokeMethodAsync('DragBegin', bar.dataset.roadmapBar, grip.dataset.roadmapGrip);
            };

            const onPointerMove = (event) => {
                if (link.active && event.pointerId === link.pointerId) {
                    drawTo(event.clientX, event.clientY);
                    markTarget(nodeAt(event.clientX, event.clientY));
                    return;
                }

                if (draw.pending && event.pointerId === draw.pointerId) {
                    // Half a rem of travel before it counts: less is a hand that
                    // twitched on the way to a double-click.
                    if (!draw.active && Math.abs(event.clientX - draw.startX) < backlogRootFontSize() / 2) return;
                    if (!draw.active) beginDraw();

                    draw.toRem = remAlong(draw.row, event.clientX);
                    askForDraft();
                    return;
                }

                if (!drag.active || event.pointerId !== drag.pointerId) return;

                const rem = backlogRootFontSize();
                const steps = drag.snaps
                    ? backlogRoadmapLinesCrossed(drag.snaps, drag.edgeRem, drag.edgeRem + (event.clientX - drag.startX) / rem)
                    : Math.round((event.clientX - drag.startX) / rem / drag.weekRem);

                // An edge has no row to land on, so vertical travel while
                // resizing is a wobble in the reader's hand, not an instruction.
                const rows = drag.target.dataset.roadmapGrip === 'move'
                    ? Math.round((event.clientY - drag.startY) / rem / rowRem)
                    : 0;

                if (steps === drag.steps && rows === drag.rows) return;

                drag.steps = steps;
                drag.rows = rows;

                reference.invokeMethodAsync('DragPreview', steps, rows);
            };

            const onPointerUp = (event) => {
                if (link.active && event.pointerId === link.pointerId) {
                    const fromId = link.fromId;
                    const toId = nodeId(nodeAt(event.clientX, event.clientY));
                    endLink();
                    if (toId && toId !== fromId) reference.invokeMethodAsync('LinkCommit', fromId, toId);
                    return;
                }

                if (draw.pending && event.pointerId === draw.pointerId) {
                    const drawn = draw.active;
                    const rowId = draw.rowId;
                    const fromRem = draw.fromRem;
                    const toRem = remAlong(draw.row, event.clientX);
                    endDraw();
                    if (drawn) reference.invokeMethodAsync('SlotDrawn', rowId, fromRem, toRem);
                    return;
                }

                if (!drag.active || event.pointerId !== drag.pointerId) return;

                reset();
                reference.invokeMethodAsync('DragCommit');
            };

            const onPointerCancel = (event) => {
                if (link.active && event.pointerId === link.pointerId) {
                    endLink();
                    return;
                }

                if (draw.pending && event.pointerId === draw.pointerId) {
                    endDraw();
                    return;
                }

                if (!drag.active || event.pointerId !== drag.pointerId) return;

                reset();
                reference.invokeMethodAsync('DragCancel');
            };

            // Escape abandons a pointer drag as well as a keyboard one. The two
            // gestures are different but the reader's "no, put it back" is the
            // same key, and a drag that could only be cancelled by dropping it
            // somewhere would have no way out at all.
            //
            // Listened for while the event is still being captured, and stopped once
            // used: an Escape that ended a gesture is spent, so it must not go on to
            // the chart, where an Escape with nothing grabbed lets a pinned trace go.
            const onKeyDown = (event) => {
                if (event.key !== 'Escape') return;

                if (link.active) {
                    endLink();
                } else if (draw.pending) {
                    // A press that never became a draw — or one whose release was lost —
                    // is ended, but its Escape was not spent on anything the person saw.
                    const shown = draw.active;
                    endDraw();
                    if (!shown) return;
                } else if (drag.active) {
                    reset();
                    reference.invokeMethodAsync('DragCancel');
                } else {
                    return;
                }

                event.stopPropagation();
            };

            // Space on a bar is always a grab or a drop, never a click. Blazor's
            // :preventDefault is bound to "is this bar grabbed", which is decided
            // after the key that grabs it, so the grabbing Space would reach the
            // browser and become a click on keyup — and a host that opens an editor
            // on click would open it on top of the grab. Decided here instead, on
            // both halves of the key, because the button activates on keyup.
            const onSpace = (event) => {
                if (event.key !== ' ' && event.key !== 'Spacebar') return;
                if (!event.target.closest?.('.roadmap-bar__body')) return;

                event.preventDefault();
            };

            /*
                A double-click on an empty place on a row: add something there. Only
                rows .NET marked with data-roadmap-slot take it — it marks none when
                nothing is listening — and never a bar or a marker, whose own
                double-click is two clicks that open it. Where along the row is told
                in rem, as every other distance here is.
            */
            const onDoubleClick = (event) => {
                if (event.button !== 0 || drag.active || link.active || draw.active) return;
                if (event.target.closest?.('[data-roadmap-bar], [data-roadmap-node], button, a, input, select, textarea')) return;

                const row = event.target.closest?.('[data-roadmap-slot]');
                if (!row || !element.contains(row) || !row.dataset.roadmapSlot) return;

                // The browser selects the word under a double-click; there is no word
                // here, but it would select the nearest label in the band instead.
                window.getSelection?.()?.removeAllRanges?.();

                const box = row.getBoundingClientRect();
                reference.invokeMethodAsync('SlotActivated', row.dataset.roadmapSlot, (event.clientX - box.left) / backlogRootFontSize());
            };

            element.addEventListener('pointerdown', onPointerDown);
            element.addEventListener('dblclick', onDoubleClick);
            element.addEventListener('pointermove', onPointerMove);
            element.addEventListener('pointerup', onPointerUp);
            element.addEventListener('pointercancel', onPointerCancel);
            element.addEventListener('keydown', onSpace);
            element.addEventListener('keyup', onSpace);
            document.addEventListener('keydown', onKeyDown, true);

            /*
                How wide the scroller is, told to .NET in rem whenever it changes, so
                the chart can stretch to fill it. The scroller's width does not depend
                on the track inside it, so widening the track cannot feed back into
                another measurement.
            */
            const scroller = options?.scroller instanceof Element ? options.scroller : element.parentElement;
            let measured = 0;
            const measure = () => {
                const width = scroller?.clientWidth ?? 0;
                if (!width || Math.abs(width - measured) < 1) return;
                measured = width;
                reference.invokeMethodAsync('Measured', width / backlogRootFontSize());
            };

            /*
                The names column, kept level with the track. Where a host lets the
                track scroll down as well as across, the column beside it is a second
                scroller of the same rows; each one's scrollTop is copied to the other,
                so the wheel works over either. Copying an equal value fires nothing,
                so the two cannot chase each other. The track's horizontal scrollbar
                takes height the column does not have; it is published on the frame
                as --roadmap-scrollbar-height for the column to pad its end with.
            */
            const frame = scroller?.parentElement ?? null;
            const sidebar = frame?.querySelector(':scope > .roadmap-timeline__sidebar') ?? null;
            const follow = (from, to) => () => {
                if (to.scrollTop !== from.scrollTop) to.scrollTop = from.scrollTop;
            };
            const fromTrack = sidebar ? follow(scroller, sidebar) : null;
            const fromSidebar = sidebar ? follow(sidebar, scroller) : null;
            const gutter = () => {
                if (!frame) return;
                frame.style.setProperty('--roadmap-scrollbar-height', `${Math.max(0, scroller.offsetHeight - scroller.clientHeight)}px`);
            };
            if (sidebar) {
                scroller.addEventListener('scroll', fromTrack, { passive: true });
                sidebar.addEventListener('scroll', fromSidebar, { passive: true });
            }

            // The window's resize as well as the observer: an observer only reports
            // on a rendered frame, and a page that is not painting still resizes. The
            // track is observed too, because its width is what decides whether the
            // horizontal scrollbar is there at all.
            const resized = () => { measure(); gutter(); };
            const resizes = typeof ResizeObserver === 'function' ? new ResizeObserver(resized) : null;
            if (scroller) resizes?.observe(scroller);
            resizes?.observe(element);
            window.addEventListener('resize', resized);
            resized();
            backlogRoadmapScrollers.set(id, scroller);

            backlogRoadmapTimelines.set(id, () => {
                resizes?.disconnect();
                if (sidebar) {
                    scroller.removeEventListener('scroll', fromTrack);
                    sidebar.removeEventListener('scroll', fromSidebar);
                }
                window.removeEventListener('resize', resized);
                backlogRoadmapScrollers.delete(id);
                reset();
                endLink();
                endDraw();
                element.removeEventListener('pointerdown', onPointerDown);
                element.removeEventListener('dblclick', onDoubleClick);
                element.removeEventListener('pointermove', onPointerMove);
                element.removeEventListener('pointerup', onPointerUp);
                element.removeEventListener('pointercancel', onPointerCancel);
                element.removeEventListener('keydown', onSpace);
                element.removeEventListener('keyup', onSpace);
                document.removeEventListener('keydown', onKeyDown, true);
            });
        },

        // Scrolls a timeline so a point on its track, stated in rem, is at the left
        // edge — how the chart opens on this week with history a scroll away.
        scrollTo(id, leftRem) {
            const scroller = backlogRoadmapScrollers.get(id);
            if (!scroller) return;
            scroller.scrollLeft = Math.max(0, Number(leftRem) * backlogRootFontSize());
        },

        dispose(id) {
            const detach = backlogRoadmapTimelines.get(id);
            detach?.();
            backlogRoadmapTimelines.delete(id);
        }
    };

    /*
        TileMap's tiles. Leaflet ships with the library under lib/leaflet/ (its
        README says which version and how to move it) and loads the first time a
        map has a tile source, so a pane with no map pays nothing for it.

        Leaflet draws the tiles and handles the pointer's pan and zoom; that is
        all it is asked to do. Its zoom control, attribution control and keyboard
        handler are off, and the pins, pills and controls are Blazor's, placed
        from the view reported here. Zoom animation is off as well: the pins are
        placed from the reported centre and zoom, and an animated zoom would leave
        them where they were until it ended.

        What .NET is told:
        - ViewMoved(lat, lng, zoom, width, height, settled, right, bottom) on
          every frame of a move, at most once per animation frame, and once more
          settled when it ends, the map is resized, or the component asks for a
          measure. right and bottom are how far in the controls' column and the
          foot reach, measured on the page, so no pin or pill is placed under the
          map's own chrome; a fit pads for them too;
        - TilesReachable(false) when a view finished loading with no tile on
          screen and at least one failed, or the browser says it went offline;
          TilesReachable(true) when a tile loads again. Tiles that fail beside
          drawn ones — a 429 on the strip a pan uncovered — stay blank and say
          nothing (ADR 0101 §11). "On screen" is the tiles Leaflet loaded and has
          not unloaded since, from its public tileload and tileunload events;
        - MapUnavailable() when Leaflet itself could not be loaded.

        A fit or a new source sent while leaflet.js is still loading has no map
        to go to yet. Each is held on the start and applied once the map exists,
        the newest of each winning, so marks that arrive during the first load
        are still framed and the map does not open on a stale URL.

        The tile URL may carry a key (ADR 0101 §9). It is handed to Leaflet and
        nowhere else: never logged, never put on an attribute of ours.
    */
    const backlogTileMaps = new Map();
    const backlogTileMapStarts = new Map();
    let backlogLeafletPromise;

    function backlogLoadLeaflet() {
        if (window.L?.map) return Promise.resolve(window.L);
        if (backlogLeafletPromise) return backlogLeafletPromise;

        const base = new URL('lib/leaflet/', backlogComponentsScriptUrl);
        const loading = (async () => {
            if (!document.querySelector('link[data-backlog-leaflet]')) {
                // Ahead of the library's own stylesheet, so the .tile-map rules
                // that dress Leaflet's container win on equal specificity.
                const link = document.createElement('link');
                link.rel = 'stylesheet';
                link.href = new URL('leaflet.css', base).href;
                link.dataset.backlogLeaflet = '';
                const library = document.querySelector('link[href*="Backlog.UI.Components/components.css"]');
                if (library) library.before(link);
                else document.head.prepend(link);
            }

            await backlogLoadScript(new URL('leaflet.js', base).href);
            if (!window.L?.map) throw new Error('Leaflet unavailable.');
            return window.L;
        })();

        // A failed load is forgotten, so the next map tries again.
        backlogLeafletPromise = loading;
        loading.catch(() => {
            if (backlogLeafletPromise === loading) backlogLeafletPromise = undefined;
        });
        return loading;
    }

    // How far in from the map's right and bottom edges its chrome reaches: the
    // controls' column and the foot (legend and attribution), read off the page
    // because their size is the stylesheet's and the host's words. None drawn is 0.
    function backlogTileMapReserved(element) {
        const section = element?.closest?.('.tile-map');
        if (!section || !element.getBoundingClientRect) return { right: 0, bottom: 0 };

        const box = element.getBoundingClientRect();
        const controls = section.querySelector('.tile-map__controls')?.getBoundingClientRect();
        const foot = section.querySelector('.tile-map__foot')?.getBoundingClientRect();
        return {
            right: controls && controls.width > 0 ? Math.max(0, box.right - controls.left) : 0,
            bottom: foot && foot.height > 0 ? Math.max(0, box.bottom - foot.top) : 0
        };
    }

    // The smallest room, in CSS pixels each way, a fit frames its marks into.
    const BACKLOG_TILE_MAP_FIT_ROOM = 48;

    // Whether a fit with this reserve and this padding still leaves the marks
    // BACKLOG_TILE_MAP_FIT_ROOM each way. A negative room is what sent Leaflet to the
    // closest zoom it may use on a short map, framing nothing.
    function backlogTileMapFits(size, right, bottom, edge) {
        return size.x - (2 * edge) - right >= BACKLOG_TILE_MAP_FIT_ROOM
            && size.y - (2 * edge) - bottom >= BACKLOG_TILE_MAP_FIT_ROOM;
    }

    // The padding a fit keeps on each side, and the reserve beside it. The reserve is the
    // chrome's — the controls' column and the foot, the same the view reports for placing
    // pins — so a mark the fit frames lands clear of every overlay drawn. When the map is
    // short, the fit gives up its own padding first, down to BACKLOG_TILE_MAP_FIT_EDGE, and
    // keeps the reserve; only a map too small even for that drops the reserve from the fit
    // (placement still keeps it, so a mark under an overlay is a pill, never a hidden pin).
    // Below that the padding shrinks until the marks have BACKLOG_TILE_MAP_FIT_ROOM.
    const BACKLOG_TILE_MAP_FIT_EDGE = 16;

    function backlogTileMapFitPadding(size, padding, reserved) {
        const room = BACKLOG_TILE_MAP_FIT_ROOM;
        const fits = (right, bottom, edge) => backlogTileMapFits(size, right, bottom, edge);

        if (fits(reserved.right, reserved.bottom, padding)) {
            return { topLeft: [padding, padding], bottomRight: [padding + reserved.right, padding + reserved.bottom] };
        }

        const tight = Math.floor(Math.min(
            padding,
            (size.x - room - reserved.right) / 2,
            (size.y - room - reserved.bottom) / 2));
        if (tight >= BACKLOG_TILE_MAP_FIT_EDGE) {
            return { topLeft: [tight, tight], bottomRight: [tight + reserved.right, tight + reserved.bottom] };
        }

        if (fits(0, 0, padding)) {
            return { topLeft: [padding, padding], bottomRight: [padding, padding] };
        }

        const edge = Math.max(0, Math.min(padding, (size.x - room) / 2, (size.y - room) / 2));
        return { topLeft: [edge, edge], bottomRight: [edge, edge] };
    }

    function backlogTileMapFit(state, fit) {
        const { map } = state;
        const size = map.getSize();

        // A map with no size yet — a pane still laid out, a hidden tab — cannot
        // work out a zoom for its bounds, so it opens on the default view and
        // frames the bounds once it has a size.
        if (!size.x || !size.y || !fit?.bounds) {
            state.pendingFit = fit?.bounds && (!size.x || !size.y) ? fit : null;
            map.setView(fit?.center ?? [0, 0], fit?.zoom ?? 2, { animate: false });
            return;
        }

        state.pendingFit = null;
        const [south, west, north, east] = fit.bounds;
        const padding = backlogTileMapFitPadding(size, Number(fit.padding) || 0, backlogTileMapReserved(state.element));
        map.fitBounds([[south, west], [north, east]], {
            paddingTopLeft: padding.topLeft,
            paddingBottomRight: padding.bottomRight,
            maxZoom: fit.maxZoom,
            animate: false
        });
    }

    window.backlogTileMap = {
        async initialize(element, id, options, dotnet) {
            window.backlogTileMap.dispose(id);

            const start = { fit: null, tileUrl: null };
            backlogTileMapStarts.set(id, start);

            let L;
            try {
                L = await backlogLoadLeaflet();
            } catch {
                if (backlogTileMapStarts.get(id) === start) {
                    backlogTileMapStarts.delete(id);
                    dotnet.invokeMethodAsync('MapUnavailable').catch(() => { });
                }
                return;
            }

            // Disposed, or started again, while the library loaded.
            if (backlogTileMapStarts.get(id) !== start || !element?.isConnected) return;
            backlogTileMapStarts.delete(id);

            const map = L.map(element, {
                zoomControl: false,
                attributionControl: false,
                keyboard: false,
                zoomAnimation: false,
                minZoom: options.minZoom,
                maxZoom: options.maxZoom,
                maxBounds: [[-90, -180], [90, 180]],
                maxBoundsViscosity: 1
            });

            const state = { map, element, layer: null, dotnet, frame: 0, drawn: new Set(), failed: 0, reachable: true, pendingFit: null };

            const send = settled => {
                const centre = map.getCenter();
                const size = map.getSize();
                const reserved = backlogTileMapReserved(element);
                dotnet.invokeMethodAsync('ViewMoved', centre.lat, centre.lng, map.getZoom(), size.x, size.y, settled, reserved.right, reserved.bottom)
                    .catch(() => { });
            };
            state.send = send;
            const report = reachable => {
                if (state.reachable === reachable) return;
                state.reachable = reachable;
                dotnet.invokeMethodAsync('TilesReachable', reachable).catch(() => { });
            };

            map.on('move', () => {
                if (state.frame) return;
                state.frame = requestAnimationFrame(() => {
                    state.frame = 0;
                    send(false);
                });
            });
            map.on('moveend resize', () => {
                if (state.frame) cancelAnimationFrame(state.frame);
                state.frame = 0;
                send(true);
            });

            backlogTileMapFit(state, start.fit ?? options.fit);

            const layer = L.tileLayer(start.tileUrl ?? options.tileUrl, { minZoom: options.minZoom, maxZoom: options.maxZoom });
            layer.on('loading', () => {
                state.failed = 0;
            });
            layer.on('tileload', event => {
                state.drawn.add(event.tile);
                report(true);
            });
            layer.on('tileunload', event => {
                state.drawn.delete(event.tile);
            });
            layer.on('tileerror', () => {
                state.failed++;
            });
            layer.on('load', () => {
                if (state.drawn.size === 0 && state.failed > 0) report(false);
            });
            layer.addTo(map);
            state.layer = layer;

            state.onOffline = () => report(false);
            state.onOnline = () => layer.redraw();
            window.addEventListener('offline', state.onOffline);
            window.addEventListener('online', state.onOnline);
            if (navigator.onLine === false) report(false);

            state.observer = new ResizeObserver(() => {
                map.invalidateSize({ pan: false });
                if (state.pendingFit) backlogTileMapFit(state, state.pendingFit);
            });
            state.observer.observe(element);

            backlogTileMaps.set(id, state);
            send(true);
        },

        // Reachability is left as it is: the new source's first tile to load
        // reports it, so an offline note over the previous source comes down then.
        setTiles(id, url) {
            const starting = backlogTileMapStarts.get(id);
            if (starting) {
                starting.tileUrl = url;
                return;
            }

            backlogTileMaps.get(id)?.layer.setUrl(url);
        },

        zoomBy(id, delta) {
            const state = backlogTileMaps.get(id);
            state?.map.setZoom(state.map.getZoom() + Number(delta), { animate: false });
        },

        panTo(id, latitude, longitude) {
            backlogTileMaps.get(id)?.map.panTo([latitude, longitude], { animate: false });
        },

        fit(id, fit) {
            const starting = backlogTileMapStarts.get(id);
            if (starting) {
                starting.fit = fit;
                return;
            }

            const state = backlogTileMaps.get(id);
            if (state) backlogTileMapFit(state, fit);
        },

        retry(id) {
            backlogTileMaps.get(id)?.layer.redraw();
        },

        // The component's chrome changed (a legend handed in late, the controls back after
        // the offline note): report the view again, settled, with what it covers now.
        measure(id) {
            backlogTileMaps.get(id)?.send(true);
        },

        dispose(id) {
            backlogTileMapStarts.delete(id);
            const state = backlogTileMaps.get(id);
            if (!state) return;

            backlogTileMaps.delete(id);
            if (state.frame) cancelAnimationFrame(state.frame);
            state.observer?.disconnect();
            window.removeEventListener('offline', state.onOffline);
            window.removeEventListener('online', state.onOnline);
            state.map.remove();
        }
    };
})();

(() => {
    /*
        The C4 zoom navigation's viewer.

        Everything here is about a diagram somebody else drew. C4DiagramView renders a
        C4 view through C4SvgWriter into a static SVG and hands it over; this adds the
        reading layer over the top: one press selects a card, and the zoom is a
        double-click, the card's Zoom in chip, or Enter.

        The bridge back to the model is the node id. C4SvgWriter writes each element
        as `<g class="node ..." id="<svg id>-<alias>">`, and the alias is the one this
        repository's own writer produced, so stripping the svg id off the front is
        the whole of the lookup, and no text matching is involved anywhere.

        Every listener sits on the diagram's own frame, never on the document. Enter
        and Backspace are moves only while focus is inside the picture, so a reader
        typing in a field anywhere else in the app is never zoomed anywhere. Backspace
        is cancelled here rather than from Blazor because a state-bound
        preventDefault is always one key late.

        The selection ring is a class this viewer puts on the card: the SVG is one
        string of markup and Blazor leaves it alone while it is unchanged.
    */

    function nodeAlias(svg, group) {
        const prefix = svg.id ? svg.id + '-' : '';
        const id = group.id || '';
        return prefix && id.startsWith(prefix) ? id.slice(prefix.length) : id;
    }

    const zooms = new Map();

    // The reduced-motion listener of each explorer, by its frame id: the function
    // that removes it.
    const motionWatches = new Map();

    function zoomNodes(svg) {
        return Array.from(svg.querySelectorAll('g.node'));
    }

    function markSelected(svg, alias) {
        zoomNodes(svg).forEach(group => {
            const selected = !!alias && nodeAlias(svg, group) === alias;
            group.classList.toggle('c4-selected', selected);
            group.setAttribute('aria-pressed', selected ? 'true' : 'false');
        });

        markRelated(svg, alias);
    }

    // The relationships into and out of the selected card, lit in the primary
    // colour with their own arrowhead, and the rest dimmed while a card is
    // selected. A picture whose lines name no ends, the empty view, is left
    // exactly as drawn.
    function markRelated(svg, alias) {
        const ends = svg.querySelectorAll('[data-c4-from]');
        if (ends.length === 0) return;

        const plain = `url(#${svg.id}-arrow)`;
        const lit = `url(#${svg.id}-arrow-related)`;
        ends.forEach(element => {
            const related = !!alias
                && (element.getAttribute('data-c4-from') === alias || element.getAttribute('data-c4-to') === alias);
            element.classList.toggle('c4-diagram__edge--related', related);
            element.querySelector(':scope > path[marker-end]')?.setAttribute('marker-end', related ? lit : plain);
        });

        svg.classList.toggle('c4-diagram--focused', !!alias);
    }

    window.backlogC4Zoom = {
        /**
         * Takes over the picture drawn in the frame with this id. Called again on
         * every new view; the frame stays, its listeners are replaced. `refocus` is
         * .NET's word that this view was reached by a move made on the picture, so
         * the keyboard goes back into it; `names` maps each card to its full name,
         * which the card itself draws cut to fit.
         */
        attach(id, reference, viewKey, selectedAlias, refocus, names) {
            this.dispose(id);

            const frame = document.getElementById(id);
            const svg = frame?.querySelector('svg');
            if (!frame || !svg) return false;

            // On the surface the frame also zooms on the wheel and pans on a
            // right-drag; the explorer's ZoomFromViewer hears the size.
            if (frame.dataset.panZoom) window.backlogPanZoom.attach(frame, reference);

            // Every card is a stop on the Tab order, so Enter has something to act
            // on and a keyboard reader can select without a pointer.
            zoomNodes(svg).forEach(group => {
                group.setAttribute('tabindex', '0');
                group.setAttribute('role', 'button');
                const alias = nodeAlias(svg, group);
                const name = names?.[alias] ?? group.querySelector('.c4-diagram__name')?.textContent ?? alias;
                group.setAttribute('aria-label', name);
            });

            // The root svg says role="img", which would hide the cards from a
            // screen reader; the frame names the picture instead.
            svg.removeAttribute('role');

            markSelected(svg, selectedAlias);

            const state = { frame, svg };

            // The card the first press of a double-click landed on. A double-click
            // zooms only when both presses were on that card: the first press of a
            // pair on the Zoom in chip already zoomed, and the second must not land on
            // whatever card of the next view now sits under the pointer.
            let pressed = null;

            const send = (method, ...args) => reference?.invokeMethodAsync(method, ...args, viewKey ?? null);

            const cardOf = (target) => target?.closest?.('g.node') ?? null;

            const onClick = (event) => {
                const group = cardOf(event.target);
                if (event.detail <= 1) pressed = group;
                if (!group) return;

                if (event.target.closest('[data-c4-zoom-in]')) {
                    // Only the first press of a double-click on the chip zooms.
                    if (event.detail > 1) return;
                    send('ZoomIn', nodeAlias(svg, group));
                    return;
                }

                // Focusing selects, through onFocusIn, so a click and a Tab are one path.
                group.focus({ preventScroll: true });
            };

            const onDoubleClick = (event) => {
                const group = cardOf(event.target);
                if (!group || group !== pressed || event.target.closest('[data-c4-zoom-in]')) return;
                send('ZoomIn', nodeAlias(svg, group));
            };

            const onFocusIn = (event) => {
                const group = cardOf(event.target);
                if (!group) return;
                const alias = nodeAlias(svg, group);
                markSelected(svg, alias);
                send('NodeSelected', alias);
            };

            const onKeyDown = (event) => {
                if (event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;

                if (event.key === 'Enter') {
                    const group = cardOf(event.target);
                    if (!group) return;
                    event.preventDefault();

                    // A held key is one move, not one per repeat.
                    if (!event.repeat) send('ZoomIn', nodeAlias(svg, group));
                    return;
                }

                if (event.key === 'Backspace') {
                    event.preventDefault();
                    if (!event.repeat) send('ZoomOut');
                }
            };

            frame.addEventListener('click', onClick);
            frame.addEventListener('dblclick', onDoubleClick);
            frame.addEventListener('focusin', onFocusIn);
            frame.addEventListener('keydown', onKeyDown);

            state.detach = () => {
                frame.removeEventListener('click', onClick);
                frame.removeEventListener('dblclick', onDoubleClick);
                frame.removeEventListener('focusin', onFocusIn);
                frame.removeEventListener('keydown', onKeyDown);
            };

            zooms.set(id, state);

            // A move made from the picture keeps the keyboard in it: the new view's
            // selected card, or the frame when nothing is selected. Without this
            // Backspace twice would only work once, the focus having gone with the
            // old picture.
            if (refocus) {
                const prefix = svg.id ? svg.id + '-' : '';
                const target = selectedAlias
                    ? svg.querySelector(`g.node[id="${CSS.escape(prefix + selectedAlias)}"]`)
                    : null;
                (target ?? frame).focus({ preventScroll: true });
            }

            return true;
        },

        /**
         * Whether the reader asks for reduced motion now, and from then on a
         * `change` listener that tells the explorer when the setting is turned on or
         * off mid-session. Play walks the steps either way: reduced motion takes the
         * animation away, never the function (accessibility.md, "Function
         * preserved"). One listener per explorer; watching again replaces it.
         */
        watchReducedMotion(id, dotnet) {
            const query = window.matchMedia?.('(prefers-reduced-motion: reduce)');
            if (!query) return false;

            motionWatches.get(id)?.();
            const changed = event => {
                dotnet.invokeMethodAsync('ReducedMotionChanged', !!event.matches).catch(() => { });
            };
            query.addEventListener('change', changed);
            motionWatches.set(id, () => query.removeEventListener('change', changed));
            return !!query.matches;
        },

        /** Removes an explorer's reduced-motion listener, when it goes. */
        unwatchReducedMotion(id) {
            motionWatches.get(id)?.();
            motionWatches.delete(id);
        },

        /** Moves the selection ring without a new picture. */
        select(id, alias) {
            const state = zooms.get(id);
            if (!state) return;
            markSelected(state.svg, alias);
        },

        dispose(id) {
            const state = zooms.get(id);
            state?.detach?.();
            zooms.delete(id);
        }
    };

    // ----- The C4 pictures' wheel zoom and right-drag pan -----
    //
    // A frame marked data-pan-zoom scrolls over a canvas marked data-zoom, the size
    // .NET drew it at. The wheel zooms around the pointer: the canvas is redrawn at
    // the new size here, at once, and the frame scrolled so the point under the
    // pointer stays under it; .NET hears the size once the wheel rests
    // (ZoomFromViewer), so the − / Fit / + and its next render agree with what is on
    // screen. A right-button drag scrolls the frame, and the frame's context menu is
    // given up for it. Each report carries the canvas's data-zoom-generation, the
    // count of sizes .NET set itself, so a report a press or a new view has since
    // overruled is dropped there. "size" draws the canvas as a percentage of the frame (a view's
    // SVG); "zoom" uses CSS zoom on a canvas of fixed pixels (the Code level).
    const panZooms = new WeakMap();
    const panZoomMin = 0.01;
    const panZoomMax = 4;

    function panZoomCanvas(frame) {
        return frame.querySelector('[data-zoom]');
    }

    function panZoomApply(frame, canvas, zoom) {
        const own = Math.abs(zoom - 1) < 0.0001;
        if (frame.dataset.panZoom === 'size') {
            canvas.style.width = own ? '' : `${zoom * 100}%`;
            canvas.style.height = own ? '' : `${zoom * 100}%`;
        } else {
            canvas.style.zoom = own ? '' : String(zoom);
        }
        canvas.dataset.zoom = String(zoom);
    }

    window.backlogPanZoom = {
        /** Takes over the frame, once per element; a later call only swaps the reference. */
        attach(frame, reference) {
            if (!frame) return;

            const known = panZooms.get(frame);
            if (known) {
                known.reference = reference;
                return;
            }

            const state = { reference, drag: null, report: 0 };
            panZooms.set(frame, state);

            frame.addEventListener('wheel', event => {
                const canvas = panZoomCanvas(frame);
                if (!canvas || !frame.dataset.panZoom) return;
                event.preventDefault();

                const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? frame.clientHeight : 1;
                const before = Number(canvas.dataset.zoom) || 1;
                const generation = Number(canvas.dataset.zoomGeneration) || 0;
                const after = Math.min(panZoomMax, Math.max(panZoomMin, before * Math.exp(-event.deltaY * unit * 0.0015)));
                if (Math.abs(after - before) < 0.0001) return;

                const box = canvas.getBoundingClientRect();
                const x = event.clientX - box.left;
                const y = event.clientY - box.top;
                const ratio = after / before;
                const left = frame.scrollLeft;
                const top = frame.scrollTop;

                panZoomApply(frame, canvas, after);
                frame.scrollLeft = left + x * (ratio - 1);
                frame.scrollTop = top + y * (ratio - 1);

                clearTimeout(state.report);
                state.report = setTimeout(() => {
                    state.reference?.invokeMethodAsync('ZoomFromViewer', after, generation).catch(() => { });
                }, 150);
            }, { passive: false });

            frame.addEventListener('pointerdown', event => {
                if (event.button !== 2 || !frame.dataset.panZoom) return;
                event.preventDefault();
                state.drag = { id: event.pointerId, x: event.clientX, y: event.clientY, left: frame.scrollLeft, top: frame.scrollTop };
                frame.setPointerCapture?.(event.pointerId);
                frame.classList.add('c4-pan-zoom--panning');
            });

            const end = event => {
                const drag = state.drag;
                if (!drag || drag.id !== event.pointerId) return;
                state.drag = null;
                if (frame.hasPointerCapture?.(event.pointerId)) frame.releasePointerCapture(event.pointerId);
                frame.classList.remove('c4-pan-zoom--panning');

                // The menu of a right-button release fires where the pointer is, which
                // after a pan may be outside the frame: the next one is given up too.
                if (drag.moved) {
                    const swallow = menu => menu.preventDefault();
                    document.addEventListener('contextmenu', swallow, { capture: true, once: true });
                    setTimeout(() => document.removeEventListener('contextmenu', swallow, { capture: true }), 500);
                }
            };

            frame.addEventListener('pointermove', event => {
                const drag = state.drag;
                if (!drag || drag.id !== event.pointerId) return;
                // The right button let go without a pointerup reaching the frame.
                if ((event.buttons & 2) === 0) {
                    end(event);
                    return;
                }
                const dx = event.clientX - drag.x;
                const dy = event.clientY - drag.y;
                if (Math.abs(dx) + Math.abs(dy) > 2) drag.moved = true;
                frame.scrollLeft = drag.left - dx;
                frame.scrollTop = drag.top - dy;
            });

            frame.addEventListener('pointerup', end);
            frame.addEventListener('pointercancel', end);
            frame.addEventListener('lostpointercapture', end);

            frame.addEventListener('contextmenu', event => {
                if (frame.dataset.panZoom) event.preventDefault();
            });
        },

        /**
         * The size that draws a picture of width × height inside the frame, never
         * larger than its own size, with the frame scrolled back to its start.
         */
        fit(frame, width, height) {
            if (!frame || !(width > 0) || !(height > 0)) return 1;
            const inset = 16;
            const zoom = Math.min((frame.clientWidth - inset) / width, (frame.clientHeight - inset) / height, 1);
            frame.scrollTo?.(0, 0);
            return zoom > 0 ? Math.max(panZoomMin, zoom) : 1;
        }
    };

    // ----- The margin layout's remarks, kept from stretching their rows -----
    //
    // MarkdownView draws each block and its remarks as one grid row, so a block
    // with three remarks beside it grew to their height and pushed the next block
    // down. Here each row's stack (.md-block-row__notes-stack) is taken out of the
    // row's height — the stylesheet positions it once the view carries
    // data-md-margin-measured — and placed: level with its block when there is
    // room, and otherwise just below the stack before it, so two never overlap.
    // Whatever the last stack runs past the end of the body is added to the body
    // as --md-notes-tail.
    //
    // Anything else the view holds between its rows — a chapter insert, the C4
    // view an arc42 heading carries — runs the full width, notes column included,
    // so a stack must not run on over it. The view's children are walked in order:
    // where the stacks above an insert reach past its top, the insert is pushed
    // down by the difference (--md-notes-clearance), and the stacks after it
    // start below it, as the rows after it already do.
    //
    // Measured because a stylesheet cannot say it. A grid row is as tall as its
    // tallest cell; floats stack without overlapping, but a float may not sit
    // higher than one before it, so a pushed-down stack pushes every block after
    // it down too — the stretching again, a row later.
    //
    // Reads, then writes, once a frame at most: every position is read before
    // any is set, and a pass is worked out from where things would be with none
    // of its own earlier writes, so reading its own result gives the same answer
    // and writes nothing (every write is skipped when the value is unchanged). A
    // ResizeObserver on the view and each stack, and a MutationObserver for rows
    // and remarks coming and going, so the component attaches once and never has
    // to report a render. Below the margin's breakpoint the stylesheet puts the
    // stack back in flow; that is read here as "not positioned", and every
    // offset, clearance and the tail are cleared.
    //
    // Without this file the attribute is never set and the rows stretch to hold
    // their stacks.
    //
    // Above the calendar's section on purpose: that section is held to running
    // no frame loop of its own, and a test reads it from its first line to the
    // end of the file.
    (() => {
        const views = new Map();

        const rowStackSelector = ':scope > .md-block-row__notes > .md-block-row__notes-stack';
        const stackSelector = ':scope > .md-block-row > .md-block-row__notes > .md-block-row__notes-stack';

        const OFFSET = '--md-notes-offset';
        const CLEARANCE = '--md-notes-clearance';
        const TAIL = '--md-notes-tail';

        const rounded = (px) => (px > 0.5 ? Math.round(px * 100) / 100 : 0);

        const setLength = (element, name, px) => {
            const value = rounded(px) ? `${rounded(px)}px` : '';
            if (element.style.getPropertyValue(name) === value) return;

            if (value) element.style.setProperty(name, value);
            else element.style.removeProperty(name);
        };

        // The length this script last wrote, read back off the element, so a
        // pass can take its own earlier writes out of what it measures.
        const written = (element, name) => parseFloat(element.style.getPropertyValue(name)) || 0;

        const isRow = (child) => child.classList.contains('md-block-row');

        const place = (state) => {
            state.frame = 0;
            const { view, resizes, observed } = state;
            if (!view.isConnected) return;

            const stacks = Array.from(view.querySelectorAll(stackSelector));

            // Watch the stacks that are new and let go of the ones that went.
            // Only the new: observing an element again reports it again, and
            // that report would schedule this again.
            const current = new Set(stacks);
            for (const stack of observed) {
                if (!current.has(stack)) {
                    resizes?.unobserve(stack);
                    observed.delete(stack);
                }
            }
            for (const stack of stacks) {
                if (!observed.has(stack)) {
                    resizes?.observe(stack);
                    observed.add(stack);
                }
            }

            const children = Array.from(view.children);
            const offsets = new Map();
            const clearances = new Map();
            let tail = 0;

            const positioned = stacks.length > 0 && getComputedStyle(stacks[0]).position === 'absolute';

            if (positioned) {
                const box = view.getBoundingClientRect();
                const tailWas = written(view, TAIL);

                // `before` is how far this script's own clearances above a child
                // have already moved it; `after` is how far this pass's will.
                let before = 0;
                let after = 0;
                let reached = -Infinity;

                for (const child of children) {
                    if (isRow(child)) {
                        const stack = child.querySelector(rowStackSelector);
                        // A row with nothing beside it draws no stack, and an
                        // empty one takes no room: neither moves nor is moved.
                        if (!stack || stack.childElementCount === 0) continue;

                        const natural = stack.parentElement.getBoundingClientRect().top - box.top - before + after;
                        const top = Math.max(natural, reached);
                        offsets.set(stack, top - natural);
                        reached = top + stack.offsetHeight;
                    } else {
                        const rect = child.getBoundingClientRect();
                        const was = written(child, CLEARANCE);
                        const top = rect.top - box.top - before + after;
                        const clearance = Math.max(0, reached - top);

                        clearances.set(child, clearance);
                        reached = top + clearance + (rect.height - was);
                        before += was;
                        after += clearance;
                    }
                }

                const body = box.height - tailWas - before + after;
                tail = Math.max(0, reached - body);
            }

            for (const stack of stacks) setLength(stack, OFFSET, offsets.get(stack) ?? 0);
            for (const child of children) {
                if (!isRow(child)) setLength(child, CLEARANCE, clearances.get(child) ?? 0);
            }
            setLength(view, TAIL, tail);
        };

        const schedule = (state) => {
            if (!state.frame) state.frame = requestAnimationFrame(() => place(state));
        };

        // The view is found by the id it wears (data-md-margin), and waited for
        // a few frames, for the reason backlogFocus waits: the desktop head's
        // WebView does not promise the render has been applied before the call
        // arrives.
        const findFrames = 10;
        const pending = new Map();

        const find = (id) => document.querySelector(`[data-md-margin="${CSS.escape(id)}"]`);

        const observe = (id, view) => {
            const state = { view, frame: 0, observed: new Set(), resizes: null, mutations: null };
            const changed = () => schedule(state);

            state.resizes = typeof ResizeObserver === 'function' ? new ResizeObserver(changed) : null;
            state.resizes?.observe(view);
            state.mutations = typeof MutationObserver === 'function' ? new MutationObserver(changed) : null;
            state.mutations?.observe(view, { childList: true, subtree: true });

            view.setAttribute('data-md-margin-measured', '');
            views.set(id, state);
            schedule(state);
        };

        window.backlogMarginNotes = {
            attach(id) {
                this.detach(id);

                const attempt = (framesLeft) => {
                    pending.delete(id);
                    const view = find(id);
                    if (view) {
                        observe(id, view);
                    } else if (framesLeft > 0) {
                        pending.set(id, requestAnimationFrame(() => attempt(framesLeft - 1)));
                    }
                };

                attempt(findFrames);
            },

            detach(id) {
                if (pending.has(id)) {
                    cancelAnimationFrame(pending.get(id));
                    pending.delete(id);
                }

                const state = views.get(id);
                if (!state) return;

                views.delete(id);
                if (state.frame) cancelAnimationFrame(state.frame);
                state.resizes?.disconnect();
                state.mutations?.disconnect();

                const { view } = state;
                view.removeAttribute('data-md-margin-measured');
                view.style.removeProperty(TAIL);
                for (const stack of view.querySelectorAll(stackSelector)) {
                    stack.style.removeProperty(OFFSET);
                }
                for (const child of view.children) {
                    if (!isRow(child)) child.style.removeProperty(CLEARANCE);
                }
            }
        };
    })();

    // ----- A comment button beside the reader's selection ---------------------
    //
    // A read view that takes remarks floats one button beside text the reader
    // selects inside a block, so a remark can be started from the words that
    // prompted it rather than from the block's corner. The remark is still
    // anchored to a block (ADR 0087 §8): pressing the button asks the view for a
    // remark on the block the selection starts in, through the same path the
    // corner button takes. The selected text goes with it as the remark's quote,
    // clipped to that block's own text — never its corner controls — with its
    // items and cells kept apart. Shaping it (one line, the length cap) is
    // DevbookAnnotation.QuoteOf's alone, so the cap has one home. The
    // corner button asks for the same quote through quote(), from the selection
    // as it stood when the pointer went down on it, since the press may collapse it.
    //
    // A Domain view page (DomainRemarkSelection) attaches the same way but holds no
    // block rows: its cards wear data-remark-chapter, the nearest one around the
    // selection's start names the chapter, and C# finds the block that holds the words.
    //
    // One button and one set of document listeners for every view attached,
    // held only while one is. The button is placed beside the end of the
    // selection, kept inside the viewport, and shown as a manual popover where
    // the browser has them, so a view inside a modal dialog still sees it on
    // top; it is put inside that dialog, because a modal makes the rest of the
    // page inert. It hides when the selection collapses or leaves every view,
    // while a pointer is held (a drag still selecting), on scroll, and when
    // the window loses focus. A press does not take the selection with it:
    // pointerdown is cancelled, so the click lands with the text still selected.
    //
    // Ctrl+Alt+M does what pressing the button does, for a selection made with
    // the keyboard; the button names the shortcut in its title and
    // aria-keyshortcuts.
    //
    // And one guard for the remark box itself, held for the page's life since a
    // view that only edits remarks attaches nothing: Enter keeps the remark and
    // closes the box (MarkdownView's OnEditorKeyDownAsync), so its newline is
    // cancelled here before it lands in the text. Shift+Enter, and Enter while an
    // IME is composing, still type a newline or the composed text.
    document.addEventListener('keydown', (event) => {
        if (event.key !== 'Enter' || event.shiftKey || event.isComposing) return;
        if (event.target instanceof Element && event.target.matches('.md-comment__edit textarea')) {
            event.preventDefault();
        }
    }, true);

    (() => {
        const views = new Map();
        const pending = new Map();
        const findFrames = 10;
        const GAP = 6;
        const EDGE = 8;
        // What a block row holds besides its text: the corner controls, and the
        // remarks and proposals drawn beside it. None of it is the passage.
        const NOT_PASSAGE = '.md-block__affordances, .md-block-row__notes, .md-comments';
        // Elements whose text a reader sees as separate from the next: a list's
        // items, a table's cells, a line break. The markup has no whitespace
        // between them, so a space is put after each before the text is read.
        const SEPARATE = 'p, li, dt, dd, h1, h2, h3, h4, h5, h6, tr, td, th, pre, blockquote, div, br';

        const CHAPTER = '[data-remark-chapter]';
        // What a chapter's card draws beside its words: threads and marks, badges,
        // controls, and what is only for the eye or only for a listener. A devbook
        // reference is a button inside a sentence, so its words are the sentence's.
        const NOT_WORDS = '.domain-card-remarks, .devbook-remark-mark, .badge, button:not(.devbook-ref), .md-fnref, .sr-only, [aria-hidden="true"], textarea, style, script';

        let button = null;
        let current = null;
        let frame = 0;
        let pointerHeld = false;
        // The selection as it stood when a pointer last went down, and on what.
        let pressed = null;

        const find = (id) => document.querySelector(`[data-md-select="${CSS.escape(id)}"]`);

        const supportsPopover = () => typeof HTMLElement !== 'undefined'
            && typeof HTMLElement.prototype.showPopover === 'function';

        const hide = () => {
            current = null;
            if (!button) return;
            if (supportsPopover() && button.matches(':popover-open')) button.hidePopover();
            button.hidden = true;
        };

        const press = () => {
            const target = current;
            hide();
            if (!target) return;

            const state = views.get(target.id);
            state?.ref?.invokeMethodAsync('CommentOnSelectionAsync', target.at, target.quote ?? null).catch(() => undefined);
        };

        const ensureButton = () => {
            if (button) return button;

            button = document.createElement('button');
            button.type = 'button';
            button.className = 'md-selection-comment';
            button.hidden = true;
            button.setAttribute('aria-label', 'Comment on the selection');
            button.setAttribute('aria-keyshortcuts', 'Control+Alt+M');
            button.title = 'Comment on the selection (Ctrl+Alt+M)';
            button.setAttribute('data-testid', 'markdown-selection-comment');
            if (supportsPopover()) button.setAttribute('popover', 'manual');

            const glyph = document.createElement('span');
            glyph.setAttribute('aria-hidden', 'true');
            glyph.textContent = '💬';
            button.appendChild(glyph);

            button.addEventListener('pointerdown', (event) => event.preventDefault());
            button.addEventListener('mousedown', (event) => event.preventDefault());
            button.addEventListener('click', press);
            return button;
        };

        // The selected text inside one block row's passage: the range clipped to the
        // row's block, with the corner controls and any remark markup left out and
        // a space after each item, cell or paragraph. Null when the range does not
        // reach the block or holds no words there. Not collapsed or capped here:
        // the store's QuoteOf does that, once.
        const quoteOf = (range, row) => {
            const block = row?.querySelector(':scope > .md-block');
            if (!block || !range || range.collapsed || !range.intersectsNode(block)) return null;

            const whole = document.createRange();
            whole.selectNodeContents(block);
            const clipped = range.cloneRange();
            if (clipped.compareBoundaryPoints(Range.START_TO_START, whole) < 0) {
                clipped.setStart(whole.startContainer, whole.startOffset);
            }
            if (clipped.compareBoundaryPoints(Range.END_TO_END, whole) > 0) {
                clipped.setEnd(whole.endContainer, whole.endOffset);
            }

            const fragment = clipped.cloneContents();
            fragment.querySelectorAll(NOT_PASSAGE).forEach((node) => node.remove());
            fragment.querySelectorAll(SEPARATE).forEach((node) => node.after(' '));
            const text = fragment.textContent ?? '';
            return text.trim() ? text : null;
        };

        // The selected words of one chapter's card: its own text inside the range,
        // without what a nested card or a control says, and a line break where the
        // page draws a new box. Read from the live text, since only the layout says
        // whether two spans stand in one line. Null when the range holds no words.
        const wordsOf = (range, card) => {
            const walker = document.createTreeWalker(card, NodeFilter.SHOW_TEXT);
            let words = '';
            let last = null;
            for (let node = walker.nextNode(); node; node = walker.nextNode()) {
                const parent = node.parentElement;
                if (!range.intersectsNode(node) || parent.closest(CHAPTER) !== card || parent.closest(NOT_WORDS)) continue;

                const from = node === range.startContainer ? range.startOffset : 0;
                const to = node === range.endContainer ? range.endOffset : node.data.length;
                const text = node.data.slice(from, to);
                if (!text) continue;

                let box = parent;
                while (box !== card && /^(inline|contents)/.test(getComputedStyle(box).display)) box = box.parentElement;
                if (last && box !== last) words += '\n';
                words += text;
                last = box;
            }

            return words.trim() ? words : null;
        };

        // The words selected in the cards of one chapter, which may be drawn as more
        // than one: the first card the range holds words of.
        const wordsIn = (range, view, chapter) => {
            for (const card of view.querySelectorAll(CHAPTER)) {
                if (card.getAttribute('data-remark-chapter') !== chapter) continue;
                const words = wordsOf(range, card);
                if (words) return words;
            }

            return null;
        };

        // The view the selection starts in, what in it a remark goes on — a block's
        // index, or a card's chapter — and the quote. Null when it starts outside
        // every attached view, outside a block or card, in a block that takes no
        // remark (a review note draws no corner button), in a remark, or holds no
        // words of its card.
        const target = (selection) => {
            if (!selection || selection.rangeCount === 0 || selection.isCollapsed) return null;
            if (!selection.toString().trim()) return null;

            const range = selection.getRangeAt(0);
            const start = range.startContainer;
            const element = start.nodeType === Node.ELEMENT_NODE ? start : start.parentElement;
            if (!element) return null;

            // The nearest view, so a view drawn inside another's block answers
            // for its own blocks.
            const view = element.closest('[data-md-select]');
            const id = view?.getAttribute('data-md-select');
            if (!id || !views.has(id)) return null;

            const card = element.closest(CHAPTER);
            if (card && view.contains(card)) {
                const words = wordsOf(range, card);
                return words ? { id, view, at: card.getAttribute('data-remark-chapter'), range, quote: words } : null;
            }

            const block = element.closest('.md-block');
            const row = block?.closest('.md-block-row[data-block]');
            if (!row || row.closest('[data-md-select]') !== view) return null;
            if (!row.querySelector(':scope > .md-block > .md-block__affordances > .md-block__comment')) return null;

            const index = Number.parseInt(row.getAttribute('data-block') ?? '', 10);
            return Number.isInteger(index) ? { id, view, at: index, range, quote: quoteOf(range, row) } : null;
        };

        const place = (range, view) => {
            const rects = range.getClientRects();
            const end = rects.length > 0 ? rects[rects.length - 1] : range.getBoundingClientRect();
            const element = ensureButton();

            const host = view.closest('dialog') ?? document.body;
            if (element.parentElement !== host) host.appendChild(element);

            element.hidden = false;
            if (supportsPopover() && !element.matches(':popover-open')) element.showPopover();

            const width = element.offsetWidth;
            const height = element.offsetHeight;
            const maxLeft = Math.max(EDGE, window.innerWidth - width - EDGE);
            const maxTop = Math.max(EDGE, window.innerHeight - height - EDGE);
            const left = Math.min(Math.max(EDGE, end.right + GAP), maxLeft);
            const top = Math.min(Math.max(EDGE, end.top + (end.height - height) / 2), maxTop);

            element.style.left = `${Math.round(left)}px`;
            element.style.top = `${Math.round(top)}px`;
        };

        const update = () => {
            frame = 0;
            if (pointerHeld) {
                hide();
                return;
            }

            const found = target(window.getSelection?.());
            if (!found) {
                hide();
                return;
            }

            current = found;
            place(found.range, found.view);
        };

        const schedule = () => {
            if (!frame) frame = requestAnimationFrame(update);
        };

        const onPointerDown = (event) => {
            // Capture phase, so the selection is still the reader's: a press on a
            // block's corner button may collapse it before the click lands.
            const selection = window.getSelection?.();
            pressed = selection && selection.rangeCount > 0 && !selection.isCollapsed
                ? { range: selection.getRangeAt(0).cloneRange(), on: event.target }
                : null;

            if (button && event.target instanceof Node && button.contains(event.target)) return;
            pointerHeld = true;
            hide();
        };

        const onPointerUp = () => {
            if (!pointerHeld) return;
            pointerHeld = false;
            schedule();
        };

        const onScroll = (event) => {
            if (button && event.target === button) return;
            hide();
        };

        // Ctrl+Alt+M: the button's press, whether or not the button is showing —
        // a selection made with the keyboard is never held by a pointer. Matched
        // on the key's position, since Alt changes the character it types.
        const onKeyDown = (event) => {
            if (!event.ctrlKey || !event.altKey || event.shiftKey || event.metaKey) return;
            if (event.code !== 'KeyM' && String(event.key).toLowerCase() !== 'm') return;

            const found = target(window.getSelection?.());
            if (!found) return;

            event.preventDefault();
            current = found;
            press();
        };

        const onBlur = () => {
            pointerHeld = false;
            hide();
        };

        const listen = () => {
            document.addEventListener('selectionchange', schedule);
            document.addEventListener('pointerdown', onPointerDown, true);
            document.addEventListener('pointerup', onPointerUp, true);
            document.addEventListener('pointercancel', onPointerUp, true);
            document.addEventListener('scroll', onScroll, true);
            document.addEventListener('keydown', onKeyDown, true);
            window.addEventListener('blur', onBlur);
        };

        const unlisten = () => {
            document.removeEventListener('selectionchange', schedule);
            document.removeEventListener('pointerdown', onPointerDown, true);
            document.removeEventListener('pointerup', onPointerUp, true);
            document.removeEventListener('pointercancel', onPointerUp, true);
            document.removeEventListener('scroll', onScroll, true);
            document.removeEventListener('keydown', onKeyDown, true);
            window.removeEventListener('blur', onBlur);
            if (frame) cancelAnimationFrame(frame);
            frame = 0;
            pointerHeld = false;
            pressed = null;
            hide();
            button?.remove();
            button = null;
        };

        window.backlogSelectionComment = {
            attach(id, ref) {
                this.detach(id);

                const attempt = (framesLeft) => {
                    pending.delete(id);
                    const view = find(id);
                    if (view) {
                        if (views.size === 0) listen();
                        views.set(id, { view, ref });
                    } else if (framesLeft > 0) {
                        pending.set(id, requestAnimationFrame(() => attempt(framesLeft - 1)));
                    }
                };

                attempt(findFrames);
            },

            detach(id) {
                if (pending.has(id)) {
                    cancelAnimationFrame(pending.get(id));
                    pending.delete(id);
                }

                if (!views.delete(id)) return;

                if (current?.id === id) hide();
                if (views.size === 0) unlisten();
            },

            // The quote for a remark started from a comment button — block `at`'s
            // corner button, or the icon of the card whose chapter `at` names: the
            // live selection when it reaches that block or card, else the one held
            // when the pointer went down on that button, else null. Read once — a
            // later press starts from what is selected then.
            quote(id, at) {
                const view = views.get(id)?.view;
                const held = pressed;
                pressed = null;
                if (!view) return null;

                const byChapter = typeof at === 'string';
                // This view's own row, not one of a view drawn inside its blocks.
                const row = byChapter
                    ? null
                    : [...view.querySelectorAll(`.md-block-row[data-block="${Number(at)}"]`)]
                        .find((candidate) => candidate.closest('[data-md-select]') === view);
                if (!byChapter && !row) return null;

                const quoted = (range) => byChapter ? wordsIn(range, view, at) : quoteOf(range, row);

                const selection = window.getSelection?.();
                const live = selection && selection.rangeCount > 0 && !selection.isCollapsed
                    ? quoted(selection.getRangeAt(0))
                    : null;
                if (live) return live;

                // Only a press on this row's or card's own button: any other press
                // in it may have been the reader deselecting those words.
                const corner = held?.on instanceof Element ? held.on : held?.on?.parentElement;
                const button = corner?.closest('.md-block__comment');
                const own = byChapter
                    ? button?.closest(CHAPTER)?.getAttribute('data-remark-chapter') === at
                    : button && row.contains(button) && button.closest('.md-block-row[data-block]') === row;
                return own ? quoted(held.range) : null;
            }
        };
    })();

    // ----- Moving a task between days on the month calendar ---------------
    //
    // The same pointer gesture `taskListDrag` above is, for the same reason: the
    // desktop head's WebView2 aborts a native drag before it delivers a drop, so
    // both halves come from pointer events. A press on a chip or a shelf plan that
    // travels past the threshold becomes a drag; the day under the pointer is lit
    // while it moves; letting go over a day tells the Calendar's grid which task landed
    // where, once, and the click that follows the release is swallowed so the
    // drop does not also open the task. A press that never travels stays a click.
    //
    // Nothing is drawn by Blazor while it runs — the lit day is feedback, not
    // state — so the classes live here and the host is told only on drop.
    // Escape, a cancelled pointer, or the window losing focus put the task back.
    //
    // Mouse and pen only. A finger on a chip is how the calendar is scrolled, and
    // the Tasks view a tap opens sets the due date as well.
    //
    // A plan on the shelf, "Plans without a window", is dragged the same way: it
    // carries `data-calendar-plan` rather than `data-calendar-task`, and its drop is
    // reported as `DropPlanOnDay` — the day its window opens on.
    const calendarRefs = new Map();
    let calendarDrag = null;
    let calendarClickBlockedUntil = 0;

    const CALENDAR_DRAG_THRESHOLD_PX = 4;
    const CALENDAR_DRAG_CLICK_GRACE_MS = 300;

    // Every element under the pointer, not only the top one: a plan bar is drawn
    // over the days it spans, and a drop on the bar is a drop on the day beneath.
    function calendarDayAt(root, x, y) {
        for (const hit of document.elementsFromPoint(x, y)) {
            const day = hit?.closest?.('[data-calendar-day]');
            if (day && root.contains(day)) return day;
        }
        return null;
    }

    function calendarMarkDay(day) {
        if (!calendarDrag || calendarDrag.over === day) return;
        calendarDrag.over?.classList.remove('task-calendar__day--drop');
        calendarDrag.over = day;
        day?.classList.add('task-calendar__day--drop');
    }

    function endCalendarDrag() {
        if (!calendarDrag) return;
        window.backlogDragAutoscroll?.release(calendarDrag);
        calendarDrag.over?.classList.remove('task-calendar__day--drop');
        calendarDrag.item.classList.remove('task-calendar__item--dragging');
        calendarDrag.root.classList.remove('task-calendar--dragging');
        calendarDrag = null;
    }

    window.backlogCalendarDrag = {
        attach(element, ownerId, dotNetRef) {
            if (!element || !ownerId) return;
            calendarRefs.set(ownerId, { element, ref: dotNetRef });
        },
        detach(ownerId) {
            if (calendarDrag && calendarDrag.ownerId === ownerId) endCalendarDrag();
            calendarRefs.delete(ownerId);
        }
    };

    document.addEventListener('pointerdown', (event) => {
        // A gesture whose release was never heard is over once a new press lands.
        endCalendarDrag();

        if (event.button !== 0 || !event.isPrimary) return;
        if (event.pointerType === 'touch') return;

        const target = event.target instanceof Element ? event.target : null;
        const item = target?.closest('[data-calendar-task], [data-calendar-plan]');
        if (!item) return;

        const root = item.closest('[data-calendar-owner]');
        const ownerId = root?.getAttribute('data-calendar-owner');
        const registration = ownerId ? calendarRefs.get(ownerId) : null;
        const plan = item.getAttribute('data-calendar-plan');
        const taskId = plan ?? item.getAttribute('data-calendar-task');
        if (!registration || !taskId) return;

        calendarDrag = {
            ownerId,
            root,
            item,
            ref: registration.ref,
            taskId,
            method: plan ? 'DropPlanOnDay' : 'DropOnDay',
            pointerId: event.pointerId,
            startX: event.clientX,
            startY: event.clientY,
            active: false,
            over: null,
            // What the shared edge-scroll loop asks of a drag — see
            // `dragScrollTarget` in the first half of this file. The scroller
            // is found from a day, not from the item: a shelf plan sits in a shelf
            // that may scroll on its own, and the days are what must come into
            // reach. The month grid clips rather than scrolls, so the walk goes
            // on up to the pane that does.
            x: event.clientX,
            y: event.clientY,
            anchor: root.querySelector('[data-calendar-day]') ?? root,
            scroller: null,
            sideways: null,
            onScrolled: () => {
                if (calendarDrag) calendarMarkDay(calendarDayAt(calendarDrag.root, calendarDrag.x, calendarDrag.y));
            }
        };
    });

    document.addEventListener('pointermove', (event) => {
        if (!calendarDrag || event.pointerId !== calendarDrag.pointerId) return;

        // No button held means the release went somewhere this never heard; a
        // later, unrelated release must not drop the task.
        if (event.buttons === 0) {
            endCalendarDrag();
            return;
        }

        // Where the pointer last was, for the edge-scroll frames between events.
        calendarDrag.x = event.clientX;
        calendarDrag.y = event.clientY;

        if (!calendarDrag.active) {
            const travelled = Math.hypot(event.clientX - calendarDrag.startX, event.clientY - calendarDrag.startY);
            if (travelled < CALENDAR_DRAG_THRESHOLD_PX) return;

            calendarDrag.active = true;
            calendarDrag.item.classList.add('task-calendar__item--dragging');
            calendarDrag.root.classList.add('task-calendar--dragging');

            // From here until the gesture ends, the pane scrolls itself when the
            // pointer nears its top or bottom edge, so a day scrolled out of view
            // can be reached — `interaction-guidelines.md#autoscroll`, through the
            // same bounded loop the task list and the board use.
            window.backlogDragAutoscroll?.follow(calendarDrag);
        }

        event.preventDefault();
        calendarMarkDay(calendarDayAt(calendarDrag.root, event.clientX, event.clientY));
    });

    document.addEventListener('pointerup', (event) => {
        if (!calendarDrag || event.pointerId !== calendarDrag.pointerId) return;

        const { ref, taskId, active, root } = calendarDrag;
        // A task let go with Shift held sets hours aside on the day rather than
        // moving its due date: the calendar opens that day's hours editor for it.
        const method = calendarDrag.method === 'DropOnDay' && event.shiftKey ? 'HoldOnDay' : calendarDrag.method;
        const day = active ? calendarDayAt(root, event.clientX, event.clientY) : null;
        endCalendarDrag();

        if (!active) return;

        calendarClickBlockedUntil = performance.now() + CALENDAR_DRAG_CLICK_GRACE_MS;

        const iso = day?.getAttribute('data-calendar-day');
        if (!iso) return;

        ref.invokeMethodAsync(method, taskId, iso).catch(() => {
        });
    });

    document.addEventListener('pointercancel', endCalendarDrag);
    window.addEventListener('blur', endCalendarDrag);

    document.addEventListener(
        'keydown',
        (event) => {
            if (event.key !== 'Escape' || !calendarDrag || !calendarDrag.active) return;
            event.preventDefault();
            event.stopPropagation();
            endCalendarDrag();
        },
        true
    );

    document.addEventListener(
        'click',
        (event) => {
            if (performance.now() >= calendarClickBlockedUntil) return;

            calendarClickBlockedUntil = 0;
            event.preventDefault();
            event.stopPropagation();
        },
        true
    );

    // An audio file the host holds, handed over as a stream and played from a
    // blob URL. Not a data: URI: a recording runs to 24 MB, which as base64 would
    // cross the Blazor Server circuit as one string and sit in the DOM. The URL
    // lives until the player that asked for it is disposed and releases it.
    window.backlogAudio = {
        open: async (streamRef, contentType) => {
            const bytes = await streamRef.arrayBuffer();
            return URL.createObjectURL(new Blob([bytes], { type: contentType }));
        },
        release: url => {
            if (url) URL.revokeObjectURL(url);
        }
    };
})();
