import type { Page } from '@playwright/test';
import { expect, test } from '../fixtures';
import { pickTopBarGame } from '../helpers';

/**
 * The live camera scanner (Scan ▸ Use webcam) against a fake camera: a canvas stream the test draws
 * cards on (`window.__camera.show(n, dx)`: card n, moved dx px right), whose track reports torch / zoom / manual-focus capabilities,
 * plus a fake ImageCapture whose stills are the same scene at twice the resolution. Detection, the
 * hold-steady gate, the crop and matching are all the real ones.
 */
declare global {
  interface Window {
    __camera: { show(scene: number, dx?: number): void; photos: number; constraints: string[] };
  }
}

async function installFakeCamera(page: Page) {
  await page.addInitScript(() => {
    let scene = 0;
    let offset = 0;
    const W = 1280;
    const H = 720;
    const camera = {
      show: (n: number, dx = 0) => {
        scene = n;
        offset = dx;
      },
      photos: 0,
      constraints: [] as string[],
    };
    window.__camera = camera;

    /** A table with (scene > 0) a card on it: a dark border around a grid of light and dark blocks laid
     *  out from the scene number, so each card's content differs as much as real cards' do. */
    function paint(ctx: CanvasRenderingContext2D, scale: number) {
      ctx.setTransform(scale, 0, 0, scale, 0, 0);
      ctx.fillStyle = '#7a7d80';
      ctx.fillRect(0, 0, W, H);
      if (scene === 0) return;
      const ch = 520;
      const cw = Math.round((ch * 63) / 88);
      ctx.translate(W / 2 + offset, H / 2);
      ctx.rotate(0.05);
      ctx.translate(-cw / 2, -ch / 2);
      ctx.fillStyle = '#141414';
      ctx.fillRect(0, 0, cw, ch);
      let seed = scene * 2654435761;
      const random = () => {
        seed = (seed * 1103515245 + 12345) >>> 0;
        return seed / 2 ** 32;
      };
      const cols = 6;
      const rows = 9;
      const bw = (cw - 40) / cols;
      const bh = (ch - 40) / rows;
      for (let r = 0; r < rows; r++)
        for (let c = 0; c < cols; c++) {
          const light = random() > 0.5;
          ctx.fillStyle = `hsl(${Math.floor(random() * 360)}, 50%, ${light ? 70 : 25}%)`;
          ctx.fillRect(20 + c * bw, 20 + r * bh, bw, bh);
        }
    }

    function newStream(): MediaStream {
      const canvas = document.createElement('canvas');
      canvas.width = W;
      canvas.height = H;
      const ctx = canvas.getContext('2d')!;
      const timer = setInterval(() => paint(ctx, 1), 40);
      const stream = canvas.captureStream(25);
      const track = stream.getVideoTracks()[0];
      const stop = track.stop.bind(track);
      track.stop = () => {
        clearInterval(timer);
        stop();
      };
      track.getCapabilities = () =>
        ({
          deviceId: 'fake-rear',
          torch: true,
          zoom: { min: 1, max: 4, step: 0.5 },
          focusMode: ['continuous', 'manual'],
          focusDistance: { min: 0, max: 1, step: 0.05 },
        }) as MediaTrackCapabilities;
      track.getSettings = () => ({ deviceId: 'fake-rear', width: W, height: H, zoom: 1 }) as MediaTrackSettings;
      track.applyConstraints = async (c?: MediaTrackConstraints) => {
        camera.constraints.push(JSON.stringify(c ?? {}));
      };
      return stream;
    }

    navigator.mediaDevices.getUserMedia = async () => newStream();
    navigator.mediaDevices.enumerateDevices = async () =>
      [{ kind: 'videoinput', deviceId: 'fake-rear', label: 'Fake rear camera', groupId: 'g', toJSON: () => ({}) }] as MediaDeviceInfo[];

    // Stills: the same scene at twice the video's resolution.
    (window as unknown as { ImageCapture: unknown }).ImageCapture = class {
      constructor(public track: MediaStreamTrack) {}
      async takePhoto(): Promise<Blob> {
        camera.photos++;
        const still = document.createElement('canvas');
        still.width = W * 2;
        still.height = H * 2;
        paint(still.getContext('2d')!, 2);
        return new Promise((resolve) => still.toBlob((b) => resolve(b!), 'image/jpeg', 0.95));
      }
      async getPhotoCapabilities() {
        return {};
      }
    };
  });
}

async function openScanner(page: Page) {
  await page.goto('/app/scan');
  await pickTopBarGame(page, 'Pokémon');
  await page.getByRole('main').getByRole('button', { name: 'Use webcam' }).click();
  const dialog = page.getByRole('dialog', { name: 'Scan with webcam' });
  await expect(dialog).toBeVisible();
  // The card finder (opencv) is loaded and the camera running.
  await expect(dialog.getByRole('button', { name: 'Capture now' })).toBeEnabled({ timeout: 60_000 });
  return dialog;
}

