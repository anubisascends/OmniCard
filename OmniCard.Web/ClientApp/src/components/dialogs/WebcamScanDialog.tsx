import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  MenuItem,
  Slider,
  Stack,
  Switch,
  Tooltip,
  Typography,
  useMediaQuery,
  useTheme,
} from '@mui/material';
import CameraAltIcon from '@mui/icons-material/CameraAlt';
import CheckCircleIcon from '@mui/icons-material/CheckCircle';
import ErrorIcon from '@mui/icons-material/Error';
import FlashlightOffIcon from '@mui/icons-material/FlashlightOff';
import FlashlightOnIcon from '@mui/icons-material/FlashlightOn';
import HelpIcon from '@mui/icons-material/Help';
import ZoomInIcon from '@mui/icons-material/ZoomIn';
import CenterFocusStrongIcon from '@mui/icons-material/CenterFocusStrong';
import {
  centroid,
  quadArea,
  scanLayoutFor,
  sigDistance,
  type DetectedCard,
  type Point,
} from '../../utils/cardDetect';
import { cardWidthPx, cropRegion, readRegions, regionsFromStill, type CardRegion } from '../../utils/cardCapture';
import { detectCards, ensureCvReady } from '../../utils/cvWorker';
import {
  identitySimilarity,
  isRepeat,
  meanAbsDiff,
  qualityIssue,
  reticleQuad,
  SAME_CARD_SIMILARITY,
  type QualityIssue,
} from '../../utils/frameQuality';
import {
  cameraBlocker,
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
  torchConstraint,
  zoomConstraint,
  type CameraControls,
  type WebcamSettings,
} from '../../utils/cameraControls';
import { primeShutter, shutterFeedback } from '../../utils/shutterFeedback';
import { SelectField } from '../SelectField';

// --- Tuning constants for the detect → hold steady → capture loop. ---
const DETECT_INTERVAL_MS = 30; // pause between detections; the worker's own detect time sets the real pace.
const DETECT_WIDTH = 720; // downscale frames for detection (fast + small worker transfer); capture is full-res.
const STABLE_MS = 350; // new card(s) must hold still this long before auto-capture...
const STABLE_DRIFT_FRAC = 0.025; // ...staying within 2.5% of frame width of where they settled...
const STABLE_AREA_FRAC = 0.06; // ...and within 6% of their settled size.
const SHARP_WAIT_MS = 1000; // focus never gets back to its best: take what we have after this long.
const GLARE_WAIT_MS = 3000; // glare that won't go away (a foil under a fixed lamp): capture anyway, warning shown.
const SAME_CARD_MOVE_FRAC = 0.08; // a captured card nudged < 8% of frame width is still that card...
const SAME_CARD_AREA_FRAC = 0.3; // ...and its identity still matches (frameQuality.SAME_CARD_SIMILARITY).
const SAME_CARD_SIG_BITS = 14; // the empty guide: a view whose 64-bit signature differs in ≤ 14 bits is still empty.
const FORGET_MS = 500; // a captured card unseen this long has been taken away (the same card can then be re-scanned).
const SMALL_CARD_PX = 500; // a card narrower than this in the full-res frame gets the "move closer" hint.
const STILL_TIMEOUT_MS = 4000; // a takePhoto() that hasn't answered by then won't; the video frame is used.
const GUIDE_FILL = 0.8; // the alignment guide fills 80% of the frame's limiting side.
const MAX_THUMBS = 8;

type Status =
  | 'starting'
  | 'searching'
  | 'learningGuide'
  | 'emptyGuide'
  | 'stabilizing'
  | 'ready'
  | 'captured'
  | 'repeat'
  | 'error';

/** How a capture handed to the scan page is getting on, for the strip at the bottom of the scanner. */
export interface CaptureState {
  status: 'matching' | 'matched' | 'unmatched' | 'error';
  /** The matched card's name, when there is one. */
  name?: string | null;
}

interface Pose {
  c: Point;
  area: number;
}
/** A card already captured and still sitting in view — not captured again until it leaves or changes.
 *  `ident` is the identity AT CAPTURE and never follows later frames: if it did, a new card slid over the
 *  old one would drag it along a little per frame and be taken for the captured card. */
interface Tracked extends Pose {
  ident: number[];
  lastSeen: number;
}

interface Thumb {
  url: string;
  /** The scan page's key for this capture, when it gave one. */
  key?: string;
}

const hasImageCapture = () => typeof window !== 'undefined' && typeof window.ImageCapture === 'function';

function withTimeout<T>(promise: Promise<T>, ms: number): Promise<T> {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('timed out')), ms);
    promise.then(
      (v) => {
        clearTimeout(timer);
        resolve(v);
      },
      (e) => {
        clearTimeout(timer);
        reject(e);
      },
    );
  });
}

