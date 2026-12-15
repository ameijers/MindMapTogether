import {
  Button,
  Checkbox,
  makeStyles,
  mergeClasses,
  ProgressBar,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import {
  ArrowSyncRegular,
  ChatRegular,
  CheckmarkRegular,
  DismissRegular,
  EditRegular,
  FlagRegular,
  InfoRegular,
  LinkRegular,
  WarningRegular,
  type FluentIcon,
} from '@fluentui/react-icons';
import type { CSSProperties } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useLookOf } from '../agents/agents';
import { clampLines } from '../common/clamp';
import { colorLook, iconLook, styleOf } from '../look/look';
import { nodeWidth } from '../map/layoutMap';
import { useCanEdit, useMapStore, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { formatDue, isOverdue, taskOf } from '../tasks/tasks';
import type { NodeData } from './nodeData';
import { noteText, type NodeInfoItem } from './nodeInfo';
import { NodeEditor } from './NodeEditor';
import { nodeLook } from './nodeLook';

const thin = tokens.strokeWidthThin;

const useStyles = makeStyles({
  card: {
    position: 'relative',
    boxSizing: 'border-box',
    width: 'max-content',
    minWidth: `${String(nodeWidth.min)}px`,
    maxWidth: `${String(nodeWidth.max)}px`,
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalM}`,
    color: tokens.colorNeutralForeground1,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${thin} solid ${tokens.colorNeutralStroke1}`,
    borderLeft: '3px solid var(--line)',
    borderRadius: tokens.borderRadiusLarge,
    boxShadow: tokens.shadow2,
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
    cursor: 'pointer',
    transitionProperty: 'opacity, box-shadow',
    transitionDuration: tokens.durationFast,
    '@media (prefers-reduced-motion: reduce)': { transitionDuration: '0.01ms' },
  },
  root: {
    maxWidth: `${String(nodeWidth.root)}px`,
    padding: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalXXL}`,
    color: tokens.colorNeutralForegroundOnBrand,
    backgroundColor: tokens.colorBrandBackground,
    border: 'none',
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow4,
    fontSize: tokens.fontSizeBase500,
    lineHeight: tokens.lineHeightBase500,
    fontWeight: tokens.fontWeightSemibold,
    textAlign: 'center',
  },
  ghost: {
    border: '1.5px dashed var(--line)',
    backgroundColor: `color-mix(in srgb, var(--tint) 24%, ${tokens.colorNeutralBackground1})`,
    boxShadow: 'none',
    opacity: 0.88,
    ':hover': { opacity: 1 },
  },
  filled: {
    backgroundColor: 'var(--fill)',
  },
  pill: {
    borderRadius: tokens.borderRadiusCircular,
    paddingLeft: tokens.spacingHorizontalL,
    paddingRight: tokens.spacingHorizontalL,
  },
  square: {
    borderRadius: tokens.borderRadiusNone,
  },
  underline: {
    border: 'none',
    borderBottom: '2px solid var(--line)',
    borderRadius: tokens.borderRadiusNone,
    backgroundColor: 'transparent',
    boxShadow: 'none',
  },
  dimmed: {
    opacity: 0.22,
  },
  faded: {
    opacity: 0.6,
  },
  match: {
    boxShadow: `0 0 0 3px ${tokens.colorPaletteMarigoldBorderActive}, ${tokens.shadow4}`,
    opacity: 1,
  },
  highlighted: {
    boxShadow: `0 0 0 4px ${tokens.colorBrandStroke2}, ${tokens.shadow8}`,
    opacity: 1,
  },
  selected: {
    outline: `${tokens.strokeWidthThick} solid ${tokens.colorBrandStroke1}`,
    outlineOffset: '2px',
    opacity: 1,
  },
  dropTarget: {
    outline: `${tokens.strokeWidthThick} dashed ${tokens.colorBrandStroke1}`,
    outlineOffset: '3px',
  },
  row: {
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalS,
  },
  icon: {
    flexShrink: 0,
    fontSize: '16px',
    marginTop: '2px',
  },
  label: {
    flexGrow: 1,
    minWidth: 0,
    overflowWrap: 'anywhere',
  },
  clamped: {
    ...clampLines(4),
  },
  badges: {
    display: 'flex',
    flexWrap: 'wrap',
    columnGap: tokens.spacingHorizontalS,
    marginTop: '2px',
    marginLeft: '22px',
  },
  badge: {
    display: 'inline-flex',
    alignItems: 'center',
    columnGap: '3px',
    padding: '1px 2px',
    border: 'none',
    borderRadius: tokens.borderRadiusSmall,
    backgroundColor: 'transparent',
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
    color: tokens.colorNeutralForeground3,
    cursor: 'pointer',
    ':hover': {
      color: tokens.colorNeutralForeground1,
      backgroundColor: tokens.colorNeutralBackground1Hover,
    },
  },
  rootBadges: {
    marginLeft: 0,
    justifyContent: 'center',
  },
  rootBadge: {
    color: 'inherit',
  },
  avatar: {
    position: 'absolute',
    top: '-11px',
    right: '-9px',
  },
  actions: {
    display: 'flex',
    justifyContent: 'flex-end',
    columnGap: '2px',
    marginTop: tokens.spacingVerticalXS,
    marginRight: '-6px',
    marginBottom: '-2px',
  },
  fold: {
    position: 'absolute',
    top: '50%',
    transform: 'translateY(-50%)',
    zIndex: 1,
    minWidth: '20px',
    height: '20px',
    padding: '0 5px',
    border: `${thin} solid ${tokens.colorNeutralStroke1}`,
    borderRadius: tokens.borderRadiusCircular,
    color: tokens.colorNeutralForeground2,
    backgroundColor: tokens.colorNeutralBackground1,
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase100,
    fontWeight: tokens.fontWeightSemibold,
    lineHeight: '18px',
    cursor: 'pointer',
    ':hover': { backgroundColor: tokens.colorNeutralBackground1Hover },
  },
  details: {
    position: 'absolute',
    bottom: '-12px',
    right: '10px',
    zIndex: 1,
    minWidth: 0,
    width: '22px',
    height: '22px',
    padding: 0,
    borderRadius: tokens.borderRadiusCircular,
  },
  tags: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: '4px',
    marginTop: '4px',
    marginLeft: '22px',
  },
  tag: {
    maxWidth: '120px',
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
    padding: '0 6px',
    borderRadius: tokens.borderRadiusCircular,
    backgroundColor: tokens.colorNeutralBackground3,
    color: tokens.colorNeutralForeground2,
    fontSize: tokens.fontSizeBase100,
    lineHeight: tokens.lineHeightBase200,
  },
  check: {
    flexShrink: 0,
    margin: '-6px -4px -6px -8px',
  },
  done: {
    color: tokens.colorNeutralForeground3,
    textDecorationLine: 'line-through',
  },
  meta: {
    marginTop: tokens.spacingVerticalXXS,
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase100,
    lineHeight: tokens.lineHeightBase200,
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
  late: {
    color: tokens.colorPaletteRedForeground1,
    fontWeight: tokens.fontWeightSemibold,
  },
  note: {
    ...clampLines(2),
    whiteSpace: 'pre-line',
    marginTop: tokens.spacingVerticalXXS,
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
  },
  // All of the notes, up to a few lines; the details show the rest.
  fullNote: {
    ...clampLines(6),
  },
  progress: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: '2px',
    marginTop: tokens.spacingVerticalXS,
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase100,
    lineHeight: tokens.lineHeightBase200,
  },
  foldRight: { right: '-30px' },
  foldLeft: { left: '-30px' },
  foldDown: { top: 'auto', bottom: '-28px', left: '50%', transform: 'translateX(-50%)' },
});

interface NodeCardProps {
  readonly data: NodeData;
}

/** One node as a card: solid when accepted, a ghost while it is a suggestion. */
export function NodeCard({ data }: NodeCardProps) {
  const { node, isRoot } = data;
  const styles = useStyles();
  const { actions } = useRoom();
  const isSelected = useUi((ui) => ui.selectedNodeId === node.id);
  const isHighlighted = useUi((ui) => ui.highlighted.has(node.id));
  const isDropTarget = useUi((ui) => ui.dropTargetId === node.id);
  const isDraft = useUi((ui) => ui.draft?.nodeId === node.id);
  // Typing in the outline leaves the card as it is.
  const isEditing = useUi((ui) => ui.editingNodeId === node.id && ui.typingIn === 'canvas');
  const isTypingHere = useUi((ui) => ui.typingIn === 'canvas');
  const info = useUi((ui) => ui.nodeInfo);
  // The selected node shows everything, apart from the notes that its details show in full; the
  // rest shows what this person chose.
  const shows = (item: NodeInfoItem) => info.has(item) || (isSelected && item !== 'notes');
  const noteLength = useUi((ui) => ui.noteLength);
  const note = shows('notes') && !isRoot ? noteText(node.body, noteLength) : null;

  const lookOf = useLookOf();
  const { icon: Icon, color, line } = nodeLook[node.type];
  const isGhost = node.status === 'Proposed';
  const isTask = node.type === 'Action' && !isGhost;
  const task = taskOf(node);
  const agent = isGhost ? lookOf(node.createdBy) : null;
  // The central topic keeps its own look; a suggestion keeps the colour of its agent.
  const look = isRoot ? null : styleOf(node);
  const own = look?.color && !isGhost ? colorLook[look.color] : null;
  const OwnIcon = look?.icon ? iconLook[look.icon] : null;
  const colors = {
    '--line': agent?.line ?? own?.line ?? data.branchColor ?? line ?? color,
    '--tint': agent?.tint,
    '--fill': own?.tint,
  } as CSSProperties;

  function save(text: string) {
    if (isDraft) {
      actions.finishDraft(text);
    } else {
      actions.finishEdit(node.id, text);
    }
  }

  return (
    <div
      className={mergeClasses(
        styles.card,
        isRoot && styles.root,
        own !== null && styles.filled,
        look?.shape === 'Pill' && styles.pill,
        look?.shape === 'Square' && styles.square,
        look?.shape === 'Underline' && !isGhost && styles.underline,
        isGhost && styles.ghost,
        data.isDimmed && styles.dimmed,
        !data.isDimmed && data.isFaded && styles.faded,
        data.isMatch && styles.match,
        isHighlighted && styles.highlighted,
        (isSelected || isDraft) && styles.selected,
        isDropTarget && styles.dropTarget,
      )}
      style={colors}
      data-node={node.id}
      data-status={node.status}
      data-type={node.type}
      data-color={own ? look?.color : undefined}
      data-shape={look?.shape ?? undefined}
      onDoubleClick={() => {
        actions.edit(node.id);
      }}
    >
      <div className={styles.row}>
        {isTask ? (
          <TaskBox nodeId={node.id} label={node.label} />
        ) : (
          !isRoot &&
          shows('type') && (
            // The colour of the type, also on a suggestion with the border of its agent.
            <Icon
              className={styles.icon}
              style={{ color }}
              role="img"
              aria-label={strings.nodeTypes[node.type]}
            />
          )
        )}
        {OwnIcon && look?.icon && (
          <OwnIcon
            className={styles.icon}
            style={{ color: own?.text ?? tokens.colorNeutralForeground2 }}
            role="img"
            aria-label={strings.look.iconLabel(strings.look.icons[look.icon])}
          />
        )}
        {(isDraft && isTypingHere) || isEditing ? (
          <div className={styles.label}>
            <NodeEditor
              text={isDraft ? '' : node.label}
              onSave={save}
              onSaveAndAddChild={(text) => {
                save(text);
                if (text.trim()) {
                  actions.addChild(node.id);
                }
              }}
              onCancel={isDraft ? actions.cancelDraft : actions.cancelEdit}
            />
          </div>
        ) : (
          <div
            className={mergeClasses(styles.label, styles.clamped, task?.done && styles.done)}
            title={node.label.length > 100 ? node.label : undefined}
          >
            {node.label}
          </div>
        )}
      </div>
      {note && (
        <div className={mergeClasses(styles.note, noteLength === 'full' && styles.fullNote)}>
          {note}
        </div>
      )}
      {isTask && shows('task') && task && (task.owner ?? task.dueDate) && (
        <div className={styles.meta}>
          {task.owner}
          {task.owner && task.dueDate && ' · '}
          {task.dueDate && (
            <span className={mergeClasses(isOverdue(task) && styles.late)}>
              {isOverdue(task)
                ? strings.tasks.late(formatDue(task.dueDate))
                : formatDue(task.dueDate)}
            </span>
          )}
        </div>
      )}
      {!isRoot && shows('tags') && <Tags tags={node.tags} />}
      {shows('progress') && data.tasksTotal > 0 && (
        <div className={styles.progress}>
          {strings.tasks.progress(data.tasksDone, data.tasksTotal)}
          <ProgressBar
            value={data.tasksDone / data.tasksTotal}
            thickness="medium"
            color={data.tasksDone === data.tasksTotal ? 'success' : 'brand'}
            aria-label={strings.tasks.progress(data.tasksDone, data.tasksTotal)}
          />
        </div>
      )}
      <Badges data={data} shows={shows} />
      {agent && (
        <>
          <span
            className={styles.avatar}
            title={strings.canvas.suggestedBy(node.createdBy.displayName)}
          >
            <ActorAvatar actor={node.createdBy} size={20} />
          </span>
          {!isEditing && <GhostActions nodeId={node.id} />}
        </>
      )}
      {isSelected && !isEditing && (
        <Tooltip content={strings.canvas.details} relationship="label" positioning="below">
          <Button
            className={mergeClasses(styles.details, 'nodrag')}
            size="small"
            tabIndex={-1}
            icon={<InfoRegular />}
            onClick={(event) => {
              event.stopPropagation();
              actions.openDetails(node.id);
            }}
          />
        </Tooltip>
      )}
      {data.canFold && (data.hidden > 0 || isSelected) && <FoldButton data={data} />}
    </div>
  );
}

/** Ticks an action off. The details have the owner and the date. */
function TaskBox({ nodeId, label }: { readonly nodeId: string; readonly label: string }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const done = useMapStore((state) => {
    const node = state.view?.nodes[nodeId];
    return node ? (taskOf(node)?.done ?? false) : false;
  });
  return (
    <Checkbox
      className={mergeClasses(styles.check, 'nodrag')}
      checked={done}
      disabled={!canEdit}
      tabIndex={-1}
      aria-label={strings.tasks.doneLabel(label)}
      onClick={(event) => {
        event.stopPropagation();
      }}
      onChange={(_, { checked }) => {
        actions.setDone(nodeId, checked === true);
      }}
    />
  );
}

function FoldButton({ data: { node, hidden, side } }: NodeCardProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const label = hidden > 0 ? strings.canvas.expand(hidden) : strings.canvas.collapse;
  return (
    <button
      type="button"
      className={mergeClasses(
        styles.fold,
        'nodrag',
        { right: styles.foldRight, left: styles.foldLeft, down: styles.foldDown }[side],
      )}
      tabIndex={-1}
      aria-label={label}
      title={label}
      onClick={(event) => {
        event.stopPropagation();
        actions.toggleCollapsed(node.id);
      }}
    >
      {hidden > 0 ? `+${String(hidden)}` : '–'}
    </button>
  );
}

const shownTags = 2;

/** The first tags, and how many more there are. */
function Tags({ tags }: { readonly tags: readonly string[] }) {
  const styles = useStyles();
  if (tags.length === 0) {
    return null;
  }
  const more = tags.length - shownTags;
  return (
    <div className={styles.tags} aria-label={strings.tags.label(tags.join(', '))}>
      {tags.slice(0, shownTags).map((tag) => (
        <span key={tag} className={styles.tag} title={tag}>
          {tag}
        </span>
      ))}
      {more > 0 && (
        <span className={styles.tag} title={tags.slice(shownTags).join(', ')}>
          +{more}
        </span>
      )}
    </div>
  );
}

interface BadgeInfo {
  readonly icon: FluentIcon;
  readonly text: string;
  readonly label: string;
  readonly onClick: () => void;
}

interface BadgesProps extends NodeCardProps {
  readonly shows: (item: NodeInfoItem) => boolean;
}

function Badges({ data, shows }: BadgesProps) {
  const { node, isRoot, risks, messages, lastMessageId, changes } = data;
  const styles = useStyles();
  const { actions } = useRoom();

  function openDetails() {
    actions.select(node.id);
    actions.openDetails(node.id);
  }

  const badges: BadgeInfo[] = [];
  if (shows('priority') && node.priority) {
    const text = strings.priorities[node.priority];
    const label = `${strings.details.priority}: ${text}`;
    badges.push({ icon: FlagRegular, text, label, onClick: openDetails });
  }
  if (shows('sources') && node.sources.length > 0) {
    const count = node.sources.length;
    const label = strings.canvas.sources(count);
    badges.push({ icon: LinkRegular, text: String(count), label, onClick: openDetails });
  }
  if (shows('risks') && risks > 0) {
    const label = strings.canvas.risks(risks);
    badges.push({ icon: WarningRegular, text: String(risks), label, onClick: openDetails });
  }
  if (shows('messages') && lastMessageId !== null) {
    badges.push({
      icon: ChatRegular,
      text: String(messages),
      label: strings.canvas.messages(messages),
      onClick: () => {
        actions.showMessage(lastMessageId);
      },
    });
  }
  if (shows('changes') && changes > 0) {
    badges.push({
      icon: ArrowSyncRegular,
      text: String(changes),
      label: strings.canvas.changes(changes),
      onClick: () => {
        actions.showTab('suggestions');
      },
    });
  }

  return badges.length === 0 ? null : (
    <div className={mergeClasses(styles.badges, isRoot && styles.rootBadges)}>
      {badges.map(({ icon: Icon, text, label, onClick }) => (
        <button
          key={label}
          type="button"
          className={mergeClasses(styles.badge, isRoot && styles.rootBadge, 'nodrag')}
          tabIndex={-1}
          title={label}
          aria-label={label}
          onClick={(event) => {
            event.stopPropagation();
            onClick();
          }}
        >
          <Icon aria-hidden />
          {text}
        </button>
      ))}
    </div>
  );
}

function GhostActions({ nodeId }: { readonly nodeId: string }) {
  const styles = useStyles();
  const { actions } = useRoom();
  if (!useCanEdit()) {
    return null;
  }
  const items = [
    { label: strings.canvas.accept, icon: <CheckmarkRegular />, onClick: actions.accept },
    { label: strings.canvas.reject, icon: <DismissRegular />, onClick: actions.reject },
    { label: strings.canvas.edit, icon: <EditRegular />, onClick: actions.edit },
  ];
  return (
    <div className={mergeClasses(styles.actions, 'nodrag')}>
      {items.map(({ label, icon, onClick }) => (
        <Tooltip key={label} content={label} relationship="label">
          <Button
            appearance="subtle"
            size="small"
            tabIndex={-1}
            icon={icon}
            onClick={(event) => {
              event.stopPropagation();
              onClick(nodeId);
            }}
          />
        </Tooltip>
      ))}
    </div>
  );
}
