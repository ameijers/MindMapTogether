import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { MapRole } from '../map/types';
import { strings } from '../strings';
import { critic } from '../test/mapFixture';
import { message, renderInRoom } from '../test/testRoom';
import { ChatPanel } from './ChatPanel';

const startButton = () => screen.queryByRole('button', { name: strings.chat.start.button });

async function openChat(
  options: { phase?: 'Seed' | 'Diverge'; role?: MapRole; agentSpoke?: boolean } = {},
) {
  const startAgents = vi.fn(() => Promise.resolve());
  await renderInRoom(<ChatPanel />, {
    map: { phase: options.phase ?? 'Seed' },
    role: options.role ?? 'Owner',
    messages: options.agentSpoke ? [message('m1', { author: critic, content: 'Hello.' })] : [],
    api: { startAgents },
  });
  return startAgents;
}

describe('the agents on a new map', () => {
  it('wait until somebody lets them start', async () => {
    const startAgents = await openChat();
    expect(screen.getByText(strings.chat.start.text)).toBeInTheDocument();

    await userEvent.click(startButton() ?? document.body);

    expect(startAgents).toHaveBeenCalledWith('map');
    await waitFor(() => {
      expect(startButton()).not.toBeInTheDocument();
    });
  });

  it.each([
    ['an agent has spoken', { agentSpoke: true }],
    ['the map is past Seed', { phase: 'Diverge' as const }],
    ['somebody may only read', { role: 'Viewer' as const }],
  ])('have nothing to wait for when %s', async (_, options) => {
    await openChat(options);
    expect(startButton()).not.toBeInTheDocument();
  });
});
