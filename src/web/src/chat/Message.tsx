import {
  Button,
  Caption1,
  makeStyles,
  mergeClasses,
  Text,
  tokens,
} from '@fluentui/react-components';
import {
  CheckmarkRegular,
  ChevronDownRegular,
  ChevronRightRegular,
  FlagCheckeredRegular,
  HandRightRegular,
  TextBulletListSquareRegular,
} from '@fluentui/react-icons';
import { memo, useState, type CSSProperties, type HTMLAttributes, type ReactNode } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useAgents, useLookOf } from '../agents/agents';
import { money } from '../common/money';
import { timeOf } from '../common/time';
import { DraftButton } from '../documents/DraftButton';
import { findNode } from '../map/state';
import type { ChatMessage } from '../map/types';
import { useCanEdit, useLive, useMapStore, useRoom } from '../room/RoomContext';
import { CheckpointResult } from '../runs/CheckpointResult';
import { strings } from '../strings';
import { useOpenCount } from '../suggestions/useOpenCount';
import { Markdown } from './Markdown';
import type { Mentionable } from './mentions';
import { useMessageStyles } from './messageStyles';
import { Questions } from './Questions';

const thin = tokens.strokeWidthThin;

const useStyles = makeStyles({
  linked: {
    ':hover': { backgroundColor: tokens.colorNeutralBackground1Hover },
  },
  continued: {
    marginTop: 0,
  },
  shown: {
    backgroundColor: tokens.colorBrandBackground2,
  },
  agentName: {
    color: 'var(--text)',
  },
  system: {
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalXXL}`,
    textAlign: 'center',
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
  },
  block: {
    margin: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalL} ${tokens.spacingVerticalS}`,
    padding: tokens.spacingHorizontalM,
    borderRadius: tokens.borderRadiusLarge,
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
  },
  summary: {
    backgroundColor: tokens.colorNeutralBackground3,
  },
  checkpoint: {
    border: `${thin} solid ${tokens.colorBrandStroke2}`,
    backgroundColor: tokens.colorBrandBackground2,
  },
  blockHeader: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    marginBottom: tokens.spacingVerticalS,
  },
  blockTitle: {
    flexGrow: 1,
  },
  hand: {
    margin: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalL} 0`,
    border: `${thin} solid ${tokens.colorNeutralStroke2}`,
    borderLeft: '3px solid var(--line)',
    borderRadius: tokens.borderRadiusMedium,
  },
  handButton: {
    width: '100%',
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    padding: `6px ${tokens.spacingHorizontalS}`,
    border: 'none',
    borderRadius: tokens.borderRadiusMedium,
    backgroundColor: 'transparent',
    color: tokens.colorNeutralForeground1,
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase300,
    textAlign: 'left',
    cursor: 'pointer',
    ':hover': { backgroundColor: tokens.colorNeutralBackground1Hover },
    ':focus-visible': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
  handIcon: {
    flexShrink: 0,
    fontSize: '18px',
    color: 'var(--line)',
  },
  handText: {
    flexGrow: 1,
    minWidth: 0,
    overflowWrap: 'anywhere',
  },
  handContent: {
    padding: `0 ${tokens.spacingHorizontalM} ${tokens.spacingVerticalS} 34px`,
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
  },
  handActions: {
    padding: `0 ${tokens.spacingHorizontalM} ${tokens.spacingVerticalS} 34px`,
  },
  chips: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalXS,
    marginTop: tokens.spacingVerticalXS,
  },
  chip: {
    maxWidth: '100%',
    padding: '1px 8px',
    border: `${thin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusCircular,
    backgroundColor: tokens.colorNeutralBackground1,
    color: tokens.colorNeutralForeground2,
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
    cursor: 'pointer',
    ':hover': { backgroundColor: tokens.colorNeutralBackground1Hover },
  },
});

interface MessageProps {
  readonly message: ChatMessage;
  readonly isContinued: boolean;
  /** Somebody just asked to see this one. */
  readonly isShown: boolean;
  /** Nobody has reacted yet to this question or raised hand. */
  readonly isWaiting: boolean;
  /** The last message of its run. */
  readonly isRunEnd: boolean;
  readonly people: readonly Mentionable[];
}

