import {
  Button,
  Caption1,
  makeStyles,
  mergeClasses,
  Popover,
  PopoverSurface,
  PopoverTrigger,
  Text,
  tokens,
} from '@fluentui/react-components';
import { CheckmarkCircleFilled, CircleRegular, FlagRegular } from '@fluentui/react-icons';
import { useState } from 'react';
import { strings } from '../strings';
import { checkPhase, nextPhase } from './phaseCheck';
import { useCanEdit, useMapState, useRoom } from './RoomContext';

const useStyles = makeStyles({
  button: {
    flexShrink: 0,
    fontWeight: tokens.fontWeightRegular,
  },
  surface: {
    boxSizing: 'border-box',
    width: 'min(320px, 92vw)',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  check: {
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalS,
    overflowWrap: 'anywhere',
  },
  icon: {
    flexShrink: 0,
    marginTop: '2px',
    color: tokens.colorNeutralForeground3,
  },
  done: {
    color: tokens.colorPaletteGreenForeground1,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  go: {
    alignSelf: 'flex-start',
  },
});

/** Always there, so that nobody has to guess whether the group can go on. People decide, not the list. */
export function PhaseCheckButton({ openQuestions }: { readonly openQuestions: number }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const state = useMapState();
  const [isOpen, setIsOpen] = useState(false);
  const { name } = strings.phases[state.phase];
  const next = nextPhase(state.phase);
  const checks = checkPhase(state, openQuestions);
  const isReady = checks.every((check) => check.isDone);

  return (
    <Popover
      open={isOpen}
      onOpenChange={(_, data) => {
        setIsOpen(data.open);
      }}
      positioning="above-end"
      trapFocus
    >
      <PopoverTrigger disableButtonEnhancement>
        <Button
          className={styles.button}
          size="small"
          appearance="subtle"
          icon={isReady ? <CheckmarkCircleFilled className={styles.done} /> : <FlagRegular />}
        >
          {next ? strings.phaseCheck.button : strings.phaseCheck.lastButton}
        </Button>
      </PopoverTrigger>
      <PopoverSurface className={styles.surface} aria-label={strings.phaseCheck.title(name)}>
        <Text weight="semibold">{strings.phaseCheck.title(name)}</Text>
        <ul className={styles.list}>
          {checks.map(({ text, isDone }) => (
            <li key={text} className={styles.check}>
              {isDone ? (
                <CheckmarkCircleFilled
                  className={mergeClasses(styles.icon, styles.done)}
                  aria-label={strings.phaseCheck.done}
                />
              ) : (
                <CircleRegular className={styles.icon} aria-label={strings.phaseCheck.open} />
              )}
              <span>{text}</span>
            </li>
          ))}
        </ul>
        <Caption1 className={styles.muted}>
          {next
            ? strings.phaseCheck.hint(strings.phases[next].name, strings.phases[next].goal)
            : strings.phaseCheck.lastHint}
        </Caption1>
        {next && canEdit && (
          <Button
            className={styles.go}
            appearance="primary"
            onClick={() => {
              setIsOpen(false);
              actions.submit({ kind: 'SetPhase', phase: next });
            }}
          >
            {strings.room.goToPhase(strings.phases[next].name)}
          </Button>
        )}
      </PopoverSurface>
    </Popover>
  );
}
