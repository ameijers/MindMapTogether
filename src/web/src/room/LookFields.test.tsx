import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import type { MapNode } from '../map/types';
import { strings } from '../strings';
import { node } from '../test/mapFixture';
import { renderInRoom } from '../test/testRoom';
import { LookFields } from './LookFields';

async function renderLook(item: MapNode, role: 'Owner' | 'Viewer' = 'Owner') {
  return renderInRoom(<LookFields node={item} />, {
    map: { nodes: [node('root', null), item] },
    role,
  });
}

describe('LookFields', () => {
  it('changes the colour and keeps the rest of the look', async () => {
    const { submit } = await renderLook(
      node('a', 'root', { style: { color: null, icon: 'Star', shape: null } }),
    );

    await userEvent.click(
      screen.getByRole('radio', { name: strings.look.colorLabel(strings.look.colors.Green) }),
    );

    expect(submit).toHaveBeenCalledWith({
      kind: 'SetStyle',
      nodeId: 'a',
      style: { color: 'Green', icon: 'Star', shape: null },
    });
  });

  it('goes back to the standard look when nothing is left', async () => {
    const { submit } = await renderLook(
      node('a', 'root', { style: { color: null, icon: null, shape: 'Pill' } }),
    );

    await userEvent.click(screen.getByRole('combobox', { name: strings.look.shape }));
    await userEvent.click(screen.getByRole('option', { name: strings.look.shapes.Rounded }));

    expect(submit).toHaveBeenCalledWith({ kind: 'SetStyle', nodeId: 'a', style: null });
  });

  it('lets a viewer see the look but not change it', async () => {
    await renderLook(
      node('a', 'root', { style: { color: null, icon: 'Flag', shape: null } }),
      'Viewer',
    );

    expect(screen.getByRole('combobox', { name: strings.look.icon })).toBeDisabled();
    expect(screen.getByRole('combobox', { name: strings.look.icon })).toHaveTextContent(
      strings.look.icons.Flag,
    );
  });
});
