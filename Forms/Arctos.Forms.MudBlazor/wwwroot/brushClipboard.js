// Browser-only adapter. Clipboard access starts in the native user event, before
// any Blazor Server round trip. The shared C# policy validates every pasted value.
export function create(root, callback) {
    const events = new AbortController();
    let disposed = false, busy = false;
    const notify = (method, text) => disposed ? Promise.resolve() : callback.invokeMethodAsync(method, text);
    const editable = target => target.closest('input,textarea,select,[contenteditable]:not([contenteditable="false"]),[role="textbox"]');
    async function perform(action) {
        if (disposed || busy) return;
        busy = true;
        try {
            if (action === 'copy' && root.dataset.copyError) {
                await notify('ClipboardMessage', root.dataset.copyError); return;
            }
            if (action === 'paste' && root.dataset.canPaste !== 'true') {
                await notify('ClipboardMessage', 'This brush input is read-only or disabled.'); return;
            }
            if (!globalThis.isSecureContext || !navigator.clipboard) {
                await notify('ClipboardMessage', 'Clipboard access requires HTTPS or localhost and browser permission.'); return;
            }
            if (action === 'copy') {
                await navigator.clipboard.writeText(root.dataset.copyText);
                await notify('ClipboardMessage', 'Brush copied.');
            } else {
                const text = await navigator.clipboard.readText();
                await notify('ClipboardPaste', text);
            }
        } catch (error) {
            // Do not expose clipboard contents, browser internals, or unhandled rejections.
            const message = error?.name === 'NotAllowedError' || error?.name === 'SecurityError'
                ? 'Clipboard access was denied. Allow clipboard access for this site and try again.'
                : 'Clipboard access failed. Keep this page focused and try again.';
            try { await notify('ClipboardMessage', message); } catch { /* Disconnected circuit. */ }
        } finally { busy = false; }
    }
    root.addEventListener('keydown', e => {
        if (root.dataset.brushClipboard !== 'compact' || editable(e.target) ||
            e.target !== root.querySelector('button') || e.target.disabled ||
            !(e.ctrlKey || e.metaKey) || e.altKey || e.shiftKey) return;
        const key = e.key.toLowerCase();
        if (key !== 'c' && key !== 'v') return;
        e.preventDefault(); e.stopPropagation();
        if (!e.repeat) void perform(key === 'c' ? 'copy' : 'paste');
    }, { signal: events.signal });
    root.addEventListener('click', e => {
        if (editable(e.target)) return;
        const button = e.target.closest('button[data-brush-copy],button[data-brush-paste]');
        if (!button || !root.contains(button) || button.disabled) return;
        e.preventDefault(); e.stopPropagation();
        void perform(button.hasAttribute('data-brush-copy') ? 'copy' : 'paste');
    }, { signal: events.signal });
    return { dispose() { disposed = true; events.abort(); } };
}
