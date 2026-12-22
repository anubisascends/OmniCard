// Pure, DOM-free frame-quality measures for the live camera scanner (WebcamScanDialog). The opencv worker
// (workers/opencv.worker.ts) runs them on each detected card's flattened pixels, so every check runs off the
// main thread; they're plain functions over pixel arrays so they can be unit-tested in Node.

import type { Point } from './cardDetect';

type Pixels = Uint8Array | Uint8ClampedArray | number[];

/** A pixel counts as blown out (specular glare off a sleeve, foil or gloss) when every channel is above this. */
export const GLARE_LEVEL = 248;

/** Share of a card's border band left out of the glare check: a white-bordered card under bright light
 *  clips along its border, which is not glare on the art or text. */
export const GLARE_INSET = 0.08;

/** Luminance (0–255) of RGBA pixels, one byte per pixel. */
export function toGray(rgba: Pixels, width: number, height: number): Uint8Array {
  const out = new Uint8Array(width * height);
  for (let i = 0, p = 0; p < out.length; i += 4, p++) {
    out[p] = (rgba[i] * 77 + rgba[i + 1] * 150 + rgba[i + 2] * 29) >> 8;
  }
  return out;
}

/** Variance of the 4-neighbour Laplacian over a grey image: high when edges are crisp, falling sharply
 *  with focus hunting or motion blur. Only comparable between frames of the same card and framing. */
export function laplacianVariance(gray: Pixels, width: number, height: number): number {
  if (width < 3 || height < 3) return 0;
  let sum = 0;
  let sumSq = 0;
  let n = 0;
  for (let y = 1; y < height - 1; y++) {
    for (let x = 1; x < width - 1; x++) {
      const i = y * width + x;
      const v = gray[i - width] + gray[i + width] + gray[i - 1] + gray[i + 1] - 4 * gray[i];
      sum += v;
      sumSq += v * v;
      n++;
    }
  }
  const mean = sum / n;
  return sumSq / n - mean * mean;
}

/** Glare in a flattened card image: the share of its inner area (past {@link GLARE_INSET}) that is blown
 *  out, and the share covered by the largest connected blown-out patch. A patch is what hides a set code
 *  or a stretch of art; scattered clipped pixels (white text, highlights) are harmless. */
export interface Glare {
  clipped: number;
  cluster: number;
}

export function measureGlare(rgba: Pixels, width: number, height: number, inset = GLARE_INSET): Glare {
  const x0 = Math.floor(width * inset);
  const y0 = Math.floor(height * inset);
  const w = width - 2 * x0;
  const h = height - 2 * y0;
  if (w <= 0 || h <= 0) return { clipped: 0, cluster: 0 };

  const hot = new Uint8Array(w * h);
  let clipped = 0;
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      const i = ((y + y0) * width + (x + x0)) * 4;
      if (rgba[i] > GLARE_LEVEL && rgba[i + 1] > GLARE_LEVEL && rgba[i + 2] > GLARE_LEVEL) {
        hot[y * w + x] = 1;
        clipped++;
      }
    }
  }

  // Largest 4-connected patch (iterative flood fill; the image is small, ~100 × 140).
  let largest = 0;
  const stack: number[] = [];
  const visit = (p: number) => {
    if (hot[p] !== 1) return;
    hot[p] = 2;
    stack.push(p);
  };
  for (let start = 0; start < hot.length; start++) {
    if (hot[start] !== 1) continue;
    visit(start);
    let size = 0;
    while (stack.length > 0) {
      const p = stack.pop()!;
      size++;
      const x = p % w;
      if (x > 0) visit(p - 1);
      if (x < w - 1) visit(p + 1);
      if (p >= w) visit(p - w);
      if (p + w < hot.length) visit(p + w);
    }
    if (size > largest) largest = size;
  }
  return { clipped: clipped / hot.length, cluster: largest / hot.length };
}

/** Mean absolute difference (grey levels) between two same-sized images: how much a card's flattened
 *  content moved between consecutive frames. Different lengths (a new card size) count as all-new. */
export function meanAbsDiff(a: Pixels, b: Pixels): number {
  if (a.length !== b.length || a.length === 0) return 255;
  let d = 0;
  for (let i = 0; i < a.length; i++) d += Math.abs(a[i] - b[i]);
  return d / a.length;
}

/** Size of the card picture compared to tell "the card just captured, put down again" from a different
 *  card: portrait, roughly the card's shape. */
export const IDENTITY_W = 16;
export const IDENTITY_H = 22;
/** Box-blur radius subtracted before comparing: it takes out the frame and text-box layout every card of a
 *  game shares (and lighting gradients), so what's compared is the card's own artwork and text. */
export const IDENTITY_BLUR = 4;
/** Similarity at or above which a card counts as the one just captured. Calibrated on the repo's paired
 *  scans (OmniCard.Tests/TestData/ScannerMargins, at the detection frame's ~300 px card width, corners
 *  jittered 1%, ±15% brightness): 99.4% of re-placements of the same card score ≥ 0.88, while no pair of
 *  2,748 different cards did (the closest, two MTG cards, 0.875). Identical copies match, which is the
 *  accepted cost. */
