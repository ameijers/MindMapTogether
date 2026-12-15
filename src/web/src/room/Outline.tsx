import {
  makeStyles,
  mergeClasses,
  tokens,
  Tree,
  TreeItem,
  TreeItemLayout,
} from '@fluentui/react-components';
import { LinkRegular } from '@fluentui/react-icons';
import { useEffect, useRef, type KeyboardEvent, type MouseEvent } from 'react';
import { matches } from '../canvas/nodeData';
import { NodeEditor } from '../canvas/NodeEditor';
import { nodeLook } from '../canvas/nodeLook';
import { colorLook } from '../look/look';
import { findNode, type MapState } from '../map/state';
import { childrenInGroups, extraChildrenOf, groupOf } from '../map/structure';
import type { MapNode } from '../map/types';
import { strings } from '../strings';
import { useCanEdit, useMapState, useRoom, useUi } from './RoomContext';
import type { RoomSession } from './session';
import type { DraftNode } from './uiStore';

const useStyles = makeStyles({
  item: {
    borderRadius: tokens.borderRadiusMedium,
  },
  label: {
    display: 'block',
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
  layout: {
    // Lets the label shrink, so that a long text does not make the panel scroll sideways.
    '& .fui-TreeItemLayout__main': { minWidth: 0, flexGrow: 1 },
  },
  selected: {
    backgroundColor: tokens.colorNeutralBackground1Selected,
    fontWeight: tokens.fontWeightSemibold,
  },
  ghost: {
    fontStyle: 'italic',
    color: tokens.colorNeutralForeground3,
  },
  dimmed: {
    opacity: 0.4,
  },
  also: {
    fontStyle: 'italic',
    color: tokens.colorNeutralForeground2,
  },
  group: {
    maxWidth: '96px',
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
    fontSize: tokens.fontSizeBase100,
    fontWeight: tokens.fontWeightSemibold,
  },
  editor: {
    flexGrow: 1,
    minWidth: 0,
    padding: '0 4px',
    borderRadius: tokens.borderRadiusSmall,
    backgroundColor: tokens.colorNeutralBackground1,
    outline: `${tokens.strokeWidthThin} solid ${tokens.colorBrandStroke1}`,
  },
});

const itemAttribute = 'data-outline';

/** Gives the keyboard to an item of the outline, once it is on the screen. */
function focusItem(nodeId: string): void {
  requestAnimationFrame(() => {
    document.querySelector<HTMLElement>(`[${itemAttribute}="${CSS.escape(nodeId)}"]`)?.focus();
  });
}

/**
 * The same map as a list. Folded branches are folded here and on the canvas. People who may edit can
 * also write the map here: Enter adds a node, Tab and Shift+Tab move it in and out, Alt with the arrow
 * keys moves it up and down, F2 renames it and Delete removes it.
 */
export function Outline() {
  const state = useMapState();
  const { actions } = useRoom();
  const collapsed = useUi((ui) => ui.collapsed);
  const isTyping = useUi(
    (ui) => ui.typingIn === 'outline' && (ui.draft !== null || ui.editingNodeId !== null),
  );
  const selectedNodeId = useUi((ui) => ui.selectedNodeId);
  const canEdit = useCanEdit();

  // Back to the list after typing, on the node that was written.
  const wasTyping = useRef(false);
  useEffect(() => {
    if (wasTyping.current && !isTyping && selectedNodeId !== null) {
      focusItem(selectedNodeId);
    }
    wasTyping.current = isTyping;
  }, [isTyping, selectedNodeId]);

  const root = findNode(state, state.rootNodeId);
  if (!root) {
    return null;
  }
  return (
    <Tree
      aria-label={strings.left.outline}
      aria-description={canEdit ? strings.left.outlineHint : undefined}
      size="small"
      openItems={Object.keys(state.nodes).filter((id) => !collapsed.has(id))}
      onOpenChange={(_, { value }) => {
        actions.toggleCollapsed(String(value));
      }}
    >
      <OutlineItem state={state} node={root} />
    </Tree>
  );
}

interface OutlineItemProps {
  readonly state: MapState;
  readonly node: MapNode;
}

function OutlineItem({ state, node }: OutlineItemProps) {
  const styles = useStyles();
  const room = useRoom();
  const { actions } = room;
  const canEdit = useCanEdit();
  const isSelected = useUi((ui) => ui.selectedNodeId === node.id);
  const isEditing = useUi((ui) => ui.editingNodeId === node.id && ui.typingIn === 'outline');
  const draft = useUi((ui) =>
    ui.typingIn === 'outline' && ui.draft?.parentId === node.id ? ui.draft : null,
  );
  const filters = useUi((ui) => ui.filters);
  const children = childrenInGroups(state, node.id);
  const alsoHere = extraChildrenOf(state, node.id);
  const group = groupOf(state, node);
  const { icon: Icon, color } = nodeLook[node.type];
  const isRoot = node.id === state.rootNodeId;

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    // Keys of the items further down come here too.
    if (event.target !== event.currentTarget || !canEdit) {
      return;
    }
    const done = handleOutlineKey(event, node.id, room);
    if (done) {
      event.preventDefault();
      event.stopPropagation();
    }
  }

  const items: (MapNode | DraftNode)[] = [...children];
  if (draft) {
    const place = children.findIndex((child) => child.id === draft.beforeNodeId);
    items.splice(place === -1 ? items.length : place, 0, draft);
  }

  return (
    <TreeItem
      itemType={items.length + alsoHere.length > 0 ? 'branch' : 'leaf'}
      value={node.id}
      className={styles.item}
      {...{ [itemAttribute]: node.id }}
      onKeyDown={onKeyDown}
      onPaste={(event) => {
        if (
          event.target === event.currentTarget &&
          actions.pasteList(event.clipboardData.getData('text/plain'), node.id)
        ) {
          event.preventDefault();
          event.stopPropagation();
        }
      }}
      onFocus={(event) => {
        if (event.target === event.currentTarget && !isSelected) {
          actions.select(node.id);
        }
      }}
    >
      <TreeItemLayout
        className={mergeClasses(
          styles.layout,
          isSelected && styles.selected,
          node.status === 'Proposed' && styles.ghost,
          !isRoot && !matches(node, filters) && styles.dimmed,
        )}
        iconBefore={isRoot ? undefined : <Icon style={{ color }} />}
        aside={
          group && (
            <span
              className={styles.group}
              style={{ color: colorLook[group.color].text }}
              title={group.label}
            >
              {group.label}
            </span>
          )
        }
        onClick={(event) => {
          // Only the arrow folds and unfolds; a click on the text goes to the node.
          if (!isOnArrow(event.target) && !isEditing) {
            event.preventDefault();
            actions.reveal(node.id);
          }
        }}
      >
        {isEditing ? (
          <span className={styles.editor} onClick={keepClick} onMouseDown={keepClick}>
            <NodeEditor
              text={node.label}
              onSave={(text) => {
                actions.finishEdit(node.id, text);
              }}
              onSaveAndAddChild={(text) => {
                actions.finishEdit(node.id, text);
                if (text.trim()) {
                  actions.addChild(node.id, 'outline');
                }
              }}
              onCancel={actions.cancelEdit}
            />
          </span>
        ) : (
          <span className={styles.label} title={node.label}>
            {node.label}
          </span>
        )}
      </TreeItemLayout>
      {items.length + alsoHere.length > 0 && (
        <Tree>
          {items.map((item) =>
            'label' in item ? (
              <OutlineItem key={item.id} state={state} node={item} />
            ) : (
              <DraftItem key={item.nodeId} draft={item} />
            ),
          )}
          {alsoHere.map((child) => (
            <AlsoItem key={child.id} parentId={node.id} node={child} />
          ))}
        </Tree>
      )}
    </TreeItem>
  );
}

