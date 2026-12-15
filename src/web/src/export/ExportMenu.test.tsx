import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/httpApi';
import { save } from '../common/download';
import type { ExportFormat } from '../map/types';
import { strings } from '../strings';
import { renderInRoom } from '../test/testRoom';
import { ExportMenu } from './ExportMenu';

vi.mock('../common/download', async (original) => ({
  ...(await original<typeof import('../common/download')>()),
  save: vi.fn(),
}));

const saved = vi.mocked(save);
const picture = new Blob(['png'], { type: 'image/png' });

async function choose(item: string) {
  const user = userEvent.setup();
  await user.click(screen.getByRole('button', { name: strings.exports.menu }));
  await user.click(await screen.findByRole('menuitem', { name: item }));
}

describe('ExportMenu', () => {
  beforeEach(() => {
    saved.mockClear();
  });

  it('downloads a file that the server makes, also for a Viewer', async () => {
    const exportMap = vi.fn((_mapId: string, format: ExportFormat) =>
      Promise.resolve({ content: new Blob(['# Coffee bar']), fileName: `Coffee bar.${format}` }),
    );
    await renderInRoom(<ExportMenu />, { role: 'Viewer', api: { exportMap } });

    await choose(strings.exports.markdown);

    await waitFor(() => {
      expect(saved).toHaveBeenCalledWith(expect.any(Blob), 'Coffee bar.markdown');
    });
    expect(exportMap).toHaveBeenCalledWith('map', 'markdown');
  });

  it('makes an image of the map in the browser', async () => {
    const { room } = await renderInRoom(<ExportMenu />);
    const takePicture = vi.fn(() => Promise.resolve(picture));
    room.ui.setState({ takePicture });

    await choose(strings.exports.svg);

    await waitFor(() => {
      expect(saved).toHaveBeenCalledWith(
        picture,
        expect.stringMatching(/^Coffee bar \d{4}-\d{2}-\d{2}\.svg$/),
      );
    });
    expect(takePicture).toHaveBeenCalledWith('svg');
  });

  it('cannot make an image without the canvas', async () => {
    await renderInRoom(<ExportMenu />);
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: strings.exports.menu }));

    expect(await screen.findByRole('menuitem', { name: strings.exports.png })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('sends the image of the map along with a Word report', async () => {
    const exportMap = vi.fn(() =>
      Promise.resolve({ content: new Blob(['docx']), fileName: 'Coffee bar.docx' }),
    );
    const { room } = await renderInRoom(<ExportMenu />, { api: { exportMap } });
    room.ui.setState({ takePicture: () => Promise.resolve(picture) });

    await choose(strings.exports.word);

    await waitFor(() => {
      expect(saved).toHaveBeenCalledWith(expect.any(Blob), 'Coffee bar.docx');
    });
    expect(exportMap).toHaveBeenCalledWith('map', 'word', picture);
  });

  it('makes the report without an image when the image fails, and says so', async () => {
    const exportMap = vi.fn(() =>
      Promise.resolve({ content: new Blob(['docx']), fileName: 'Coffee bar.docx' }),
    );
    const { room } = await renderInRoom(<ExportMenu />, { api: { exportMap } });
    room.ui.setState({ takePicture: () => Promise.reject(new Error('No canvas')) });

    await choose(strings.exports.word);

    await waitFor(() => {
      expect(saved).toHaveBeenCalled();
    });
    expect(exportMap).toHaveBeenCalledWith('map', 'word', undefined);
    expect(room.ui.getState().notice?.text).toBe(strings.exports.imageFailed);
  });

  it('explains what went wrong', async () => {
    const exportMap = vi.fn(() => Promise.reject(new ApiError(400, 'This format does not exist.')));
    const { room } = await renderInRoom(<ExportMenu />, { api: { exportMap } });

    await choose(strings.exports.opml);

    await waitFor(() => {
      expect(room.ui.getState().notice?.text).toBe('This format does not exist.');
    });
    expect(saved).not.toHaveBeenCalled();

    exportMap.mockImplementation(() => Promise.reject(new Error('Network')));
    await choose(strings.exports.json);
    await waitFor(() => {
      expect(room.ui.getState().notice?.text).toBe(strings.exports.failed);
    });
  });
});
