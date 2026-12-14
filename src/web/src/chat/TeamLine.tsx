import { Caption1, Link, makeStyles, Spinner, tokens } from '@fluentui/react-components';
import { Fragment, useMemo } from 'react';
import { agentsOn, useAgents } from '../agents/agents';
import type { ChatMessage } from '../map/types';
import { PhaseCheckButton } from '../room/PhaseCheckButton';
import { useCanEdit, useLive, useMapState, useRoom } from '../room/RoomContext';
import { runningOn } from '../room/session';
import { RunLine } from '../runs/RunLine';
import { strings } from '../strings';
import { openSuggestions } from '../suggestions/suggestions';

const useStyles = makeStyles({
  line: {
    flexShrink: 0,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    columnGap: tokens.spacingHorizontalS,
    padding: `${tokens.spacingVerticalXS} ${tokens.spacingHorizontalS} ${tokens.spacingVerticalXS} ${tokens.spacingHorizontalL}`,
    borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  text: {
    minWidth: 0,
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    color: tokens.colorNeutralForeground2,
  },
  turn: {
    fontWeight: tokens.fontWeightSemibold,
    color: tokens.colorNeutralForeground1,
  },
});

interface TeamLineProps {
  readonly messages: readonly ChatMessage[];
  /** Questions and raised hands that nobody has reacted to yet. */
  readonly waiting: ReadonlySet<string>;
}

/** Whose turn it is: what the agents are doing, or what waits for the people. */
export function TeamLine({ messages, waiting }: TeamLineProps) {
  const styles = useStyles();
  const { info, me } = useRoom();
  const hasTeam = agentsOn(info, useAgents()).length > 0;
  const team = useLive((live) => live.team);
  const run = useLive(runningOn);
  const isSomebodyTyping = useLive((live) =>
    live.others.some((other) => other.isTyping && other.userId !== me.id),
  );
  const open = useMemo(() => messages.filter(({ id }) => waiting.has(id)), [messages, waiting]);
  const questions = open.filter((message) => message.kind !== 'HandRaise');
  const hands = open.filter((message) => message.kind === 'HandRaise');
  const questionCount = questions.reduce(
    (sum, { questions: asked }) => sum + (asked?.length ?? 0),
    0,
  );

  const busy =
    team.activity === 'Waiting'
      ? isSomebodyTyping
        ? strings.team.waitingForTyping
        : strings.team.waiting
      : team.activity === 'Choosing'
        ? strings.team.choosing
        : team.activity === 'Working' && team.speaker
          ? strings.team.working(
              team.speaker.displayName,
              team.next.map((agent) => agent.displayName),
            )
          : null;

  if (run) {
    return <RunLine run={run} activity={team.activity === 'Working' ? busy : null} />;
  }
  return (
    <div className={styles.line}>
      <Caption1 className={styles.text} role="status">
        {busy !== null ? (
          <>
            <Spinner size="extra-tiny" aria-hidden />
            {busy}
          </>
        ) : (
          hasTeam && (
            <YourTurn
              questionCount={questionCount}
              firstQuestion={questions[0]?.id}
              handCount={hands.length}
              firstHand={hands[0]?.id}
            />
          )
        )}
      </Caption1>
      <PhaseCheckButton openQuestions={questionCount} />
    </div>
  );
}

interface YourTurnProps {
  readonly questionCount: number;
  readonly firstQuestion: string | undefined;
  readonly handCount: number;
  readonly firstHand: string | undefined;
}

/** What people can do now. Every part is a link to the place where they can do it. */
function YourTurn({ questionCount, firstQuestion, handCount, firstHand }: YourTurnProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const suggestionCount = openSuggestions(useMapState()).length;
  const hasNothingToAdd = useLive((live) => live.team.hasNothingToAdd);

  const show = (messageId: string | undefined) => () => {
    if (messageId !== undefined) {
      actions.setUi({ messageToShow: messageId });
    }
  };
  const parts = [
    { count: questionCount, text: strings.team.questions, go: show(firstQuestion) },
    { count: handCount, text: strings.team.hands, go: show(firstHand) },
    {
      count: suggestionCount,
      text: strings.team.suggestions,
      go: () => {
        actions.showTab('suggestions');
      },
    },
  ].filter((part) => part.count > 0);

  // Viewers can read along, but have nothing to decide.
  if (!canEdit) {
    return strings.team.ready;
  }
  if (parts.length === 0) {
    return hasNothingToAdd ? strings.team.nothingToAdd : strings.team.free;
  }
  return (
    <span>
      <span className={styles.turn}>{strings.team.yourTurn}</span>{' '}
      {parts.map(({ count, text, go }, index) => (
        <Fragment key={index}>
          {index > 0 && ', '}
          <Link as="button" inline onClick={go}>
            {text(count)}
          </Link>
        </Fragment>
      ))}
    </span>
  );
}