/** A node that has its own place elsewhere, and is also under this one. Opens the node itself. */
function AlsoItem({ parentId, node }: { readonly parentId: string; readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  return (
    <TreeItem itemType="leaf" value={`also-${parentId}-${node.id}`} className={styles.item}>
      <TreeItemLayout
        className={mergeClasses(styles.layout, styles.also)}
        iconBefore={<LinkRegular />}
        onClick={(event) => {
          event.preventDefault();
          actions.reveal(node.id);
        }}
      >
        <span className={styles.label} title={strings.alsoUnder.outline(node.label)}>
          {node.label}
        </span>
      </TreeItemLayout>
    </TreeItem>
  );
}

/** A new node that is being typed in the outline. */
function DraftItem({ draft }: { readonly draft: DraftNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  return (
    <TreeItem itemType="leaf" value={draft.nodeId} className={styles.item}>
      <TreeItemLayout className={styles.layout}>
        <span className={styles.editor} onClick={keepClick} onMouseDown={keepClick}>
          <NodeEditor
            text=""
            onSave={actions.finishDraft}
            onSaveAndAddChild={(text) => {
              actions.finishDraft(text);
              if (text.trim()) {
                actions.addChild(draft.nodeId, 'outline');
              }
            }}
            onCancel={actions.cancelDraft}
          />
        </span>
      </TreeItemLayout>
    </TreeItem>
  );
}

/** The keys for writing in the outline. Returns whether the key was used. */
function handleOutlineKey(
  {
    key,
    shiftKey,
    altKey,
    ctrlKey,
    metaKey,
  }: Pick<KeyboardEvent, 'key' | 'shiftKey' | 'altKey' | 'ctrlKey' | 'metaKey'>,
  nodeId: string,
  { actions, ui }: Pick<RoomSession, 'actions' | 'ui'>,
): boolean {
  if (ctrlKey || metaKey) {
    return false;
  }
  if (altKey) {
    const moved =
      key === 'ArrowUp'
        ? actions.moveUp(nodeId)
        : key === 'ArrowDown'
          ? actions.moveDown(nodeId)
          : null;
    if (moved === null) {
      return false;
    }
    if (moved) {
      focusItem(nodeId);
    }
    // Also when it could not move: Alt with an arrow does nothing else here.
    return true;
  }
  switch (key) {
    case 'Enter':
      actions.select(nodeId);
      actions.addSibling(nodeId, 'outline');
      return true;
    case 'Tab': {
      // Tab only stays here when it moves the node; otherwise it goes on to the next part of the page.
      const moved = shiftKey ? actions.outdent(nodeId) : actions.indent(nodeId);
      if (moved) {
        focusItem(nodeId);
      }
      return moved;
    }
    case 'F2':
      actions.edit(nodeId, 'outline');
      return true;
    case 'Delete': {
      actions.select(nodeId);
      actions.remove();
      const next = ui.getState().selectedNodeId;
      if (next !== null) {
        focusItem(next);
      }
      return true;
    }
    default:
      return false;
  }
}

/** A click in a text box belongs to the box; the tree would take the keyboard away from it. */
function keepClick(event: MouseEvent): void {
  event.stopPropagation();
}

function isOnArrow(target: EventTarget): boolean {
  return target instanceof Element && target.closest('.fui-TreeItemLayout__expandIcon') !== null;
}
