(() => {
    const dialogs = new Map();
    const isolated = new Set();
    let active;
    let sequence = 0;

    // The shared sprite viewer mounts beside the main tracker. Only the top dialog
    // can own isolation, otherwise its host may still be inert from the graph.
    function activate(state) {
        active = state;
        const siblings = new Set();
        for (let node = state?.root; node && node !== document.body; node = node.parentElement) {
            for (const sibling of node.parentElement.children) {
                if (sibling !== node && !sibling.matches('dialog[data-startup-preparation], script, style, link'))
                    siblings.add(sibling);
            }
        }
        for (const element of isolated) {
            if (siblings.has(element)) continue;
            element.inert = false;
            isolated.delete(element);
        }
        for (const element of siblings) {
            if (element.inert) continue;
            element.inert = true;
            isolated.add(element);
        }
    }

    window.ironmonDialog = {
        attach(root) {
            const dialog = root?.isConnected && root.querySelector('[role="dialog"]');
            if (!dialog) return 0;
            const previous = document.activeElement;
            dialog.tabIndex = -1;
            const controls = () => [...dialog.querySelectorAll('button:not(:disabled), a[href], input:not(:disabled), select:not(:disabled), textarea:not(:disabled), summary, [tabindex="0"]')].filter(e => e.getClientRects().length && !e.closest('[inert]'));
            const focus = () => {
                const items = controls();
                const initial = items.find(element => element.hasAttribute('data-initial-focus'));
                (initial || items[0] || dialog).focus({ preventScroll: true });
            };
            const keydown = event => {
                if (event.key !== 'Tab' || active?.root !== root) return;
                const items = controls();
                const first = items[0] || dialog;
                const last = items.at(-1) || dialog;
                if (event.shiftKey && (document.activeElement === first || document.activeElement === dialog)) {
                    event.preventDefault(); last.focus();
                } else if (!event.shiftKey && (document.activeElement === last || !items.length)) {
                    event.preventDefault(); first.focus();
                }
            };
            root.addEventListener('keydown', keydown);
            const observer = new MutationObserver(() => {
                if (active?.root === root && dialog.isConnected && document.activeElement === document.body)
                    focus();
            });
            observer.observe(dialog, { childList: true, subtree: true });
            const handle = ++sequence;
            const state = { root, keydown, previous, observer, focus };
            dialogs.set(handle, state);
            activate(state);
            focus();
            return handle;
        },
        detach(handle) {
            const state = dialogs.get(handle);
            if (!state) return;
            state.root.removeEventListener('keydown', state.keydown);
            state.observer.disconnect();
            dialogs.delete(handle);
            if (state !== active) {
                for (const remaining of dialogs.values()) {
                    if (state.root.contains(remaining.previous)) remaining.previous = state.previous;
                }
                return;
            }
            activate([...dialogs.values()].findLast(entry => entry.root.isConnected));
            if (state.previous?.isConnected) state.previous.focus({ preventScroll: true });
            if (document.activeElement === document.body) active?.focus();
        }
    };
})();

window.ironmonStartup = {
    show(dialog) {
        if (!dialog?.isConnected) return;
        if (typeof ironmonHideSettingHelp === 'function') ironmonHideSettingHelp();
        dialog.inert = false;
        dialog.oncancel = event => event.preventDefault();
        if (!dialog.open) dialog.showModal();
    },
    close(dialog) {
        if (dialog?.open) dialog.close();
    }
};

window.ironmonSearch = {
    initialize(input) {
        input.addEventListener('keydown', event => {
            if (['ArrowDown', 'ArrowUp', 'Enter'].includes(event.key)) event.preventDefault();
        });
    },
    scrollActive(input) {
        const option = document.getElementById(input.getAttribute('aria-activedescendant'));
        option?.scrollIntoView({ block: 'nearest' });
    }
};
