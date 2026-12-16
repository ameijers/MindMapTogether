import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { maxBriefLength } from '../map/types';
import { strings } from '../strings';
import { renderInRoom } from '../test/testRoom';
import { BriefPanel } from './BriefPanel';

describe('the brief of a map', () => {
  it('is written by editors and saved for everybody', async () => {
    const updateSettings = vi.fn(() => Promise.resolve());
    const { room } = await renderInRoom(<BriefPanel />, {
      role: 'Editor',
      api: { updateSettings },
    });
    const save = screen.getByRole('button', { name: strings.brief.save });
    expect(save).toBeDisabled();

    await userEvent.type(screen.getByRole('textbox', { name: strings.brief.label }), ' 40 guests ');
    await userEvent.click(save);

    expect(updateSettings).toHaveBeenCalledWith('map', { brief: ' 40 guests ' });
    expect(room.live.getState().settings.brief).toBe('40 guests');
    expect(await screen.findByRole('status')).toHaveTextContent(strings.brief.saved);
  });

  it('shows what others add while nobody is typing, and keeps a draft', async () => {
    const { room } = await renderInRoom(<BriefPanel />);
    const box = screen.getByRole('textbox', { name: strings.brief.label });
    act(() => {
      room.live.setState(({ settings }) => ({ settings: { ...settings, brief: '- In June.' } }));
    });
    expect(box).toHaveValue('- In June.');

    await userEvent.type(box, ' Mine');
    act(() => {
      room.live.setState(({ settings }) => ({ settings: { ...settings, brief: 'Other' } }));
    });
    expect(box).toHaveValue('- In June. Mine');

    await userEvent.click(screen.getByRole('button', { name: strings.brief.undo }));
    expect(box).toHaveValue('Other');
  });

  it('cannot be longer than the agents read', async () => {
    await renderInRoom(<BriefPanel />);
    const box = screen.getByRole('textbox', { name: strings.brief.label });
    await userEvent.click(box);
    await userEvent.paste('x'.repeat(maxBriefLength + 1));

    expect(screen.getByRole('button', { name: strings.brief.save })).toBeDisabled();
    expect(
      screen.getByText(strings.brief.length(maxBriefLength + 1, maxBriefLength)),
    ).toBeInTheDocument();
  });

  it('is only read by viewers', async () => {
    const { room } = await renderInRoom(<BriefPanel />, { role: 'Viewer' });
    expect(screen.getByText(strings.brief.empty)).toBeInTheDocument();
    act(() => {
      room.live.setState(({ settings }) => ({ settings: { ...settings, brief: '40 guests' } }));
    });
    expect(screen.getByText('40 guests')).toBeInTheDocument();
    expect(screen.queryByRole('textbox')).toBeNull();
  });
});
