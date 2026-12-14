import { Button, Caption1, makeStyles, Spinner, tokens } from '@fluentui/react-components';
import { StopRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { money } from '../common/money';
import { messageOf, OfflineError } from '../map/mapStore';
import type { TeamRun } from '../map/types';
import { useCanEdit, useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  line: {
    flexShrink: 0,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    columnGap: tokens.spacingHorizontalS,
    padding: `${tokens.spacingVerticalXS} ${tokens.spacingHorizontalS} ${tokens.spacingVerticalXS} ${tokens.spacingHorizontalL}`,
    borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    backgroundColor: tokens.colorBrandBackground2,
  },
  text: {
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
  },
  status: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
  hint: {
    color: tokens.colorNeutralForeground3,
  },
});

interface RunLineProps {
  readonly run: TeamRun;
  /** What the agents are doing at this moment, if anything. */
  readonly activity: string | null;
}

/** Follows the team while it works by itself, and can stop it. */
export function RunLine({ run, activity }: RunLineProps) {
  const styles = useStyles();
  const { stopRun, actions } = useRoom();
  const canEdit = useCanEdit();
  const currency = useLive((live) => live.usage?.currency ?? 'EUR');
  const { mutate, isPending } = useMutation({
    mutationFn: stopRun,
    onError: (error) => {
      actions.notify(error instanceof OfflineError ? strings.runs.offline : messageOf(error));
    },
  });

  const isEnding = run.roundsCompleted >= run.roundsRequested;
  const status = isPending
    ? strings.runs.stopping
    : isEnding
      ? strings.runs.summingUp
      : `${strings.runs.round(run.roundsCompleted + 1, run.roundsRequested)}: ${activity ?? strings.runs.planning}`;

  return (
    <div className={styles.line}>
      <div className={styles.text}>
        <Caption1 className={styles.status} role="status">
          <Spinner size="extra-tiny" aria-hidden />
          {status}
        </Caption1>
        <Caption1 className={styles.hint}>
          {strings.runs.spent(money(run.costSoFar, currency), money(run.budget, currency))}
          {canEdit && ` ${strings.runs.answersLater}`}
        </Caption1>
      </div>
      {canEdit && (
        <Button
          size="small"
          icon={<StopRegular />}
          disabled={isPending}
          onClick={() => {
            mutate();
          }}
        >
          {strings.runs.stop}
        </Button>
      )}
    </div>
  );
}
