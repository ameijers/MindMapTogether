import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { RelationSuggestion } from '../map/types';
import { strings } from '../strings';
import { node } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { LinkDialog } from './LinkDialog';

const nodes = [
  node('root', null),
  node('a', 'root', { label: 'Open the bar' }),
  node('b', 'root', { label: 'Get a permit' }),
];

async function drawLink(
  answer: Promise<RelationSuggestion | null>,
  role: 'Owner' | 'Editor' = 'Owner',
) {
  const suggestRelation = vi.fn(() => answer);
  const updateSettings = vi.fn(() => Promise.resolve());
  const opened = await renderInRoom(<LinkDialog />, {
    map: { nodes },
    role,
    api: { suggestRelation, updateSettings },
  });
  act(() => {
    opened.room.actions.startLink('a', 'b');
  });
  return { ...opened, suggestRelation, updateSettings };
}

function choice(relation: keyof typeof strings.relations) {
  return screen.getByRole('button', { name: new RegExp(strings.relations[relation]) });
}

describe('LinkDialog', () => {
  it('pre-selects what the Facilitator suggests, and Enter takes it', async () => {
    const { submit, suggestRelation } = await drawLink(
      Promise.resolve({ relation: 'DependsOn', reason: 'The bar needs the permit first.' }),
    );

    expect(
      await screen.findByText(strings.canvas.linkSuggested('The bar needs the permit first.')),
    ).toBeInTheDocument();
    expect(suggestRelation).toHaveBeenCalledWith('map', 'a', 'b');
    expect(choice('DependsOn')).toHaveFocus();
    expect(choice('DependsOn')).toHaveTextContent(strings.canvas.linkSuggestion);

    await userEvent.keyboard('{Enter}');
    expect(submit).toHaveBeenCalledWith(
      expect.objectContaining({ kind: 'AddEdge', fromId: 'a', toId: 'b', relation: 'DependsOn' }),
    );
  });

  it('can be answered before the suggestion arrives', async () => {
    const { submit } = await drawLink(new Promise(() => undefined));

    expect(screen.getByText(strings.canvas.linkThinking)).toBeInTheDocument();
    await userEvent.click(choice('Supports'));

    expect(submit).toHaveBeenCalledWith(expect.objectContaining({ relation: 'Supports' }));
    expect(screen.queryByText(strings.canvas.linkThinking)).not.toBeInTheDocument();
  });

  it('works as before without a suggestion', async () => {
    await drawLink(Promise.resolve(null), 'Editor');

    await vi.waitFor(() => {
      expect(screen.queryByText(strings.canvas.linkThinking)).not.toBeInTheDocument();
    });
    expect(screen.queryByText(strings.canvas.linkSuggestion)).not.toBeInTheDocument();
    // Only the owner switches the suggestions off.
    expect(
      screen.queryByRole('switch', { name: strings.canvas.linkSuggestSetting }),
    ).not.toBeInTheDocument();
  });

  it('can put the second node under the first one too, also as the suggestion', async () => {
    const { submit } = await drawLink(
      Promise.resolve({ relation: null, reason: 'The permit is a step of opening.', under: true }),
    );
    const under = screen.getByRole('button', { name: new RegExp(strings.canvas.linkUnder) });

    await vi.waitFor(() => {
      expect(under).toHaveFocus();
    });
    expect(under).toHaveTextContent('Get a permit');
    await userEvent.click(under);

    expect(submit).toHaveBeenCalledWith({ kind: 'AddParent', nodeId: 'b', parentId: 'a' });
  });

  it('lets the owner switch the suggestions off', async () => {
    const { updateSettings } = await drawLink(Promise.resolve(null));

    await userEvent.click(screen.getByRole('switch', { name: strings.canvas.linkSuggestSetting }));

    expect(updateSettings).toHaveBeenCalledWith('map', { suggestRelations: false });
    await vi.waitFor(() => {
      expect(
        screen.getByRole('switch', { name: strings.canvas.linkSuggestSetting }),
      ).not.toBeChecked();
    });
  });
});
