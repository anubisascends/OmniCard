import { test } from 'node:test';
import assert from 'node:assert/strict';
import {
  FOCUS_MIN,
  GLARE_MAX,
  IDENTITY_H,
  IDENTITY_W,
  identitySimilarity,
  identityVector,
  isRepeat,
  laplacianVariance,
  meanAbsDiff,
  measureGlare,
  MOTION_MAX,
  qualityIssue,
  reticleQuad,
  SAME_CARD_SIMILARITY,
  toGray,
  videoToPhoto,
} from '../src/utils/frameQuality.ts';
import { scanLayoutFor } from '../src/utils/cardDetect.ts';

/** A w × h RGBA image filled by `px(x, y)` → [r, g, b]. */
function rgba(w: number, h: number, px: (x: number, y: number) => [number, number, number]): Uint8ClampedArray {
  const out = new Uint8ClampedArray(w * h * 4);
  for (let y = 0; y < h; y++)
    for (let x = 0; x < w; x++) {
      const [r, g, b] = px(x, y);
      out.set([r, g, b, 255], (y * w + x) * 4);
    }
  return out;
}

/** A grey image with a sharp checkerboard, and the same board box-blurred. */
function boards(size = 64, cell = 4) {
  const sharp = new Uint8Array(size * size);
  for (let y = 0; y < size; y++)
    for (let x = 0; x < size; x++) sharp[y * size + x] = (Math.floor(x / cell) + Math.floor(y / cell)) % 2 ? 220 : 30;
  const blurred = new Uint8Array(size * size);
  const r = 3;
  for (let y = 0; y < size; y++)
    for (let x = 0; x < size; x++) {
      let sum = 0;
      let n = 0;
      for (let dy = -r; dy <= r; dy++)
        for (let dx = -r; dx <= r; dx++) {
          const xx = Math.min(size - 1, Math.max(0, x + dx));
          const yy = Math.min(size - 1, Math.max(0, y + dy));
          sum += sharp[yy * size + xx];
          n++;
        }
      blurred[y * size + x] = Math.round(sum / n);
    }
  return { sharp, blurred, size };
}

test('laplacian variance is far higher for a sharp image than the same image blurred', () => {
  const { sharp, blurred, size } = boards();
  const s = laplacianVariance(sharp, size, size);
  const b = laplacianVariance(blurred, size, size);
  assert.ok(s > 10 * b, `sharp ${s} vs blurred ${b}`);
});

test('laplacian variance of a flat image is zero', () => {
  assert.equal(laplacianVariance(new Uint8Array(32 * 32).fill(128), 32, 32), 0);
  assert.equal(laplacianVariance(new Uint8Array(4), 2, 2), 0);
});

test('toGray weights channels like luminance', () => {
  const g = toGray(rgba(3, 1, (x) => (x === 0 ? [255, 0, 0] : x === 1 ? [0, 255, 0] : [0, 0, 255])), 3, 1);
  assert.ok(g[1] > g[0] && g[0] > g[2]);
  assert.equal(toGray(rgba(1, 1, () => [200, 200, 200]), 1, 1)[0], 200);
});

test('a blown-out patch on the art is glare', () => {
  // A 100 × 140 card, mid-grey, with a 20 × 20 specular hotspot in the middle.
  const img = rgba(100, 140, (x, y) => (x >= 40 && x < 60 && y >= 60 && y < 80 ? [255, 255, 255] : [120, 110, 100]));
  const g = measureGlare(img, 100, 140);
  assert.ok(g.cluster > GLARE_MAX, `cluster ${g.cluster}`);
  assert.ok(Math.abs(g.cluster - g.clipped) < 1e-9, 'one patch is all the clipped pixels');
});

test('a white border clipping under bright light is not glare', () => {
  const img = rgba(100, 140, (x, y) => (x < 5 || x >= 95 || y < 5 || y >= 135 ? [255, 255, 255] : [90, 90, 90]));
  assert.equal(measureGlare(img, 100, 140).cluster, 0);
});

test('scattered clipped pixels make no patch', () => {
  // White text-like specks every few pixels: lots clipped, no big connected patch.
  const img = rgba(100, 140, (x, y) => (x % 4 === 0 && y % 4 === 0 ? [255, 255, 255] : [40, 40, 40]));
  const g = measureGlare(img, 100, 140);
  assert.ok(g.clipped > 0.04, `clipped ${g.clipped}`);
  assert.ok(g.cluster < GLARE_MAX, `cluster ${g.cluster}`);
});

test('near-white that is not clipped on every channel is not glare', () => {
  const img = rgba(100, 140, () => [255, 255, 240]);
  assert.equal(measureGlare(img, 100, 140).clipped, 0);
});

test('mean absolute difference measures content change', () => {
  assert.equal(meanAbsDiff([10, 20, 30], [10, 20, 30]), 0);
  assert.equal(meanAbsDiff([0, 0, 0, 0], [8, 8, 0, 0]), 4);
  assert.equal(meanAbsDiff([1, 2], [1, 2, 3]), 255, 'different sizes count as all new');
  assert.equal(meanAbsDiff([], []), 255);
});