export const Message = memo(function Message({
  message,
  isContinued,
  isShown,
  isWaiting,
  isRunEnd,
  people,
}: MessageProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const shared = useMessageStyles();
  const { author, kind, content, linkedNodeIds, createdAt, questions } = message;
  const lookOf = useLookOf();
  const agent = author.kind === 'Agent' ? lookOf(author) : null;
  const name = author.displayName;
  const hasLinks = linkedNodeIds.length > 0;

  const item: HTMLAttributes<HTMLLIElement> & Record<`data-${string}`, string> = {
    'data-message': message.id,
    'data-kind': kind,
    style: { '--line': agent?.line, '--text': agent?.text } as CSSProperties,
    onMouseEnter: () => {
      if (hasLinks) {
        actions.highlight(linkedNodeIds);
      }
    },
    onMouseLeave: () => {
      if (hasLinks) {
        actions.highlight([]);
      }
    },
  };
  const body = (
    <>
      <Markdown text={content} people={people} />
      <LinkedNodes nodeIds={linkedNodeIds} />
      {message.checkpoint && message.runId !== null ? (
        <CheckpointResult runId={message.runId} checkpoint={message.checkpoint} />
      ) : (
        isRunEnd && <AcceptAll runId={message.runId} />
      )}
      {questions && questions.length > 0 && (
        <Questions questions={questions} isWaiting={isWaiting} />
      )}
      {message.cost !== null && !message.checkpoint && <Cost amount={message.cost} />}
    </>
  );

  switch (kind) {
    case 'System':
      return (
        <li {...item} className={mergeClasses(styles.system, isShown && styles.shown)}>
          {content} · {timeOf(createdAt)}
          {message.documentId !== null && <DraftButton documentId={message.documentId} />}
        </li>
      );

    case 'HandRaise':
      return (
        <li {...item} className={mergeClasses(styles.hand, isShown && styles.shown)}>
          <HandRaise message={message} isWaiting={isWaiting}>
            {body}
          </HandRaise>
        </li>
      );

    case 'Summary':
    case 'Checkpoint': {
      const isSummary = kind === 'Summary';
      const Icon = isSummary ? TextBulletListSquareRegular : FlagCheckeredRegular;
      return (
        <li
          {...item}
          className={mergeClasses(
            styles.block,
            isSummary ? styles.summary : styles.checkpoint,
            isShown && styles.shown,
          )}
        >
          <div className={styles.blockHeader}>
            <Icon aria-hidden />
            <Text weight="semibold" className={styles.blockTitle}>
              {isSummary ? strings.chat.summary : strings.chat.checkpoint}
            </Text>
            <Caption1 className={shared.muted}>
              {name} · {timeOf(createdAt)}
            </Caption1>
          </div>
          {body}
        </li>
      );
    }

    default:
      return (
        <li
          {...item}
          className={mergeClasses(
            shared.message,
            isContinued && styles.continued,
            hasLinks && styles.linked,
            isShown && styles.shown,
          )}
        >
          {!isContinued && <ActorAvatar actor={author} />}
          <div className={shared.content}>
            {!isContinued && (
              <div className={shared.header}>
                <Text
                  weight="semibold"
                  className={mergeClasses(agent !== null && styles.agentName)}
                >
                  {name}
                </Text>
                <Caption1 className={shared.muted}>{timeOf(createdAt)}</Caption1>
              </div>
            )}
            {body}
          </div>
        </li>
      );
  }
});

interface HandRaiseProps {
  readonly message: ChatMessage;
  readonly isWaiting: boolean;
  readonly children: ReactNode;
}

/** An agent that wants to say something without interrupting: one line, until somebody opens it. */
function HandRaise({ message, isWaiting, children }: HandRaiseProps) {
  const styles = useStyles();
  const { chat } = useRoom();
  const canEdit = useCanEdit();
  const { author, linkedNodeIds } = message;
  const name = author.displayName;
  // What it is about.
  const nodeId = linkedNodeIds[0];
  const canSpeak = useAgents().some((agent) => agent.id === author.id);
  const [isOpen, setIsOpen] = useState(false);
  const subject = useMapStore(({ view }) =>
    view && nodeId !== undefined ? (findNode(view, nodeId)?.label ?? null) : null,
  );
  return (
    <>
      <button
        type="button"
        className={styles.handButton}
        aria-expanded={isOpen}
        onClick={() => {
          setIsOpen(!isOpen);
        }}
      >
        <HandRightRegular className={styles.handIcon} aria-hidden />
        <span className={styles.handText}>{strings.chat.raisedHand(name, subject)}</span>
        {isOpen ? <ChevronDownRegular aria-hidden /> : <ChevronRightRegular aria-hidden />}
      </button>
      {isOpen && <div className={styles.handContent}>{children}</div>}
      {isWaiting && canEdit && canSpeak && (
        <div className={styles.handActions}>
          <Button
            size="small"
            onClick={() => {
              chat.send({
                content: strings.chat.goAhead(name),
                mentions: [author.id],
                linkedNodeIds,
              });
            }}
          >
            {strings.chat.letSpeak}
          </Button>
        </div>
      )}
    </>
  );
}

function LinkedNodes({ nodeIds }: { readonly nodeIds: readonly string[] }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const view = useMapStore((state) => state.view);
  const nodes = view ? nodeIds.flatMap((id) => findNode(view, id) ?? []) : [];
  return nodes.length === 0 ? null : (
    <div className={styles.chips} role="group" aria-label={strings.chat.linkedNodes}>
      {nodes.map((node) => (
        <button
          key={node.id}
          type="button"
          className={styles.chip}
          title={node.label}
          onClick={() => {
            actions.reveal(node.id);
          }}
        >
          {node.label}
        </button>
      ))}
    </div>
  );
}

/** Small, for who wants to know. */
function Cost({ amount }: { readonly amount: number }) {
  const { muted } = useMessageStyles();
  const currency = useLive((live) => live.usage?.currency);
  return amount > 0 && currency !== undefined ? (
    <Caption1 block className={muted} title={strings.cost.ofMessage}>
      {money(amount, currency)}
    </Caption1>
  ) : null;
}

/** The messages and the suggestions of agents that answered together belong to the same run. */
function AcceptAll({ runId }: { readonly runId: string | null }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const count = useOpenCount(runId);
  return canEdit && runId !== null && count > 0 ? (
    <div className={styles.chips}>
      <Button
        size="small"
        icon={<CheckmarkRegular />}
        onClick={() => {
          actions.submit({ kind: 'AcceptRun', runId });
        }}
      >
        {strings.chat.acceptAll(count)}
      </Button>
    </div>
  ) : null;
}