test.describe('camera scanner', () => {
  test('captures a card held still as a full-resolution photo, then the next card swapped in', async ({ page }) => {
    await installFakeCamera(page);
    const dialog = await openScanner(page);
    const count = dialog.getByTestId('webcam-captured-count');
    await expect(count).toHaveText('Captured: 0');

    await page.evaluate(() => window.__camera.show(1));
    await expect(count).toHaveText('Captured: 1', { timeout: 20_000 });
    // The final picture came from the camera's still, not the video frame.
    await expect.poll(() => page.evaluate(() => window.__camera.photos)).toBeGreaterThan(0);
    // It went for matching like any scan, and the strip reports back when it's done.
    await expect(dialog.getByTestId('webcam-progress')).toContainText('0 matching', { timeout: 30_000 });
    await expect(dialog.getByTestId('webcam-progress')).toContainText(/1 (matched|not matched)/);

    // A different card swapped into the same spot is captured too.
    await page.evaluate(() => window.__camera.show(2));
    await expect(count).toHaveText('Captured: 2', { timeout: 20_000 });

    await dialog.getByRole('button', { name: 'Done' }).click();
    await expect(dialog).toBeHidden();
    // Both captures are on the review list.
    await expect(page.getByRole('main').getByRole('img', { name: 'uploaded scan', exact: true })).toHaveCount(2);
  });

  test('turns away the card just captured when it is put down again, until the picture is clicked', async ({ page }) => {
    await installFakeCamera(page);
    const dialog = await openScanner(page);
    const count = dialog.getByTestId('webcam-captured-count');
    const status = dialog.getByRole('status');

    await page.evaluate(() => window.__camera.show(5));
    await expect(count).toHaveText('Captured: 1', { timeout: 20_000 });

    // Picked up and put down again elsewhere: the same card, so not captured again.
    await page.evaluate(() => window.__camera.show(0));
    await expect(status).toHaveText('Point a card at the camera');
    await page.evaluate(() => window.__camera.show(5, 200));
    await expect(status).toHaveText('Not captured: same card as the last one', { timeout: 20_000 });
    await expect(dialog.getByRole('alert')).toHaveText('Same card as the last one. To scan it again, click the picture.');
    await expect(count).toHaveText('Captured: 1');

    // A click on the picture scans it anyway.
    await dialog.getByTestId('webcam-view').click();
    await expect(count).toHaveText('Captured: 2');
    await expect(dialog.getByRole('alert')).toHaveCount(0);

    // A different card is captured as usual, after which the first card is no longer "the last one".
    await page.evaluate(() => window.__camera.show(6));
    await expect(count).toHaveText('Captured: 3', { timeout: 20_000 });
    await page.evaluate(() => window.__camera.show(0));
    await expect(status).toHaveText('Point a card at the camera');
    await page.evaluate(() => window.__camera.show(5, -200));
    await expect(count).toHaveText('Captured: 4', { timeout: 20_000 });
  });

  test('shows the controls the camera supports and applies them', async ({ page }) => {
    await installFakeCamera(page);
    const dialog = await openScanner(page);

    const torch = dialog.getByRole('button', { name: 'Torch' });
    await expect(torch).toHaveAttribute('aria-pressed', 'false');
    await torch.click();
    await expect(torch).toHaveAttribute('aria-pressed', 'true');
    await expect.poll(() => page.evaluate(() => window.__camera.constraints.join('\n'))).toContain('"torch":true');

    const zoom = dialog.getByRole('slider', { name: 'Zoom' });
    await zoom.focus();
    await page.keyboard.press('ArrowRight');
    await expect(zoom).toHaveValue('1.5');
    await expect.poll(() => page.evaluate(() => window.__camera.constraints.join('\n'))).toContain('"zoom":1.5');

    // Manual focus: switching autofocus off enables the focus slider.
    const focus = dialog.getByRole('slider', { name: 'Focus' });
    await expect(focus).toBeDisabled();
    await dialog.getByRole('checkbox', { name: 'Autofocus' }).click();
    await expect(focus).toBeEnabled();
    await expect.poll(() => page.evaluate(() => window.__camera.constraints.join('\n'))).toContain('"focusMode":"manual"');
  });

  test('with Auto-capture off, a card is captured only on Capture now', async ({ page }) => {
    await installFakeCamera(page);
    const dialog = await openScanner(page);
    await dialog.getByRole('checkbox', { name: 'Auto-capture' }).click();
    await expect(dialog.getByRole('checkbox', { name: 'Auto-capture' })).not.toBeChecked();

    await page.evaluate(() => window.__camera.show(3));
    // Steady and sharp, but waiting to be told.
    await expect(dialog.getByRole('status')).toHaveText('Ready: press Capture now', { timeout: 20_000 });
    const count = dialog.getByTestId('webcam-captured-count');
    await expect(count).toHaveText('Captured: 0');

    await dialog.getByRole('button', { name: 'Capture now' }).click();
    await expect(count).toHaveText('Captured: 1');
  });

  test('with Find card edges off, the guide is cropped once a card is put in it', async ({ page }) => {
    await installFakeCamera(page);
    const dialog = await openScanner(page);
    await dialog.getByRole('checkbox', { name: 'Find card edges' }).click();
    // Multiple cards needs card edges.
    await expect(dialog.getByRole('checkbox', { name: 'Multiple cards' })).toBeDisabled();

    // The empty table is learned first and never captured by itself.
    await expect(dialog.getByRole('status')).toHaveText('Put a card in the guide', { timeout: 20_000 });
    await page.evaluate(() => window.__camera.show(4));
    await expect(dialog.getByTestId('webcam-captured-count')).toHaveText('Captured: 1', { timeout: 20_000 });
  });

  test('explains that the camera needs a secure connection', async ({ page }) => {
    await page.addInitScript(() => Object.defineProperty(window, 'isSecureContext', { value: false }));
    await page.goto('/app/scan');
    await page.getByRole('main').getByRole('button', { name: 'Use webcam' }).click();
    const dialog = page.getByRole('dialog', { name: 'Scan with webcam' });
    await expect(dialog.getByRole('alert')).toContainText('The camera needs a secure connection');
    await expect(dialog.getByRole('button', { name: 'Capture now' })).toHaveCount(0);
  });
});