export const SAME_CARD_SIMILARITY = 0.88;

/**
 * A card's identity vector from its flattened `w`×`h` grey picture: the picture minus a box blur of radius
 * `blur` (edges clamped), zero-mean, unit length, so two cards compare by dot product (`identitySimilarity`)
 * independent of brightness and contrast.
 */
export function identityVector(gray: Pixels, w: number, h: number, blur = IDENTITY_BLUR): number[] {
  const out = new Array<number>(w * h);
  const side = 2 * blur + 1;
  for (let y = 0; y < h; y++) {
    for (let x = 0; x < w; x++) {
      let sum = 0;
      for (let dy = -blur; dy <= blur; dy++) {
        const row = Math.min(h - 1, Math.max(0, y + dy)) * w;
        for (let dx = -blur; dx <= blur; dx++) sum += gray[row + Math.min(w - 1, Math.max(0, x + dx))];
      }
      out[y * w + x] = gray[y * w + x] - sum / (side * side);
    }
  }
  const mean = out.reduce((s, v) => s + v, 0) / out.length;
  let norm = 0;
  for (let i = 0; i < out.length; i++) {
    out[i] -= mean;
    norm += out[i] * out[i];
  }
  norm = Math.sqrt(norm);
  return norm > 0 ? out.map((v) => v / norm) : out.map(() => 0);
}

/** How alike two identity vectors are: 1 = the same picture, ~0 = unrelated. Unlike sizes compare as 0. */
export function identitySimilarity(a: readonly number[], b: readonly number[]): number {
  if (a.length !== b.length || a.length === 0) return 0;
  let dot = 0;
  for (let i = 0; i < a.length; i++) dot += a[i] * b[i];
  return dot;
}

/** Whether a card is (by its identity vector) one of `last`, the card(s) of the previous capture. */
export function isRepeat(ident: readonly number[], last: readonly (readonly number[])[]): boolean {
  return last.some((prev) => identitySimilarity(ident, prev) >= SAME_CARD_SIMILARITY);
}

/**
 * The on-screen alignment guide: a card-shaped rectangle (`aspect` = width / height, portrait) centred in
 * the frame, as large as `fill` of whichever frame side limits it. Corners in [tl, tr, br, bl] order.
 * Doubles as the crop when card edges aren't being found (or none was found).
 */
export function reticleQuad(frameW: number, frameH: number, aspect: number, fill = 0.8): Point[] {
  let h = frameH * fill;
  let w = h * aspect;
  if (w > frameW * fill) {
    w = frameW * fill;
    h = w / aspect;
  }
  const x0 = (frameW - w) / 2;
  const y0 = (frameH - h) / 2;
  return [
    { x: x0, y: y0 },
    { x: x0 + w, y: y0 },
    { x: x0 + w, y: y0 + h },
    { x: x0, y: y0 + h },
  ];
}

/**
 * Map a quad from the video frame onto a full-resolution still from the same camera. Cameras often
 * stream a crop of the sensor (16:9 video off a 4:3 still), so the video is taken to be the still's
 * centred crop at the video's aspect ratio. The caller refines the result by finding the card in the
 * still itself where it can.
 */
export function videoToPhoto(
  quad: Point[],
  video: { width: number; height: number },
  photo: { width: number; height: number },
): Point[] {
  const videoAspect = video.width / video.height;
  const photoAspect = photo.width / photo.height;
  let scale: number;
  let dx = 0;
  let dy = 0;
  if (photoAspect < videoAspect) {
    // The still is taller: the video spans its full width and a central band of its height.
    scale = photo.width / video.width;
    dy = (photo.height - video.height * scale) / 2;
  } else {
    scale = photo.height / video.height;
    dx = (photo.width - video.width * scale) / 2;
  }
  return quad.map((p) => ({ x: p.x * scale + dx, y: p.y * scale + dy }));
}

/** What keeps a steady card from being captured right now, in the order the user should fix it. */
export type QualityIssue = 'moving' | 'blurry' | 'glare' | null;

export interface QualityGate {
  /** Mean grey-level change of the card's content since the previous frame. */
  motion: number;
  /** Focus now as a share of the best seen while holding still (1 = as sharp as it gets). */
  focus: number;
  /** Largest blown-out patch, as a share of the card's inner area. */
  glare: number;
}

/** Content change (grey levels) above which the card (or the hand holding it) is still moving. */
export const MOTION_MAX = 6;
/** Focus share below which the frame is soft (the lens hunting or motion blur). */
export const FOCUS_MIN = 0.75;
/** A blown-out patch covering this share of the card hides text or art. */
export const GLARE_MAX = 0.015;

export function qualityIssue(q: QualityGate): QualityIssue {
  if (q.motion > MOTION_MAX) return 'moving';
  if (q.focus < FOCUS_MIN) return 'blurry';
  if (q.glare > GLARE_MAX) return 'glare';
  return null;
}
