// Camera hardware controls for the live scanner: which of torch / zoom / focus a camera track exposes
// (MediaStreamTrack.getCapabilities, absent on iOS Safari and Firefox), the constraints that set them, and
// the scanner's per-browser settings. Pure so the capability parsing can be unit-tested; none of these
// fields are in the standard DOM typings, so they're read defensively.

export interface Range {
  min: number;
  max: number;
  step: number;
}

/** The controls to show for a camera: only what it actually supports. */
export interface CameraControls {
  torch: boolean;
  zoom: Range | null;
  /** Continuous autofocus can be switched on. */
  autoFocus: boolean;
  /** Manual focus distance, when the camera exposes it (and a manual focus mode to use it in). */
  focusDistance: Range | null;
}

export const NO_CONTROLS: CameraControls = { torch: false, zoom: null, autoFocus: false, focusDistance: null };

function range(value: unknown): Range | null {
  if (!value || typeof value !== 'object') return null;
  const { min, max, step } = value as Record<string, unknown>;
  if (typeof min !== 'number' || typeof max !== 'number' || !(max > min)) return null;
  return { min, max, step: typeof step === 'number' && step > 0 ? step : (max - min) / 100 };
}

/** Read a track's capabilities (whatever `getCapabilities()` returned, or undefined where it's missing). */
export function readControls(caps: unknown): CameraControls {
  if (!caps || typeof caps !== 'object') return NO_CONTROLS;
  const c = caps as Record<string, unknown>;
  const torch = c.torch === true || (Array.isArray(c.torch) && c.torch.includes(true));
  const modes = Array.isArray(c.focusMode) ? (c.focusMode as unknown[]) : [];
  const autoFocus = modes.includes('continuous');
  const manual = modes.includes('manual');
  return {
    torch,
    zoom: range(c.zoom),
    autoFocus,
    focusDistance: manual ? range(c.focusDistance) : null,
  };
}

/** Constraint sets (for `applyConstraints({ advanced: [...] })`) for each control. */
// (Image Capture constraints aren't in the DOM typings, hence the casts.)
export const torchConstraint = (on: boolean) => ({ torch: on }) as unknown as MediaTrackConstraintSet;
export const zoomConstraint = (zoom: number) => ({ zoom }) as unknown as MediaTrackConstraintSet;
export const focusConstraint = (distance: number | null) =>
  (distance === null
    ? { focusMode: 'continuous' }
    : { focusMode: 'manual', focusDistance: distance }) as unknown as MediaTrackConstraintSet;

/** Keep a value on a control's range and step grid. */
export function snap(value: number, r: Range): number {
  const stepped = r.min + Math.round((value - r.min) / r.step) * r.step;
  return Math.min(r.max, Math.max(r.min, Number(stepped.toFixed(6))));
}

// --- Per-browser scanner settings. These belong to the device the camera is on (a phone on a stand, a
// desk webcam), not the signed-in user, so they live in localStorage like the camera choice itself.

export interface WebcamSettings {
  /** Capture by itself once a card holds still, sharp and glare-free; off = only on "Capture now". */
  auto: boolean;
  /** Every card in view becomes its own scan. */
  multi: boolean;
  /** Find the card's edges, straighten and crop to them; off = crop to the on-screen guide. */
  findEdges: boolean;
  /** Take the final picture as a full-resolution still (ImageCapture.takePhoto) where the browser can. */
  stills: boolean;
  /** Shutter sound + vibration on each capture. */
  feedback: boolean;
}

export const DEFAULT_SETTINGS: WebcamSettings = { auto: true, multi: false, findEdges: true, stills: true, feedback: true };

const KEY_PREFIX = 'omnicard.webcam.';
const DEVICE_KEY = `${KEY_PREFIX}device`;
const ZOOM_KEY = `${KEY_PREFIX}zoom`;

type Store = Pick<Storage, 'getItem' | 'setItem'>;

function storage(): Store | null {
  try {
    return typeof localStorage === 'undefined' ? null : localStorage;
  } catch {
    return null; // Storage blocked (privacy mode): settings just don't persist.
  }
}

export function loadSettings(store: Store | null = storage()): WebcamSettings {
  const out = { ...DEFAULT_SETTINGS };
  if (!store) return out;
  for (const key of Object.keys(out) as (keyof WebcamSettings)[]) {
    try {
      const v = store.getItem(KEY_PREFIX + key);
      if (v === 'true' || v === 'false') out[key] = v === 'true';
    } catch {
      // Keep the default.
    }
  }
  return out;
}

export function saveSetting<K extends keyof WebcamSettings>(key: K, value: WebcamSettings[K], store: Store | null = storage()) {
  try {
    store?.setItem(KEY_PREFIX + key, String(value));
  } catch {
    // Per-browser convenience only.
  }
}

/** The camera last chosen in this browser ('' = none yet: start with the rear camera). */
export function loadDeviceId(store: Store | null = storage()): string {
  try {
    return store?.getItem(DEVICE_KEY) ?? '';
  } catch {
    return '';
  }
}

export function saveDeviceId(id: string, store: Store | null = storage()) {
  try {
    store?.setItem(DEVICE_KEY, id);
  } catch {
    // Per-browser convenience only.
  }
}

/** Zoom remembered per camera, so a phone on a stand comes back framed the same way. */
export function loadZoom(deviceId: string, store: Store | null = storage()): number | null {
  try {
    const all = JSON.parse(store?.getItem(ZOOM_KEY) ?? '{}') as Record<string, unknown>;
    const v = all[deviceId];
    return typeof v === 'number' && Number.isFinite(v) ? v : null;
  } catch {
    return null;
  }
}

export function saveZoom(deviceId: string, zoom: number, store: Store | null = storage()) {
  if (!deviceId) return;
  try {
    const all = JSON.parse(store?.getItem(ZOOM_KEY) ?? '{}') as Record<string, unknown>;
    all[deviceId] = zoom;
    store?.setItem(ZOOM_KEY, JSON.stringify(all));
  } catch {
    // Per-browser convenience only.
  }
}

/** Why the camera can't be used at all here, before asking for it: browsers only offer getUserMedia on a
 *  secure origin (https, or localhost). Null when it can be tried. */
export function cameraBlocker(env: { isSecureContext: boolean; hasMediaDevices: boolean }): 'insecure' | 'unsupported' | null {
  if (!env.isSecureContext) return 'insecure';
  if (!env.hasMediaDevices) return 'unsupported';
  return null;
}
