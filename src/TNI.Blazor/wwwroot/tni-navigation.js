window.tniNavigation = (() => {
    let previousFocus = null;
    let activeDrawer = null;
    const scrollRuns = new WeakMap();
    const focusTrapBindings = new WeakMap();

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
        unbindPanelFocusTrap
    };
})();
