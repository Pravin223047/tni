(() => {
    let activeDialog = null;
    let previousFocus = null;
    let keydownHandler = null;
    let focusinHandler = null;
    let dotNetReference = null;

    const focusableSelector = [
        'a[href]',
        'area[href]',
        'button:not([disabled])',
        'input:not([disabled]):not([type="hidden"])',
        'select:not([disabled])',
        'textarea:not([disabled])',
        '[tabindex]:not([tabindex="-1"])'
    ].join(',');

    function getFocusableElements() {
        if (!activeDialog) return [];
        return Array.from(activeDialog.querySelectorAll(focusableSelector))
            .filter(element => element.getClientRects().length > 0 && !element.hasAttribute('inert'));
    }

    window.tniDialogFocus = {
        activate(dialog, reference) {
            if (!dialog) return;
            if (activeDialog === dialog) {
                dotNetReference = reference;
                return;
            }

            this.deactivate();
            activeDialog = dialog;
            dotNetReference = reference;
            previousFocus = document.activeElement instanceof HTMLElement
                ? document.activeElement
                : null;

            keydownHandler = event => {
                if (!activeDialog) return;

                if (event.key === 'Escape') {
                    event.preventDefault();
                    event.stopPropagation();
                    if (dotNetReference) {
                        dotNetReference.invokeMethodAsync('CloseFromKeyboardAsync').catch(() => {});
                    }
                    return;
                }

                if (event.key !== 'Tab') return;
                const focusable = getFocusableElements();

                if (focusable.length === 0) {
                    event.preventDefault();
                    activeDialog.focus();
                    return;
                }

                const first = focusable[0];
                const last = focusable[focusable.length - 1];
                if (event.shiftKey && (document.activeElement === first || !activeDialog.contains(document.activeElement))) {
                    event.preventDefault();
                    last.focus();
                } else if (!event.shiftKey && (document.activeElement === last || !activeDialog.contains(document.activeElement))) {
                    event.preventDefault();
                    first.focus();
                }
            };

            focusinHandler = event => {
                if (activeDialog && !activeDialog.contains(event.target)) {
                    const first = getFocusableElements()[0];
                    (first || activeDialog).focus();
                }
            };

            // Capture at document level so Escape still closes the dialog if focus moves
            // to a descendant that does not bubble keyboard events as expected.
            document.addEventListener('keydown', keydownHandler, true);
            document.addEventListener('focusin', focusinHandler, true);

            const firstFocusable = getFocusableElements()[0];
            (firstFocusable || activeDialog).focus();
        },

        deactivate() {
            if (keydownHandler) document.removeEventListener('keydown', keydownHandler, true);
            if (focusinHandler) document.removeEventListener('focusin', focusinHandler, true);

            activeDialog = null;
            keydownHandler = null;
            focusinHandler = null;
            dotNetReference = null;

            if (previousFocus?.isConnected) previousFocus.focus();
            previousFocus = null;
        }
    };
})();
