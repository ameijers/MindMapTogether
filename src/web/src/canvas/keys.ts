import type { Placed } from '../map/layout';
import type { Direction } from '../room/neighbour';
import type { RoomSession } from '../room/session';

const directions: Readonly<Record<string, Direction>> = {
  ArrowLeft: 'left',
  ArrowRight: 'right',
  ArrowUp: 'up',
  ArrowDown: 'down',
};

type KeyPress = Pick<KeyboardEvent, 'key' | 'ctrlKey' | 'metaKey' | 'shiftKey' | 'altKey'>;

/** Keyboard shortcuts of the canvas (README section 3.2). Returns whether the key was used. */
export function handleKey(
  { key, ctrlKey, metaKey, shiftKey, altKey }: KeyPress,
  { ui, actions }: Pick<RoomSession, 'ui' | 'actions'>,
  layout: ReadonlyMap<string, Placed>,
): boolean {
  const { selectedNodeId, selectedLinkId } = ui.getState();
  if (altKey) {
    return false;
  }

  if (ctrlKey || metaKey) {
    const letter = key.toLowerCase();
    if (letter === 'y' || (letter === 'z' && shiftKey)) {
      actions.redo();
      return true;
    }
    if (letter === 'z') {
      actions.undo();
      return true;
    }
    if (key === 'Enter' && selectedNodeId !== null) {
      actions.openDetails(selectedNodeId);
      return true;
    }
    if (letter === 'g' && selectedNodeId !== null) {
      actions.makeGroup(selectedNodeId);
      return true;
    }
    return false;
  }

  const direction = directions[key];
  if (direction) {
    actions.navigate(direction, layout);
    return true;
  }

  // A link chosen from a node's menu waits for the node it goes to.
  if (key === 'Escape' && actions.cancelLink()) {
    return true;
  }
  if (key === 'Enter' && !shiftKey && selectedNodeId !== null && actions.linkTo(selectedNodeId)) {
    return true;
  }

  if (key === 'Escape') {
    if (selectedNodeId === null && selectedLinkId === null) {
      return false;
    }
    actions.select(null);
    return true;
  }
  if (key === 'Delete' || key === 'Backspace') {
    actions.remove();
    return true;
  }

  // Without a selection Tab goes to the next part of the page, as everywhere else.
  if (selectedNodeId === null || shiftKey) {
    return false;
  }
  switch (key) {
    case 'Enter':
      actions.addSibling(selectedNodeId);
      return true;
    case 'Tab':
      actions.addChild(selectedNodeId);
      return true;
    case 'F2':
      actions.edit(selectedNodeId);
      return true;
    case ' ':
      actions.toggleCollapsed(selectedNodeId);
      return true;
    default:
      return false;
  }
}
