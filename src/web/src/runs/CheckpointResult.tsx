import {
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  tokens,
} from '@fluentui/react-components';
import { CheckmarkRegular, DismissRegular, EyeRegular } from '@fluentui/react-icons';
import { useState } from 'react';
import type { Checkpoint } from '../map/types';
import { useCanEdit, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { useOpenCount } from '../suggestions/useOpenCount';
import { describeEnd, describeResult } from './runs';

const useStyles = makeStyles({
  box: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
    marginTop: tokens.spacingVerticalS,
  },
  numbers: {
    color: tokens.colorNeutralForeground2,
  },
  buttons: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalS,
    marginTop: tokens.spacingVerticalXS,
  },
  surface: {
    maxWidth: '440px',
  },
});

interface CheckpointResultProps {
  readonly runId: string;
  readonly checkpoint: Checkpoint;
}

/** What the team has brought in numbers, and what people can do with it in one go. */
export function CheckpointResult({ runId, checkpoint }: CheckpointResultProps) {
  const styles = useStyles();
  const { counts, rounds, cost, currency, reason } = checkpoint;
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const openCount = useOpenCount(runId);
  const [isRejecting, setIsRejecting] = useState(false);
  const end = describeEnd(reason);

  return (
    <div className={styles.box}>
      <Caption1 className={styles.numbers}>
        {describeResult(counts, rounds, cost, currency)}
        {end !== null && (
          <>
            <br />
            {end}
          </>
        )}
      </Caption1>
      {openCount === 0 ? (
        counts.nodes + counts.changes > 0 && (
          <Caption1 className={styles.numbers}>{strings.runs.allReviewed}</Caption1>
        )
      ) : (
        <div className={styles.buttons}>
          <Button
            size="small"
            appearance="primary"
            icon={<EyeRegular />}
            onClick={() => {
              actions.reviewRun(runId);
            }}
          >
            {strings.runs.reviewCount(openCount)}
          </Button>
          {canEdit && (
            <>
              <Button
                size="small"
                icon={<CheckmarkRegular />}
                onClick={() => {
                  actions.submit({ kind: 'AcceptRun', runId });
                }}
              >
                {strings.runs.acceptAll}
              </Button>
              <Button
                size="small"
                icon={<DismissRegular />}
                onClick={() => {
                  setIsRejecting(true);
                }}
              >
                {strings.runs.rejectAll}
              </Button>
            </>
          )}
        </div>
      )}
      <Dialog
        open={isRejecting}
        onOpenChange={(_, { open }) => {
          setIsRejecting(open);
        }}
      >
        <DialogSurface className={styles.surface}>
          <DialogBody>
            <DialogTitle>{strings.runs.rejectTitle(openCount)}</DialogTitle>
            <DialogContent>{strings.runs.rejectText}</DialogContent>
            <DialogActions>
              <Button
                onClick={() => {
                  setIsRejecting(false);
                }}
              >
                {strings.common.cancel}
              </Button>
              <Button
                appearance="primary"
                onClick={() => {
                  setIsRejecting(false);
                  actions.submit({ kind: 'RejectRun', runId });
                }}
              >
                {strings.runs.rejectAll}
              </Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
    </div>
  );
}
