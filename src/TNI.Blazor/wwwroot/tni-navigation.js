window.tniNavigation = (() => {
    let previousFocus = null;
    let activeDrawer = null;
    const scrollRuns = new WeakMap();
    const focusTrapBindings = new WeakMap();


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
        scrollPercentFrame = requestAnimationFrame(() => { scrollPercentFrame = 0; updateScrollPercent(); });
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
        if (event.key === 'Escape')
            delete target.dataset.tniArrowSelected;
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
        if (target.dataset.tniArrowSelected === 'true') {
            const root = target.closest('#admin-global-search,#employee-global-search');
            const selected = root?.querySelector('[role="option"][aria-selected="true"]');
            if (selected) { delete target.dataset.tniArrowSelected; selected.click(); return; }
        }
        delete target.dataset.tniArrowSelected;
        const base = target.id === 'admin-claim-search' ? '/admin/claims' : '/applications';
        const link = document.createElement('a');
        link.href = base + '?search=' + encodeURIComponent(term);
        link.style.display = 'none';
        document.body.appendChild(link);
        link.click();
        link.remove();
    }, true);
    document.addEventListener('input', event => {
        const target = event.target;
        if (target && target.matches
            && target.matches('#admin-claim-search,#employee-claim-search'))
            delete target.dataset.tniArrowSelected;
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
        window.history.replaceState(window.history.state, '', url.pathname + url.search + url.hash);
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
    function scrollAdminNavActive() {
        bindAdminSearchKeys();
        document.querySelectorAll('[data-admin-nav] a[aria-current="page"]').forEach(link => {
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
        history.replaceState(null, '', location.pathname);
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
    window.addEventListener('popstate', () => { historyTraversal = true; });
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
    function currentHistoryState(state) {
        return browserHistoryState() || {
            canBack: Boolean(state && state.index > 0),
            canForward: Boolean(state && state.index < state.stack.length - 1)
        };
    }
    // Admin list state (search/filters/page) is written into the current
    // history entry with replaceState: no new entry is created, Back
    // returns to this exact URL, and the breadcrumb stack entry is kept
    // in sync so Forward matching still works after the query changes.
    function replaceUrlState(url) {
        try { history.replaceState(history.state, '', url); } catch { return false; }
        const state = readHistoryState();
        if (state && samePath(state.stack[state.index], url)) {
            state.stack[state.index] = absoluteUrl(url);
            saveHistoryState(state);
        }
        return true;
    }
    // Predicted Back/Forward availability for a navigation that has
    // started but not finished loading, so the breadcrumb arrows show
    // the target page's state during load instead of the previous
    // page's stale disabled/enabled state.
    function historyStateFor(url) {
        url = absoluteUrl(url);
        const state = readHistoryState();
        // A prediction that returns after the traversal has landed is
        // reporting the current entry, not a future one: answer with
        // the browser's actual availability instead of the stale
        // custom-stack prediction (which disabled Forward after Back).
        if (url === absoluteUrl(window.location.href)) {
            const browser = browserHistoryState();
            if (browser) return browser;
        }
        if (!state) return { canBack: true, canForward: false }; // fresh entry: Back becomes available
        const base = pendingTraversalIndex !== null ? pendingTraversalIndex : state.index;
        if (state.stack[base - 1] === url || (pendingTraversalIndex !== null && base < state.index))
            return { canBack: base - 1 > 0, canForward: true };
        if (state.stack[base + 1] === url || (pendingTraversalIndex !== null && base > state.index))
            return { canBack: true, canForward: base + 1 < state.stack.length - 1 };
        if (samePath(state.stack[state.index], url))
            return { canBack: state.index > 0, canForward: state.index < state.stack.length - 1 };
        // A fresh entry: Back becomes available, Forward is truncated.
        return { canBack: true, canForward: false };
    }
    let initialHistorySyncDone = false;
    function syncHistory(url, isNewNavigation) {
        url = absoluteUrl(url);
        // Stale async sync guard: a queued LocationChanged/render sync
        // for the previous page can arrive after Back has already
        // landed. Syncing that old URL as a fresh entry truncated the
        // forward stack and pushed a duplicate, leaving Forward
        // disabled/no-op on the page the user was actually on. Only
        // the current entry may mutate the stack; the real landing
        // sync (same path as the address bar) still runs normally.
        if (!samePath(url, window.location.href))
            return currentHistoryState(readHistoryState());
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
        if (!state || !Array.isArray(state.stack) || typeof state.index !== 'number') {
            state = { stack: [url], index: 0 };
        } else if (traversed && pendingTraversalIndex !== null
                && samePath(state.stack[pendingTraversalIndex], url)
                // Rapid traversal: an intermediate landing whose exact
                // URL is the next entry is not the pending target,
                // even when it shares the target's path (same page,
                // different search/page query). Taking the pending
                // branch here overwrote the final entry with the
                // intermediate URL and lost the exact target index.
                && !(state.stack[pendingTraversalIndex] !== url
                    && (state.stack[previousIndex + 1] === url
                        || state.stack[previousIndex - 1] === url))) {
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
        } else if (state.stack.lastIndexOf(url, state.index - 1) >= 0
                && state.stack.indexOf(url, state.index + 1) < 0) {
            // Browser Back (possibly several steps) to an earlier entry.
            state.index = state.stack.lastIndexOf(url, state.index - 1);
        } else if (state.stack.indexOf(url, state.index + 1) >= 0) {
            // Browser Forward to a later entry.
            state.index = state.stack.indexOf(url, state.index + 1);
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
            armPendingTraversalReset();
        } else {
            pendingTraversalIndex = null;
            if (pendingTraversalTimer) {
                window.clearTimeout(pendingTraversalTimer);
                pendingTraversalTimer = 0;
            }
        }
        try { sessionStorage.setItem(key, JSON.stringify(state)); } catch { }
        return currentHistoryState(state);
    }
    let pendingTraversalTimer = 0;
    function armPendingTraversalReset() {
        // If the traversal is cancelled (guard dialog) syncHistory
        // never runs and the pending index would poison the next
        // Back/Forward click. Reset it if nothing syncs shortly.
        if (pendingTraversalTimer) window.clearTimeout(pendingTraversalTimer);
        pendingTraversalTimer = window.setTimeout(() => { pendingTraversalIndex = null; }, 4000);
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
            // Stack desynced (fresh load/deep link reset it to index 0)
            // but the browser still has history: Back must not be a
            // dead button.
            if (window.history.length > 1) { window.history.back(); return true; }
            return false;
        }
        pendingTraversalIndex = base - 1;
        armPendingTraversalReset();
        window.history.back();
        return true;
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
            armPendingTraversalReset();
            window.history.forward();
            return true;
        }
        pendingTraversalIndex = base + 1;
        armPendingTraversalReset();
        window.history.forward();
        return true;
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
    function userTimeZone() {
        try { return Intl.DateTimeFormat().resolvedOptions().timeZone || null; }
        catch { return null; }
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
    let navSkeletonTimer = 0;
    function hideNavigationSkeleton() {
        document.getElementById('tni-nav-skeleton')?.remove();
        if (navSkeletonTimer) { window.clearTimeout(navSkeletonTimer); navSkeletonTimer = 0; }
    }
    function showNavigationSkeleton(targetPath) {
        hideNavigationSkeleton();
        const startPath = window.location.pathname;
        const overlay = document.createElement('div');
        overlay.id = 'tni-nav-skeleton';
        overlay.setAttribute('role', 'status');
        overlay.setAttribute('aria-label', 'Loading page');
        // Bound the skeleton to the main content column only. The old
        // full-viewport overlay (inset:0) ran underneath the fixed
        // desktop sidebar (z-40), so its left edge was clipped, while
        // covering the sticky header and the footer. Measuring
        // #page-content keeps sidebar/header/footer visible and the
        // skeleton aligned with the page it replaces; the top is also
        // clipped below the sticky header when scrolled, and the
        // bottom ends where main ends, before the footer.
        const main = document.getElementById('page-content');
        const headerRect = document.querySelector('header')?.getBoundingClientRect();
        const headerBottom = headerRect && headerRect.bottom > 0 ? headerRect.bottom : 0;
        let mainRect = main?.getBoundingClientRect();
        // Blank-transition root cause: scrolled into the footer, main's
        // bottom is at/above the sticky header, so bounding the overlay
        // to main gave it zero/sliver height and the layout skeleton
        // (top of main) was off-viewport — the transition looked blank.
        // A page navigation lands at the top anyway (FocusOnNavigate),
        // so scroll there on click when main is essentially out of
        // view; if a Leave/Stay guard then pauses navigation, the
        // watcher below restores the exact scroll position.
        let restoreScrollY = null;
        if (mainRect && window.scrollY > 0 && mainRect.bottom < headerBottom + 320) {
            restoreScrollY = window.scrollY;
            window.scrollTo(0, 0);
            mainRect = main.getBoundingClientRect();
        }
        const left = mainRect ? Math.max(0, mainRect.left) : 0;
        const top = mainRect ? Math.max(mainRect.top, headerBottom) : headerBottom;
        const width = mainRect ? mainRect.width : window.innerWidth;
        // Never cover the footer: end at main's bottom, and in any
        // case above the footer top when the footer is in view.
        const footerRect = document.querySelector('footer')?.getBoundingClientRect();
        let bottom = mainRect ? mainRect.bottom : window.innerHeight;
        if (footerRect && footerRect.top > top)
            bottom = Math.min(bottom, footerRect.top);
        // Cap at the viewport: a long page's main bottom is far
        // below the fold, and the fixed overlay otherwise extended
        // past the viewport and covered the footer when it jumped
        // up during the transition (footer absent).
        bottom = Math.min(bottom, window.innerHeight);
        const height = Math.max(0, bottom - top);
        const mainStyle = main ? window.getComputedStyle(main) : null;
        const padLeft = mainStyle?.paddingLeft || '1rem';
        const padRight = mainStyle?.paddingRight || '1rem';
        const clippedByHeader = Boolean(mainRect && mainRect.top < headerBottom);
        const padTop = clippedByHeader
            ? '1rem'
            : `calc(${mainStyle?.paddingTop || '1.25rem'} + 3rem)`;
        overlay.style.cssText = `position:fixed;left:${left}px;top:${top}px;width:${width}px;height:${height}px;z-index:35;pointer-events:none;overflow:hidden;background:linear-gradient(180deg,#eff6ff,#ffffff);padding:${padTop} ${padRight} 1rem ${padLeft};box-sizing:border-box`;
        const row = '<div aria-hidden="true" style="display:flex;gap:.75rem;align-items:flex-start;margin-bottom:.75rem;animation:tni-nav-pulse 1.4s ease-in-out infinite"><span style="width:1.75rem;height:1.75rem;border-radius:.5rem;background:#dbeafe;flex-shrink:0"></span><span style="flex:1;min-width:0"><span style="display:block;height:.875rem;width:66%;border-radius:.25rem;background:#e2e8f0"></span><span style="display:block;height:.75rem;width:50%;border-radius:.25rem;background:#f1f5f9;margin-top:.375rem"></span><span style="display:block;height:.75rem;width:33%;border-radius:.25rem;background:#f1f5f9;margin-top:.375rem"></span></span></div>';
        overlay.innerHTML = '<div style="width:100%;border:1px solid rgba(255,255,255,.8);border-radius:1.5rem;background:#ffffff;box-shadow:0 1px 2px rgba(15,23,42,.06);padding:1rem;box-sizing:border-box">'
            + row.repeat(6)
            + '</div><style>@keyframes tni-nav-pulse{50%{opacity:.45}}@media (prefers-reduced-motion:reduce){#tni-nav-skeleton div{animation:none!important}}</style>';
        document.body.appendChild(overlay);
        // If we scrolled to the top for the skeleton and a Leave/Stay
        // guard then pauses navigation, restore the scroll position.
        // The guard can appear after the aria-busy hand-off removed
        // this overlay, so watch independently until the path changes
        // (navigation succeeded) or a short timeout passes.
        if (restoreScrollY !== null) {
            const restoreY = restoreScrollY;
            const guardObserver = new MutationObserver(() => {
                if (window.location.pathname !== startPath) { guardObserver.disconnect(); return; }
                if (document.querySelector('[role="alertdialog"],[data-tni-leave-dialog]')) {
                    guardObserver.disconnect();
                    window.scrollTo(0, restoreY);
                }
            });
            guardObserver.observe(document.body, { childList: true, subtree: true });
            window.setTimeout(() => guardObserver.disconnect(), 6000);
        }
        let navSkeletonPoll = 0;
        const done = () => {
            observer.disconnect();
            if (navSkeletonPoll) { window.clearInterval(navSkeletonPoll); navSkeletonPoll = 0; }
            hideNavigationSkeleton();
        };
        const check = () => {
            // Guard dialog (Leave/Stay) means navigation was paused:
            // never keep the skeleton over it.
            if (document.querySelector('[role="alertdialog"],[data-tni-leave-dialog]')) { done(); return; }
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
            // Hand off once Blazor's own skeleton is rendered (busy),
            // or the target page is current and no longer busy.
            if (busy || (arrived && !busy && pathChanged)) done();
        };
        const observer = new MutationObserver(check);
        observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['aria-busy'] });
        // pushState after the DOM swap fires no mutation, so an
        // arrival whose renders batched before the URL updated was
        // missed by the observer alone. Poll the same check until
        // hand-off; done() clears it.
        navSkeletonPoll = window.setInterval(check, 100);
        navSkeletonTimer = window.setTimeout(done, 6000);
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
            if (url.pathname === window.location.pathname) return null; // query/hash only
            if (url.pathname.startsWith('/auth/')) return null;
            if (isClaimLink(event.target)) return null; // claim overlay owns it
            return url.pathname;
        }
        const backForward = event.target?.closest?.('button[aria-label="Go back to previous page"],button[aria-label="Go forward to next page"]');
        if (backForward && !backForward.disabled) return '';
        return null;
    }
    // Optimistic sidebar active state: the server active item only
    // updates after the SignalR LocationChanging round-trip (Admin)
    // or the router swap (employee), so the clicked item lagged
    // behind the click. Mark it active synchronously; the layout
    // re-render (target path / current URI) then confirms the same
    // state, and a guard-cancelled navigation re-renders the old
    // active item over this.
    function markSidebarActive(link) {
        const nav = link.closest('aside nav, aside[data-admin-nav], nav[data-admin-nav]');
        if (!nav) return;
        const activeClasses = ['bg-blue-600', 'font-semibold', 'shadow-lg', 'shadow-blue-950/20', 'tni-sidebar-link-active'];
        // Active-both root cause: only the clicked nav copy was
        // updated, so the other desktop/mobile copy kept the
        // previous item active during the transition. Clear every
        // sidebar copy and mark the matching href in each, so all
        // copies agree on the single active item.
        const href = link.getAttribute('href');
        document.querySelectorAll('aside nav a[href], nav[data-admin-nav] a[href]').forEach(item => {
            const isTarget = item === link
                || (href !== null && item.getAttribute('href') === href);
            item.classList.remove(...activeClasses);
            item.removeAttribute('aria-current');
            if (isTarget) {
                item.classList.remove('font-medium', 'text-slate-200');
                item.classList.add(...activeClasses);
                item.setAttribute('aria-current', 'page');
            } else {
                item.classList.add('font-medium', 'text-slate-200');
            }
        });
    }
    document.addEventListener('click', event => {
        if (event.defaultPrevented || event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) return;
        const target = navigationTargetPath(event);
        if (target !== null) {
            const link = event.target?.closest?.('a[href]');
            if (link) markSidebarActive(link);
            showNavigationSkeleton(target || null);
        }
    }, true);
    // No JS skeleton on search Enter: Enter navigates synchronously
    // in Blazor, and mutating the DOM from a capture-phase keydown
    // during that navigation is an unnecessary race. The layout
    // skeleton covers the transition.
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
        historyStateFor,
        setDocumentTitle,
        keepCaretAtEnd,
        userTimeZone,
        inputValue,
        inputValues,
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
        notificationSound
    };
})();
