import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
// Dependency-free runner, including older Node versions without node:test.
const source = await readFile(new URL('../Arctos.Forms.MudBlazor/wwwroot/brushClipboard.js', import.meta.url), 'utf8');
const { create } = await import(`data:text/javascript;base64,${Buffer.from(source).toString('base64')}`);
const tests = [];
const test = (name, run) => tests.push({ name, run });

const flush = () => new Promise(resolve => setImmediate(resolve));
function fixture({ compact = true, denied = false, secure = true } = {}) {
    const calls = [], writes = [];
    let reads = 0;
    Object.defineProperty(globalThis, 'isSecureContext', { configurable: true, value: secure });
    Object.defineProperty(globalThis, 'navigator', { configurable: true, value: { clipboard: {
        writeText: async text => { if (denied) throw { name: 'NotAllowedError' }; writes.push(text); },
        readText: async () => { reads++; if (denied) throw { name: 'NotAllowedError' }; return '@Surface'; }
    } } });
    const root = new EventTarget();
    root.dataset = { brushClipboard: compact ? 'compact' : 'actions', copyText: '#12345678', copyError: '', canPaste: 'true' };
    const button = { disabled: false, closest: () => null };
    root.querySelector = () => button;
    root.contains = () => true;
    const adapter = create(root, { invokeMethodAsync: async (method, text) => { calls.push([method, text]); } });
    function key(key, target = button, extra = {}) {
        const event = new Event('keydown', { cancelable: true });
        Object.defineProperties(event, Object.fromEntries(Object.entries({ target, key, ctrlKey: true, ...extra }).map(([name, value]) => [name, { value }])));
        root.dispatchEvent(event); return event;
    }
    function click(copy) {
        const target = { disabled: false, hasAttribute: () => copy,
            closest: selector => selector.startsWith('button') ? target : null };
        const event = new Event('click', { cancelable: true });
        Object.defineProperty(event, 'target', { value: target });
        root.dispatchEvent(event); return event;
    }
    return { root, adapter, calls, writes, key, click, reads: () => reads };
}

test('compact Copy invokes browser clipboard in the key event before a server callback', async () => {
    const f = fixture();
    assert.equal(f.key('c').defaultPrevented, true);
    assert.deepEqual(f.writes, ['#12345678']);
    assert.deepEqual(f.calls, []);
    await flush(); assert.deepEqual(f.calls, [['ClipboardMessage', 'Brush copied.']]);
    f.adapter.dispose();
});
test('compact Paste forwards text unchanged for shared validation', async () => {
    const f = fixture();
    assert.equal(f.key('v').defaultPrevented, true);
    assert.equal(f.reads(), 1);
    await flush(); assert.deepEqual(f.calls, [['ClipboardPaste', '@Surface']]);
    f.adapter.dispose();
});
test('editable descendants retain native text shortcuts', async () => {
    const f = fixture();
    for (const kind of ['hex', 'rgb', 'hsv', 'hsl', 'coordinate', 'textarea', 'contenteditable']) {
        const target = { kind, closest: () => ({}) };
        assert.equal(f.key('c', target).defaultPrevented, false);
        assert.equal(f.key('v', target).defaultPrevented, false);
    }
    await flush(); assert.deepEqual(f.writes, []); assert.equal(f.reads(), 0);
    f.adapter.dispose();
});
test('noncompact scope never takes over Ctrl+C/V; explicit actions still work', async () => {
    const f = fixture({ compact: false });
    assert.equal(f.key('c').defaultPrevented, false);
    f.click(true); assert.deepEqual(f.writes, ['#12345678']);
    await flush(); f.click(false); await flush();
    assert.ok(f.calls.some(([method]) => method === 'ClipboardPaste'));
    f.adapter.dispose();
});
test('invalid draft does not overwrite clipboard', async () => {
    const f = fixture(); f.root.dataset.copyError = 'Invalid draft';
    f.key('c'); await flush(); assert.deepEqual(f.writes, []);
    assert.deepEqual(f.calls, [['ClipboardMessage', 'Invalid draft']]);
    f.adapter.dispose();
});
test('browser denial is reported without applying a paste', async () => {
    const f = fixture({ denied: true }); f.key('v'); await flush();
    assert.equal(f.calls.length, 1);
    assert.equal(f.calls[0][0], 'ClipboardMessage'); assert.match(f.calls[0][1], /denied/);
    f.adapter.dispose();
});
test('insecure context is reported without accessing clipboard', async () => {
    const f = fixture({ secure: false }); f.key('v'); await flush();
    assert.equal(f.reads(), 0); assert.match(f.calls[0][1], /HTTPS/);
    f.adapter.dispose();
});
test('read-only paste does not access browser clipboard', async () => {
    const f = fixture(); f.root.dataset.canPaste = 'false'; f.key('v'); await flush();
    assert.equal(f.reads(), 0); assert.match(f.calls[0][1], /read-only/);
    f.adapter.dispose();
});
test('disposing removes listeners and suppresses late paste callbacks', async () => {
    const f = fixture(); f.key('v'); f.adapter.dispose(); await flush();
    assert.deepEqual(f.calls, []);
    assert.equal(f.key('c').defaultPrevented, false); assert.deepEqual(f.writes, []);
});

let failures = 0;
for (const { name, run } of tests) {
    try { await run(); console.log(`PASS ${name}`); }
    catch (error) { failures++; console.error(`FAIL ${name}`, error); }
}
console.log(`${tests.length - failures}/${tests.length} browser-adapter tests passed.`);
process.exitCode = failures ? 1 : 0;
