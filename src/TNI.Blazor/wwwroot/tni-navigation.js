window.tniNavigation = (() => {
    let previousFocus = null;
    let activeDrawer = null;
    const scrollRuns = new WeakMap();
    const focusTrapBindings = new WeakMap();


    let footerDockController = null;

    function unbindFooterDock() {
        if (!footerDockController) return;
        footerDockController.cleanup();
        footerDockController = null;
    }

    function bindFooterDock() {
        unbindFooterDock();

        const launcher = document.getElementById('tni-saarthi-launcher');
        const tooltip = document.getElementById('tni-saarthi-launcher-tooltip');
        if (!launcher) return;

        const reducedMotion = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches === true;
        let copyrightNode = null;
        const copyrightOriginalStyles = new Map();
        const restoreCopyrightNode = node => {
            if (!node) return;
            const original = copyrightOriginalStyles.get(node);
            if (!original) return;
            node.style.transform = original.transform;
            node.style.transition = original.transition;
            node.removeAttribute('data-saarthi-expanded');
        };
        const getCurrentCopyrightNode = () => {
            const nextNode = document.getElementById('tni-footer-copyright');
            if (nextNode !== copyrightNode) {
                restoreCopyrightNode(copyrightNode);
                copyrightNode = nextNode;
                if (copyrightNode && !copyrightOriginalStyles.has(copyrightNode)) {
                    copyrightOriginalStyles.set(copyrightNode, {
                        transform: copyrightNode.style.transform,
                        transition: copyrightNode.style.transition
                    });
                }
            }
            return copyrightNode;
        };
        const setCopyrightExpanded = expanded => {
            const copyright = getCurrentCopyrightNode();
            if (!copyright) return;
            const original = copyrightOriginalStyles.get(copyright);
            const offset = window.innerWidth <= 480 ? 44 : window.innerWidth <= 900 ? 84 : 128;
            copyright.style.transition = reducedMotion ? 'none' : 'transform 240ms cubic-bezier(.2,.8,.2,1)';
            copyright.style.transform = expanded ? `translate3d(-${offset}px,0,0)` : (original?.transform ?? '');
            copyright.toggleAttribute('data-saarthi-expanded', expanded);
        };
        const handleLauncherEnter = () => setCopyrightExpanded(true);
        const handleLauncherLeave = () => setCopyrightExpanded(false);
        const handleLauncherFocus = () => setCopyrightExpanded(true);
        const handleLauncherBlur = () => setCopyrightExpanded(false);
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
        const originalTransitionProperty = launcher.style.transitionProperty;
        const originalTransitionDuration = launcher.style.transitionDuration;
        const originalTransitionTimingFunction = launcher.style.transitionTimingFunction;

        const clearTransform = () => {
            launcher.style.transform = '';
            launcher.style.transitionProperty = 'width,border-radius,transform';
            launcher.style.transitionDuration = reducedMotion ? '0ms' : '200ms';
            launcher.style.transitionTimingFunction = 'cubic-bezier(.4,0,.2,1)';
            if (tooltip) tooltip.style.transform = '';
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

            const deltaX = dockRect.left + dockRect.width / 2 - (launcherRect.left + launcherRect.width / 2);
            const deltaY = dockRect.top + dockRect.height / 2 - (launcherRect.top + launcherRect.height / 2);
            launcher.style.transitionProperty = 'width,border-radius,transform';
            launcher.style.transitionDuration = reducedMotion || launcher.hasAttribute('data-footer-docked') ? '0ms' : '320ms';
            launcher.style.transitionTimingFunction = 'cubic-bezier(.2,.8,.2,1)';
            launcher.style.transform = `translate3d(${deltaX}px, ${deltaY}px, 0)`;
            launcher.setAttribute('data-footer-docked', 'true');
            if (inner) {
                inner.classList.remove('bg-white');
                inner.classList.add('bg-blue-50');
            }

            if (tooltip) {
                const tooltipRect = measureBaseRect(tooltip);
                if (tooltipRect) {
                    const tooltipX = dockRect.left + dockRect.width / 2 - (tooltipRect.left + tooltipRect.width / 2);
                    const tooltipY = dockRect.top - 10 - (tooltipRect.top + tooltipRect.height);
                    tooltip.style.transform = `translate3d(${tooltipX}px, ${tooltipY}px, 0)`;
                }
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
                }, { root: null, threshold: [0, 0.01, 0.1] });
                intersectionObserver.observe(dock);
            } else {
                refreshDockVisibility();
            }
        };

        const syncLauncherExpandedState = () => {
            setCopyrightExpanded(
                launcher.classList.contains('w-44') ||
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
            }
        };
    }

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
            element.focus();
        }
    }

    function focusTrigger(trigger) {
        if (activeDrawer) activeDrawer.removeEventListener('keydown', trapFocus);
        activeDrawer = null;
        if (trigger && trigger.isConnected) trigger.focus();
        else if (previousFocus && previousFocus.isConnected) previousFocus.focus();
        previousFocus = null;
    }

    return {
        focusDrawer,
        focusTrigger,
        focusElement,
        copyText,
        bindChatComposer,
        scrollToBottom,
        bindPanelFocusTrap,
        unbindPanelFocusTrap,
        bindFooterDock,
        unbindFooterDock
    };
})();
