import { Button, makeStyles, mergeClasses, tokens, Tooltip } from '@fluentui/react-components';
import { CheckmarkRegular, DeleteRegular, DismissRegular } from '@fluentui/react-icons';
import {
  BaseEdge,
  EdgeLabelRenderer,
  getBezierPath,
  type Edge,
  type EdgeProps,
} from '@xyflow/react';
import { memo, type ReactElement } from 'react';
import { useLookOf, type AgentLook } from '../agents/agents';
import type { Actor, MapLink } from '../map/types';
import { suggestionClass } from '../export/mapImage';
import { useCanEdit, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { aroundPath } from './aroundPath';

/** The line between a node and its parent. A suggestion has the colour of its agent. */
export type BranchEdgeType = Edge<
  {
    readonly suggestedBy: Actor | null;
    readonly isMain: boolean;
    readonly isDimmed: boolean;
    readonly isFaded: boolean;
    /** The colour of the main branch; null for the usual grey. */
    readonly color: string | null;
    /** From a node that it is also under, besides its own place. */
    readonly isExtra?: boolean;
  },
  'branch'
>;

export type LinkEdgeType = Edge<
  {
    readonly link: MapLink;
    /** Both nodes are in the same column, so the line goes around what is in between. */
    readonly isStacked: boolean;
    readonly isDimmed: boolean;
    readonly isFaded: boolean;
    /** It starts or ends at the selected node. */
    readonly isEmphasized: boolean;
  },
  'link'
>;

const dimmed = 0.22;
const faded = 0.5;

function opacityOf(
  data: { readonly isDimmed: boolean; readonly isFaded: boolean } | undefined,
): number {
  return data?.isDimmed ? dimmed : data?.isFaded ? faded : 1;
}

const useStyles = makeStyles({
  label: {
    position: 'absolute',
    display: 'flex',
    alignItems: 'center',
    padding: '0 6px',
    borderRadius: tokens.borderRadiusCircular,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    backgroundColor: tokens.colorNeutralBackground1,
    color: tokens.colorNeutralForeground2,
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase300,
    pointerEvents: 'all',
    cursor: 'pointer',
  },
  contradicts: {
    color: tokens.colorPaletteRedForeground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorPaletteRedBorder1}`,
  },
  selected: {
    border: `${tokens.strokeWidthThin} solid ${tokens.colorBrandStroke1}`,
  },
});

export const BranchEdge = memo(function BranchEdge({
  data,
  markerEnd,
  ...places
}: EdgeProps<BranchEdgeType>) {
  const [path] = getBezierPath(places);
  const lookOf = useLookOf();
  const agentColor = data?.suggestedBy ? lookOf(data.suggestedBy).line : null;
  return (
    <BaseEdge
      path={path}
      markerEnd={markerEnd}
      interactionWidth={0}
      style={{
        stroke: agentColor ?? data?.color ?? tokens.colorNeutralStroke1Pressed,
        strokeWidth: data?.isMain ? 2.5 : 1.5,
        strokeLinecap: 'round',
        strokeDasharray: agentColor ? '5 5' : undefined,
        opacity: opacityOf(data),
      }}
    />
  );
});

/** A cross-link between two nodes, with the relation on it. */
export const LinkEdge = memo(function LinkEdge({ data, ...places }: EdgeProps<LinkEdgeType>) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const lookOf = useLookOf();
  const link = data?.link;
  const isSelected = useUi((ui) => link !== undefined && ui.selectedLinkId === link.id);
  if (!link) {
    return null;
  }

  const [path, x, y] = data.isStacked
    ? aroundPath(places)
    : getBezierPath({ ...places, curvature: 0.35 });
  const isGhost = link.status === 'Proposed';
  const opacity = opacityOf(data);
  const isStrong = isSelected || data.isEmphasized;

  return (
    <>
      <BaseEdge
        path={path}
        interactionWidth={16}
        style={{
          stroke: colorOf(link, isStrong, lookOf(link.createdBy)),
          strokeWidth: isStrong ? 2 : 1.25,
          strokeDasharray: isGhost ? '2 5' : '6 4',
          opacity,
        }}
      />
      <EdgeLabelRenderer>
        <div
          className={mergeClasses(
            styles.label,
            link.relation === 'Contradicts' && styles.contradicts,
            isSelected && styles.selected,
            isGhost && suggestionClass,
            'nodrag nopan',
          )}
          style={{
            transform: `translate(-50%, -50%) translate(${String(x)}px, ${String(y)}px)`,
            opacity,
          }}
          onClick={() => {
            actions.selectLink(link.id);
          }}
        >
          {withDirection(link, places.sourceX <= places.targetX)}
          {canEdit && isGhost && (
            <>
              <LabelButton
                label={strings.canvas.accept}
                icon={<CheckmarkRegular />}
                onClick={() => {
                  actions.accept(link.id);
                }}
              />
              <LabelButton
                label={strings.canvas.reject}
                icon={<DismissRegular />}
                onClick={() => {
                  actions.reject(link.id);
                }}
              />
            </>
          )}
          {canEdit && !isGhost && isSelected && (
            <LabelButton
              label={strings.canvas.deleteLink}
              icon={<DeleteRegular />}
              onClick={actions.remove}
            />
          )}
        </div>
      </EdgeLabelRenderer>
    </>
  );
});

/** Who depends on whom? The arrow points to the second node. */
function withDirection(link: MapLink, isToTheRight: boolean): string {
  const text = strings.relations[link.relation];
  if (link.relation === 'RelatedTo') {
    return text;
  }
  return isToTheRight ? `${text} →` : `← ${text}`;
}

function colorOf(link: MapLink, isSelected: boolean, creator: AgentLook): string {
  if (link.status === 'Proposed') {
    return creator.line;
  }
  if (link.relation === 'Contradicts') {
    return tokens.colorPaletteRedBorderActive;
  }
  return isSelected ? tokens.colorBrandStroke1 : tokens.colorNeutralStrokeAccessible;
}

interface LabelButtonProps {
  readonly label: string;
  readonly icon: ReactElement;
  readonly onClick: () => void;
}

function LabelButton({ label, icon, onClick }: LabelButtonProps) {
  return (
    <Tooltip content={label} relationship="label">
      <Button
        appearance="transparent"
        size="small"
        icon={icon}
        tabIndex={-1}
        onClick={(event) => {
          event.stopPropagation();
          onClick();
        }}
      />
    </Tooltip>
  );
}
