(() => {
    let activeDialog = null;
    let previousFocus = null;
    let keydownHandler = null;

    const focusableSelector = [
        'a[href]',
        'area[href]',
        'button:not([disabled])',
        'input:not([disabled]):not([type="hidden"])',
        'select:not([disabled])',
        'textarea:not([disabled])',
        '[tabindex]:not([tabindex="-1"])'
    ].join(',');

    window.tniDialogFocus = {
        activate(dialog) {
            if (!dialog || activeDialog === dialog) return;
            this.deactivate();
            activeDialog = dialog;
            previousFocus = document.activeElement instanceof HTMLElement
                ? document.activeElement
                : null;

            keydownHandler = event => {
                if (event.key !== 'Tab') return;
                const focusable = Array.from(activeDialog.querySelectorAll(focusableSelector))
                    .filter(element => element.getClientRects().length > 0);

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

            activeDialog.addEventListener('keydown', keydownHandler);
            const firstFocusable = activeDialog.querySelector(focusableSelector);
            if (firstFocusable instanceof HTMLElement) firstFocusable.focus();
            else activeDialog.focus();
        },

        deactivate() {
            if (activeDialog && keydownHandler) {
                activeDialog.removeEventListener('keydown', keydownHandler);
            }
            activeDialog = null;
            keydownHandler = null;
            if (previousFocus?.isConnected) previousFocus.focus();
            previousFocus = null;
        }
    };
})();
