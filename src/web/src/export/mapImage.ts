import { toBlob, toSvg } from 'html-to-image';
import type { Bounds } from '../canvas/canvasItems';

export type ImageFormat = 'png' | 'svg';

/** Marks a node, line or label on the canvas that is a suggestion, so that it stays out of an image. */
export const suggestionClass = 'mm-suggestion';

/** Room around the map. */
const padding = 32;

/** Browsers refuse larger canvases, and nobody needs a sharper picture of a map. */
const maxPixels = 8000;

export interface ImageFrame {
  readonly width: number;
  readonly height: number;
  /** Puts the map in the frame, at its own size. */
  readonly transform: string;
  /** Sharper on a screen that has more pixels, but never larger than maxPixels. */
  readonly pixelRatio: number;
}

export function imageFrame(bounds: Bounds, devicePixelRatio = 2): ImageFrame {
  const width = Math.ceil(bounds.width + 2 * padding);
  const height = Math.ceil(bounds.height + 2 * padding);
  return {
    width,
    height,
    transform: `translate(${String(padding - bounds.x)}px, ${String(padding - bounds.y)}px) scale(1)`,
    pixelRatio: Math.min(Math.max(devicePixelRatio, 1), maxPixels / width, maxPixels / height),
  };
}

export function isPartOfImage(node: HTMLElement): boolean {
  return !(node instanceof Element && node.classList.contains(suggestionClass));
}

/**
 * An image of the whole map, also of what is outside the screen. `viewport` is the element of React
 * Flow that holds the nodes and lines; `bounds` are those of the accepted nodes.
 */
export async function takePicture(
  viewport: HTMLElement,
  bounds: Bounds,
  format: ImageFormat,
  backgroundColor: string,
): Promise<Blob> {
  const restore = prepare(viewport);
  const frame = imageFrame(withLines(viewport, bounds), window.devicePixelRatio);
  const options = {
    backgroundColor,
    width: frame.width,
    height: frame.height,
    pixelRatio: frame.pixelRatio,
    // Our fonts come with the system; looking for web fonts only costs time.
    skipFonts: true,
    filter: isPartOfImage,
    style: {
      width: `${String(frame.width)}px`,
      height: `${String(frame.height)}px`,
      transform: frame.transform,
    },
  };

  try {
    if (format === 'svg') {
      // The background of an SVG would move along with the map; a rectangle behind it does not.
      const url = await toSvg(viewport, { ...options, backgroundColor: undefined });
      const svg = decodeURIComponent(url.slice(url.indexOf(',') + 1));
      const start = svg.indexOf('>') + 1;
      const background = `<rect width="100%" height="100%" fill="${escapeAttribute(backgroundColor)}"/>`;
      return new Blob([svg.slice(0, start), background, svg.slice(start)], {
        type: 'image/svg+xml',
      });
    }
    const png = await toBlob(viewport, options);
    if (!png) {
      throw new Error('The browser could not make an image of the map.');
    }
    return png;
  } finally {
    restore();
  }
}

/**
 * The bounds of the nodes, made larger for lines and labels that go outside them, such as a link that
 * curves around the nodes. Measured on the page, in the coordinates of the map.
 */
export function withLines(viewport: HTMLElement, bounds: Bounds): Bounds {
  const parent = viewport.parentElement?.getBoundingClientRect();
  // React Flow writes it as "translate(Xpx, Ypx) scale(Z)".
  const numbers = /translate\(([-\d.e]+)px, ?([-\d.e]+)px\) scale\(([-\d.e]+)\)/.exec(
    viewport.style.transform,
  );
  const [dx, dy, zoom] = (numbers?.slice(1) ?? []).map(Number);
  if (!parent || dx === undefined || dy === undefined || !zoom || zoom <= 0) {
    return bounds;
  }
  let left = bounds.x;
  let top = bounds.y;
  let right = bounds.x + bounds.width;
  let bottom = bounds.y + bounds.height;
  const parts = viewport.querySelectorAll('path, .react-flow__edgelabel-renderer > *');
  for (const part of parts) {
    const box = part.getBoundingClientRect();
    if (getComputedStyle(part).visibility === 'hidden' || box.width + box.height === 0) {
      continue;
    }
    left = Math.min(left, (box.left - parent.left - dx) / zoom);
    top = Math.min(top, (box.top - parent.top - dy) / zoom);
    right = Math.max(right, (box.right - parent.left - dx) / zoom);
    bottom = Math.max(bottom, (box.bottom - parent.top - dy) / zoom);
  }
  return { x: left, y: top, width: right - left, height: bottom - top };
}

/**
 * Two things that the copy of html-to-image misses, put right on the page for a moment: the filter
 * does not reach lines inside an SVG, and the colours of lines are CSS variables, which do not exist
 * in an image of its own. Returns what puts the page back as it was.
 */
export function prepare(viewport: HTMLElement): () => void {
  const undo: (() => void)[] = [];
  for (const element of viewport.querySelectorAll<HTMLElement | SVGElement>(
    `.${suggestionClass}`,
  )) {
    const before = element.style.visibility;
    element.style.visibility = 'hidden';
    undo.push(() => {
      element.style.visibility = before;
    });
  }
  for (const path of viewport.querySelectorAll<SVGPathElement>('path')) {
    const before = path.style.stroke;
    path.style.stroke = getComputedStyle(path).stroke;
    undo.push(() => {
      path.style.stroke = before;
    });
  }
  return () => {
    for (const step of undo) {
      step();
    }
  };
}

function escapeAttribute(text: string): string {
  return text.replace(/[&<>"]/g, (character) => `&#${String(character.charCodeAt(0))};`);
}
