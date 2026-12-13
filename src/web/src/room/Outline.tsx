import {
  makeStyles,
  mergeClasses,
  tokens,
  Tree,
  TreeItem,
  TreeItemLayout,
} from '@fluentui/react-components';
import { nodeLook } from '../canvas/nodeLook';
import { matches } from '../canvas/nodeData';
import { childrenOf, findNode, type MapState } from '../map/state';
import type { MapNode } from '../map/types';
import { strings } from '../strings';
import { useMapState, useRoom, useUi } from './RoomContext';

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
});

/** The same map as a list. Folded branches are folded here and on the canvas. */
export function Outline() {
  const state = useMapState();
  const { actions } = useRoom();
  const collapsed = useUi((ui) => ui.collapsed);
  const root = findNode(state, state.rootNodeId);
  if (!root) {
    return null;
  }
  return (
    <Tree
      aria-label={strings.left.outline}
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
  const { actions } = useRoom();
  const isSelected = useUi((ui) => ui.selectedNodeId === node.id);
  const filters = useUi((ui) => ui.filters);
  const children = childrenOf(state, node.id);
  const { icon: Icon, color } = nodeLook[node.type];
  const isRoot = node.id === state.rootNodeId;

  return (
    <TreeItem
      itemType={children.length > 0 ? 'branch' : 'leaf'}
      value={node.id}
      className={styles.item}
    >
      <TreeItemLayout
        className={mergeClasses(
          styles.layout,
          isSelected && styles.selected,
          node.status === 'Proposed' && styles.ghost,
          !isRoot && !matches(node, filters) && styles.dimmed,
        )}
        iconBefore={isRoot ? undefined : <Icon style={{ color }} />}
        onClick={(event) => {
          // Only the arrow folds and unfolds; a click on the text goes to the node.
          if (!isOnArrow(event.target)) {
            event.preventDefault();
            actions.reveal(node.id);
          }
        }}
      >
        <span className={styles.label} title={node.label}>
          {node.label}
        </span>
      </TreeItemLayout>
      {children.length > 0 && (
        <Tree>
          {children.map((child) => (
            <OutlineItem key={child.id} state={state} node={child} />
          ))}
        </Tree>
      )}
    </TreeItem>
  );
}

function isOnArrow(target: EventTarget): boolean {
  return target instanceof Element && target.closest('.fui-TreeItemLayout__expandIcon') !== null;
}
