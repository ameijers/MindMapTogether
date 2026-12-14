import {
  Accordion,
  AccordionHeader,
  AccordionItem,
  AccordionPanel,
  Button,
  Caption1,
  makeStyles,
  MessageBar,
  MessageBarActions,
  MessageBarBody,
  Spinner,
  Text,
  tokens,
} from '@fluentui/react-components';
import { EyeRegular, HistoryRegular } from '@fluentui/react-icons';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useMemo } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useAgents } from '../agents/agents';
import { useBackend } from '../api/backend';
import { Markdown } from '../chat/Markdown';
import { mentionablesOf, type Mentionable } from '../chat/mentions';
import { money } from '../common/money';
import { Placeholder } from '../common/Placeholder';
import { timeOf } from '../common/time';
import { findNode } from '../map/state';
import type { Actor, RunTurn, TeamRun } from '../map/types';
import { useLive, useMapState, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { useOpenCount } from '../suggestions/useOpenCount';
import { describeEnd, describeResult } from './runs';

const useStyles = makeStyles({
  list: {
    flexGrow: 1,
    overflowY: 'auto',
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalS} ${tokens.spacingVerticalL}`,
  },
  loading: {
    padding: tokens.spacingVerticalXXL,
  },
  header: {
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
    padding: `${tokens.spacingVerticalS} 0`,
    textAlign: 'left',
    overflowWrap: 'anywhere',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  content: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'flex-start',
    rowGap: tokens.spacingVerticalM,
    paddingBottom: tokens.spacingVerticalM,
  },
  round: {
    alignSelf: 'stretch',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  turns: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  turn: {
    display: 'flex',
    columnGap: tokens.spacingHorizontalS,
  },
  turnText: {
    minWidth: 0,
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
  },
});

/** What the team did by itself on this map, the latest run first. */
export function ActivityPanel() {
  const styles = useStyles();
  const { info } = useRoom();
  const { api } = useBackend();
  const agents = useAgents();
  const people = useMemo(() => mentionablesOf(info, agents), [info, agents]);
  const joins = useLive((live) => live.joins);
  const current = useLive((live) => live.run);
  const { data, error, refetch } = useQuery({
    // A run that goes on is sent to us, so this is only for the ones that have started or ended.
    queryKey: ['runs', info.id, joins, current?.id, current?.status],
    queryFn: () => api.listRuns(info.id),
    placeholderData: keepPreviousData,
  });

  // What was sent to us is never older than what we loaded.
  const runs = current
    ? [current, ...(data ?? []).filter(({ id }) => id !== current.id)]
    : (data ?? []);

  if (runs.length === 0) {
    return error ? (
      <MessageBar intent="error">
        <MessageBarBody>{strings.runs.loadFailed}</MessageBarBody>
        <MessageBarActions>
          <Button onClick={() => void refetch()}>{strings.common.tryAgain}</Button>
        </MessageBarActions>
      </MessageBar>
    ) : data ? (
      <Placeholder icon={HistoryRegular} title={strings.runs.empty} text={strings.runs.emptyHint} />
    ) : (
      <Spinner className={styles.loading} size="small" aria-label={strings.common.loading} />
    );
  }
  return (
    <div className={styles.list}>
      <Accordion collapsible multiple defaultOpenItems={[runs[0]?.id]}>
        {runs.map((run) => (
          <RunItem key={run.id} run={run} people={people} />
        ))}
      </Accordion>
    </div>
  );
}

interface RunItemProps {
  readonly run: TeamRun;
  readonly people: readonly Mentionable[];
}

function RunItem({ run, people }: RunItemProps) {
  const styles = useStyles();
  const { info, actions } = useRoom();
  const state = useMapState();
  const currency = useLive((live) => live.usage?.currency ?? 'EUR');
  const openCount = useOpenCount(run.id);
  const { goal, focusNodeId, counts, rounds, status, roundsCompleted, costSoFar } = run;
  const isRunning = status === 'Running';
  const branch =
    focusNodeId === null
      ? null
      : (findNode(state, focusNodeId)?.label ?? strings.suggestions.unknownNode);
  const starter = info.members.find(({ userId }) => userId === run.startedBy)?.displayName;
  const end = describeEnd(run.endReason);

  return (
    <AccordionItem value={run.id}>
      <AccordionHeader expandIconPosition="end">
        <span className={styles.header}>
          <Text weight="semibold">{goal ?? strings.runs.name(branch)}</Text>
          <Caption1 className={styles.muted}>
            {[timeOf(run.startedAt), starter, goal !== null && branch !== null ? branch : null]
              .filter(Boolean)
              .join(' · ')}
          </Caption1>
          <Caption1 className={styles.muted}>
            {isRunning && `${strings.runs.working} `}
            {describeResult(counts, roundsCompleted, costSoFar, currency)}
          </Caption1>
        </span>
      </AccordionHeader>
      <AccordionPanel>
        <div className={styles.content}>
          {openCount > 0 && (
            <Button
              size="small"
              icon={<EyeRegular />}
              onClick={() => {
                actions.reviewRun(run.id);
              }}
            >
              {strings.runs.reviewCount(openCount)}
            </Button>
          )}
          {rounds.map((round) => (
            <section
              key={round.number}
              className={styles.round}
              aria-label={strings.runs.roundName(round.number)}
            >
              <div>
                <Caption1>
                  <strong>{strings.runs.roundName(round.number)}</strong> {round.plan}
                </Caption1>
              </div>
              <ul className={styles.turns}>
                {round.turns.map((turn, index) => (
                  <Turn key={index} turn={turn} people={people} currency={currency} />
                ))}
              </ul>
            </section>
          ))}
          {end !== null && <Caption1 className={styles.muted}>{end}</Caption1>}
        </div>
      </AccordionPanel>
    </AccordionItem>
  );
}

interface TurnProps {
  readonly turn: RunTurn;
  readonly people: readonly Mentionable[];
  readonly currency: string;
}

function Turn({ turn: { agent, text, suggestions, cost }, people, currency }: TurnProps) {
  const styles = useStyles();
  const actor: Actor = people.find((person) => person.actor.id === agent)?.actor ?? {
    kind: 'Agent',
    id: agent,
    displayName: agent,
  };
  return (
    <li className={styles.turn}>
      <ActorAvatar actor={actor} size={24} />
      <div className={styles.turnText}>
        <Markdown text={text} people={people} />
        <Caption1 className={styles.muted}>
          {[suggestions > 0 && strings.team.suggestions(suggestions), money(cost, currency)]
            .filter(Boolean)
            .join(' · ')}
        </Caption1>
      </div>
    </li>
  );
}
