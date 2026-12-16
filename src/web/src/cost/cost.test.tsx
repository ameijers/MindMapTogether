import { act, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/httpApi';
import { ChatPanel } from '../chat/ChatPanel';
import type { CostOverview } from '../map/types';
import { strings } from '../strings';
import { critic, node } from '../test/mapFixture';
import { fakeBackend, message, renderApp, renderInRoom } from '../test/testRoom';
import { CostMeter } from './CostMeter';
import { MyUsage } from './MyUsage';

const overview: CostOverview = {
  total: 0.42,
  budget: 10,
  currency: 'EUR',
  items: [
    { agent: 'critic', service: 'reasoning-model', cost: 0.3 },
    { agent: 'documents', service: 'content-understanding', cost: 0.07 },
    { agent: 'critic', service: 'fast-model', cost: 0.05 },
  ],
};

const open = async () => {
  await userEvent.click(screen.getByRole('button', { name: /^Cost of this map/ }));
  return within(await screen.findByRole('dialog'));
};

describe('the cost of a map', () => {
  it('follows what is used, and warns in time', async () => {
    const { events } = await renderInRoom(<CostMeter />);
    const button = screen.getByRole('button');
    expect(button).toHaveTextContent('€0.42');
    expect(button).toHaveAccessibleName('Cost of this map: €0.42');

    act(() => {
      events().onUsage({ mapId: 'map', mapCost: 8, currency: 'EUR' });
    });
    expect(button).toHaveAccessibleName(
      `Cost of this map: €8.00. ${strings.cost.states.nearlyUsed}`,
    );

    act(() => {
      events().onUsage({ mapId: 'map', mapCost: 10.02, currency: 'EUR' });
    });
    expect(button).toHaveAccessibleName(`Cost of this map: €10.02. ${strings.cost.states.used}`);
  });

  it('is split by agent and by service', async () => {
    await renderInRoom(<CostMeter />, { api: { getMapUsage: () => Promise.resolve(overview) } });
    const dialog = await open();

    const agents = within(await dialog.findByRole('region', { name: strings.cost.byAgent }));
    expect(agents.getAllByRole('definition').map((item) => item.textContent)).toEqual([
      '€0.35',
      '€0.07',
    ]);
    expect(agents.getByText(critic.displayName)).toBeInTheDocument();
    expect(agents.getByText(strings.cost.documents)).toBeInTheDocument();
    const services = within(dialog.getByRole('region', { name: strings.cost.byService }));
    expect(services.getByText(strings.cost.services['reasoning-model'])).toBeInTheDocument();
  });

  it('leads to the cost per run', async () => {
    const { room } = await renderInRoom(<CostMeter />);
    const dialog = await open();
    await userEvent.click(dialog.getByRole('button', { name: strings.cost.perRun }));
    expect(room.ui.getState().rightTab).toBe('activity');
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('lets the owner change the budgets', async () => {
    const updateSettings = vi.fn(() => Promise.resolve());
    const { room } = await renderInRoom(<CostMeter />, { api: { updateSettings } });
    const dialog = await open();
    const save = dialog.getByRole('button', { name: strings.common.save });
    const budget = dialog.getByRole('spinbutton', { name: strings.cost.mapBudget });
    expect(save).toBeDisabled();

    await userEvent.clear(budget);
    expect(dialog.getByText(strings.cost.wrongBudget(1000))).toBeInTheDocument();
    await userEvent.type(budget, '25');
    await userEvent.click(save);

    expect(updateSettings).toHaveBeenCalledWith('map', { mapBudget: 25, runBudget: 1 });
    expect(room.live.getState().settings.mapBudget).toBe(25);
    expect(dialog.getByText('€0.42 of €25.00')).toBeInTheDocument();
  });

  it('explains a refusal', async () => {
    await renderInRoom(<CostMeter />, {
      api: {
        updateSettings: () => Promise.reject(new ApiError(403, 'Only the owner can do this.')),
      },
    });
    const dialog = await open();
    await userEvent.type(dialog.getByRole('spinbutton', { name: strings.cost.mapBudget }), '0');
    await userEvent.click(dialog.getByRole('button', { name: strings.common.save }));
    expect(await dialog.findByRole('alert')).toHaveTextContent('Only the owner can do this.');
  });

  it('lets the owner choose how far the agents go, Thorough until then', async () => {
    const updateSettings = vi.fn(() => Promise.resolve());
    const { room } = await renderInRoom(<CostMeter />, { api: { updateSettings } });
    const dialog = await open();
    const choices = dialog.getByRole('radiogroup', { name: strings.cost.reach.title });
    expect(within(choices).getByRole('radio', { name: /^Thorough/ })).toBeChecked();

    await userEvent.click(within(choices).getByRole('radio', { name: /^Deep/ }));

    expect(updateSettings).toHaveBeenCalledWith('map', { reach: 'Deep' });
    expect(room.live.getState().settings.reach).toBe('Deep');
  });

  it('shows the others how far the agents go, without the choice', async () => {
    await renderInRoom(<CostMeter />, { role: 'Editor' });
    const dialog = await open();
    expect(dialog.queryByRole('radiogroup')).not.toBeInTheDocument();
    expect(dialog.getByText(strings.cost.reach.onlyOwner)).toBeInTheDocument();
    expect(dialog.getByText(/^Thorough:/)).toBeInTheDocument();
  });

  it('shows the others the budget, but not the form', async () => {
    await renderInRoom(<CostMeter />, { role: 'Editor' });
    const dialog = await open();
    expect(dialog.getByText('€0.42 of €10.00')).toBeInTheDocument();
    expect(dialog.getByText(strings.cost.onlyOwner)).toBeInTheDocument();
    expect(dialog.queryByRole('spinbutton')).not.toBeInTheDocument();
  });
});

describe('the cost of a message', () => {
  it('is only there for agents', async () => {
    await renderInRoom(<ChatPanel />, {
      map: { nodes: [node('root', null)] },
      messages: [message('m1'), message('m2', { author: critic, cost: 0.0042 })],
    });
    expect(screen.getAllByTitle(strings.cost.ofMessage)).toHaveLength(1);
    expect(screen.getByText('<€0.01')).toBeInTheDocument();
  });
});

describe('my usage this month', () => {
  it('shows what is used of the budget', async () => {
    const { backend } = fakeBackend({
      getMyUsage: () => Promise.resolve({ ...overview, total: 10 }),
    });
    renderApp(<MyUsage />, backend);
    expect(await screen.findByText(/€10\.00 of €10\.00/)).toBeInTheDocument();
    expect(screen.getByText(strings.cost.mineUsed)).toBeInTheDocument();
  });

  it('is left out when it cannot be loaded', async () => {
    const getMyUsage = vi.fn(() => Promise.reject(new Error('No connection.')));
    const { container } = renderApp(<MyUsage />, fakeBackend({ getMyUsage }).backend);
    await vi.waitFor(() => {
      expect(getMyUsage).toHaveBeenCalled();
    });
    expect(container.querySelector('section')).toBeNull();
  });
});
