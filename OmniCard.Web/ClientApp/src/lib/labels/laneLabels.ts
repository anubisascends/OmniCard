import type { Template } from '@pdfme/common';
import { blankLabel, newElement } from './design';
import { labelPlugins, type Translate } from './plugins';
import { renderTemplateSheets } from './render';
import { labelSize, type SheetLayout } from './sheet';

// Lane labels: one label per lane of a box split into lanes — a QR code to the lane's view on the location page
// beside the lane's name (large), the box's name and the lane's game. Printed on the sheet layout of a saved
// label template (its card design isn't used). Loaded on demand like the card labels.

export interface LaneLabel {
  boxName: string;
  laneName: string;
  /** The lane's game, or '' for any game. */
  gameName: string;
  /** Where the QR code points: the location page narrowed to the lane. */
  url: string;
}

const MM_PER_PT = 25.4 / 72;
const fontFor = (heightMm: number, max: number) => Math.max(5, Math.min(max, Math.floor(heightMm / MM_PER_PT / 1.25)));

/** The fixed one-label design for lane labels, sized to the sheet's label. */
function laneTemplate(t: Translate, width: number, height: number): Template {
  const plugins = labelPlugins(t);
  const pad = Math.min(1.5, height * 0.08);
  const inner = height - 2 * pad;
  const qr = Math.max(4, Math.min(inner, width * 0.35));
  const textX = pad * 2 + qr;
  const textW = Math.max(5, width - textX - pad);
  const laneH = inner * 0.5;
  const boxH = inner * 0.28;
  const gameH = inner * 0.22;
  const text = (name: string, y: number, h: number, max: number, extra: Record<string, unknown> = {}) =>
    newElement(plugins, 'text', name, { x: textX, y, width: textW, height: h }, {
      content: '',
      fontSize: fontFor(h, max),
      dynamicFontSize: { min: 5, max: fontFor(h, max), fit: 'horizontal' },
      verticalAlignment: 'middle',
      ...extra,
    });
  return {
    basePdf: blankLabel(width, height),
    schemas: [
      [
        newElement(plugins, 'qrcode', 'laneUrl', { x: pad, y: pad + (inner - qr) / 2, width: qr, height: qr }, {
          content: 'https://example.com',
        }),
        text('laneName', pad, laneH, 28),
        text('boxName', pad + laneH, boxH, 11),
        text('gameName', pad + laneH + boxH, gameH, 9),
      ],
    ],
  };
}

/** One label per lane on the given sheet layout. */
export async function renderLaneLabels(opts: {
  sheet: SheetLayout;
  labels: LaneLabel[];
  skip?: number;
  outlines?: boolean;
  t: Translate;
}): Promise<Uint8Array> {
  const { width, height } = labelSize(opts.sheet);
  return renderTemplateSheets({
    sheet: opts.sheet,
    template: laneTemplate(opts.t, width, height),
    inputs: opts.labels.map((l) => ({
      laneUrl: l.url,
      laneName: l.laneName,
      boxName: l.boxName,
      gameName: l.gameName,
    })),
    skip: opts.skip,
    outlines: opts.outlines,
    t: opts.t,
  });
}
