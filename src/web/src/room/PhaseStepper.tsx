import { makeStyles, mergeClasses, tokens, Tooltip } from '@fluentui/react-components';
import { CheckmarkRegular } from '@fluentui/react-icons';
import { phases } from '../map/types';
import { strings } from '../strings';
import { useCanEdit, useMapState, useRoom } from './RoomContext';

const useStyles = makeStyles({
  // The phases, and below them what the current one is for.
  phases: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    minWidth: 0,
  },
  goal: {
    maxWidth: '100%',
    margin: 0,
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase100,
    lineHeight: tokens.lineHeightBase100,
    '@media (max-width: 800px)': { display: 'none' },
  },
  steps: {
    display: 'flex',
    alignItems: 'center',
    margin: 0,
    padding: 0,
    listStyleType: 'none',
  },
  step: {
    display: 'flex',
    alignItems: 'center',
    '&:not(:first-child)::before': {
      content: '""',
      width: '14px',
      height: '1px',
      backgroundColor: tokens.colorNeutralStroke1,
    },
  },
  button: {
    display: 'flex',
    alignItems: 'center',
    columnGap: '6px',
    padding: '2px 6px',
    border: 'none',
    borderRadius: tokens.borderRadiusCircular,
    backgroundColor: 'transparent',
    color: tokens.colorNeutralForeground3,
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
    ':focus-visible': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
  clickable: {
    cursor: 'pointer',
    ':hover': {
      color: tokens.colorNeutralForeground1,
      backgroundColor: tokens.colorNeutralBackground1Hover,
    },
  },
  number: {
    display: 'grid',
    placeItems: 'center',
    width: '20px',
    height: '20px',
    boxSizing: 'border-box',
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke1}`,
    borderRadius: tokens.borderRadiusCircular,
    fontSize: tokens.fontSizeBase100,
  },
  done: {
    color: tokens.colorBrandForeground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorBrandStroke2}`,
    backgroundColor: tokens.colorBrandBackground2,
  },
  current: {
    color: tokens.colorNeutralForeground1,
    fontWeight: tokens.fontWeightSemibold,
  },
  currentNumber: {
    color: tokens.colorNeutralForegroundOnBrand,
    backgroundColor: tokens.colorBrandBackground,
    border: 'none',
  },
  // There is only room for all the names on a large screen.
  name: {
    '@media (max-width: 1360px)': { display: 'none' },
  },
  other: {
    '@media (max-width: 800px)': { display: 'none' },
  },
  only: {
    '@media (max-width: 800px)': { '::before': { display: 'none' } },
  },
});

export function PhaseStepper() {
  const styles = useStyles();
  const { actions } = useRoom();
  const { phase } = useMapState();
  const canEdit = useCanEdit();
  const current = phases.indexOf(phase);

  return (
    <nav aria-label={strings.room.phase} className={styles.phases}>
      <ol className={styles.steps}>
        {phases.map((item, index) => {
          const { name, goal } = strings.phases[item];
          const isCurrent = index === current;
          return (
            <li
              key={item}
              className={mergeClasses(styles.step, isCurrent ? styles.only : styles.other)}
            >
              <Tooltip content={`${name}: ${goal}`} relationship="description">
                <button
                  type="button"
                  className={mergeClasses(
                    styles.button,
                    canEdit && styles.clickable,
                    isCurrent && styles.current,
                  )}
                  aria-label={strings.room.phaseOf(name, index + 1)}
                  aria-current={isCurrent ? 'step' : undefined}
                  aria-disabled={!canEdit}
                  onClick={() => {
                    if (!isCurrent) {
                      actions.submit({ kind: 'SetPhase', phase: item });
                    }
                  }}
                >
                  <span
                    className={mergeClasses(
                      styles.number,
                      index < current && styles.done,
                      isCurrent && styles.currentNumber,
                    )}
                  >
                    {index < current ? <CheckmarkRegular /> : index + 1}
                  </span>
                  {/* Between the two, so that the visible text is the same as the name. */}{' '}
                  <span className={mergeClasses(!isCurrent && styles.name)}>{name}</span>
                </button>
              </Tooltip>
            </li>
          );
        })}
      </ol>
      <p className={styles.goal}>{strings.phases[phase].goal}</p>
    </nav>
  );
}
