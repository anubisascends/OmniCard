import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  cameraBlocker,
  DEFAULT_SETTINGS,
  focusConstraint,
  loadDeviceId,
  loadSettings,
  loadZoom,
  NO_CONTROLS,
  readControls,
  saveDeviceId,
  saveSetting,
  saveZoom,
  snap,
} from '../src/utils/cameraControls.ts';

function memoryStore() {
  const data = new Map<string, string>();
  return {
    getItem: (k: string) => data.get(k) ?? null,
    setItem: (k: string, v: string) => void data.set(k, v),
    data,
  };
}

test('an Android rear camera exposes torch, zoom and both focus modes', () => {
  const c = readControls({
    torch: true,
    zoom: { min: 1, max: 8, step: 0.1 },
    focusMode: ['manual', 'single-shot', 'continuous'],
    focusDistance: { min: 0.1, max: 10, step: 0.01 },
  });
  assert.equal(c.torch, true);
  assert.deepEqual(c.zoom, { min: 1, max: 8, step: 0.1 });
  assert.equal(c.autoFocus, true);
  assert.deepEqual(c.focusDistance, { min: 0.1, max: 10, step: 0.01 });
});

test('controls the camera lacks stay hidden', () => {
  // A desk webcam: continuous focus only, no torch, a degenerate zoom range.
  const c = readControls({ focusMode: ['continuous'], zoom: { min: 1, max: 1, step: 1 }, focusDistance: { min: 0, max: 1 } });
  assert.equal(c.torch, false);
  assert.equal(c.zoom, null);
  assert.equal(c.autoFocus, true);
  assert.equal(c.focusDistance, null, 'no manual mode, so no focus slider');
});

test('no getCapabilities (iOS Safari, Firefox) means no controls', () => {
  assert.deepEqual(readControls(undefined), NO_CONTROLS);
  assert.deepEqual(readControls('nonsense'), NO_CONTROLS);
});

test('a torch reported as a list of supported values counts', () => {
  assert.equal(readControls({ torch: [false, true] }).torch, true);
  assert.equal(readControls({ torch: [false] }).torch, false);
});

test('a zoom range without a step gets one', () => {
  assert.deepEqual(readControls({ zoom: { min: 1, max: 5 } }).zoom, { min: 1, max: 5, step: 0.04 });
});

test('snap keeps a value on the range and step grid', () => {
  const r = { min: 1, max: 8, step: 0.5 };
  assert.equal(snap(3.3, r), 3.5);
  assert.equal(snap(0, r), 1);
  assert.equal(snap(99, r), 8);
});

test('focus constraints switch between continuous and manual', () => {
  assert.deepEqual(focusConstraint(null), { focusMode: 'continuous' });
  assert.deepEqual(focusConstraint(0.3), { focusMode: 'manual', focusDistance: 0.3 });
});

test('settings default on, except multiple cards, and round-trip', () => {
  const store = memoryStore();
  assert.deepEqual(loadSettings(store), DEFAULT_SETTINGS);
  assert.equal(DEFAULT_SETTINGS.multi, false);
  saveSetting('auto', false, store);
  saveSetting('multi', true, store);
  assert.deepEqual(loadSettings(store), { ...DEFAULT_SETTINGS, auto: false, multi: true });
  // The Multiple cards switch keeps the key it always had.
  assert.equal(store.data.get('omnicard.webcam.multi'), 'true');
});

test('a garbled stored setting falls back to its default', () => {
  const store = memoryStore();
  store.setItem('omnicard.webcam.stills', 'maybe');
  assert.equal(loadSettings(store).stills, true);
});

test('settings survive blocked storage', () => {
  const blocked = {
    getItem: () => {
      throw new Error('denied');
    },
    setItem: () => {
      throw new Error('denied');
    },
  };
  assert.deepEqual(loadSettings(blocked), DEFAULT_SETTINGS);
  assert.doesNotThrow(() => saveSetting('auto', false, blocked));
  assert.equal(loadDeviceId(blocked), '');
  assert.equal(loadZoom('cam', blocked), null);
  assert.equal(loadSettings(null).auto, true);
});

test('the chosen camera and its zoom are remembered', () => {
  const store = memoryStore();
  assert.equal(loadDeviceId(store), '');
  saveDeviceId('rear-macro', store);
  assert.equal(loadDeviceId(store), 'rear-macro');
  saveZoom('rear-macro', 2.5, store);
  saveZoom('front', 1, store);
  assert.equal(loadZoom('rear-macro', store), 2.5);
  assert.equal(loadZoom('front', store), 1);
  assert.equal(loadZoom('other', store), null);
  saveZoom('', 3, store);
  assert.equal(loadZoom('', store), null, 'no device id, nothing saved');
});

test('the camera is blocked on an insecure origin before anything else', () => {
  assert.equal(cameraBlocker({ isSecureContext: false, hasMediaDevices: false }), 'insecure');
  assert.equal(cameraBlocker({ isSecureContext: true, hasMediaDevices: false }), 'unsupported');
  assert.equal(cameraBlocker({ isSecureContext: true, hasMediaDevices: true }), null);
});