test('the guide is a centred card-shaped rectangle', () => {
  const aspect = 63 / 88;
  // Landscape webcam: height limits it.
  const [tl, tr, br, bl] = reticleQuad(1280, 720, aspect, 0.8);
  assert.equal(br.y - tl.y, 576);
  assert.ok(Math.abs((tr.x - tl.x) / (bl.y - tl.y) - aspect) < 1e-9);
  assert.ok(Math.abs((tl.x + tr.x) / 2 - 640) < 1e-9 && Math.abs((tl.y + bl.y) / 2 - 360) < 1e-9);
  // Narrow portrait phone: width limits it.
  const q = reticleQuad(500, 2000, aspect, 0.8);
  assert.equal(q[1].x - q[0].x, 400);
  assert.ok(q[0].y > 0 && q[3].y < 2000);
});

test('video quads map onto a still of the same framing by scale', () => {
  const quad = [{ x: 100, y: 50 }, { x: 200, y: 50 }, { x: 200, y: 190 }, { x: 100, y: 190 }];
  const out = videoToPhoto(quad, { width: 640, height: 480 }, { width: 3200, height: 2400 });
  assert.deepEqual(out[0], { x: 500, y: 250 });
  assert.deepEqual(out[2], { x: 1000, y: 950 });
});

test('16:9 video maps onto the centre band of a 4:3 still', () => {
  // 1280 × 720 video off a 4000 × 3000 sensor: the video is the still's full width, 2250 px tall band.
  const out = videoToPhoto([{ x: 640, y: 360 }, { x: 0, y: 0 }], { width: 1280, height: 720 }, { width: 4000, height: 3000 });
  assert.deepEqual(out[0], { x: 2000, y: 1500 });
  assert.deepEqual(out[1], { x: 0, y: 375 });
});

test('a still wider than the video maps into its centre columns', () => {
  const out = videoToPhoto([{ x: 0, y: 0 }], { width: 1000, height: 1000 }, { width: 4000, height: 3000 });
  assert.deepEqual(out[0], { x: 500, y: 0 });
});

test('the quality gate names the first thing to fix', () => {
  assert.equal(qualityIssue({ motion: 0, focus: 1, glare: 0 }), null);
  assert.equal(qualityIssue({ motion: MOTION_MAX + 1, focus: 0, glare: 1 }), 'moving');
  assert.equal(qualityIssue({ motion: 0, focus: FOCUS_MIN - 0.1, glare: 1 }), 'blurry');
  assert.equal(qualityIssue({ motion: 0, focus: 1, glare: GLARE_MAX * 2 }), 'glare');
});

test('captures use the server reference layout (OmniCard.Imaging/Scanning/ScanLayout.cs)', () => {
  const mtg = scanLayoutFor('Mtg');
  assert.equal(mtg.padL + mtg.cardW + mtg.padR, 769);
  assert.equal(mtg.padT + mtg.cardH + mtg.padB, 1061);
  assert.equal(mtg.bed, 217);
  const ygo = scanLayoutFor('YuGiOh');
  assert.equal(ygo.cardW, 695);
  assert.equal(ygo.cardH, 1024);
});

/** A card-sized grey picture from a seed: blocks of random light and dark, like artwork and text. */
function cardPicture(seed: number, w = IDENTITY_W, h = IDENTITY_H): number[] {
  let state = seed;
  const rand = () => ((state = (state * 1103515245 + 12345) % 2147483648) / 2147483648);
  const blocks = Array.from({ length: 64 }, () => 40 + rand() * 180);
  return Array.from({ length: w * h }, (_, i) => blocks[Math.floor((i % w) / 2) + Math.floor(Math.floor(i / w) / 3) * 8]);
}

test('identityVector is zero-mean and unit length, whatever the brightness', () => {
  const v = identityVector(cardPicture(1), IDENTITY_W, IDENTITY_H);
  assert.equal(v.length, IDENTITY_W * IDENTITY_H);
  assert.ok(Math.abs(v.reduce((s, x) => s + x, 0)) < 1e-9);
  assert.ok(Math.abs(Math.hypot(...v) - 1) < 1e-9);
  // A flat picture has nothing to compare: all zeros, never a match.
  const flat = identityVector(new Array(IDENTITY_W * IDENTITY_H).fill(128), IDENTITY_W, IDENTITY_H);
  assert.ok(flat.every((x) => x === 0));
  assert.equal(identitySimilarity(flat, flat), 0);
});

test('the same card under other light matches; a different card does not', () => {
  const card = cardPicture(7);
  const a = identityVector(card, IDENTITY_W, IDENTITY_H);
  // Put down again: brighter, less contrast, a little sensor noise.
  const again = identityVector(
    card.map((p, i) => Math.min(255, p * 0.85 + 30 + ((i * 37) % 7) - 3)),
    IDENTITY_W,
    IDENTITY_H,
  );
  const other = identityVector(cardPicture(8), IDENTITY_W, IDENTITY_H);
  assert.ok(identitySimilarity(a, again) >= SAME_CARD_SIMILARITY, `same card ${identitySimilarity(a, again)}`);
  assert.ok(identitySimilarity(a, other) < SAME_CARD_SIMILARITY, `other card ${identitySimilarity(a, other)}`);
  assert.equal(identitySimilarity(a, a.slice(1)), 0, 'unlike sizes never match');
});

test('isRepeat checks against every card of the last capture', () => {
  const v = (seed: number) => identityVector(cardPicture(seed), IDENTITY_W, IDENTITY_H);
  assert.equal(isRepeat(v(3), []), false, 'nothing captured yet');
  assert.equal(isRepeat(v(3), [v(4), v(3)]), true);
  assert.equal(isRepeat(v(3), [v(4), v(5)]), false);
});