/**
 * Live camera card capture (desktop webcam or phone). Opens the chosen camera (remembered per browser),
 * finds cards via opencv.js contour detection (workers/opencv.worker.ts) — or, with **Find card edges** off,
 * uses the on-screen guide as the card — and, when new card(s) hold still, in focus and free of glare,
 * captures them: as a full-resolution still (ImageCapture.takePhoto) where the browser offers one, else the
 * video frame, deskewed into the reference scan layout (utils/cardDetect.scanLayoutFor) and handed to
 * `onCapture` while the view carries on with the next card. A captured card is remembered by position +
 * content, so it isn't captured again while it sits there, but a different card put in its place is. Nor is
 * it auto-captured again when it comes back: a card matching the last capture is turned away with a note
 * to tap the picture to scan it again (identical copies are turned away too — the price of never scanning
 * one card twice by accident).
 * Torch, zoom and focus controls appear for the cameras that support them. **Auto-capture** off leaves
 * capturing to **Capture now** (or Space).
 */
export function WebcamScanDialog({
  open,
  game,
  onCapture,
  captures,
  onClose,
}: {
  open: boolean;
  /** The scan session's game — sets the card size of the scan layout. */
  game: string;
  /** Takes one captured card; may return the key the scan page tracks it by, to report on in `captures`. */
  onCapture: (file: File) => string | void;
  /** Matching progress of the captures, by the keys `onCapture` returned. */
  captures?: Record<string, CaptureState>;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const theme = useTheme();
  const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));
  const touch = useMediaQuery('(pointer: coarse)');
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const overlayRef = useRef<HTMLCanvasElement | null>(null);
  const workRef = useRef<HTMLCanvasElement | null>(null);
  const captureCanvasRef = useRef<HTMLCanvasElement | null>(null);
  const streamRef = useRef<MediaStream | null>(null);
  const imageCaptureRef = useRef<ImageCapture | null>(null);
  const stillBusyRef = useRef(false);

  // Loop/state kept in refs so the detection loop never re-renders per frame.
  const runningRef = useRef(false);
  const trackedRef = useRef<Tracked[]>([]);
  const holdRef = useRef<{ poses: Pose[]; since: number; maxSharp: number } | null>(null);
  const lastCardsRef = useRef<DetectedCard[]>([]);
  /** Identities of the card(s) of the last capture: the same card again isn't auto-captured. */
  const lastCaptureRef = useRef<number[][]>([]);
  /** Cards in the latest frame turned away as the last capture again; tapping the picture captures them. */
  const repeatsRef = useRef<DetectedCard[]>([]);
  /** In guide mode: the guide's content with no card in it, which is never captured by itself. */
  const emptyGuideRef = useRef<number[] | null>(null);
  const captureSeqRef = useRef(0);
  const thumbsRef = useRef<Thumb[]>([]);
  const onCaptureRef = useRef(onCapture);
  onCaptureRef.current = onCapture;
  const gameRef = useRef(game);
  gameRef.current = game;

  const blocker = useMemo(
    () =>
      cameraBlocker({
        isSecureContext: typeof window === 'undefined' || window.isSecureContext,
        hasMediaDevices: typeof navigator !== 'undefined' && !!navigator.mediaDevices?.getUserMedia,
      }),
    [],
  );
  const [devices, setDevices] = useState<MediaDeviceInfo[]>([]);
  const [deviceId, setDeviceId] = useState<string>('');
  const [status, setStatus] = useState<Status>('starting');
  const [issue, setIssue] = useState<QualityIssue>(null);
  const [error, setError] = useState<string | null>(null);
  const [cvReady, setCvReady] = useState(false);
  const [tooSmall, setTooSmall] = useState(false);
  const [capturedCount, setCapturedCount] = useState(0);
  const [thumbs, setThumbs] = useState<Thumb[]>([]);
  const [flash, setFlash] = useState(false);
  const [settings, setSettings] = useState<WebcamSettings>(loadSettings);
  const settingsRef = useRef(settings);
  settingsRef.current = settings;
  const [controls, setControls] = useState<CameraControls>(NO_CONTROLS);
  const [torch, setTorch] = useState(false);
  const torchRef = useRef(torch);
  torchRef.current = torch;
  const [zoom, setZoom] = useState<number | null>(null);
  /** Manual focus distance; null = continuous autofocus. */
  const [focusDistance, setFocusDistance] = useState<number | null>(null);
  const [stillsAvailable, setStillsAvailable] = useState(false);

  /** The alignment guide in work-canvas (detection) coordinates. */
  const guideFor = useCallback((w: number, h: number) => {
    const layout = scanLayoutFor(gameRef.current);
    return reticleQuad(w, h, layout.cardW / layout.cardH, GUIDE_FILL);
  }, []);

  const drawOverlay = useCallback(
    (cards: DetectedCard[], known: Set<DetectedCard>, repeats: Set<DetectedCard>) => {
      const overlay = overlayRef.current;
      const work = workRef.current;
      if (!overlay || !work) return;
      if (overlay.width !== work.width || overlay.height !== work.height) {
        overlay.width = work.width;
        overlay.height = work.height;
      }
      const ctx = overlay.getContext('2d');
      if (!ctx) return;
      ctx.clearRect(0, 0, overlay.width, overlay.height);
      const lineWidth = Math.max(3, overlay.width / 240);
      const trace = (quad: Point[]) => {
        ctx.beginPath();
        ctx.moveTo(quad[0].x, quad[0].y);
        for (let i = 1; i < quad.length; i++) ctx.lineTo(quad[i].x, quad[i].y);
        ctx.closePath();
        ctx.stroke();
      };
      // The alignment guide: where to put a card (and what's cropped when edges aren't being found).
      const guideMode = !settingsRef.current.findEdges;
      if (!guideMode || cards.length === 0) {
        ctx.save();
        ctx.setLineDash([lineWidth * 4, lineWidth * 3]);
        ctx.lineWidth = Math.max(2, lineWidth * 0.6);
        ctx.strokeStyle = 'rgba(255, 255, 255, 0.55)';
        trace(guideFor(overlay.width, overlay.height));
        ctx.restore();
      }
      ctx.lineWidth = lineWidth;
      for (const card of cards) {
        ctx.strokeStyle = known.has(card) ? '#4caf50' : repeats.has(card) ? '#90a4ae' : '#ffb300';
        trace(card.pts);
      }
    },
    [guideFor],
  );

  const emit = useCallback((blob: Blob) => {
    const file = new File([blob], `webcam-${Date.now()}-${captureSeqRef.current++}.jpg`, { type: 'image/jpeg' });
    const key = onCaptureRef.current(file) ?? undefined;
    thumbsRef.current = [{ url: URL.createObjectURL(blob), key }, ...thumbsRef.current];
    // Revoke thumbnails beyond the visible strip.
    while (thumbsRef.current.length > MAX_THUMBS) {
      const old = thumbsRef.current.pop();
      if (old) URL.revokeObjectURL(old.url);
    }
    setThumbs([...thumbsRef.current]);
    setCapturedCount((n) => n + 1);
  }, []);

  /** Swap the video-frame regions for a full-resolution still's where the camera can take one. */
  const fromStill = useCallback(
    async (quads: Point[][], video: { width: number; height: number }, edges: boolean): Promise<CardRegion[] | null> => {
      const ic = imageCaptureRef.current;
      if (!ic || !settingsRef.current.stills || stillBusyRef.current) return null;
      stillBusyRef.current = true;
      try {
        const still = await withTimeout(ic.takePhoto(), STILL_TIMEOUT_MS);
        const regions = await regionsFromStill(still, quads, video, edges);
        return regions && regions.length === quads.length ? regions : null;
      } catch {
        return null; // No still this time (busy camera, unsupported track): the video frame stands.
      } finally {
        stillBusyRef.current = false;
        // Some cameras drop the torch for the still; put it back.
        if (torchRef.current) {
          void streamRef.current
            ?.getVideoTracks()[0]
            ?.applyConstraints({ advanced: [torchConstraint(true)] })
            .catch(() => undefined);
        }
      }
    },
    [],
  );

  /** Capture `cards` (work-canvas coordinates). The video frame's pixels are read synchronously (so the
   *  next frames can't change them); a full-resolution still replaces them when one comes back, and the
   *  crops run in the worker while detection carries on. `edges` = the quads are found card edges (a
   *  still is then searched for the card again), not the guide. `turnedAway` = cards in view left out as
   *  the last capture again: they stay "the last capture", so they're still turned away afterwards. */
  const capture = useCallback(
    (cards: DetectedCard[], edges: boolean, turnedAway: DetectedCard[] = []) => {
      const video = videoRef.current;
      const work = workRef.current;
      if (!video || !work || video.videoWidth === 0 || cards.length === 0) return;
      const vw = video.videoWidth;
      const vh = video.videoHeight;
      const scale = vw / work.width;
      const cap = (captureCanvasRef.current ??= document.createElement('canvas'));
      if (cap.width !== vw || cap.height !== vh) {
        cap.width = vw;
        cap.height = vh;
      }
      const cctx = cap.getContext('2d', { willReadFrequently: true });
      if (!cctx) {
        setError(t('dialogs.webcam.errors.canvasUnavailable'));
        return;
      }
      cctx.drawImage(video, 0, 0, vw, vh);
      const quads = cards.map((card) => card.pts.map((p) => ({ x: p.x * scale, y: p.y * scale })));
      const frameRegions = readRegions(cap, quads);

      // Remember them now so the frames that follow don't capture them again while the crops run. A card
      // captured again ("Capture now" on a card already taken) replaces its old entry rather than adding a
      // second one for the same spot.
      const now = performance.now();
      for (const card of cards) {
        // A guide capture with nothing measured has no content to recognise it by again.
        if (card.ident.length === 0) continue;
        const c = centroid(card.pts);
        trackedRef.current = trackedRef.current.filter(
          (tr) => Math.hypot(c.x - tr.c.x, c.y - tr.c.y) / work.width >= SAME_CARD_MOVE_FRAC,
        );
        trackedRef.current.push({ c, area: quadArea(card.pts), ident: card.ident, lastSeen: now });
      }
      lastCaptureRef.current = [...cards, ...turnedAway].map((card) => card.ident).filter((id) => id.length > 0);
      repeatsRef.current = [];
      setStatus('captured');
      setFlash(true);
      setTimeout(() => setFlash(false), 220);
      if (settingsRef.current.feedback) shutterFeedback();

      void (async () => {
        const regions = (await fromStill(quads, { width: vw, height: vh }, edges)) ?? frameRegions;
        for (const region of regions) {
          try {
            emit(await cropRegion(region, gameRef.current));
          } catch (e) {
            // A single failed crop shouldn't kill the loop — surface it but keep scanning.
            setError((e as Error).message);
          }
        }
      })();
    },
    [emit, fromStill, t],
  );

  // One detection pass. The loop (setTimeout-after-completion) never overlaps passes, and the cadence
  // naturally backs off when a frame takes longer to process.
  const detectOnce = useCallback(async () => {
    const video = videoRef.current;
    const work = workRef.current;
    if (!video || !work || video.readyState < 2 || video.videoWidth === 0) return;
    const { findEdges, multi, auto } = settingsRef.current;

    // Detect on a downscaled copy — cheaper CV and a smaller buffer to ship to the worker.
    const dw = Math.min(DETECT_WIDTH, video.videoWidth);
    const dh = Math.round((video.videoHeight * dw) / video.videoWidth);
    if (work.width !== dw || work.height !== dh) {
      work.width = dw;
      work.height = dh;
    }
    const wctx = work.getContext('2d', { willReadFrequently: true });
    if (!wctx) return;
    wctx.drawImage(video, 0, 0, dw, dh);
    const imgData = wctx.getImageData(0, 0, dw, dh);

    let cards: DetectedCard[] = [];
    try {
      cards = await detectCards(imgData, multi && findEdges, findEdges ? null : guideFor(dw, dh));
    } catch {
      cards = [];
    }
    const now = performance.now();
    const frameW = work.width;
    const previous = lastCardsRef.current;

    // Split what's in view into cards already captured (same spot, same content) and new ones.
    const known = new Set<DetectedCard>();
    const claimed = new Set<Tracked>();
    for (const card of cards) {
      const c = centroid(card.pts);
      const area = quadArea(card.pts);
      const hit = trackedRef.current.find(
        (tr) =>
          !claimed.has(tr) &&
          Math.hypot(c.x - tr.c.x, c.y - tr.c.y) / frameW < SAME_CARD_MOVE_FRAC &&
          Math.abs(area - tr.area) / tr.area < SAME_CARD_AREA_FRAC &&
          identitySimilarity(card.ident, tr.ident) >= SAME_CARD_SIMILARITY,
      );
      if (hit) {
        claimed.add(hit);
        // Follow the card's position, but keep the signature it was captured with (see Tracked).
        Object.assign(hit, { c, area, lastSeen: now });
        known.add(card);
      }
    }
    trackedRef.current = trackedRef.current.filter((tr) => now - tr.lastSeen <= FORGET_MS);
    let fresh = cards.filter((card) => !known.has(card));
    // In guide mode the guide is always "a card": what it shows with nothing in it is never captured.
    const empty = emptyGuideRef.current;
    if (!findEdges && empty) fresh = fresh.filter((card) => sigDistance(card.sig, empty) > SAME_CARD_SIG_BITS);
    // The card(s) of the last capture, put down again: not auto-captured (a tap on the picture overrides).
    const last = lastCaptureRef.current;
    const repeats = auto && last.length > 0 ? fresh.filter((card) => isRepeat(card.ident, last)) : [];
    if (repeats.length > 0) fresh = fresh.filter((card) => !repeats.includes(card));
    repeatsRef.current = repeats;

    lastCardsRef.current = cards;
    // Guide mode outlines the guide (as a card) only once there's a card in it.
    const inView = findEdges
      ? cards
      : empty
        ? cards.filter((card) => known.has(card) || fresh.includes(card) || repeats.includes(card))
        : [];
    drawOverlay(inView, known, new Set(repeats));
    const scale = video.videoWidth / frameW;
    setTooSmall(findEdges && cards.some((card) => cardWidthPx(card.pts) * scale < SMALL_CARD_PX));

    if (fresh.length === 0) {
      holdRef.current = null;
      setIssue(null);
      setStatus(repeats.length > 0 ? 'repeat' : known.size > 0 ? 'captured' : findEdges ? 'searching' : 'emptyGuide');
      return;
    }

    // New card(s): wait until they hold still where they settled, then catch the sharpest moment.
    const poses = fresh.map((card) => ({ c: centroid(card.pts), area: quadArea(card.pts) }));
    const sharp = fresh.reduce((s, card) => s + card.sharpness, 0);
    // Content change since the last frame: the card (or the hand holding it) still moving.
    const motion = Math.max(
      ...fresh.map((card) => {
        const c = centroid(card.pts);
        const prev = previous.find((p) => {
          const pc = centroid(p.pts);
          return Math.hypot(pc.x - c.x, pc.y - c.y) / frameW < STABLE_DRIFT_FRAC;
        });
        return prev ? meanAbsDiff(card.thumb, prev.thumb) : 255;
      }),
    );
    const glare = Math.max(...fresh.map((card) => card.glare));
    const hold = holdRef.current;
    const steady =
      hold !== null &&
      hold.poses.length === poses.length &&
      poses.every((p) =>
        hold.poses.some(
          (h) =>
            Math.hypot(p.c.x - h.c.x, p.c.y - h.c.y) / frameW < STABLE_DRIFT_FRAC &&
            Math.abs(p.area - h.area) / h.area < STABLE_AREA_FRAC,
        ),
      );
    const learning = !findEdges && !empty;
    if (!steady || qualityIssue({ motion, focus: 1, glare: 0 }) === 'moving') {
      holdRef.current = { poses, since: now, maxSharp: sharp };
      setIssue(learning ? null : 'moving');
      setStatus(learning ? 'learningGuide' : 'stabilizing');
      return;
    }
    hold.maxSharp = Math.max(hold.maxSharp, sharp);
    const held = now - hold.since;

    // Guide mode, nothing learned yet: the first steady view is taken to be the empty guide (the
    // status asks for it to be cleared), so an empty table is never captured by itself.
    if (learning) {
      setIssue(null);
      if (held >= STABLE_MS) {
        emptyGuideRef.current = fresh[0].sig;
        holdRef.current = null;
        setStatus('emptyGuide');
      } else setStatus('learningGuide');
      return;
    }

    const current = qualityIssue({ motion, focus: hold.maxSharp > 0 ? sharp / hold.maxSharp : 1, glare });
    setIssue(current);

    if (held < STABLE_MS) {
      setStatus('stabilizing');
      return;
    }
    setStatus(current === null ? 'ready' : 'stabilizing');
    if (!auto) return;
    const waited =
      current === null ||
      (current === 'blurry' && held >= SHARP_WAIT_MS) ||
      (current === 'glare' && held >= GLARE_WAIT_MS);
    if (waited) {
      holdRef.current = null;
      capture(fresh, findEdges, repeats);
    }
  }, [drawOverlay, capture, guideFor]);

  // A tap (or click) on the picture: scan the card(s) turned away as the last capture again after all.
  const captureRepeats = useCallback(() => {
    const repeats = repeatsRef.current;
    if (repeats.length === 0) return;
    holdRef.current = null;
    capture(repeats, settingsRef.current.findEdges);
  }, [capture]);

  // Manual capture — everything in view, including cards already captured; the guide when no card is found.
  const captureNow = useCallback(() => {
    holdRef.current = null;
    const work = workRef.current;
    const cards = lastCardsRef.current;
    if (cards.length > 0) {
      capture(cards, settingsRef.current.findEdges);
    } else if (work && work.width > 0) {
      capture([{ pts: guideFor(work.width, work.height), sig: [], sharpness: 0, glare: 0, thumb: [], ident: [] }], false);
    }
  }, [capture, guideFor]);

  /** Read what the camera can do and put back what this browser last used with it. */
  const setUpControls = useCallback(async (track: MediaStreamTrack | undefined, id: string) => {
    const caps = readControls(typeof track?.getCapabilities === 'function' ? track.getCapabilities() : undefined);
    setControls(caps);
    setTorch(false);
    setFocusDistance(null);
    if (!track) return;
    // Keep autofocus running where the camera has it.
    if (caps.autoFocus) await track.applyConstraints({ advanced: [focusConstraint(null)] }).catch(() => undefined);
    if (caps.zoom) {
      const saved = loadZoom(id);
      const settingsZoom = (track.getSettings() as { zoom?: number }).zoom;
      const value = snap(saved ?? settingsZoom ?? caps.zoom.min, caps.zoom);
      setZoom(value);
      if (saved !== null) await track.applyConstraints({ advanced: [zoomConstraint(value)] }).catch(() => undefined);
    } else setZoom(null);
  }, []);

  // Start (or restart) the camera stream for the chosen device.
  const startStream = useCallback(
    async (preferredDeviceId?: string) => {
      // Tear down any existing stream first.
      streamRef.current?.getTracks().forEach((tr) => tr.stop());
      streamRef.current = null;
      imageCaptureRef.current = null;
      setError(null);
      setStatus('starting');
      // Ask for up to 4K: the capture is cropped from the full frame, so sensor pixels are what the
      // fine print (collector number, set code) is read from. Cameras that can't do it pick their best.
      const size = { width: { ideal: 3840 }, height: { ideal: 2160 } };
      const open = (id?: string) =>
        navigator.mediaDevices.getUserMedia({
          video: id ? { deviceId: { exact: id }, ...size } : { facingMode: 'environment', ...size },
          audio: false,
        });
      try {
        let stream: MediaStream;
        try {
          stream = await open(preferredDeviceId);
        } catch (e) {
          // The remembered camera is gone (unplugged, another phone): fall back to the rear camera.
          const name = (e as DOMException).name;
          if (!preferredDeviceId || (name !== 'OverconstrainedError' && name !== 'NotFoundError')) throw e;
          stream = await open();
        }
        streamRef.current = stream;
        const track = stream.getVideoTracks()[0];
        const active = track?.getSettings().deviceId ?? preferredDeviceId ?? '';
        if (videoRef.current) {
          videoRef.current.srcObject = stream;
          await videoRef.current.play().catch(() => undefined);
        }
        await setUpControls(track, active);
        if (track && hasImageCapture()) {
          try {
            imageCaptureRef.current = new ImageCapture(track);
          } catch {
            imageCaptureRef.current = null;
          }
        }
        setStillsAvailable(imageCaptureRef.current !== null);
        // Labels are only populated after permission is granted — (re)enumerate now.
        const all = await navigator.mediaDevices.enumerateDevices();
        setDevices(all.filter((d) => d.kind === 'videoinput'));
        if (active) setDeviceId(active);
        trackedRef.current = [];
        holdRef.current = null;
        emptyGuideRef.current = null;
        setStatus('searching');
      } catch (e) {
        const err = e as DOMException;
        const msg =
          err.name === 'NotAllowedError'
            ? t('dialogs.webcam.errors.permissionDenied')
            : err.name === 'NotFoundError'
              ? t('dialogs.webcam.errors.notFound')
              : t('dialogs.webcam.errors.startFailed', { message: err.message });
        setError(msg);
        setStatus('error');
      }
    },
    [setUpControls, t],
  );

  // Lifecycle: on open, warm up opencv and start the camera + loop; on close, tear everything down.
  useEffect(() => {
    if (!open || blocker) return;
    let cancelled = false;

    // Reset per-session state.
    trackedRef.current = [];
    holdRef.current = null;
    lastCardsRef.current = [];
    lastCaptureRef.current = [];
    repeatsRef.current = [];
    emptyGuideRef.current = null;
    setCapturedCount(0);
    setThumbs([]);
    setTooSmall(false);
    setIssue(null);
    primeShutter();

    ensureCvReady()
      .then(() => {
        if (!cancelled) setCvReady(true);
      })
      .catch(() => {
        if (!cancelled) setError(t('dialogs.webcam.errors.engineLoadFailed'));
      });

    void startStream(loadDeviceId() || undefined);

    runningRef.current = true;
    const tick = async () => {
      if (!runningRef.current) return;
      try {
        await detectOnce();
      } catch {
        // One bad frame (or a capture that threw) must never stop the loop — it would silently stop
        // capturing for the rest of the session.
      }
      if (runningRef.current) setTimeout(tick, DETECT_INTERVAL_MS);
    };
    void tick();

    return () => {
      cancelled = true;
      runningRef.current = false;
      streamRef.current?.getTracks().forEach((tr) => tr.stop());
      streamRef.current = null;
      imageCaptureRef.current = null;
      thumbsRef.current.forEach((th) => URL.revokeObjectURL(th.url));
      thumbsRef.current = [];
    };
    // detectOnce/startStream are stable (useCallback); we intentionally run this once per open.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  const changeSetting = <K extends keyof WebcamSettings>(key: K, value: WebcamSettings[K]) => {
    setSettings((s) => ({ ...s, [key]: value }));
    saveSetting(key, value);
    if (key === 'multi' || key === 'findEdges') {
      trackedRef.current = [];
      holdRef.current = null;
      emptyGuideRef.current = null;
    }
  };

  const track = () => streamRef.current?.getVideoTracks()[0];
  const applyTorch = (on: boolean) => {
    setTorch(on);
    void track()?.applyConstraints({ advanced: [torchConstraint(on)] }).catch(() => setTorch(false));
  };
  const applyZoom = (value: number) => {
    setZoom(value);
    void track()?.applyConstraints({ advanced: [zoomConstraint(value)] }).catch(() => undefined);
  };
  const applyFocus = (distance: number | null) => {
    setFocusDistance(distance);
    void track()?.applyConstraints({ advanced: [focusConstraint(distance)] }).catch(() => undefined);
  };

  // Space (or Enter) captures, like a shutter button — unless a control has focus and wants the key.
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== ' ' && e.key !== 'Enter') return;
    const target = e.target as HTMLElement;
    if (target.closest('input, button, textarea, [role="slider"], [role="combobox"], [role="option"]')) return;
    if (!cvReady || !!error || status === 'starting') return;
    e.preventDefault();
    captureNow();
  };

  const multi = settings.multi && settings.findEdges;
  const statusText: Record<Status, string> = {
    starting: t('dialogs.webcam.status.starting'),
    searching: multi ? t('dialogs.webcam.status.searchingMulti') : t('dialogs.webcam.status.searching'),
    learningGuide: t('dialogs.webcam.status.learningGuide'),
    emptyGuide: t('dialogs.webcam.status.emptyGuide'),
    stabilizing: t('dialogs.webcam.status.stabilizing'),
    ready: settings.auto ? t('dialogs.webcam.status.ready') : t('dialogs.webcam.status.readyManual'),
    captured: multi ? t('dialogs.webcam.status.capturedMulti') : t('dialogs.webcam.status.captured'),
    repeat: t('dialogs.webcam.status.repeat'),
    error: t('dialogs.webcam.status.error'),
  };
  const issueText =
    issue === 'blurry'
      ? t('dialogs.webcam.quality.blurry')
      : issue === 'glare'
        ? torch
          ? t('dialogs.webcam.quality.glareTorch')
          : t('dialogs.webcam.quality.glare')
        : null;

  // Matching progress of this session's captures, from the scan page.
  const progress = useMemo(() => {
    const counts = { matching: 0, matched: 0, unmatched: 0 };
    for (const state of Object.values(captures ?? {})) {
      if (state.status === 'matching') counts.matching++;
      else if (state.status === 'matched') counts.matched++;
      else counts.unmatched++;
    }
    return counts;
  }, [captures]);

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm" fullScreen={fullScreen} onKeyDown={onKeyDown}>
      <DialogTitle>{t('dialogs.webcam.title')}</DialogTitle>
      <DialogContent dividers>
        {blocker ? (
          <Alert severity="warning">
            {blocker === 'insecure' ? t('dialogs.webcam.errors.insecure') : t('dialogs.webcam.errors.unsupported')}
          </Alert>
        ) : (
          <Stack spacing={1.5}>
            {error && <Alert severity="error">{error}</Alert>}

            {devices.length > 1 && (
              <SelectField
                size="small"
                label={t('dialogs.webcam.camera')}
                value={deviceId}
                onChange={(e) => {
                  setDeviceId(e.target.value);
                  saveDeviceId(e.target.value);
                  void startStream(e.target.value);
                }}
              >
                {devices.map((d, i) => (
                  <MenuItem key={d.deviceId} value={d.deviceId}>
                    {d.label || t('dialogs.webcam.cameraN', { number: i + 1 })}
                  </MenuItem>
                ))}
              </SelectField>
            )}
            <Stack direction="row" columnGap={2} rowGap={0} flexWrap="wrap" useFlexGap>
              <Tooltip title={t('dialogs.webcam.autoHint')} describeChild>
                <FormControlLabel
                  control={<Switch checked={settings.auto} onChange={(e) => changeSetting('auto', e.target.checked)} />}
                  label={t('dialogs.webcam.auto')}
                />
              </Tooltip>
              <Tooltip title={t('dialogs.webcam.findEdgesHint')} describeChild>
                <FormControlLabel
                  control={
                    <Switch checked={settings.findEdges} onChange={(e) => changeSetting('findEdges', e.target.checked)} />
                  }
                  label={t('dialogs.webcam.findEdges')}
                />
              </Tooltip>
              <FormControlLabel
                disabled={!settings.findEdges}
                control={<Switch checked={multi} onChange={(e) => changeSetting('multi', e.target.checked)} />}
                label={t('dialogs.webcam.multiple')}
              />
              {stillsAvailable && (
                <Tooltip title={t('dialogs.webcam.stillsHint')} describeChild>
                  <FormControlLabel
                    control={
                      <Switch checked={settings.stills} onChange={(e) => changeSetting('stills', e.target.checked)} />
                    }
                    label={t('dialogs.webcam.stills')}
                  />
                </Tooltip>
              )}
              <FormControlLabel
                control={
                  <Switch checked={settings.feedback} onChange={(e) => changeSetting('feedback', e.target.checked)} />
                }
                label={t('dialogs.webcam.feedback')}
              />
            </Stack>
            {multi && (
              <Typography variant="body2" color="text.secondary">
                {t('dialogs.webcam.multipleHint')}
              </Typography>
            )}

            <Box
              sx={{
                position: 'relative',
                width: '100%',
                backgroundColor: 'black',
                borderRadius: 1,
                overflow: 'hidden',
                aspectRatio: fullScreen ? '3 / 4' : '4 / 3',
                outline: flash ? '4px solid #4caf50' : 'none',
                transition: 'outline 0.1s',
                cursor: status === 'repeat' ? 'pointer' : 'default',
              }}
              data-testid="webcam-view"
              onClick={captureRepeats}
            >
              <video
                ref={videoRef}
                playsInline
                muted
                style={{ width: '100%', height: '100%', objectFit: 'contain', display: 'block' }}
              />
              <canvas
                ref={overlayRef}
                data-testid="webcam-overlay"
                style={{
                  position: 'absolute',
                  inset: 0,
                  width: '100%',
                  height: '100%',
                  objectFit: 'contain',
                  pointerEvents: 'none',
                }}
              />
              {(!cvReady || status === 'starting') && !error && (
                <Box
                  sx={{
                    position: 'absolute',
                    inset: 0,
                    display: 'flex',
                    alignItems: 'center',
                    justifyContent: 'center',
                    color: 'white',
                    gap: 1,
                  }}
                >
                  <CircularProgress size={20} color="inherit" />
                  <Typography variant="body2">
                    {cvReady ? t('dialogs.webcam.status.starting') : t('dialogs.webcam.loadingEngine')}
                  </Typography>
                </Box>
              )}
              {status === 'repeat' && (
                <Typography
                  variant="body2"
                  role="alert"
                  sx={{
                    position: 'absolute',
                    left: '50%',
                    bottom: 12,
                    transform: 'translateX(-50%)',
                    maxWidth: 'calc(100% - 24px)',
                    px: 1.5,
                    py: 0.5,
                    borderRadius: 1,
                    textAlign: 'center',
                    color: 'common.white',
                    bgcolor: 'rgba(0, 0, 0, 0.7)',
                    pointerEvents: 'none',
                  }}
                >
                  {touch ? t('dialogs.webcam.repeatTap') : t('dialogs.webcam.repeatClick')}
                </Typography>
              )}
            </Box>
            {/* Offscreen canvas the detection loop draws frames into. */}
            <canvas ref={workRef} style={{ display: 'none' }} />

            {(controls.torch || controls.zoom || controls.focusDistance) && (
              <Stack direction="row" spacing={2} alignItems="center">
                {controls.torch && (
                  <Tooltip title={torch ? t('dialogs.webcam.torchOff') : t('dialogs.webcam.torchOn')}>
                    <IconButton
                      aria-label={t('dialogs.webcam.torch')}
                      aria-pressed={torch}
                      color={torch ? 'warning' : 'default'}
                      onClick={() => applyTorch(!torch)}
                    >
                      {torch ? <FlashlightOnIcon /> : <FlashlightOffIcon />}
                    </IconButton>
                  </Tooltip>
                )}
                {controls.zoom && zoom !== null && (
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ flex: 1, minWidth: 0 }}>
                    <ZoomInIcon fontSize="small" color="action" />
                    <Slider
                      size="small"
                      aria-label={t('dialogs.webcam.zoom')}
                      min={controls.zoom.min}
                      max={controls.zoom.max}
                      step={controls.zoom.step}
                      value={zoom}
                      valueLabelDisplay="auto"
                      valueLabelFormat={(v) => `${v}×`}
                      onChange={(_, v) => applyZoom(v as number)}
                      onChangeCommitted={(_, v) => saveZoom(deviceId, v as number)}
                    />
                  </Stack>
                )}
                {controls.focusDistance && (
                  <Stack direction="row" spacing={1} alignItems="center" sx={{ flex: 1, minWidth: 0 }}>
                    <Tooltip title={t('dialogs.webcam.autofocus')} describeChild>
                      <Switch
                        size="small"
                        checked={focusDistance === null}
                        inputProps={{ 'aria-label': t('dialogs.webcam.autofocus') }}
                        onChange={(e) =>
                          applyFocus(e.target.checked ? null : (controls.focusDistance!.min + controls.focusDistance!.max) / 2)
                        }
                      />
                    </Tooltip>
                    <CenterFocusStrongIcon fontSize="small" color="action" />
                    <Slider
                      size="small"
                      aria-label={t('dialogs.webcam.focus')}
                      disabled={focusDistance === null}
                      min={controls.focusDistance.min}
                      max={controls.focusDistance.max}
                      step={controls.focusDistance.step}
                      value={focusDistance ?? controls.focusDistance.min}
                      onChange={(_, v) => applyFocus(v as number)}
                    />
                  </Stack>
                )}
              </Stack>
            )}

            <Stack direction="row" spacing={1} alignItems="center" justifyContent="space-between">
              <Typography
                variant="body2"
                role="status"
                color={
                  status === 'captured' || status === 'ready'
                    ? 'success.main'
                    : status === 'repeat'
                      ? 'warning.main'
                      : 'text.secondary'
                }
                sx={{ display: 'flex', alignItems: 'center', gap: 0.5 }}
              >
                {status === 'captured' && <CheckCircleIcon fontSize="small" color="success" />}
                {statusText[status]}
              </Typography>
              <Typography variant="body2" color="text.secondary" data-testid="webcam-captured-count">
                {t('dialogs.webcam.capturedCount', { count: capturedCount })}
              </Typography>
            </Stack>
            {issueText && (
              <Typography variant="body2" color="warning.main">
                {issueText}
              </Typography>
            )}
            {tooSmall && (
              <Typography variant="body2" color="warning.main">
                {t('dialogs.webcam.tooSmall')}
              </Typography>
            )}

            {thumbs.length > 0 && (
              <>
                {captures && (
                  <Typography variant="body2" color="text.secondary" data-testid="webcam-progress">
                    {[
                      t('dialogs.webcam.progress.matching', { count: progress.matching }),
                      t('dialogs.webcam.progress.matched', { count: progress.matched }),
                      t('dialogs.webcam.progress.unmatched', { count: progress.unmatched }),
                    ].join(' · ')}
                  </Typography>
                )}
                <Stack direction="row" spacing={1} sx={{ overflowX: 'auto', pb: 0.5 }}>
                  {thumbs.map((thumb, i) => {
                    const state = thumb.key ? captures?.[thumb.key] : undefined;
                    return (
                      <Tooltip key={thumb.url} title={state?.name ?? ''}>
                        <Box sx={{ position: 'relative', flex: 'none' }}>
                          <Box
                            component="img"
                            src={thumb.url}
                            alt={t('dialogs.webcam.captureAlt', { number: capturedCount - i })}
                            sx={{ height: 72, display: 'block', borderRadius: 1, border: '1px solid', borderColor: 'divider' }}
                          />
                          {state && (
                            <Box
                              sx={{
                                position: 'absolute',
                                right: 2,
                                bottom: 2,
                                display: 'flex',
                                bgcolor: 'background.paper',
                                borderRadius: '50%',
                              }}
                            >
                              {state.status === 'matching' ? (
                                <CircularProgress size={14} aria-label={t('dialogs.webcam.state.matching')} />
                              ) : state.status === 'matched' ? (
                                <CheckCircleIcon sx={{ fontSize: 16 }} color="success" aria-label={t('dialogs.webcam.state.matched')} />
                              ) : state.status === 'unmatched' ? (
                                <HelpIcon sx={{ fontSize: 16 }} color="warning" aria-label={t('dialogs.webcam.state.unmatched')} />
                              ) : (
                                <ErrorIcon sx={{ fontSize: 16 }} color="error" aria-label={t('dialogs.webcam.state.error')} />
                              )}
                            </Box>
                          )}
                        </Box>
                      </Tooltip>
                    );
                  })}
                </Stack>
              </>
            )}
          </Stack>
        )}
      </DialogContent>
      <DialogActions>
        {!blocker && (
          <Tooltip title={t('dialogs.webcam.captureNowHint')} describeChild>
            <span>
              <Button
                onClick={captureNow}
                startIcon={<CameraAltIcon />}
                disabled={!cvReady || !!error || status === 'starting'}
              >
                {t('dialogs.webcam.captureNow')}
              </Button>
            </span>
          </Tooltip>
        )}
        <Box sx={{ flex: 1 }} />
        <Button onClick={onClose} variant="contained">
          {t('common.actions.done')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
