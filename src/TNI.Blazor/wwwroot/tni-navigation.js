window.tniNavigation = (() => {
    let previousFocus = null;
    let activeDrawer = null;
    const scrollRuns = new WeakMap();
    // Scroll position per path+query entry. Same-path range/drill
    // Back/Forward must restore the timeline position, but by the
    // time popstate fired the browser had often already clamped
    // scroll to 0 (collapsed reload height), so preserving the
    // then-current scrollY preserved 0 (scroll 0 residual).
    const scrollPositions = new Map();
    let scrollPreserveActive = false;
    function recordScrollPosition() {
        // Never record a collapse clamp or the overlay's
        // scroll-to-top as the entry's real position.
        if (scrollPreserveActive || navSkeletonCleanup) return;
        try { scrollPositions.set(urlKey(window.location.href), window.scrollY || 0); } catch { }
    }
    const focusTrapBindings = new WeakMap();

    // Employee global-search submit suppression. The server
    // dismissed state alone could not keep the dropdown closed
    // after a rapid icon/Enter submit: a queued oninput from
    // the submitted typing reaches the server after the submit
    // navigation (seconds later on a slow circuit, and not
    // reliably a prefix of the submitted term), reset the
    // dismissed flag, and the re-rendered listbox/status node
    // reopened under the applied search. Enter's server mark
    // could also race the anchor navigation, or be lost while
    // the DotNet reference was not registered yet. So the
    // submit is stamped here, synchronously in the capture
    // phase, and any dropdown node Blazor re-renders while
    // stamped is hidden again until genuine typing resumes:
    // the capture-phase input listener below reports that
    // resume to the server (clearing its late-input guard)
    // before the Blazor oninput dispatch that follows it.
    let employeeSearchSubmitted = false;
    let employeeSearchSuppressObserver = null;
    let pendingEmployeeSearchState = null;
    function hideEmployeeSearchDropdown() {
        const root = document.getElementById('employee-global-search');
        root?.querySelectorAll('[role="listbox"],[role="status"]')
            .forEach(node => node.style.display = 'none');
        document.getElementById('employee-claim-search')
            ?.setAttribute('aria-expanded', 'false');
    }
    function suppressEmployeeSearchDropdown() {
        employeeSearchSubmitted = true;
        hideEmployeeSearchDropdown();
        if (!employeeSearchSuppressObserver) {
            employeeSearchSuppressObserver = new MutationObserver(() => {
                if (employeeSearchSubmitted) hideEmployeeSearchDropdown();
            });
            employeeSearchSuppressObserver.observe(document.documentElement,
                { childList: true, subtree: true });
        }
    }
    function reportEmployeeSearchSubmitted(term) {
        if (employeeSearchRef)
            employeeSearchRef.invokeMethodAsync('MarkEmployeeSearchSubmitted', term).catch(() => { });
        else
            pendingEmployeeSearchState = { submitted: term };
    }
    function resumeEmployeeSearchDropdown() {
        if (!employeeSearchSubmitted) return;
        employeeSearchSubmitted = false;
        // Unhide any node the suppression hid: Blazor may reuse
        // that exact listbox/status element for the genuine
        // typing results, and a leftover inline display:none
        // would keep the reopened suggestions invisible.
        const root = document.getElementById('employee-global-search');
        root?.querySelectorAll('[role="listbox"],[role="status"]')
            .forEach(node => node.style.display = '');
        document.getElementById('employee-claim-search')
            ?.removeAttribute('aria-expanded');
        if (employeeSearchRef)
            employeeSearchRef.invokeMethodAsync('ResumeEmployeeSearchTyping').catch(() => { });
        else
            pendingEmployeeSearchState = { resumed: true };
    }


    let footerDockController = null;

    // Page scroll percentage is a shell feature (employee + Admin). It must
    // not depend on the Saarthi footer dock: Admin has no Saarthi launcher,
    // so binding it inside bindFooterDock left the Admin badge stuck at 0%.
    function updateScrollPercent() {
        const el = document.getElementById('tni-scroll-percent');
        const doc = document.documentElement;
        const max = Math.max(doc.scrollHeight, document.body?.scrollHeight || 0) - window.innerHeight;
        const pct = max > 0 ? Math.min(100, Math.max(0, Math.round((window.scrollY || doc.scrollTop || 0) / max * 100))) : 0;
        const value = document.getElementById('tni-scroll-percent-value');
        if (value) value.textContent = pct + '%';
        const border = document.getElementById('tni-header-gradient-border');
        if (border) border.style.backgroundPosition = (pct * 2) + '% 0';
        if (el) {
            el.style.color = `hsl(${220 - pct * 1.4} 85% 45%)`;
            el.style.background = `conic-gradient(hsl(${220 - pct * 1.4} 85% 50%) ${pct * 3.6}deg,#e2e8f0 0deg)`;
            el.setAttribute('aria-label', `Page scroll percentage: ${pct}%`);
        }
        document.querySelectorAll('#tni-sidebar-scroll-fill,.tni-sidebar-scroll-fill')
            .forEach(fill => fill.style.height = pct + '%');
        return pct;
    }
    let scrollPercentFrame = 0;
    function scheduleScrollPercent() {
        if (scrollPercentFrame) return;
        scrollPercentFrame = requestAnimationFrame(() => { scrollPercentFrame = 0; recordScrollPosition(); updateScrollPercent(); });
    }
    window.addEventListener('scroll', scheduleScrollPercent, { passive: true });
    window.addEventListener('resize', scheduleScrollPercent, { passive: true });
    // Blazor swaps the badge node on navigation; refresh when it appears.
    let scrollPercentNode = null;
    new MutationObserver(() => {
        const node = document.getElementById('tni-scroll-percent');
        if (node && node !== scrollPercentNode) { scrollPercentNode = node; scheduleScrollPercent(); }
    }).observe(document.documentElement, { childList: true, subtree: true });

    // Document-level so it survives Blazor recreating the search input
    // after a clear/reset (per-node binding was lost on the new node,
    // letting native search-input Escape/Enter behaviour fight Blazor).
    document.addEventListener('keydown', event => {
        const target = event.target;
        if (!target || !target.matches
            || !target.matches('#admin-claim-search,[data-admin-list-search],#employee-claim-search')
            || !['ArrowDown', 'ArrowUp', 'Enter', 'Escape'].includes(event.key))
            return;
        event.preventDefault();
        if (event.key === 'ArrowDown' || event.key === 'ArrowUp')
            target.dataset.tniArrowSelected = 'true';
        if (event.key === 'Escape') {
            delete target.dataset.tniArrowSelected;
            // Admin Escape clears the search: stamp it like the x
            // button so the clear sync is not blocked by the
            // typing guard, and empty the box synchronously.
            if (target.id === 'admin-claim-search') {
                target.value = '';
                target.dataset.tniClearedAt = String(Date.now());
            }
        }
        // Global-search Enter is handled here, deterministically, and
        // never reaches the Blazor keydown handler: NavigateTo from
        // inside that handler repeatedly faulted the circuit live
        // (unexpected-error UI, dropdown stuck open, Escape/clear/
        // sidebar dead), while ordinary anchor navigation to the
        // same URL works. So Enter clicks a real anchor (arrow-
        // selected suggestion button when the user arrowed to one,
        // otherwise the typed term), which Blazor intercepts as a
        // normal SPA navigation. List-page search inputs keep their
        // in-page Blazor Enter (search in place, no navigation).
        if (event.key !== 'Enter'
            || !target.matches('#admin-claim-search,#employee-claim-search'))
            return;
        event.stopPropagation();
        const term = (target.value || '').trim();
        if (!term) return;
        // Close the suggestions immediately on Enter submit, not
        // after the navigation/render round-trip: hide the listbox
        // synchronously and sync the server state (cancel pending
        // suggestion work, keep the typed text) so Blazor does not
        // resurrect the dropdown under the applied search.
        const root = target.closest('#admin-global-search,#employee-global-search');
        if (target.id === 'employee-claim-search')
            suppressEmployeeSearchDropdown();
        else {
            const listbox = root?.querySelector('[role="listbox"]');
            if (listbox) listbox.style.display = 'none';
            target.setAttribute('aria-expanded', 'false');
        }
        const selected = target.dataset.tniArrowSelected === 'true'
            ? root?.querySelector('[role="option"][aria-selected="true"]')
            : null;
        // Server-sync the close only on the typed-term path: on
        // the arrow-selected path the suggestion click handler
        // itself cancels/closes, and closing server-side first
        // could re-render the button away before its queued click
        // event is processed, losing the Enter.
        if (!selected) {
            if (target.id === 'admin-claim-search')
                adminOverlayRef?.invokeMethodAsync('CloseAdminOverlays', true, false, false).catch(() => { });
            else
                reportEmployeeSearchSubmitted(term);
        }
        if (selected) { delete target.dataset.tniArrowSelected; selected.click(); return; }
        delete target.dataset.tniArrowSelected;
        // Employee shell: HR/Admin global search targets the HR
        // queue (all claims); plain employees their own list. The
        // layout stamps the authorized target on the input.
        const base = target.dataset.globalSearchTarget
            || (target.id === 'admin-claim-search' ? '/admin/claims' : '/applications');
        // Typed Enter never reaches the Blazor handler (capture +
        // stopPropagation above), so this anchor URL must preserve
        // the filters already applied on the target page exactly
        // like the icon/suggestion Blazor path (TryClaimsQuery):
        // building a bare ?search= URL reset the Claims status
        // and from/to dates while the icon kept them. Carry every
        // current query pair except the old search and page (page
        // resets); from another page the search starts clean.
        const url = new URL(base, window.location.href);
        url.searchParams.set('search', term);
        const currentPath = window.location.pathname.replace(/\/+$/, '').toLowerCase();
        if (currentPath === base) {
            for (const [name, value] of new URLSearchParams(window.location.search)) {
                const key = name.toLowerCase();
                if (key !== 'search' && key !== 'page')
                    url.searchParams.append(name, value);
            }
            url.hash = window.location.hash;
        }
        const link = document.createElement('a');
        link.href = url.pathname + url.search + url.hash;
        link.style.display = 'none';
        document.body.appendChild(link);
        link.click();
        link.remove();
    }, true);
    document.addEventListener('input', event => {
        const target = event.target;
        if (!target || !target.matches) return;
        // Remember active typing so a late server value-restore
        // (navigation/clear round-trip landing mid-entry) never
        // wipes characters already typed: DEMO3 arrived as MO3
        // when the restore reset the box after DE.
        if (target.matches('input')) target.dataset.tniLastInputAt = String(Date.now());
        if (target.matches('#admin-claim-search,#employee-claim-search'))
            delete target.dataset.tniArrowSelected;
        // Genuine typing after an employee submit ends the
        // suppression and clears the server late-input guard;
        // capture phase runs before the Blazor oninput dispatch,
        // so the resume reaches the server first and only this
        // genuine input reopens suggestions.
        if (target.id === 'employee-claim-search')
            resumeEmployeeSearchDropdown();
    }, true);
    // Intentional Admin global-search clear (x button) empties the
    // box synchronously and stamps the clear, so the typing guard
    // in setElementValue still lets the server clear sync through
    // while text typed after the clear is preserved.
    document.addEventListener('click', event => {
        // Employee suggestion click: hide the listbox
        // synchronously, like the Enter path, instead of leaving
        // it open over the page until the navigation/render
        // round-trip closes it server-side. Visual only (no
        // preventDefault/stopPropagation, no server close first):
        // the queued Blazor click on the suggestion must still be
        // processed, and its handler cancels/closes server-side.
        const option = event.target?.closest?.('#employee-global-search [role="option"]');
        if (option) {
            suppressEmployeeSearchDropdown();
            return;
        }
        // Employee magnifying-glass icon submit: stamp the
        // suppression synchronously, before the Blazor click
        // handler navigates, so a late queued oninput cannot
        // reopen the dropdown on the landed page. Visual only:
        // the queued Blazor click still submits server-side.
        if (event.target?.closest?.('[data-employee-search-icon]')) {
            suppressEmployeeSearchDropdown();
            return;
        }
        const button = event.target?.closest?.('#admin-global-search button[title="Clear search"]');
        if (!button) return;
        const input = document.getElementById('admin-claim-search');
        if (!input) return;
        input.value = '';
        input.dataset.tniClearedAt = String(Date.now());
    }, true);
    function bindAdminSearchKeys() { /* handled by the document listener above */ }

    // Admin overlays (global-search dropdown + notifications panel) must
    // close on Escape / outside click wherever focus currently is. The
    // panel's own @onkeydown only fired while focus stayed inside it, so
    // Escape after clicking panel text (focus on body) did nothing.
    let adminOverlayRef = null;
    function adminOverlayKeyDown(event) {
        if (event.key !== 'Escape' || !adminOverlayRef) return;
        const searchOpen = !!document.getElementById('admin-claim-results');
        const notificationsOpen = !!document.getElementById('tni-notifications-panel');
        if (!searchOpen && !notificationsOpen) return;
        // Always close deterministically, even when focus is in the
        // search input: relying on the input's own Escape handler
        // alone left the dropdown open live. The server clear is
        // idempotent, so the input handler firing too is harmless.
        adminOverlayRef.invokeMethodAsync('CloseAdminOverlays',
            searchOpen, notificationsOpen, true).catch(() => { });
    }
    function adminOverlayPointerDown(event) {
        if (!adminOverlayRef) return;
        const searchOpen = !!document.getElementById('admin-claim-results');
        const notificationsOpen = !!document.getElementById('tni-notifications-panel');
        if (!searchOpen && !notificationsOpen) return;
        const inSearch = !!event.target.closest?.('#admin-global-search');
        const inNotifications = !!event.target.closest?.('#tni-notifications');
        const closeSearch = searchOpen && !inSearch;
        const closeNotifications = notificationsOpen && !inNotifications;
        if (closeSearch || closeNotifications)
            adminOverlayRef.invokeMethodAsync('CloseAdminOverlays', closeSearch, closeNotifications, false).catch(() => { });
    }
    let notificationCentreRef = null;
    function notificationCentreKeyDown(event) {
        if (event.key === 'Escape' && notificationCentreRef
            && document.getElementById('tni-notifications-panel'))
            notificationCentreRef.invokeMethodAsync('CloseNotifications').catch(() => { });
    }
    function notificationCentrePointerDown(event) {
        if (!notificationCentreRef || !document.getElementById('tni-notifications-panel')) return;
        if (!event.target.closest?.('#tni-notifications'))
            notificationCentreRef.invokeMethodAsync('CloseNotifications').catch(() => { });
    }
    function registerNotificationCentre(dotNetRef) {
        unregisterNotificationCentre();
        notificationCentreRef = dotNetRef;
        document.addEventListener('keydown', notificationCentreKeyDown, true);
        document.addEventListener('pointerdown', notificationCentrePointerDown, true);
    }
    function unregisterNotificationCentre() {
        document.removeEventListener('keydown', notificationCentreKeyDown, true);
        document.removeEventListener('pointerdown', notificationCentrePointerDown, true);
        notificationCentreRef = null;
    }
    function clearSearchParam() {
        const url = new URL(window.location.href);
        if (!url.searchParams.has('search')) return;
        url.searchParams.delete('search');
        // Route through replaceUrlState so the breadcrumb stack entry
        // is refreshed with the address bar; a raw replaceState left
        // the stack query stale and Back matching could then land on
        // (or truncate to) the wrong entry.
        replaceUrlState(url.pathname + url.search + url.hash);
    }
    // Employee global-search dropdown: close on outside click / Escape
    // wherever focus is. It previously only closed on navigation,
    // Escape inside the input, or clear, so an open dropdown stayed
    // over the page blocking clicks underneath it.
    let employeeSearchRef = null;
    function employeeSearchDropdownOpen() {
        const root = document.getElementById('employee-global-search');
        return !!root && !!root.querySelector('[role="listbox"],[role="status"]');
    }
    function employeeSearchPointerDown(event) {
        if (!employeeSearchRef || !employeeSearchDropdownOpen()) return;
        if (!event.target.closest?.('#employee-global-search'))
            employeeSearchRef.invokeMethodAsync('CloseEmployeeGlobalSearch').catch(() => { });
    }
    function employeeSearchKeyDown(event) {
        if (event.key !== 'Escape' || !employeeSearchRef) return;
        // Always dismiss deterministically, even inside the input
        // (the input handler clears the text; this guarantees the
        // dropdown itself closes).
        if (employeeSearchDropdownOpen())
            employeeSearchRef.invokeMethodAsync('CloseEmployeeGlobalSearch').catch(() => { });
    }
    function registerEmployeeSearch(dotNetRef) {
        unregisterEmployeeSearch();
        employeeSearchRef = dotNetRef;
        // A submit/resume that happened before registration
        // (rapid typing + Enter while the shell was still
        // mounting) was kept as the latest pending state;
        // deliver it now so the server guard matches the
        // client suppression instead of the mark being lost.
        if (pendingEmployeeSearchState?.submitted)
            employeeSearchRef.invokeMethodAsync('MarkEmployeeSearchSubmitted',
                pendingEmployeeSearchState.submitted).catch(() => { });
        else if (pendingEmployeeSearchState?.resumed)
            employeeSearchRef.invokeMethodAsync('ResumeEmployeeSearchTyping').catch(() => { });
        pendingEmployeeSearchState = null;
        document.addEventListener('pointerdown', employeeSearchPointerDown, true);
        document.addEventListener('keydown', employeeSearchKeyDown, true);
    }
    function unregisterEmployeeSearch() {
        document.removeEventListener('pointerdown', employeeSearchPointerDown, true);
        document.removeEventListener('keydown', employeeSearchKeyDown, true);
        employeeSearchRef = null;
    }
    function registerAdminOverlays(dotNetRef) {
        unregisterAdminOverlays();
        adminOverlayRef = dotNetRef;
        document.addEventListener('keydown', adminOverlayKeyDown, true);
        document.addEventListener('pointerdown', adminOverlayPointerDown, true);
    }
    function unregisterAdminOverlays() {
        document.removeEventListener('keydown', adminOverlayKeyDown, true);
        document.removeEventListener('pointerdown', adminOverlayPointerDown, true);
        adminOverlayRef = null;
    }
    // Rapid sidebar clicks: an intermediate landing re-render calls
    // scrollAdminNavActive, which shifted the nav under the user's
    // next mousedown/mouseup so the final click landed on the
    // common ancestor (no anchor) and was lost. Never scroll the
    // nav while the user is interacting with it; retry once the
    // interaction settles so the active item still ends visible.
    let lastNavPointerAt = 0;
    let navScrollRetryTimer = 0;
    document.addEventListener('pointerdown', event => {
        if (event.target?.closest?.('[data-admin-nav],aside nav'))
            lastNavPointerAt = Date.now();
    }, true);
    function scrollAdminNavActive() {
        bindAdminSearchKeys();
        if (Date.now() - lastNavPointerAt < 1200) {
            if (navScrollRetryTimer) window.clearTimeout(navScrollRetryTimer);
            navScrollRetryTimer = window.setTimeout(() => {
                navScrollRetryTimer = 0;
                scrollAdminNavActive();
            }, 1250);
            updateScrollPercent();
            return;
        }
        document.querySelectorAll('[data-admin-nav] a[aria-current="page"]').forEach(link => {
            // Only scroll when the active item is not fully visible
            // inside its nav: unconditional scrollIntoView shifted
            // the sidebar between the user's mousedown/mouseup on
            // the next item (Audit click lost, stayed on Policy).
            const nav = link.closest('[data-admin-nav]');
            if (!nav) return;
            const linkRect = link.getBoundingClientRect();
            const navRect = nav.getBoundingClientRect();
            if (linkRect.top < navRect.top || linkRect.bottom > navRect.bottom)
                link.scrollIntoView({ block: 'nearest', inline: 'nearest' });
        });
        updateScrollPercent();
    }

    function unbindFooterDock() {
        if (!footerDockController) return;
        footerDockController.cleanup();
        footerDockController = null;
    }

    function bindFooterDock() {
        unbindFooterDock();

        const launcher = document.getElementById('tni-saarthi-launcher');
        if (!launcher) return;

        const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true;
        const originalLauncherBottom = launcher.style.bottom;
        let copyrightNode = null;
        const copyrightOriginalStyles = new Map();
        const restoreCopyrightNode = node => {
            if (!node) return;
            const original = copyrightOriginalStyles.get(node);
            if (!original) return;
            node.style.transform = original.transform;
            node.style.transition = original.transition;
            node.style.maxWidth = original.maxWidth;
            node.removeAttribute('data-saarthi-expanded');
        };
        const getCurrentCopyrightNode = () => {
            const nextNode = document.getElementById('tni-footer-copyright');
            if (nextNode !== copyrightNode) {
                if (copyrightNode) {
                    restoreCopyrightNode(copyrightNode);
                    copyrightOriginalStyles.delete(copyrightNode);
                }
                copyrightNode = nextNode;
                if (copyrightNode && !copyrightOriginalStyles.has(copyrightNode)) {
                    copyrightOriginalStyles.set(copyrightNode, {
                        transform: copyrightNode.style.transform,
                        transition: copyrightNode.style.transition,
                        maxWidth: copyrightNode.style.maxWidth
                    });
                }
            }
            return copyrightNode;
        };
        const setLauncherExpandedInset = () => {
            // The Razor base position and expanded position are identical. Hover/focus
            // therefore changes width only and cannot jump the launcher vertically.
            launcher.style.bottom = 'max(1rem, env(safe-area-inset-bottom))';
            launcher.style.transitionProperty = 'width,transform';
        };
        const setCopyrightExpanded = expanded => {
            setLauncherExpandedInset();
            if (dock?.isConnected) {
                dock.style.width = expanded ? '188px' : '';
                requestAnimationFrame(() => scheduleUpdate());
                window.setTimeout(() => scheduleUpdate(), 280);
                window.setTimeout(() => scheduleUpdate(), 450);
            }
            const copyright = getCurrentCopyrightNode();
            if (!copyright) return;
            const original = copyrightOriginalStyles.get(copyright);
            if (!expanded) {
                copyright.style.maxWidth = original?.maxWidth ?? '';
                copyright.style.transition = reducedMotion ? 'none' : 'transform 90ms cubic-bezier(.2,.8,.2,1)';
                copyright.style.transform = original?.transform ?? '';
                copyright.toggleAttribute('data-saarthi-expanded', false);
                return;
            }

            const launcherRect = measureBaseRect(launcher);
            let targetLauncherLeft = launcherRect?.left ?? window.innerWidth;
            if (dockVisible && dock?.isConnected && launcher.getAttribute('aria-expanded') !== 'true') {
                const dockRect = dock.getBoundingClientRect();
                if (dockRect.width > 0) {
                    targetLauncherLeft = launcher.classList.contains('w-[172px]')
                        ? dockRect.right - 188
                        : dockRect.left + (dockRect.width - (launcherRect?.width ?? dockRect.width)) / 2;
                }
            }

            const parentRect = copyright.parentElement
                ? measureBaseRect(copyright.parentElement)
                : null;
            const copyrightRect = measureBaseRect(copyright);
            const dockRect = dockVisible && dock?.isConnected
                ? measureBaseRect(dock)
                : null;
            const launcherBaseRect = measureBaseRect(launcher);
            const movementRect = dockRect ?? launcherBaseRect;
            const overlapsVertically = Boolean(
                copyrightRect &&
                movementRect &&
                movementRect.bottom > copyrightRect.top &&
                movementRect.top < copyrightRect.bottom
            );

            if (parentRect && overlapsVertically) {
                copyright.style.maxWidth = `${Math.max(0, targetLauncherLeft - 12 - parentRect.left)}px`;
            } else {
                copyright.style.maxWidth = original?.maxWidth ?? '';
            }

            const availableRight = targetLauncherLeft - 12;
            const requiredShift = overlapsVertically && copyrightRect
                ? Math.max(0, copyrightRect.right - availableRight)
                : 0;
            const offset = requiredShift > 0 ? requiredShift : 0;
            copyright.style.transition = 'none';
            copyright.style.transform = `translate3d(-${offset}px,0,0)`;
            copyright.toggleAttribute('data-saarthi-expanded', true);
        };
        const syncLauncherExpanded = () => requestAnimationFrame(() => setCopyrightExpanded(launcher.classList.contains('w-[172px]') || launcher.getAttribute('aria-expanded') === 'true'));
        const handleLauncherEnter = syncLauncherExpanded;
        const handleLauncherLeave = () => setCopyrightExpanded(
            launcher.classList.contains('w-[172px]') || launcher.getAttribute('aria-expanded') === 'true'
        );
        const handleLauncherFocus = syncLauncherExpanded;
        const handleLauncherBlur = () => setCopyrightExpanded(
            launcher.getAttribute('aria-expanded') === 'true'
        );
        launcher.addEventListener('mouseenter', handleLauncherEnter);
        launcher.addEventListener('mouseleave', handleLauncherLeave);
        launcher.addEventListener('focus', handleLauncherFocus);
        launcher.addEventListener('blur', handleLauncherBlur);
        let dock = null;
        let dockVisible = false;
        let frame = 0;
        let intersectionObserver = null;
        let launcherObserver = null;
        let documentObserver = null;
        let disposed = false;
        const inner = launcher.querySelector('span[aria-hidden="true"]');
        const launcherIcon = launcher.querySelector('svg');
        const launcherLabel = launcher.querySelector('span.text-sm.font-bold');
        const originalIconLeft = launcherIcon?.style.left ?? '';
        const originalLabelLeft = launcherLabel?.style.left ?? '';
        const originalTransitionProperty = launcher.style.transitionProperty;
        const originalTransitionDuration = launcher.style.transitionDuration;
        const originalTransitionTimingFunction = launcher.style.transitionTimingFunction;
        const originalBeforeContent = launcher.style.getPropertyValue('--tw-content');

        const clearTransform = () => {
            launcher.style.transform = '';
            if (launcherIcon) launcherIcon.style.left = originalIconLeft;
            if (launcherLabel) launcherLabel.style.left = originalLabelLeft;
            if (originalBeforeContent) {
                launcher.style.setProperty('--tw-content', originalBeforeContent);
            } else {
                launcher.style.removeProperty('--tw-content');
            }
            launcher.style.transitionProperty = 'width,transform';
            launcher.style.transitionDuration = reducedMotion ? '0ms' : '200ms';
            launcher.style.transitionTimingFunction = 'cubic-bezier(.4,0,.2,1)';
            launcher.removeAttribute('data-footer-docked');
            if (inner) {
                inner.classList.remove('bg-blue-50');
                inner.classList.add('bg-white');
            }
        };

        const measureBaseRect = element => {
            if (!element) return null;
            const previousTransform = element.style.transform;
            const previousTransition = element.style.transition;
            element.style.transition = 'none';
            element.style.transform = 'none';
            const rect = element.getBoundingClientRect();
            element.style.transform = previousTransform;
            element.style.transition = previousTransition;
            return rect;
        };

        const updatePosition = () => {
            if (disposed || !dock || !dock.isConnected || !dockVisible || launcher.getAttribute('aria-expanded') === 'true') {
                clearTransform();
                return;
            }

            const launcherRect = measureBaseRect(launcher);
            const dockRect = dock.getBoundingClientRect();
            if (!launcherRect || !dockRect || dockRect.width === 0 || dockRect.height === 0) {
                clearTransform();
                return;
            }

            const expanded = launcher.classList.contains('w-[172px]');
            const targetLeft = dockRect.left + (dockRect.width - launcherRect.width) / 2;
            const deltaX = targetLeft - launcherRect.left;
            const deltaY = dockRect.top + (dockRect.height - launcherRect.height) / 2 - launcherRect.top;
            launcher.style.transitionProperty = 'width,transform';
            launcher.style.transitionDuration = reducedMotion || launcher.hasAttribute('data-footer-docked') ? '0ms' : '320ms';
            launcher.style.transitionTimingFunction = 'cubic-bezier(.2,.8,.2,1)';
            launcher.style.transform = `translate3d(${deltaX}px, ${deltaY}px, 0)`;
            if (expanded) {
                launcher.style.removeProperty('--tw-content');
                if (launcherIcon) launcherIcon.style.left = '1.5rem';
                if (launcherLabel) launcherLabel.style.left = '3.625rem';
            } else {
                launcher.style.setProperty('--tw-content', 'none');
                if (launcherIcon) launcherIcon.style.left = '50%';
                if (launcherLabel) launcherLabel.style.left = '3.875rem';
            }
            launcher.setAttribute('data-footer-docked', 'true');
            if (inner) {
                inner.classList.remove('bg-white');
                inner.classList.add('bg-blue-50');
            }

        };

        const scheduleUpdate = () => {
            if (frame) cancelAnimationFrame(frame);
            frame = requestAnimationFrame(() => {
                frame = 0;
                updatePosition();
            });
        };

        const refreshDockVisibility = () => {
            if (!intersectionObserver && dock?.isConnected) {
                const rect = dock.getBoundingClientRect();
                dockVisible = rect.bottom > 0 && rect.top < window.innerHeight && rect.right > 0 && rect.left < window.innerWidth;
            }
            scheduleUpdate();
            syncLauncherExpandedState();
        };

        const attachDock = () => {
            const nextDock = document.getElementById('tni-saarthi-footer-dock');
            if (nextDock === dock) return;
            intersectionObserver?.disconnect();
            intersectionObserver = null;
            dock = nextDock;
            dockVisible = false;
            clearTransform();
            if (!dock) return;
            if (typeof IntersectionObserver !== 'undefined') {
                intersectionObserver = new IntersectionObserver(entries => {
                    const entry = entries[0];
                    dockVisible = Boolean(entry?.isIntersecting && entry.intersectionRatio > 0);
                    scheduleUpdate();
                    syncLauncherExpandedState();
                }, { root: null, threshold: [0, 0.01, 0.1] });
                intersectionObserver.observe(dock);
            } else {
                refreshDockVisibility();
            }
        };

        const syncLauncherExpandedState = () => {
            setCopyrightExpanded(
                launcher.classList.contains('w-[172px]') ||
                launcher.getAttribute('aria-expanded') === 'true'
            );
        };
        launcherObserver = new MutationObserver(() => {
            scheduleUpdate();
            syncLauncherExpandedState();
        });
        launcherObserver.observe(launcher, { attributes: true, attributeFilter: ['aria-expanded', 'class'] });
        documentObserver = new MutationObserver(() => {
            attachDock();
            syncLauncherExpandedState();
        });
        documentObserver.observe(document.body, { childList: true, subtree: true });
        const handleResize = () => {
            refreshDockVisibility();
            syncLauncherExpandedState();
        };
        window.addEventListener('scroll', refreshDockVisibility, { passive: true });
        window.addEventListener('resize', handleResize, { passive: true });
        attachDock();
        syncLauncherExpandedState();

        footerDockController = {
            cleanup: () => {
                disposed = true;
                if (frame) cancelAnimationFrame(frame);
                intersectionObserver?.disconnect();
                launcherObserver?.disconnect();
                documentObserver?.disconnect();
                window.removeEventListener('scroll', refreshDockVisibility);
                window.removeEventListener('resize', handleResize);
                launcher.removeEventListener('mouseenter', handleLauncherEnter);
                launcher.removeEventListener('mouseleave', handleLauncherLeave);
                launcher.removeEventListener('focus', handleLauncherFocus);
                launcher.removeEventListener('blur', handleLauncherBlur);
                for (const node of copyrightOriginalStyles.keys()) {
                    restoreCopyrightNode(node);
                }
                copyrightNode = null;
                copyrightOriginalStyles.clear();
                clearTransform();
                launcher.style.transitionProperty = originalTransitionProperty;
                launcher.style.transitionDuration = originalTransitionDuration;
                launcher.style.transitionTimingFunction = originalTransitionTimingFunction;
                launcher.style.bottom = originalLauncherBottom;
            }
        };
    }


    // Professional notification sound: a soft two-tone chime generated
    // with WebAudio (no audio file to load). Browsers block audio
    // before a user gesture, so the context is created/resumed only
    // after the first pointer/key interaction; play() before that is
    // a silent no-op. Mute choice persists in localStorage.
    const notificationSound = (() => {
        let context = null;
        let unlocked = false;
        const mutedKey = 'tni-notification-sound-muted';
        const isMuted = () => { try { return localStorage.getItem(mutedKey) === '1'; } catch { return false; } };
        function unlock() {
            unlocked = true;
            if (!context) {
                const AudioCtor = window.AudioContext || window.webkitAudioContext;
                if (AudioCtor) context = new AudioCtor();
            }
            if (context && context.state === 'suspended') context.resume().catch(() => { });
        }
        window.addEventListener('pointerdown', unlock, { passive: true });
        window.addEventListener('keydown', unlock);
        function tone(frequency, start, duration) {
            const oscillator = context.createOscillator();
            const gain = context.createGain();
            oscillator.type = 'sine';
            oscillator.frequency.value = frequency;
            gain.gain.setValueAtTime(0, start);
            gain.gain.linearRampToValueAtTime(0.12, start + 0.02);
            gain.gain.exponentialRampToValueAtTime(0.0001, start + duration);
            oscillator.connect(gain).connect(context.destination);
            oscillator.start(start);
            oscillator.stop(start + duration + 0.05);
        }
        function play() {
            if (!unlocked || isMuted()) return false;
            unlock();
            if (!context || context.state !== 'running') return false;
            const now = context.currentTime;
            tone(1318.5, now, 0.35);        // E6
            tone(1760, now + 0.12, 0.45);   // A6
            return true;
        }
        function setMuted(muted) {
            try { localStorage.setItem(mutedKey, muted ? '1' : '0'); } catch { }
            if (!muted) { unlock(); play(); }
            return isMuted();
        }
        return { play, isMuted, setMuted };
    })();

    function focusDrawer(drawer) {
        if (!drawer) return;
        previousFocus = document.activeElement;
        activeDrawer = drawer;
        const focusable = drawer.querySelector('a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])');
        (focusable || drawer).focus();
        drawer.addEventListener('keydown', trapFocus);
    }

    function trapFocus(event) {
        if (event.key !== 'Tab' || !activeDrawer) return;
        const items = [...activeDrawer.querySelectorAll('a[href], button:not([disabled]), input:not([disabled]), [tabindex]:not([tabindex="-1"])')]
            .filter(item => item.getClientRects().length > 0);
        if (!items.length) {
            event.preventDefault();
            activeDrawer.focus();
            return;
        }
        const first = items[0];
        const last = items[items.length - 1];
        if (event.shiftKey && document.activeElement === first) {
            event.preventDefault();
            last.focus();
        } else if (!event.shiftKey && document.activeElement === last) {
            event.preventDefault();
            first.focus();
        }
    }

    async function copyText(text) {
        await navigator.clipboard.writeText(text);
    }

    function resizeChatComposer(textarea) {
        if (!textarea) return;
        textarea.style.height = 'auto';
        const maxHeight = 144;
        const nextHeight = Math.min(Math.max(textarea.scrollHeight, 68), maxHeight);
        textarea.style.height = `${nextHeight}px`;
        textarea.style.overflowY = textarea.scrollHeight > maxHeight ? 'auto' : 'hidden';
        textarea.scrollTop = textarea.scrollHeight;
    }

    function bindChatComposer(textarea) {
        if (!textarea || textarea.dataset.tniKeyboardBound === 'true') return;
        textarea.dataset.tniKeyboardBound = 'true';
        textarea.addEventListener('keydown', event => {
            if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
                event.preventDefault();
                textarea.closest('form')?.requestSubmit();
                return;
            }

            if (event.key === 'Enter' && event.shiftKey) {
                // Keep the browser's native newline insertion and caret behavior.
                requestAnimationFrame(() => resizeChatComposer(textarea));
            }
        });
        textarea.addEventListener('input', () => resizeChatComposer(textarea));
        resizeChatComposer(textarea);
    }

    function scrollToBottom(element) {
        if (!element) return Promise.resolve();

        const runId = (scrollRuns.get(element) || 0) + 1;
        scrollRuns.set(element, runId);

        return new Promise(resolve => {
            let stableFrames = 0;
            let previousHeight = -1;
            let lastChangeAt = performance.now();
            const startedAt = performance.now();
            const observer = new MutationObserver(() => {
                stableFrames = 0;
                lastChangeAt = performance.now();
            });
            observer.observe(element, {
                childList: true,
                subtree: true,
                characterData: true
            });

            const resizeObserver = typeof ResizeObserver !== 'undefined'
                ? new ResizeObserver(() => {
                    stableFrames = 0;
                    lastChangeAt = performance.now();
                })
                : null;
            resizeObserver?.observe(element);
            if (element.lastElementChild) resizeObserver?.observe(element.lastElementChild);

            const finish = () => {
                observer.disconnect();
                resizeObserver?.disconnect();
                resolve();
            };

            const settle = () => {
                if (scrollRuns.get(element) !== runId) {
                    finish();
                    return;
                }

                const currentHeight = element.scrollHeight;
                element.scrollTop = currentHeight;
                if (currentHeight === previousHeight) {
                    stableFrames += 1;
                } else {
                    previousHeight = currentHeight;
                    stableFrames = 0;
                    lastChangeAt = performance.now();
                }

                const now = performance.now();
                if ((stableFrames >= 6 && now - lastChangeAt >= 100) ||
                    now - startedAt >= 2500) {
                    element.scrollTop = element.scrollHeight;
                    finish();
                    return;
                }

                requestAnimationFrame(settle);
            };

            requestAnimationFrame(settle);
        });
    }

    function bindPanelFocusTrap(panel) {
        if (!panel || focusTrapBindings.has(panel)) return;

        const getFocusable = () => [...panel.querySelectorAll(
            'a[href], button:not([disabled]), input:not([disabled]), textarea:not([disabled]), select:not([disabled]), [tabindex]:not([tabindex="-1"])'
        )].filter(item =>
            item.getAttribute('aria-hidden') !== 'true' &&
            item.getClientRects().length > 0
        );

        const handleKeyDown = event => {
            if (event.key !== 'Tab') return;
            const items = getFocusable();
            if (!items.length) {
                event.preventDefault();
                panel.focus();
                return;
            }

            const first = items[0];
            const last = items[items.length - 1];
            if (event.shiftKey && (document.activeElement === first || !panel.contains(document.activeElement))) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && (document.activeElement === last || !panel.contains(document.activeElement))) {
                event.preventDefault();
                first.focus();
            }
        };

        const handleFocusIn = event => {
            if (panel.contains(event.target)) return;
            const items = getFocusable();
            (items[0] || panel).focus();
        };

        panel.addEventListener('keydown', handleKeyDown);
        document.addEventListener('focusin', handleFocusIn, true);
        focusTrapBindings.set(panel, { handleKeyDown, handleFocusIn });
    }

    function unbindPanelFocusTrap(panel) {
        if (!panel) return;
        const binding = focusTrapBindings.get(panel);
        if (!binding) return;
        panel.removeEventListener('keydown', binding.handleKeyDown);
        document.removeEventListener('focusin', binding.handleFocusIn, true);
        focusTrapBindings.delete(panel);
    }

    function focusElement(elementId) {
        if (!elementId) return;
        const element = document.getElementById(elementId);
        if (element && !element.disabled) {
            element.focus({ preventScroll: true });
            element.scrollIntoView({ block: 'center', behavior: 'smooth' });
        }
    }

    function focusTrigger(trigger) {
        if (activeDrawer) activeDrawer.removeEventListener('keydown', trapFocus);
        activeDrawer = null;
        if (trigger && trigger.isConnected) trigger.focus();
        else if (previousFocus && previousFocus.isConnected) previousFocus.focus();
        previousFocus = null;
    }

    function clearGlobalSearch() {
        const input = document.querySelector('input[role="searchbox"]');
        if (input) { input.value = ''; input.dispatchEvent(new Event('input', { bubbles: true })); }
        replaceUrlState(location.pathname);
    }
    // Browser Back/Forward (including the breadcrumb arrows, which call
    // history.back()/forward()) fires popstate. Blazor may still report
    // that traversal as an intercepted navigation, so without this flag
    // Back was treated as a brand-new entry and the forward stack was
    // truncated — Forward stayed disabled after Back.
    let historyTraversal = false;
    // Exact stack index the breadcrumb Back/Forward arrows are moving to.
    // URL-only matching is ambiguous when the same page appears twice in
    // the stack, which left Forward disabled after Back.
    let pendingTraversalIndex = null;
    // Exact URL of the pending traversal target. Index alone is
    // ambiguous on rapid traversals through duplicate paths / the
    // same page with different search/page query: an intermediate
    // landing must not be taken for the final target.
    let pendingTraversalUrl = null;
    // Rapid pill traversals are a desired final index, not one
    // browser traversal per click: history.forward() calls made
    // while Blazor is still processing the first popstate can
    // coalesce into a single step, so the final Forward click
    // never navigated. Queue the desired index and drive one
    // further step after each intermediate landing.
    let pendingTraversalBrowserIndex = null;
    let traversalInFlight = false;
    // Lost-click watchdog navigation (below) dispatches popstate for
    // a fresh entry it pushed itself: that is a new navigation, not
    // a traversal, so the stack must push/truncate, not move index.
    let watchdogNavigation = false;
    // Only the latest navigation click may be watchdog-recovered.
    // Rapid Users -> Claims clicks each armed a 900ms watchdog:
    // the first fired, pushed Users, and the final Claims watchdog
    // then saw the pathname had changed and gave up — the final
    // click was lost and the intermediate page settled.
    let latestNavClickId = 0;
    // In-page URL-state sync (timeline range/drill, list search/page)
    // pushes/replaces a same-path query entry without navigating.
    // It must bypass the history.pushState skeleton wrapper below:
    // covering it flashed the whole-dashboard skeleton and scrolled
    // to the top on every timeline range change.
    let suppressHistoryCover = false;
    // Admin in-page state (timeline range/drill, list search/page)
    // now navigates through Blazor NavigateTo so the history entry
    // is Blazor-owned: manual pushState entries with a copied
    // history.state made browser Back reload the whole dashboard
    // (whole Loading, scroll 0) or land with Navigation.Uri stale
    // (7-day timeline still shown under the restored URL). The
    // same-path query push must not flash the whole-page skeleton,
    // so the caller arms this one-shot suppression first; it
    // expires so a cancelled navigation cannot suppress the next
    // real page change.
    let suppressNextCoverUntil = 0;
    function suppressNextHistoryCover() {
        suppressNextCoverUntil = Date.now() + 3000;
    }
    // Pathname before the current traversal, so a same-path query
    // traversal (Back/Forward between timeline range/drill entries)
    // is recognised as in-page state restore, not a page change.
    let lastKnownPathname = window.location.pathname;
    window.addEventListener('popstate', () => {
        // A traversal supersedes any pending lost-click watchdog:
        // recovering the old click after Back would hijack it.
        latestNavClickId++;
        const landedPathname = window.location.pathname;
        const samePathQueryTraversal = landedPathname === lastKnownPathname;
        lastKnownPathname = landedPathname;
        if (watchdogNavigation) { watchdogNavigation = false; return; }
        historyTraversal = true;
        traversalInFlight = false;
        continuePendingTraversal();
        // Same-path query traversal restores in-page state (timeline
        // range/drill, list search/page): the section re-renders its
        // own local skeleton. Covering it with the whole-page
        // navigation skeleton also scrolled the dashboard to the
        // top, losing the timeline position. Preserve the scroll
        // position explicitly: clearing the timeline/drill while
        // it reloads collapses the page height and the browser
        // clamps scroll to 0 before the content returns.
        if (samePathQueryTraversal) {
            preserveScrollPosition(scrollPositions.get(urlKey(window.location.href)));
            return;
        }
        cancelScrollPreserve();
        // No click exists to mark the sidebar optimistically on
        // browser Back/Forward, so the previous item stayed active
        // under the new URL for the whole transition. Mark by the
        // landed path synchronously (function declarations hoist).
        markNavigationTarget(window.location.pathname);
        // Browser Back/Forward (keyboard, mouse buttons, swipe) has
        // no click for the capture handler to cover, and the layout
        // skeleton needs a SignalR round-trip: without this the
        // previous page stayed visible under the new URL for that
        // frame (immediate stale frame). popstate fires with the
        // URL already changed and the old DOM still shown, so cover
        // it synchronously. showNavigationSkeleton is hoisted.
        showNavigationSkeleton(window.location.pathname, true);
    });
    function readHistoryState() {
        try {
            const state = JSON.parse(sessionStorage.getItem('tni-breadcrumb-history') || 'null');
            return state && Array.isArray(state.stack) && typeof state.index === 'number' ? state : null;
        } catch { return null; }
    }
    // Stack entries must all be absolute URLs. syncHistory receives
    // absolute locations from Blazor, while Admin list-state sync
    // passes a relative URL; mixing the two made exact matching in
    // syncHistory fail on browser Back, truncating Forward history.
    function absoluteUrl(url) {
        try { return new URL(url, location.origin).href; }
        catch { return url; }
    }
    function samePath(a, b) {
        try { return new URL(a, location.origin).pathname === new URL(b, location.origin).pathname; }
        catch { return a === b; }
    }
    // Full path+query identity (hash ignored): the same page with a
    // different search/page query is a different history entry.
    function urlKey(url) {
        try { const parsed = new URL(url, location.origin); return parsed.pathname + parsed.search; }
        catch { return String(url).split('#')[0]; }
    }
    function sameUrl(a, b) { return urlKey(a) === urlKey(b); }
    // Chromium Navigation API entry index: tells syncHistory which
    // direction a browser traversal actually moved, so a duplicate
    // URL present on both sides of the stack resolves to the entry
    // the user landed on instead of always the forward copy.
    function browserEntryIndex() {
        const index = window.navigation?.currentEntry?.index;
        return typeof index === 'number' ? index : null;
    }
    function saveHistoryState(state) {
        try { sessionStorage.setItem('tni-breadcrumb-history', JSON.stringify(state)); } catch { }
    }
    // The sessionStorage stack is only a model of browser history: a
    // full reload, deep link, replaceState query sync or a stale async
    // sync can desync it, which left Forward disabled/no-op even though
    // the browser still had a forward entry. Chromium's Navigation API
    // reports the browser's own Back/Forward availability, so it wins
    // whenever the URL being reported is the current entry.
    function browserHistoryState() {
        const nav = window.navigation;
        if (nav && typeof nav.canGoBack === 'boolean'
                && typeof nav.canGoForward === 'boolean')
            return { canBack: nav.canGoBack, canForward: nav.canGoForward };
        return null;
    }
    function currentHistoryState(state, accepted = true) {
        const browser = browserHistoryState();
        return {
            // Back only within the modelled app stack: browser
            // canGoBack is also true for the external/login entry
            // before a deep link, and the pill then exited the app.
            canBack: Boolean(state && state.index > 0),
            canForward: browser ? browser.canForward : Boolean(state && state.index < state.stack.length - 1),
            // False when syncHistory rejected a stale URL: the caller
            // must not mark that URL synced or the real landing sync
            // is suppressed and the stack stays on the wrong entry.
            accepted
        };
    }
    // Admin list state (search/filters/page) is written into the current
    // history entry with replaceState: no new entry is created, Back
    // returns to this exact URL, and the breadcrumb stack entry is kept
    // in sync so Forward matching still works after the query changes.
    function replaceUrlState(url) {
        const before = window.location.href;
        suppressHistoryCover = true;
        try { history.replaceState(history.state, '', url); } catch { return false; }
        finally { suppressHistoryCover = false; }
        lastKnownPathname = window.location.pathname;
        const state = readHistoryState();
        // Only refresh the stack entry that is the current browser
        // entry. During a pending traversal state.index still points
        // at the page being left; a query sync from an intermediate
        // landing with the same path overwrote that entry (rapid
        // wrong landing). Exact previous-URL match proves ownership.
        if (state && pendingTraversalIndex === null
                && sameUrl(state.stack[state.index], before)) {
            state.stack[state.index] = absoluteUrl(url);
            saveHistoryState(state);
        }
        return true;
    }
    // Timeline range/drill selection pushes a real history entry
    // (without dispatching popstate, so Blazor does not reload the
    // page): browser Back then restores the previous range/period
    // instead of exiting the dashboard. The modelled stack is
    // pushed/truncated to match.
    function pushUrlState(url) {
        // In-page state entry (timeline range/drill): no navigation
        // skeleton, no scroll-to-top. The wrapper below would treat
        // the same-path query change as a page navigation.
        suppressHistoryCover = true;
        try { history.pushState(history.state, '', url); } catch { return false; }
        finally { suppressHistoryCover = false; }
        lastKnownPathname = window.location.pathname;
        let state = readHistoryState();
        if (!state) state = { stack: [absoluteUrl(url)], index: 0 };
        else {
            state.stack = state.stack.slice(0, state.index + 1);
            state.stack.push(absoluteUrl(url));
            state.index = state.stack.length - 1;
            if (typeof state.browserIndex === 'number') state.browserIndex += 1;
        }
        saveHistoryState(state);
        return true;
    }
    // Modelled-stack half of pushUrlState for callers that push
    // the real entry through Blazor NavigateTo: the breadcrumb
    // pill must still step through range/drill entries, but the
    // browser entry itself is Blazor-owned (see above).
    function noteUrlStatePush(url) {
        let state = readHistoryState();
        if (!state) state = { stack: [absoluteUrl(url)], index: 0 };
        else {
            state.stack = state.stack.slice(0, state.index + 1);
            state.stack.push(absoluteUrl(url));
            state.index = state.stack.length - 1;
            if (typeof state.browserIndex === 'number') state.browserIndex += 1;
        }
        saveHistoryState(state);
        return true;
    }
    function scrollIntoViewById(elementId) {
        document.getElementById(elementId)?.scrollIntoView({ block: 'start', behavior: 'smooth' });
    }
    // Predicted Back/Forward availability for a navigation that has
    // started but not finished loading, so the breadcrumb arrows show
    // the target page's state during load instead of the previous
    // page's stale disabled/enabled state.
    function historyStateFor(url, isNewNavigation) {
        url = absoluteUrl(url);
        const state = readHistoryState();
        // A prediction that returns after the traversal has landed is
        // reporting the current entry, not a future one: answer with
        // the browser's actual availability instead of the stale
        // custom-stack prediction (which disabled Forward after Back).
        if (sameUrl(url, window.location.href)) {
            const browser = browserHistoryState();
            if (browser) return { canBack: Boolean(state && state.index > 0), canForward: browser.canForward, accepted: true };
        }
        // Intercepted link/programmatic navigation is a fresh entry:
        // Forward is truncated even when the target is the same page
        // with a new query. Predicting the current entry's Forward
        // state here left Forward enabled into a truncated stack.
        if (isNewNavigation) return { canBack: true, canForward: false, accepted: true };
        if (!state) return { canBack: true, canForward: false, accepted: true };
        const base = pendingTraversalIndex !== null ? pendingTraversalIndex : state.index;
        if (sameUrl(state.stack[base - 1] || '', url) || (pendingTraversalIndex !== null && base < state.index))
            return { canBack: base - 1 > 0, canForward: true, accepted: true };
        if (sameUrl(state.stack[base + 1] || '', url) || (pendingTraversalIndex !== null && base > state.index))
            return { canBack: true, canForward: base + 1 < state.stack.length - 1, accepted: true };
        if (samePath(state.stack[state.index], url))
            return { canBack: state.index > 0, canForward: state.index < state.stack.length - 1, accepted: true };
        return { canBack: true, canForward: false, accepted: true };
    }
    let initialHistorySyncDone = false;
    function syncHistory(url, isNewNavigation) {
        url = absoluteUrl(url);
        // Stale async sync guard: a queued LocationChanged/render sync
        // for the previous page can arrive after Back has already
        // landed. Syncing that old URL as a fresh entry truncated the
        // forward stack and pushed a duplicate, leaving Forward
        // disabled/no-op on the page the user was actually on. Only
        // the current entry may mutate the stack. Path-only matching
        // was not enough: a stale sync for the same page with an old
        // search/page query overwrote the final entry with that old
        // query (rapid wrong landing), so identity is full
        // path+query. A rejected sync does not consume the traversal
        // flag or the initial-sync marker: the real landing sync
        // still needs both.
        if (!sameUrl(url, window.location.href))
            return currentHistoryState(readHistoryState(), false);
        // Full-load traversal (typed 404 URL, then Back/Forward):
        // the document reloads, so popstate never fires and the
        // pending index is lost. Without this the landing sync was
        // treated as a brand-new entry: Forward was truncated, a
        // duplicate entry pushed, and the Forward pill stayed
        // disabled. The navigation entry type identifies exactly
        // that first sync; later SPA syncs in this document must
        // not reuse it, so it is consumed once.
        const navigationType = performance.getEntriesByType?.('navigation')?.[0]?.type;
        const fullLoadTraversal = !initialHistorySyncDone
            && navigationType === 'back_forward';
        initialHistorySyncDone = true;
        const traversed = historyTraversal || fullLoadTraversal;
        historyTraversal = false;
        const key = 'tni-breadcrumb-history';
        let state;
        try { state = JSON.parse(sessionStorage.getItem(key) || 'null'); } catch { state = null; }
        if (state && Array.isArray(state.stack)) state.stack = state.stack.map(absoluteUrl);
        const previousIndex = state && typeof state.index === 'number' ? state.index : 0;
        const pendingBefore = pendingTraversalIndex;
        const pendingUrlBefore = pendingTraversalUrl;
        const entryIndex = browserEntryIndex();
        const previousEntryIndex = state && typeof state.browserIndex === 'number'
            ? state.browserIndex : null;
        // Actual traversal direction from the browser entry index.
        // Duplicate URLs on both sides of the stack otherwise always
        // resolved to the forward copy, even on browser Back.
        const traversalDirection = traversed && entryIndex !== null && previousEntryIndex !== null
            ? Math.sign(entryIndex - previousEntryIndex)
            : (pendingBefore !== null ? Math.sign(pendingBefore - previousIndex) : 0);
        const findExact = (from, step) => {
            for (let i = from; i >= 0 && i < state.stack.length; i += step)
                if (sameUrl(state.stack[i], url)) return i;
            return -1;
        };
        if (!state || !Array.isArray(state.stack) || typeof state.index !== 'number') {
            state = { stack: [url], index: 0 };
        } else if (traversed && pendingTraversalIndex !== null
                && pendingUrlBefore !== null
                && !sameUrl(pendingUrlBefore, url)
                && findExact(previousIndex + (traversalDirection < 0 ? -1 : 1),
                    traversalDirection < 0 ? -1 : 1) >= 0) {
            // Rapid traversal intermediate landing: move only to the
            // exact intermediate entry and keep the pending final
            // target. Taking the pending branch here (path-only
            // match) overwrote the final entry with the intermediate
            // URL and lost the exact target index.
            state.index = findExact(previousIndex + (traversalDirection < 0 ? -1 : 1),
                traversalDirection < 0 ? -1 : 1);
        } else if (traversed && pendingTraversalIndex !== null
                && samePath(state.stack[pendingTraversalIndex], url)) {
            // Breadcrumb arrow traversal to a known exact entry. The URL
            // may carry restored search/page query state, so match the
            // entry by path and refresh it to the full URL.
            state.index = pendingTraversalIndex;
            state.stack[state.index] = url;
        } else if (!traversed && !isNewNavigation
                && samePath(state.stack[state.index], url)) {
            // Query-only change (search/page state sync or programmatic
            // navigation to the same page): replace the current entry
            // instead of truncating Forward and pushing a duplicate.
            state.stack[state.index] = url;
        } else if (state.stack[state.index] === url && !traversed) {
            // Same page re-render; keep position. A traversal landing on
            // the same URL (duplicate entry) must still move the index,
            // so it falls through to the Back/Forward matching below.
        } else if (!traversed) {
            // Link/programmatic navigation is always a new entry, even when
            // the target already exists earlier in the stack (sidebar click
            // to a visited page must not look like browser Back, which
            // moved the index and made the next Back skip a page).
            state.stack = state.stack.slice(0, state.index + 1);
            state.stack.push(url);
            state.index = state.stack.length - 1;
        } else if (traversalDirection < 0 && findExact(state.index - 1, -1) >= 0) {
            // Browser Back (possibly several steps) to an earlier
            // entry, even when the same URL also exists forward.
            state.index = findExact(state.index - 1, -1);
        } else if (traversalDirection > 0 && findExact(state.index + 1, 1) >= 0) {
            // Browser Forward to a later entry, even when the same
            // URL also exists behind.
            state.index = findExact(state.index + 1, 1);
        } else if (findExact(state.index - 1, -1) >= 0
                && findExact(state.index + 1, 1) < 0) {
            state.index = findExact(state.index - 1, -1);
        } else if (findExact(state.index + 1, 1) >= 0
                && findExact(state.index - 1, -1) < 0) {
            state.index = findExact(state.index + 1, 1);
        } else if (findExact(state.index - 1, -1) >= 0
                && findExact(state.index + 1, 1) >= 0) {
            // No direction signal and duplicates on both sides: the
            // nearest entry is the only defensible landing; always
            // choosing Forward was the wrong-landing bug.
            const backIndex = findExact(state.index - 1, -1);
            const forwardIndex = findExact(state.index + 1, 1);
            state.index = state.index - backIndex <= forwardIndex - state.index
                ? backIndex : forwardIndex;
        } else {
            state.stack = state.stack.slice(0, state.index + 1);
            state.stack.push(url);
            state.index = state.stack.length - 1;
        }
        let pendingAfterCap = pendingBefore;
        if (state.stack.length > 50) {
            const drop = state.stack.length - 50;
            state.stack = state.stack.slice(drop);
            state.index = Math.max(0, state.index - drop);
            if (pendingAfterCap !== null)
                pendingAfterCap = Math.max(0, pendingAfterCap - drop);
        }
        // Rapid Back/Forward: an intermediate landing must not wipe
        // the pending target. Clearing it here made the next rapid
        // click base itself on the intermediate index (duplicate /
        // same-path entries then matched the wrong exact entry and
        // Forward state went stale). Keep the pending target until
        // the landing index actually reaches it.
        if (pendingAfterCap !== null && state.index !== pendingAfterCap
                && ((pendingAfterCap > previousIndex && state.index < pendingAfterCap)
                    || (pendingAfterCap < previousIndex && state.index > pendingAfterCap))) {
            pendingTraversalIndex = pendingAfterCap;
            pendingTraversalUrl = pendingUrlBefore;
            armPendingTraversalReset();
        } else {
            pendingTraversalIndex = null;
            pendingTraversalUrl = null;
            pendingTraversalBrowserIndex = null;
            if (pendingTraversalTimer) {
                window.clearTimeout(pendingTraversalTimer);
                pendingTraversalTimer = 0;
            }
        }
        if (entryIndex !== null) state.browserIndex = entryIndex;
        try { sessionStorage.setItem(key, JSON.stringify(state)); } catch { }
        return currentHistoryState(state, true);
    }
    let pendingTraversalTimer = 0;
    function armPendingTraversalReset() {
        // If the traversal is cancelled (guard dialog) syncHistory
        // never runs and the pending index would poison the next
        // Back/Forward click. Reset it if nothing syncs shortly.
        if (pendingTraversalTimer) window.clearTimeout(pendingTraversalTimer);
        pendingTraversalTimer = window.setTimeout(() => {
            pendingTraversalIndex = null;
            pendingTraversalUrl = null;
            pendingTraversalBrowserIndex = null;
            traversalInFlight = false;
        }, 4000);
    }
    function startTraversalStep(direction) {
        traversalInFlight = true;
        if (direction < 0) window.history.back();
        else window.history.forward();
    }
    // After an intermediate rapid landing, drive the next step
    // toward the desired final index. Calling history.forward()
    // once per rapid click coalesced into one browser step while
    // Blazor processed the first popstate, so the final Forward
    // click never navigated.
    function continuePendingTraversal() {
        if (pendingTraversalIndex === null || traversalInFlight) return;
        let direction = 0;
        const entryIndex = browserEntryIndex();
        if (pendingTraversalBrowserIndex !== null && entryIndex !== null) {
            direction = Math.sign(pendingTraversalBrowserIndex - entryIndex);
        } else if (pendingTraversalUrl
                && !sameUrl(pendingTraversalUrl, window.location.href)) {
            const state = readHistoryState();
            if (state) {
                let landed = -1, best = Infinity;
                state.stack.forEach((entry, index) => {
                    if (sameUrl(entry, window.location.href)
                            && Math.abs(index - pendingTraversalIndex) < best) {
                        best = Math.abs(index - pendingTraversalIndex);
                        landed = index;
                    }
                });
                if (landed >= 0) direction = Math.sign(pendingTraversalIndex - landed);
            }
        }
        if (direction !== 0) {
            armPendingTraversalReset();
            window.setTimeout(() => {
                if (pendingTraversalIndex !== null && !traversalInFlight)
                    startTraversalStep(direction);
            }, 0);
        }
    }
    let scrollPreserveTimer = 0;
    function cancelScrollPreserve() {
        if (scrollPreserveTimer) window.clearInterval(scrollPreserveTimer);
        scrollPreserveTimer = 0;
        scrollPreserveActive = false;
    }
    function preserveScrollPosition(targetOverride, durationMs = 8000) {
        const targetY = typeof targetOverride === 'number'
            ? targetOverride
            : (window.scrollY || document.documentElement?.scrollTop || 0);
        if (targetY <= 0) return;
        cancelScrollPreserve();
        scrollPreserveActive = true;
        let userScrolled = false;
        const cancel = () => { userScrolled = true; };
        window.addEventListener('wheel', cancel, { passive: true, once: true });
        window.addEventListener('touchstart', cancel, { passive: true, once: true });
        window.addEventListener('keydown', cancel, { once: true });
        const startedAt = Date.now();
        scrollPreserveTimer = window.setInterval(() => {
            // 8s, not 2.5s: a slow tunnel timeline/drill reload
            // kept the page collapsed past 2.5s, the interval
            // stopped, and scroll stayed clamped at 0 (range
            // browser Back whole Loading, scroll lost).
            if (userScrolled || Date.now() - startedAt > durationMs) {
                window.clearInterval(scrollPreserveTimer);
                scrollPreserveTimer = 0;
                scrollPreserveActive = false;
                if (!userScrolled) recordScrollPosition();
                return;
            }
            // Only restore a collapse clamp (scroll dropped toward
            // 0 while content reloads), never fight a deliberate
            // position the browser restored for this entry.
            if ((window.scrollY || 0) < targetY - 4)
                window.scrollTo(0, targetY);
        }, 100);
    }
    function queueTraversal(state, base, target, direction) {
        const previousBrowserIndex = pendingTraversalBrowserIndex;
        pendingTraversalIndex = target;
        pendingTraversalUrl = state.stack[target] || null;
        pendingTraversalBrowserIndex = previousBrowserIndex !== null
            ? previousBrowserIndex + direction
            : (typeof state.browserIndex === 'number'
                ? state.browserIndex + (target - state.index) : null);
        armPendingTraversalReset();
        if (pendingTraversalUrl) {
            try { markNavigationTarget(new URL(pendingTraversalUrl, location.origin).pathname); } catch { }
        }
        // A traversal step is already in flight: this click only
        // extends the desired final index; continuePendingTraversal
        // drives the next step after the intermediate landing.
        if (!traversalInFlight) startTraversalStep(direction);
        return true;
    }
    function goBack() {
        const state = readHistoryState();
        if (!state) { window.history.back(); return true; }
        // While a traversal is still loading, the stack index has not
        // been synced yet; base the next move on the pending target so
        // rapid Back clicks during load keep moving instead of no-ops.
        const base = pendingTraversalIndex !== null ? pendingTraversalIndex : state.index;
        if (base <= 0) {
            // Rapid Back already traversing to the stack start: an
            // extra click must not overshoot into older browser
            // entries outside the modelled stack.
            if (pendingTraversalIndex !== null) return false;
            // At the modelled stack start Back is disabled: falling
            // back to raw history.back() exited the app to the
            // login/external entry before a deep link.
            return false;
        }
        return queueTraversal(state, base, base - 1, -1);
    }
    function goForward() {
        const state = readHistoryState();
        if (!state) { window.history.forward(); return true; }
        const base = pendingTraversalIndex !== null ? pendingTraversalIndex : state.index;
        if (base >= state.stack.length - 1) {
            // Rapid Forward already traversing to the stack end (e.g.
            // the employee 404 entry): an extra click must not call
            // browser Forward again or report success, which left
            // Forward enabled-but-dead at the end.
            if (pendingTraversalIndex !== null) return false;
            // Custom stack at its end is not proof the browser has no
            // forward entry (desync after reload/deep link/stale sync
            // made Forward a dead button). Only a definite browser
            // "cannot go forward" stops the click; otherwise let the
            // browser traverse and the landing sync reconciles state.
            if (window.navigation?.canGoForward === false) return false;
            pendingTraversalIndex = null;
            pendingTraversalUrl = null;
            pendingTraversalBrowserIndex = null;
            armPendingTraversalReset();
            startTraversalStep(1);
            return true;
        }
        return queueTraversal(state, base, base + 1, 1);
    }
    function setDocumentTitle(title) {
        if (title) document.title = title;
    }
    function datePickerOpensUp(elementId) {
        const element = document.getElementById(elementId);
        if (!element) return false;
        const rect = element.getBoundingClientRect();
        return rect.bottom + 380 > window.innerHeight && rect.top > 380;
    }
    function inputValue(elementId) {
        const element = document.getElementById(elementId);
        return element ? element.value : null;
    }
    function inputValues(elementIds) {
        const values = {};
        for (const elementId of elementIds || []) {
            const element = document.getElementById(elementId);
            values[elementId] = element ? element.value : null;
        }
        return values;
    }
    // Search/date inputs are DOM-owned while typing: their rendered
    // value is the restored initial only (unchanged during entry, so
    // no transient placeholder/blank first frame and typing is never
    // overwritten). Components call this for restores after mount;
    // it returns false when the element is not rendered yet so the
    // caller does not mark the value applied against a missing node
    // (custom FROM date blank on reload).
    function setElementValue(element, value) {
        if (!element) return false;
        const next = value ?? '';
        // Typing guard: a restore landing while the user is
        // actively typing in this focused text input must not
        // overwrite the in-progress text (rapid DEMO3 became MO3
        // when a late restore wiped DE). The typed text wins and
        // the value counts as applied so it is not retried after
        // a pause. An intentional clear stamps tniClearedAt after
        // the last keystroke, so clear syncs still go through;
        // text typed after that clear is newer and preserved.
        const lastInputAt = Number(element.dataset?.tniLastInputAt || 0);
        const clearedAt = Number(element.dataset?.tniClearedAt || 0);
        if (element === document.activeElement
            && (element.type === 'text' || element.type === 'search')
            && element.value !== next
            && lastInputAt > clearedAt
            && Date.now() - lastInputAt < 1500)
            return true;
        if (element.value !== next) element.value = next;
        return true;
    }
    function userTimeZone() {
        try { return Intl.DateTimeFormat().resolvedOptions().timeZone || null; }
        catch { return null; }
    }
    function userTimeZoneOffsetMinutes() {
        return -new Date().getTimezoneOffset();
    }
    function keepCaretAtEnd(element) {
        requestAnimationFrame(() => { const end = element.value.length; element.setSelectionRange(end, end); });
    }

    // Claim Reimbursement only: show loading synchronously on click, even
    // before the interactive circuit/enhanced navigation responds, so the
    // dashboard never sits visible with no feedback. Prefetch on hover or
    // focus warms the server render so the click itself is faster.
    let claimPrefetched = false;
    function isClaimLink(element) {
        const link = element?.closest?.('a[href="/new-application"], a[href="/claim-reimbursement"]');
        return link || null;
    }
    function prefetchClaim() {
        if (claimPrefetched) return;
        claimPrefetched = true;
        fetch('/new-application', { credentials: 'same-origin' }).catch(() => { claimPrefetched = false; });
    }
    function showClaimOpening() {
        if (document.getElementById('tni-claim-opening')) return;
        const overlay = document.createElement('div');
        overlay.id = 'tni-claim-opening';
        overlay.setAttribute('role', 'status');
        overlay.setAttribute('aria-live', 'polite');
        overlay.setAttribute('aria-label', 'Opening Claim Reimbursement');
        overlay.style.cssText = 'position:fixed;inset:0;z-index:140;display:flex;align-items:center;justify-content:center;background:rgba(7,27,69,.45);backdrop-filter:blur(2px);padding:1rem';
        overlay.innerHTML = '<div style="display:flex;align-items:center;gap:.75rem;border:1px solid #dbeafe;border-radius:1rem;background:#fff;padding:1rem 1.25rem;box-shadow:0 25px 50px -12px rgba(15,23,42,.35)"><span aria-hidden="true" style="width:1.5rem;height:1.5rem;border-radius:9999px;border:3px solid #dbeafe;border-top-color:#2563eb;animation:tni-claim-spin .7s linear infinite"></span><span style="font-size:.875rem;font-weight:700;color:#1e293b">Opening Claim Reimbursement…</span></div><style>@keyframes tni-claim-spin{to{transform:rotate(360deg)}}</style>';
        document.body.appendChild(overlay);
        const remove = () => overlay.remove();
        const observer = new MutationObserver(() => {
            if (document.getElementById('CertificationName')) { observer.disconnect(); remove(); }
        });
        observer.observe(document.body, { childList: true, subtree: true });
        window.setTimeout(() => { observer.disconnect(); remove(); }, 12000);
    }
    // Immediate skeleton on navigation click: Blazor Server needs a
    // SignalR round-trip before the layout's _navigating skeleton can
    // render, so the previous page stayed visible for that frame
    // (stale content under a click that already happened). Show a
    // click-through skeleton overlay synchronously in the capture
    // phase; hand off to the Blazor skeleton (aria-busy) or remove it
    // when the target page renders / a guard dialog cancels.
    let navSkeletonGeneration = 0;
    let navSkeletonCleanup = null;
    let navSkeletonTargetPath = null;
    let navSkeletonStartPath = null;
    let navSkeletonStartSignature = null;
    let pendingFocusPathname = null;
    function bodySignature() {
        // Body only, never the whole main: the Back/Next pill
        // title and the layout skeleton label inside main change
        // to the target section before the router swaps the
        // body, so a main-wide signature reported "content
        // changed" while the previous section was still the
        // body (immediate previous frame). The layouts wrap
        // @Body in #tni-page-body; its text only changes when
        // the target page actually renders.
        const body = document.getElementById('tni-page-body')
            || document.getElementById('page-content');
        if (!body) return '';
        const text = (body.innerText || body.textContent || '')
            .replace(/\s+/g, ' ').trim().slice(0, 4000);
        return `${body.childElementCount}|${text}`;
    }
    function aliasPair(a, b) {
        return (a === '/admin' && b === '/admin/dashboard')
            || (a === '/admin/dashboard' && b === '/admin')
            || (['/admin/identity', '/admin/identity-access', '/admin/identity/users'].includes(a)
                && ['/admin/identity', '/admin/identity-access', '/admin/identity/users'].includes(b));
    }
    function focusMain() {
        const main = document.getElementById('page-content');
        if (!main) return;
        if (!main.hasAttribute('tabindex'))
            main.setAttribute('tabindex', '-1');
        try { main.focus({ preventScroll: false }); } catch { main.focus(); }
    }
    function hideNavigationSkeleton(generation) {
        // Generation guard: a superseded overlay's observer/poll used
        // to call done() after a rapid second click and remove the
        // new overlay, revealing the stale page. Only the active
        // generation may hide itself; an external hide (no argument)
        // cleans the active one fully, observers and listeners too.
        if (generation !== undefined && generation !== navSkeletonGeneration) return;
        navSkeletonTargetPath = null;
        navSkeletonStartPath = null;
        navSkeletonStartSignature = null;
        if (navSkeletonCleanup) {
            const cleanup = navSkeletonCleanup;
            navSkeletonCleanup = null;
            cleanup();
        }
        document.getElementById('tni-nav-skeleton')?.remove();
        if (pendingFocusPathname
                && pendingFocusPathname === window.location.pathname) {
            pendingFocusPathname = null;
            focusMain();
        } else if (pendingFocusPathname
                && pendingFocusPathname !== window.location.pathname) {
            pendingFocusPathname = null;
        }
    }
    // TniNavigationFocus OnAfterRender for the new RouteData is
    // NOT proof the target page DOM rendered: it is a sibling of
    // AuthorizeRouteView and renders as soon as RouteData changes,
    // while the layout is still busy with the previous section
    // hidden underneath. Hiding the overlay on that signal left
    // the blank/layout skeleton with previous DOM/title/highlight.
    // Only hide when busy has cleared, the body is visible, and
    // its content actually changed (or an alias route renders
    // identical content). Focus likewise waits for that proof;
    // focusing main early scrolled to the top over the old page.
    // Same-path query traversal never focuses (range Back scroll).
    let lastRenderedPathname = null;
    let lastRenderedHref = null;
    function pageRendered(pathname, href) {
        const path = pathname || window.location.pathname;
        lastKnownPathname = window.location.pathname;
        // Same pathname, new query = in-page state restore
        // (timeline range/drill browser Back): never focus main
        // (scrolls to top, losing the timeline position) and
        // never let a stale pending focus from the previous
        // navigation fire here. The overlay poll still completes
        // any same-path skeleton.
        if (href && path === lastRenderedPathname
                && href !== lastRenderedHref) {
            lastRenderedHref = href;
            pendingFocusPathname = null;
            return;
        }
        if (href) lastRenderedHref = href;
        const main = document.getElementById('page-content');
        const busyValue = main?.getAttribute('aria-busy');
        const busy = busyValue !== null && busyValue !== undefined
            && busyValue.toLowerCase() !== 'false';
        const body = document.getElementById('tni-page-body');
        const bodyHidden = body?.getAttribute('aria-hidden') === 'true'
            || body?.classList?.contains('hidden');
        const contentProof = navSkeletonStartSignature === null
            || bodySignature() !== navSkeletonStartSignature
            || aliasPair(path, navSkeletonStartPath);
        const proof = !busy && !bodyHidden && contentProof
            && main?.getAttribute('data-current-path') === path;
        if (path !== lastRenderedPathname)
            pendingFocusPathname = path;
        if (!navSkeletonTargetPath) {
            if (proof && pendingFocusPathname === path) {
                pendingFocusPathname = null;
                focusMain();
            }
        } else if (navSkeletonTargetPath === path && proof) {
            hideNavigationSkeleton();
        }
        lastRenderedPathname = path;
    }
    function showNavigationSkeleton(targetPath, urlAlreadyChanged = false) {
        // One overlay per target: the click handler, the pushState
        // wrapper below and the lost-click watchdog can all fire for
        // the same navigation; restarting the overlay each time
        // reset its busy/content tracking and could hand off early.
        if (targetPath && navSkeletonCleanup
                && navSkeletonTargetPath === targetPath
                && navSkeletonStartPath === window.location.pathname) {
            return document.getElementById('tni-nav-skeleton');
        }
        // Rapid A -> B -> A: the first A overlay started from A, so
        // deduping the second A click to it kept its old start
        // signature/path and its completion check could reveal B.
        // Restart whenever the current path differs from the
        // overlay's start path.
        hideNavigationSkeleton();
        navSkeletonTargetPath = targetPath || null;
        navSkeletonStartPath = window.location.pathname;
        const generation = ++navSkeletonGeneration;
        const startPath = window.location.pathname;
        const startedAt = Date.now();
        const overlay = document.createElement('div');
        overlay.id = 'tni-nav-skeleton';
        overlay.setAttribute('role', 'status');
        overlay.setAttribute('aria-label', 'Loading page');
        const mainAtStart = document.getElementById('page-content');
        const busyAtStart = (() => {
            const value = mainAtStart?.getAttribute('aria-busy');
            return value !== null && value !== undefined
                && value.toLowerCase() !== 'false';
        })();
        const contentSignature = bodySignature;
        const startSignature = contentSignature();
        navSkeletonStartSignature = startSignature;
        let restoreScrollY = null;
        // Bound the skeleton to the main content column only. The old
        // full-viewport overlay (inset:0) ran underneath the fixed
        // desktop sidebar (z-40), so its left edge was clipped, while
        // covering the sticky header and the footer. Measuring
        // #page-content keeps sidebar/header/footer visible and the
        // skeleton aligned with the page it replaces.
        const positionOverlay = () => {
            const main = document.getElementById('page-content');
            const headerRect = document.querySelector('header')?.getBoundingClientRect();
            const headerBottom = headerRect && headerRect.bottom > 0 ? headerRect.bottom : 0;
            let mainRect = main?.getBoundingClientRect();
            // Blank-transition root cause: scrolled into the footer,
            // main's bottom is at/above the sticky header, so bounding
            // the overlay to main gave it zero/sliver height and the
            // layout skeleton (top of main) was off-viewport. The same
            // zero height happened when main started below the fold.
            // A page navigation lands at the top anyway
            // (FocusOnNavigate), so scroll there on click when main
            // does not meaningfully intersect the viewport; if a
            // Leave/Stay guard then pauses navigation, the watcher
            // below restores the exact scroll position.
            // Same-path query navigation is an in-page restore:
            // scrolling to the top for its skeleton lost the
            // timeline/list position (scroll 0).
            const samePathTarget = !!targetPath && targetPath === startPath;
            if (mainRect && restoreScrollY === null && !samePathTarget
                    && (mainRect.bottom < headerBottom + 320
                        || mainRect.top >= window.innerHeight - 80)) {
                if (window.scrollY > 0) restoreScrollY = window.scrollY;
                window.scrollTo(0, 0);
                mainRect = main.getBoundingClientRect();
            }
            const asideRect = document.querySelector('aside')?.getBoundingClientRect();
            let left = mainRect ? Math.max(0, mainRect.left) : 0;
            let width = mainRect ? mainRect.width : window.innerWidth;
            if (!mainRect || width < 200 || left >= window.innerWidth
                    || left + width <= 0) {
                // Main column not measurable (layout switch / drawer):
                // fall back to the area right of the fixed sidebar
                // instead of a zero-width blank frame.
                left = asideRect && asideRect.right > 0 && asideRect.right < window.innerWidth
                    ? asideRect.right : 0;
                width = Math.max(200, window.innerWidth - left);
            }
            width = Math.min(width, window.innerWidth - left);
            // Cover from below the header, including the Back/Next
            // pill: bounding to main top + large top padding left
            // the previous page title/pill visible above the
            // skeleton (stale/double transition frame).
            let top = Math.min(headerBottom,
                Math.max(0, window.innerHeight - 160));
            // Never cover the footer when there is room above it:
            // end at main's bottom / the footer top, capped at the
            // viewport so a long page cannot extend the fixed
            // overlay past the fold over the footer.
            const footerRect = document.querySelector('footer')?.getBoundingClientRect();
            let bottom = mainRect ? mainRect.bottom : window.innerHeight;
            if (footerRect && footerRect.top > top)
                bottom = Math.min(bottom, footerRect.top);
            bottom = Math.min(bottom, window.innerHeight);
            // A short main (footer immediately below) still needs a
            // visible skeleton, not a blank sliver: guarantee a
            // minimum height, but shift the overlay up instead of
            // extending it over the footer (employee footer hidden
            // under the skeleton). Only when header-to-footer space
            // itself is under the minimum may it reach the footer.
            // Never extend over a visible footer to reach a minimum
            // height: that painted the footer blank under the overlay
            // on short pages (Admin Training). A shorter clipped
            // skeleton above the footer is correct.
            const height = Math.max(80, bottom - top);
            const mainStyle = main ? window.getComputedStyle(main) : null;
            const padLeft = mainStyle?.paddingLeft || '1rem';
            const padRight = mainStyle?.paddingRight || '1rem';
            const clippedByHeader = Boolean(mainRect && mainRect.top < headerBottom);
            // Compact top padding on short overlays: the old
            // padding-top + card padding pushed the first skeleton
            // row below a 100px overlay, which painted as blank.
            const padTop = height < 240 ? '0.75rem' : '1rem';
            overlay.style.cssText = `position:fixed;left:${left}px;top:${top}px;width:${width}px;height:${height}px;z-index:45;pointer-events:none;overflow:hidden;background:linear-gradient(180deg,#eff6ff,#ffffff);padding:${padTop} ${padRight} 1rem ${padLeft};box-sizing:border-box`;
        };
        // Route-shaped skeleton mirroring TniSkeletonVariantResolver:
        // the JS overlay and the Blazor layout skeleton must show the
        // same page shape, not generic list rows then a table/form.
        const bar = (w, h = '.875rem', bg = '#e2e8f0', mt = '0') =>
            `<span style="display:block;height:${h};width:${w};border-radius:.375rem;background:${bg};margin-top:${mt}"></span>`;
        const card = inner => `<div style="border:1px solid #e2e8f0;border-radius:1.25rem;background:#fff;padding:1.25rem;box-sizing:border-box">${inner}</div>`;
        const tableSkeleton = cols => {
            const head = `<div style="display:grid;grid-template-columns:repeat(${cols},minmax(0,1fr));gap:1rem;background:#eff6ff;padding:1rem 1.25rem;border-bottom:1px solid #dbeafe">${bar('75%','.75rem','#bfdbfe').repeat(cols)}</div>`;
            const rows = Array.from({length:5}, () =>
                `<div style="display:grid;grid-template-columns:repeat(${cols},minmax(0,1fr));gap:1rem;padding:1.25rem;border-top:1px solid #f1f5f9">${bar('75%','1rem').repeat(cols)}</div>`).join('');
            return `<div style="overflow:hidden;border:1px solid #e2e8f0;border-radius:1rem;background:#fff">${head}${rows}</div>`;
        };
        const path = (targetPath || '').replace(/^\/+|\/+$/g, '').toLowerCase();
        let skeletonBody;
        if (path === 'dashboard' || path === 'admin' || path === 'admin/dashboard') {
            skeletonBody = `<div style="height:9rem;border-radius:1.5rem;background:#dbeafe"></div>`
                + `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(10rem,1fr));gap:.75rem;margin-top:1.25rem">${card(bar('2.25rem','2.25rem','#dbeafe') + bar('50%','1.5rem','#e2e8f0','.75rem') + bar('75%','.75rem','#e2e8f0','.5rem')).repeat(4)}</div>`
                + `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(16rem,1fr));gap:1.25rem;margin-top:1.25rem">${card(bar('33%') + bar('92%','.875rem','#e2e8f0','1rem') + bar('78%','.875rem','#e2e8f0','1rem')).repeat(2)}</div>`;
        } else if (path === 'new-application' || path === 'claim-reimbursement' || path === 'training-applications/new'
                || (path.startsWith('training-applications/') && path.endsWith('/edit'))) {
            const field = `<span>${bar('7rem','.875rem')}${bar('100%','2.75rem','#f1f5f9','.5rem')}</span>`;
            skeletonBody = card(bar('13rem','1.25rem')
                + `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(14rem,1fr));gap:1.25rem;margin-top:1.5rem">${field.repeat(9)}</div>`
                + bar('10rem','.875rem','#e2e8f0','1.5rem') + bar('100%','7rem','#f1f5f9','.5rem'));
        } else if (path.startsWith('applications/') || path.startsWith('hr/claims/') || path.startsWith('training-applications/')) {
            skeletonBody = card(bar('8rem','.75rem','#bfdbfe') + bar('66%','1.75rem','#e2e8f0','.75rem') + bar('50%','.875rem','#e2e8f0','.75rem'))
                + `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(16rem,1fr));gap:1.25rem;margin-top:1.25rem">${card(bar('10rem') + bar('80%','1rem','#e2e8f0','1.25rem') + bar('65%','1rem','#e2e8f0','1rem'))}${card(bar('8rem','.75rem','#ddd6fe') + bar('75%','1.25rem','#ddd6fe','.75rem') + bar('96%','.875rem','#ede9fe','.75rem') + bar('80%','.875rem','#ede9fe','.75rem'))}</div>`;
        } else if (path === 'documents' || path === 'admin/documents' || path === 'admin/health') {
            skeletonBody = `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(15rem,1fr));gap:1.25rem">${card(bar('2.75rem','2.75rem','#dbeafe') + bar('80%','1rem','#e2e8f0','1rem') + bar('60%','.875rem','#e2e8f0','.5rem') + bar('100%','2.5rem','#f1f5f9','1.25rem')).repeat(6)}</div>`;
        } else if (path === 'admin/reports') {
            const bars = [38,62,48,80,58,92,70,52].map(h => `<span style="flex:1;height:${h}%;border-radius:.5rem .5rem 0 0;background:#bfdbfe"></span>`).join('');
            skeletonBody = `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(16rem,1fr));gap:1.25rem">${card(bar('11rem') + `<div style="display:flex;align-items:flex-end;gap:.75rem;height:11rem;margin-top:1.5rem">${bars}</div>`)}${card(bar('9rem') + '<span style="display:block;width:9rem;height:9rem;margin:1.5rem auto 0;border-radius:9999px;border:18px solid #dbeafe;border-top-color:#93c5fd;box-sizing:border-box"></span>')}</div>`;
        } else if (path === 'admin/settings' || path === 'admin/branding' || path === 'admin/policy') {
            const rowS = `<div style="display:grid;grid-template-columns:repeat(auto-fit,minmax(14rem,1fr));gap:.75rem;align-items:center;border-top:1px solid #f1f5f9;padding-top:1.25rem;margin-top:1.5rem"><span>${bar('10rem','.875rem')}${bar('14rem','.75rem','#e2e8f0','.5rem')}</span>${bar('100%','2.75rem','#f1f5f9')}</div>`;
            skeletonBody = card(bar('14rem','1.25rem') + bar('66%','.875rem','#e2e8f0','.75rem') + rowS.repeat(4));
        } else if (path === 'admin/notifications') {
            const rowS = `<div style="display:flex;gap:.75rem;align-items:flex-start;border:1px solid #f1f5f9;border-radius:1rem;background:#fff;padding:.75rem;margin-bottom:.5rem"><span style="width:1.75rem;height:1.75rem;border-radius:.5rem;background:#dbeafe;flex-shrink:0"></span><span style="flex:1;min-width:0">${bar('66%')}${bar('50%','.75rem','#e2e8f0','.375rem')}</span></div>`;
            skeletonBody = rowS.repeat(6);
        } else {
            const cols = path === 'hr/claims' ? 11 : path === 'admin/audit' ? 6 : 7;
            skeletonBody = tableSkeleton(cols);
        }
        overlay.innerHTML = '<div aria-hidden="true" style="width:100%;animation:tni-nav-pulse 1.4s ease-in-out infinite">'
            + skeletonBody
            + '</div><style>@keyframes tni-nav-pulse{50%{opacity:.55}}@media (prefers-reduced-motion:reduce){#tni-nav-skeleton div{animation:none!important}}</style>';
        document.body.appendChild(overlay);
        positionOverlay();
        // If we scrolled to the top for the skeleton and a Leave/Stay
        // guard then pauses navigation, restore the scroll position.
        let guardObserver = null;
        if (restoreScrollY !== null) {
            const restoreY = restoreScrollY;
            guardObserver = new MutationObserver(() => {
                if (window.location.pathname !== startPath) { guardObserver.disconnect(); return; }
                if (document.querySelector('[role="alertdialog"],[data-tni-leave-dialog]')) {
                    guardObserver.disconnect();
                    window.scrollTo(0, restoreY);
                }
            });
            guardObserver.observe(document.body, { childList: true, subtree: true });
            window.setTimeout(() => guardObserver?.disconnect(), 6000);
        }
        // Only a busy cycle that starts after this navigation began
        // belongs to it. Busy already true at the start is the
        // previous transition's skeleton: treating it as this
        // navigation's hand-off (the old `arrived` shortcut, trivially
        // true on popstate where the URL already changed) removed
        // the overlay after two frames and revealed the previous
        // page/active item under the new URL.
        let sawBusyCycle = false;
        let busyWasTrue = busyAtStart;
        let poll = 0;
        let safetyTimer = 0;
        const onViewportChange = () => {
            if (generation === navSkeletonGeneration) positionOverlay();
        };
        const cleanup = () => {
            observer.disconnect();
            guardObserver?.disconnect();
            if (poll) window.clearInterval(poll);
            if (safetyTimer) window.clearTimeout(safetyTimer);
            window.removeEventListener('scroll', onViewportChange);
            window.removeEventListener('resize', onViewportChange);
            overlay.remove();
        };
        navSkeletonCleanup = cleanup;
        const done = () => hideNavigationSkeleton(generation);
        const check = () => {
            if (generation !== navSkeletonGeneration) return;
            // A server render for an intermediate rapid target can
            // overwrite the JS active marking for the final target
            // (stale/double active). Re-mark the final target while
            // this overlay is alive.
            if (targetPath) markNavigationTarget(targetPath);
            else if (urlAlreadyChanged) markNavigationTarget(window.location.pathname);
            // Guard dialog (Leave/Stay) means navigation was paused:
            // never keep the skeleton over it.
            if (document.querySelector('[role="alertdialog"],[data-tni-leave-dialog]')) {
                // Guard paused navigation: restore highlight/title
                // to the page the user stayed on.
                pendingFocusPathname = null;
                markNavigationTarget(window.location.pathname);
                done(); return;
            }
            const main = document.getElementById('page-content');
            // Open-employee blank root cause: the layouts rendered
            // the bool aria-busy value, which is not the lowercase
            // string 'true', so this hand-off never fired and the
            // opaque overlay stayed over main/header/footer (only
            // Saarthi, z-125, visible above it) until the safety
            // timeout. Accept any non-false value, and the layouts
            // now render lowercase true/false explicitly.
            const busyValue = main?.getAttribute('aria-busy');
            const busy = busyValue !== null && busyValue !== undefined
                && busyValue.toLowerCase() !== 'false';
            const pathChanged = window.location.pathname !== startPath;
            const arrived = targetPath ? window.location.pathname === targetPath : pathChanged;
            if (busy && !busyWasTrue) sawBusyCycle = true;
            busyWasTrue = busy;
            if (busy) {
                // Never hand off to the layout skeleton: busy only
                // proves the layout queued its skeleton, and the
                // layout can clear busy onto the previous section
                // before the router swaps the body (its Body
                // fragment identity changes on re-renders that still
                // wrap the previous page). Removing this overlay on
                // the busy frame left that premature clear uncovered
                // (immediate previous frame). This overlay has the
                // same skeleton look, so it stays until busy clears
                // AND the body proof below passes, or pageRendered
                // reports the target page's first render.
                return;
            }
            const contentChanged = contentSignature() !== startSignature;
            const renderedPath = main?.getAttribute('data-current-path');
            const renderedTarget = !!targetPath && renderedPath === targetPath;
            const elapsed = Date.now() - startedAt;
            // URL arrival alone is not arrival of the page: pushState
            // lands before the SignalR round-trip swaps the body, so
            // the previous page is still in the DOM under the new
            // URL. A main-content change is not proof of the swap
            // either — a toast, bell count or search-dropdown close
            // mutates main while the old page is still shown, and
            // removing the overlay on that mutation revealed the
            // stale frame. Different-path navigation therefore
            // completes only on this navigation's busy cycle (the
            // layout skeleton, handed off above or clearing here)
            // or on the layout rendering the target path with busy
            // clear (data-current-path: a busy cycle coalesced into
            // one render batch, or an identical-content target).
            // The old elapsed>2500 fallback revealed the previous
            // page whenever SignalR was slower than 2.5s.
            // Same-path query navigation never sets layout busy
            // (the handler returns early), so there a content
            // change after a minimum display time completes it.
            const samePathQuery = !!targetPath && targetPath === startPath
                && !urlAlreadyChanged;
            // data-current-path follows Navigation.Uri, which updates
            // when navigation starts, and a busy cycle can clear on
            // LocationChanged before the router swaps the body:
            // either signal alone removed this overlay onto the
            // previous section (immediate previous frame). Require
            // the visible content to have actually changed, except
            // exact alias routes that render identical content.
            const contentProof = contentChanged
                || (!!targetPath && aliasPair(targetPath, startPath));
            if (arrived && !busy && ((sawBusyCycle && contentProof)
                    || (renderedTarget && !samePathQuery && elapsed > 150
                        && contentProof)
                    // Busy at start was the previous transition: its
                    // body landing is not this target's proof unless
                    // the layout also reports the target path (rapid
                    // A -> B -> C revealed B under the C URL).
                    || (busyAtStart && renderedTarget && contentChanged)
                    || (samePathQuery && contentChanged && elapsed > 400))) {
                done();
                return;
            }
            // popstate to the same path with a different query also
            // never sets layout busy; content change is its only
            // completion signal. Require that no previous transition
            // was busy at the start, or that change may just be the
            // previous skeleton clearing.
            if (urlAlreadyChanged && !busy && !busyAtStart
                    && contentChanged && elapsed > 400) {
                done();
                return;
            }
            if (elapsed > (arrived ? 12000 : 6000)) done();
        };
        const observer = new MutationObserver(check);
        observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['aria-busy', 'data-current-path'] });
        // pushState after the DOM swap fires no mutation, so an
        // arrival whose renders batched before the URL updated was
        // missed by the observer alone. Poll the same check until
        // hand-off; cleanup clears it. Reposition too: scroll/resize
        // or a closing drawer otherwise left the fixed overlay
        // misaligned with stale content showing around it.
        poll = window.setInterval(() => { positionOverlay(); check(); }, 100);
        safetyTimer = window.setTimeout(done, 12000);
        window.addEventListener('scroll', onViewportChange, { passive: true });
        window.addEventListener('resize', onViewportChange, { passive: true });
        check();
        return overlay;
    }
    function navigationTargetPath(event) {
        const link = event.target?.closest?.('a[href]');
        if (link) {
            if (link.target === '_blank' || link.hasAttribute('download')
                || link.hasAttribute('data-no-nav-skeleton')
                || link.getAttribute('aria-disabled') === 'true') return null;
            let url;
            try { url = new URL(link.href, window.location.href); } catch { return null; }
            if (url.origin !== window.location.origin) return null;
            // Hash-only is in-page. Same pathname with a different
            // query is a real navigation (search/page state): it
            // previously got no skeleton and the stale list stayed
            // visible under the new query.
            if (url.pathname === window.location.pathname
                    && url.search === window.location.search) return null;
            if (url.pathname.startsWith('/auth/')) return null;
            if (isClaimLink(event.target)) return null; // claim overlay owns it
            return url.pathname;
        }
        // Global-search suggestion buttons navigate programmatically,
        // so no anchor click exists to cover: cover the stale frame
        // from the button click itself.
        const suggestion = event.target?.closest?.('[role="option"]');
        if (suggestion?.closest?.('#admin-global-search')) return '/admin/claims';
        if (suggestion?.closest?.('#employee-global-search')) return '/applications';
        const backForward = event.target?.closest?.('button[aria-label="Go back to previous page"],button[aria-label="Go forward to next page"]');
        if (backForward && !backForward.disabled) {
            // The modelled stack knows the traversal target before
            // the click handler runs goBack/goForward. A same-path
            // query entry (timeline range/drill) is an in-page
            // state restore: covering it flashed the whole-page
            // skeleton and positionOverlay scrolled to the top
            // (range Back whole skeleton, scroll 0). Only a real
            // pathname change gets the overlay, targeted exactly.
            const state = readHistoryState();
            const base = pendingTraversalIndex !== null
                ? pendingTraversalIndex : state?.index;
            const delta = (backForward.getAttribute?.('aria-label') || '')
                .includes('forward') ? 1 : -1;
            const entry = state && typeof base === 'number'
                ? state.stack[base + delta] : null;
            if (entry) {
                try {
                    const entryPath = new URL(entry, window.location.href).pathname;
                    return entryPath === window.location.pathname
                        ? null : entryPath;
                } catch { return ''; }
            }
            return '';
        }
        return null;
    }
    // Optimistic sidebar active state: the server active item only
    // updates after the SignalR LocationChanging round-trip (Admin)
    // or the router swap (employee), so the clicked item lagged
    // behind the click. Mark it active synchronously; the layout
    // re-render (target path / current URI) then confirms the same
    // state, and a guard-cancelled navigation re-renders the old
    // active item over this.
    function canonicalNavHref(pathname) {
        const path = (pathname || '').toLowerCase().replace(/\/$/, '') || '/';
        if (path === '/admin/identity' || path === '/admin/identity-access'
                || path.startsWith('/admin/identity/')) return '/admin/identity/users';
        if (path === '/admin/dashboard') return '/admin';
        if (path.startsWith('/applications/')) return '/applications';
        if (path.startsWith('/hr/claims/')) return '/hr/claims';
        if (path === '/claim-reimbursement' || path.startsWith('/claim-reimbursement/')) return '/new-application';
        if (path.startsWith('/new-application/')) return '/new-application';
        // Employee shell has a single Admin entry for the whole area.
        if (path.startsWith('/admin/')
                && !document.querySelector('nav[data-admin-nav]')) return '/admin';
        return path;
    }
    function markSidebarActive(link) {
        try { markSidebarActiveForPath(new URL(link.href, window.location.href).pathname); }
        catch { }
    }
    function markSidebarActiveForPath(pathname) {
        // Footer/logo/header/content links are not inside the sidebar
        // nav: requiring a sidebar ancestor left the previous item
        // active (double/stale active) for the whole transition when
        // navigation started from the employee footer. Mark by the
        // canonical target path instead, in every sidebar copy.
        // Also used for popstate / Back-Forward pill traversals,
        // which have no link click to mark from.
        const targetHref = canonicalNavHref(pathname);
        const activeClasses = ['bg-blue-600', 'font-semibold', 'shadow-lg', 'shadow-blue-950/20', 'tni-sidebar-link-active'];
        document.querySelectorAll('aside nav a[href], nav[data-admin-nav] a[href]').forEach(item => {
            const isTarget = item.getAttribute('href') === targetHref;
            item.classList.remove(...activeClasses);
            item.removeAttribute('aria-current');
            if (isTarget) {
                item.classList.remove('font-medium', 'text-slate-200');
                item.classList.add(...activeClasses, 'text-white');
                item.setAttribute('aria-current', 'page');
            } else {
                // Remove text-white too: JS class mutations persist
                // where Blazor's diff sees an unchanged class string,
                // so the previous item kept active-looking white text
                // alongside the newly marked item.
                item.classList.remove('text-white');
                item.classList.add('font-medium', 'text-slate-200');
            }
        });
    }
    // Document title follows the navigation target synchronously:
    // PageTitle only updates when the target page renders, so the
    // immediate transition frame kept the previous section's title
    // (and, for search-suggestion buttons with no anchor click, the
    // previous sidebar highlight too).
    function documentTitleForPath(pathname) {
        const path = (pathname || '').toLowerCase().replace(/\/$/, '') || '/';
        const admin = {
            '/admin': 'Admin Dashboard | TNI Admin',
            '/admin/dashboard': 'Admin Dashboard | TNI Admin',
            '/admin/users': 'User Management | TNI Admin',
            '/admin/hr': 'HR Management | TNI Admin',
            '/admin/identity/users': 'Identity & HR Access | TNI Admin',
            '/admin/identity': 'Identity & HR Access | TNI Admin',
            '/admin/identity-access': 'Identity & HR Access | TNI Admin',
            '/admin/claims': 'Claim Management | TNI Admin',
            '/admin/documents': 'Document Management | TNI Admin',
            '/admin/notifications': 'Notifications & Email | TNI Admin',
            '/admin/branding': 'Branding & Logo | TNI Admin',
            '/admin/policy': 'Policy & Configuration | TNI Admin',
            '/admin/audit': 'Audit & Security | TNI Admin',
            '/admin/health': 'System Health & Jobs | TNI Admin',
            '/admin/reports': 'Reports & Exports | TNI Admin',
            '/admin/settings': 'Admin Settings | TNI Admin'
        };
        if (admin[path]) return admin[path];
        if (path.startsWith('/hr/claims/')) return 'HR Claim Details | TNI Intelligence';
        if (path.startsWith('/applications/')) return 'Application Details | TNI Intelligence';
        const employee = {
            '/dashboard': 'Dashboard | TNI Intelligence',
            '/applications': 'My Applications | TNI Intelligence',
            '/new-application': 'Claim Reimbursement | TNI Intelligence',
            '/claim-reimbursement': 'Claim Reimbursement | TNI Intelligence',
            '/documents': 'Documents | TNI Intelligence',
            '/hr/claims': 'HR Claim Review | TNI Intelligence',
            '/support': 'Help & Support | TNI Intelligence',
            '/policy': 'Policy | TNI Intelligence',
            '/resources': 'Resources | TNI Intelligence'
        };
        return employee[path] || null;
    }
    function markNavigationTarget(pathname) {
        markSidebarActiveForPath(pathname);
        const title = documentTitleForPath(pathname);
        if (title) document.title = title;
    }
    // Programmatic navigation (NavigationManager.NavigateTo from a
    // button handler, search Enter fallback, redirect) has no anchor
    // click for the capture handler below, so the URL changed while
    // the previous page/active item stayed visible until the SignalR
    // round-trip rendered the layout skeleton — the remaining
    // immediate stale frame. Blazor drives every SPA navigation
    // through history.pushState, so cover it there: mark the sidebar
    // and show the skeleton synchronously, before the URL changes.
    // Anchor clicks already showed the overlay in the capture phase;
    // showNavigationSkeleton dedupes the same target. replaceState
    // is covered only for a pathname change (redirect): same-path
    // query replaceState is list search/filter/page state sync and
    // must not flash a skeleton on every keystroke.
    const originalPushState = history.pushState.bind(history);
    const originalReplaceState = history.replaceState.bind(history);
    function historyNavigationTarget(url, pathnameOnly) {
        if (!url) return null;
        let parsed;
        try { parsed = new URL(url, window.location.href); } catch { return null; }
        if (parsed.origin !== window.location.origin) return null;
        if (parsed.pathname.startsWith('/auth/')) return null;
        if (parsed.pathname === window.location.pathname
                && (pathnameOnly || parsed.search === window.location.search)) return null;
        return parsed.pathname;
    }
    function coverHistoryNavigation(target) {
        if (!target) return false;
        if (navSkeletonCleanup && navSkeletonTargetPath === target
                && navSkeletonStartPath === window.location.pathname) return false;
        markNavigationTarget(target);
        showNavigationSkeleton(target);
        return true;
    }
    history.pushState = (state, title, url) => {
        recordScrollPosition();
        const target = historyNavigationTarget(url, false);
        const suppressSamePath = target !== null
            && target === window.location.pathname
            && Date.now() < suppressNextCoverUntil;
        if (suppressSamePath) suppressNextCoverUntil = 0;
        const covered = !suppressHistoryCover && !suppressSamePath
            && coverHistoryNavigation(target);
        try {
            const result = originalPushState(state, title, url);
            lastKnownPathname = window.location.pathname;
            return result;
        } catch (error) { if (covered) hideNavigationSkeleton(); throw error; }
    };
    history.replaceState = (state, title, url) => {
        recordScrollPosition();
        const covered = !suppressHistoryCover
            && coverHistoryNavigation(historyNavigationTarget(url, true));
        try {
            const result = originalReplaceState(state, title, url);
            lastKnownPathname = window.location.pathname;
            return result;
        } catch (error) { if (covered) hideNavigationSkeleton(); throw error; }
    };
    document.addEventListener('click', event => {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        const target = navigationTargetPath(event);
        if (target !== null) {
            const link = event.target?.closest?.('a[href]');
            // Suggestion buttons and Back/Forward pill have no
            // anchor: mark highlight/title from the resolved
            // target for every navigation start.
            if (target) markNavigationTarget(target);
            else if (link) markSidebarActive(link);
            showNavigationSkeleton(target || null);
            if (!link) latestNavClickId++;
            // Lost-click watchdog: a sidebar click (Audit from
            // Policy) was sometimes swallowed with no URL change,
            // no busy state and no error, leaving the user on the
            // previous page. If navigation has not started shortly
            // after the click and no guard dialog paused it, drive
            // the same SPA navigation once via pushState+popstate
            // (Blazor's router listens to popstate) instead of a
            // full reload.
            if (link && target) {
                const startPath = window.location.pathname;
                const href = link.href;
                const clickEvent = event;
                const clickId = ++latestNavClickId;
                window.setTimeout(() => {
                    if (clickId !== latestNavClickId) return;
                    // Blazor intercepted the click (defaultPrevented)
                    // but the tunnel round-trip is slow: pushing the
                    // target here too created a duplicate history
                    // entry, so browser Back landed on the same page
                    // and the next Back exited. Only recover clicks
                    // nobody intercepted.
                    if (clickEvent.defaultPrevented) return;
                    if (window.location.pathname !== startPath) return;
                    const main = document.getElementById('page-content');
                    const busyValue = main?.getAttribute('aria-busy');
                    if (busyValue && busyValue.toLowerCase() !== 'false') return;
                    if (document.querySelector('[role="alertdialog"],[data-tni-leave-dialog]')) return;
                    try {
                        watchdogNavigation = true;
                        history.pushState(null, '', href);
                        markNavigationTarget(target);
                        showNavigationSkeleton(target);
                        window.dispatchEvent(new PopStateEvent('popstate'));
                    } catch { watchdogNavigation = false; }
                }, 900);
            }
        }
    }, true);
    // Search Enter clicks a real anchor (handled above) or navigates
    // programmatically; both paths are covered by the click handler
    // and the pushState wrapper, so no keydown skeleton is needed.
    document.addEventListener('pointerover', event => { if (isClaimLink(event.target)) prefetchClaim(); }, { passive: true });
    document.addEventListener('focusin', event => { if (isClaimLink(event.target)) prefetchClaim(); });
    document.addEventListener('click', event => {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        if (isClaimLink(event.target)) showClaimOpening();
    }, true);


    return {
        goBack,
        syncHistory,
        goForward,
        replaceUrlState,
        pushUrlState,
        noteUrlStatePush,
        suppressNextHistoryCover,
        preserveScrollPosition,
        scrollIntoViewById,
        historyStateFor,
        setDocumentTitle,
        keepCaretAtEnd,
        userTimeZone,
        userTimeZoneOffsetMinutes,
        inputValue,
        inputValues,
        setElementValue,
        datePickerOpensUp,
        clearGlobalSearch,
        clearSearchParam,
        focusDrawer,
        focusTrigger,
        focusElement,
        copyText,
        bindChatComposer,
        scrollToBottom,
        bindPanelFocusTrap,
        unbindPanelFocusTrap,
        bindFooterDock,
        unbindFooterDock,
        updateScrollPercent,
        scrollAdminNavActive,
        registerAdminOverlays,
        unregisterAdminOverlays,
        registerNotificationCentre,
        unregisterNotificationCentre,
        registerEmployeeSearch,
        unregisterEmployeeSearch,
        showNavigationSkeleton,
        hideNavigationSkeleton,
        pageRendered,
        notificationSound
    };
})();
