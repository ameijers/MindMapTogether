import { makeStyles, mergeClasses, tokens } from '@fluentui/react-components';
import type { Node, NodeProps } from '@xyflow/react';
import { memo } from 'react';
import { colorLook } from '../look/look';
import type { NodeColor } from '../map/types';
import { useRoom } from '../room/RoomContext';
import { strings } from '../strings';

export interface FrameData extends Record<string, unknown> {
  readonly groupId: string;
  readonly label: string;
  readonly color: NodeColor;
  /** Clicking the name opens this node, where the group can be changed. */
  readonly firstMemberId: string;
  readonly width: number;
  readonly height: number;
  readonly isDimmed: boolean;
  /** Only one frame of a group shows its name. */
  readonly showsLabel: boolean;
  /** A tight frame around one node, with the name on its edge. */
  readonly isCompact: boolean;
}

export type FrameNodeType = Node<FrameData, 'frame'>;

const useStyles = makeStyles({
  frame: {
    position: 'relative',
    boxSizing: 'border-box',
    borderRadius: tokens.borderRadiusXLarge,
    border: `${tokens.strokeWidthThick} solid transparent`,
    // The frame lets clicks through to the canvas; only its name can be clicked.
    pointerEvents: 'none',
  },
  compact: {
    top: '-10px',
    backgroundColor: tokens.colorNeutralBackground2,
  },
  label: {
    position: 'absolute',
    top: '3px',
    left: '8px',
    maxWidth: 'calc(100% - 16px)',
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
    padding: `0 ${tokens.spacingHorizontalXS}`,
    border: 'none',
    borderRadius: tokens.borderRadiusMedium,
    backgroundColor: 'transparent',
    fontFamily: tokens.fontFamilyBase,
    fontSize: tokens.fontSizeBase200,
    fontWeight: tokens.fontWeightSemibold,
    lineHeight: tokens.lineHeightBase200,
    cursor: 'pointer',
    pointerEvents: 'auto',
    ':hover': { textDecorationLine: 'underline' },
    ':focus-visible': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
});

/** A named, coloured frame behind the members of a group and what is below them. */
export const GroupFrame = memo(function GroupFrame({ data }: NodeProps<FrameNodeType>) {
  const styles = useStyles();
  const { actions } = useRoom();
  const look = colorLook[data.color];
  return (
    <div
      className={styles.frame}
      data-group={data.groupId}
      style={{
        width: data.width,
        height: data.height,
        borderColor: `color-mix(in srgb, ${look.line} 55%, transparent)`,
        backgroundColor: `color-mix(in srgb, ${look.tint} 45%, transparent)`,
        opacity: data.isDimmed ? 0.35 : 1,
      }}
    >
      {data.showsLabel && (
        <button
          type="button"
          className={mergeClasses(styles.label, data.isCompact && styles.compact)}
          style={{ color: look.text }}
          title={strings.groups.open(data.label)}
          onClick={(event) => {
            event.stopPropagation();
            actions.select(data.firstMemberId);
            actions.openDetails(data.firstMemberId);
          }}
        >
          {data.label}
        </button>
      )}
    </div>
  );
});
