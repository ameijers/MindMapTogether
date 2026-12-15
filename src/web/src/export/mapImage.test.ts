import { describe, expect, it, vi } from 'vitest';
import { imageFrame, isPartOfImage, suggestionClass, takePicture, withLines } from './mapImage';

vi.mock('html-to-image', () => ({
  toBlob: vi.fn(() => Promise.resolve(new Blob(['png'], { type: 'image/png' }))),
  toSvg: vi.fn(() =>
    Promise.resolve(
      `data:image/svg+xml;charset=utf-8,${encodeURIComponent('<svg width="10">a &amp; b</svg>')}`,
    ),
  ),
}));

const { toBlob, toSvg } = await import('html-to-image');

describe('imageFrame', () => {
  it('holds the whole map with room around it, also what is left of or above zero', () => {
    const frame = imageFrame({ x: -100, y: -50, width: 800, height: 400 }, 2);

    expect(frame).toEqual({
      width: 864,
      height: 464,
      transform: 'translate(132px, 82px) scale(1)',
      pixelRatio: 2,
    });
  });

  it('keeps a large map within what a browser can draw', () => {
    const frame = imageFrame({ x: 0, y: 0, width: 9936, height: 1000 }, 2);

    expect(frame.width).toBe(10000);
    expect(frame.width * frame.pixelRatio).toBeLessThanOrEqual(8000);
  });

  it('is never less sharp than the map itself on a small map', () => {
    expect(imageFrame({ x: 0, y: 0, width: 100, height: 100 }, 0.5).pixelRatio).toBe(1);
  });
});

describe('isPartOfImage', () => {
  it('leaves suggestions out', () => {
    const ghost = document.createElement('div');
    ghost.classList.add('react-flow__node', suggestionClass);
    const node = document.createElement('div');
    node.classList.add('react-flow__node');

    expect(isPartOfImage(ghost)).toBe(false);
    expect(isPartOfImage(node)).toBe(true);
  });
});

describe('takePicture', () => {
  const viewport = document.createElement('div');
  const bounds = { x: 0, y: 0, width: 200, height: 100 };

  it('makes a PNG of the whole map, without suggestions', async () => {
    const png = await takePicture(viewport, bounds, 'png', 'rgb(250, 250, 250)');

    expect(png.type).toBe('image/png');
    expect(toBlob).toHaveBeenCalledWith(
      viewport,
      expect.objectContaining({
        backgroundColor: 'rgb(250, 250, 250)',
        width: 264,
        height: 164,
        filter: isPartOfImage,
        style: expect.objectContaining({ transform: 'translate(32px, 32px) scale(1)' }) as unknown,
      }),
    );
  });

  it('makes an SVG file of its own, with the background behind the whole picture', async () => {
    const svg = await takePicture(viewport, bounds, 'svg', 'rgb(31, 31, 31)');

    expect(svg.type).toBe('image/svg+xml');
    expect(await svg.text()).toBe(
      '<svg width="10"><rect width="100%" height="100%" fill="rgb(31, 31, 31)"/>a &amp; b</svg>',
    );
    expect(toSvg).toHaveBeenCalledWith(
      viewport,
      expect.objectContaining({ backgroundColor: undefined }),
    );
  });
});

describe('withLines', () => {
  function box(left: number, top: number, width: number, height: number): DOMRect {
    return DOMRect.fromRect({ x: left, y: top, width, height });
  }

  it('makes room for labels and lines outside the nodes, but not for hidden suggestions', () => {
    const pane = document.createElement('div');
    const viewport = document.createElement('div');
    viewport.style.transform = 'translate(100px, 50px) scale(0.5)';
    const labels = document.createElement('div');
    labels.className = 'react-flow__edgelabel-renderer';
    const label = document.createElement('div');
    const ghost = document.createElement('div');
    ghost.style.visibility = 'hidden';
    labels.append(label, ghost);
    viewport.append(labels);
    pane.append(viewport);
    vi.spyOn(pane, 'getBoundingClientRect').mockReturnValue(box(10, 10, 800, 600));
    // On the screen: 20 pixels left of where the map starts, so 40 in the map at half size.
    vi.spyOn(label, 'getBoundingClientRect').mockReturnValue(box(90, 60, 30, 10));
    vi.spyOn(ghost, 'getBoundingClientRect').mockReturnValue(box(0, 0, 500, 500));

    expect(withLines(viewport, { x: 0, y: 0, width: 400, height: 200 })).toEqual({
      x: -40,
      y: 0,
      width: 440,
      height: 200,
    });
  });
});
