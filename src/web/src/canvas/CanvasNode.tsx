import { makeStyles, mergeClasses, tokens } from '@fluentui/react-components';
import { Handle, Position, type Node, type NodeProps } from '@xyflow/react';
import { memo } from 'react';
import { useCanEdit } from '../room/RoomContext';
import { strings } from '../strings';
import { NodeCard } from './NodeCard';
import { isSameData, type NodeData } from './nodeData';

export type CanvasNodeType = Node<NodeData, 'map'>;

const useStyles = makeStyles({
  box: {
    ':hover .react-flow__handle': { opacity: 1 },
  },
  handle: {
    width: '10px',
    height: '10px',
    minWidth: 0,
    minHeight: 0,
    boxSizing: 'border-box',
    opacity: 0,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThick} solid ${tokens.colorBrandStroke1}`,
    borderRadius: tokens.borderRadiusCircular,
    transitionProperty: 'opacity',
    transitionDuration: tokens.durationFast,
    // Easier to grab than it looks.
    '::after': {
      content: '""',
      position: 'absolute',
      inset: '-6px',
    },
  },
  // Edges need them, also when they cannot be used.
  inert: {
    visibility: 'hidden',
  },
});

/** A node card with the places where lines start and end. */
export const CanvasNode = memo(
  function CanvasNode({ data }: NodeProps<CanvasNodeType>) {
    const styles = useStyles();
    const canEdit = useCanEdit();
    const className = mergeClasses(
      styles.handle,
      !(canEdit && data.node.status === 'Accepted') && styles.inert,
    );
    return (
      <div className={styles.box}>
        <NodeCard data={data} />
        {[Position.Left, Position.Right, Position.Top, Position.Bottom].map((side) => (
          <Handle
            key={side}
            id={side}
            type="source"
            position={side}
            className={className}
            title={strings.canvas.link}
          />
        ))}
      </div>
    );
  },
  // The place of a node changes all the time while the map moves; what it shows does not.
  (previous, next) => isSameData(previous.data, next.data),
);
