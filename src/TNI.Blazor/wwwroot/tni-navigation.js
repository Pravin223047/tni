window.tniNavigation = (() => {
    let previousFocus = null;
    let activeDrawer = null;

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

    function bindChatComposer(textarea) {
        if (!textarea || textarea.dataset.tniKeyboardBound === 'true') return;
        textarea.dataset.tniKeyboardBound = 'true';
        textarea.addEventListener('keydown', event => {
            if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
                event.preventDefault();
                textarea.closest('form')?.requestSubmit();
            }
        });
    }

    function scrollToBottom(element) {
        if (!element) return;
        const reduceMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
        element.scrollTo({ top: element.scrollHeight, behavior: reduceMotion ? 'auto' : 'smooth' });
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

    return { focusDrawer, focusTrigger, focusElement, copyText, bindChatComposer, scrollToBottom };
})();
