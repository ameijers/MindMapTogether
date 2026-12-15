import {
  Button,
  Caption1,
  makeStyles,
  Subtitle1,
  Title1,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { ChevronLeftRegular, ChevronRightRegular, DismissRegular } from '@fluentui/react-icons';
import { useEffect, useEffectEvent, useMemo, useRef } from 'react';
import { Markdown } from '../chat/Markdown';
import { findNode, type MapState } from '../map/state';
import type { OutcomeItem, OutcomeSection } from '../map/types';
import { useMapState, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { slidesOf, stepSlide, type Slide } from './slides';

const useStyles = makeStyles({
  // Text slides lie over the map, which stays visible behind them.
  backdrop: {
    position: 'absolute',
    inset: 0,
    zIndex: 7,
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'center',
    padding: tokens.spacingHorizontalXXL,
    backgroundColor: `color-mix(in srgb, ${tokens.colorNeutralBackground2} 82%, transparent)`,
  },
  sheet: {
    boxSizing: 'border-box',
    width: 'min(760px, 100%)',
    maxHeight: '100%',
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalL,
    padding: `${tokens.spacingVerticalXXL} ${tokens.spacingHorizontalXXXL}`,
    backgroundColor: tokens.colorNeutralBackground1,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow28,
  },
  heading: {
    margin: 0,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  list: {
    margin: 0,
    paddingLeft: '20px',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
  },
  // What is written about the branch that is shown.
  notes: {
    position: 'absolute',
    top: tokens.spacingVerticalL,
    right: tokens.spacingHorizontalL,
    zIndex: 7,
    boxSizing: 'border-box',
    width: 'min(340px, calc(100% - 32px))',
    maxHeight: 'calc(100% - 120px)',
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    padding: tokens.spacingHorizontalL,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow16,
  },
  tags: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: '4px',
  },
  tag: {
    padding: '0 8px',
    borderRadius: tokens.borderRadiusCircular,
    backgroundColor: tokens.colorNeutralBackground3,
    color: tokens.colorNeutralForeground2,
    fontSize: tokens.fontSizeBase200,
  },
  controls: {
    position: 'absolute',
    bottom: tokens.spacingVerticalL,
    left: '50%',
    transform: 'translateX(-50%)',
    zIndex: 8,
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    padding: tokens.spacingHorizontalXS,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow8,
  },
  count: {
    minWidth: '56px',
    textAlign: 'center',
  },
});

const forward = new Set(['ArrowRight', 'ArrowDown', 'PageDown', ' ', 'Enter']);
const back = new Set(['ArrowLeft', 'ArrowUp', 'PageUp', 'Backspace']);

/**
 * Walks through the map branch by branch, on the canvas itself: every slide shows one branch, as focus
 * mode does. Only what was accepted is shown, and nothing on the map can change meanwhile.
 */
export function Presenter() {
  const styles = useStyles();
  const { ui, actions } = useRoom();
  const state = useMapState();
  const slide = useUi((current) => current.slide) ?? 0;
  const slides = useMemo(() => slidesOf(state), [state]);
  const current = slides[Math.min(slide, slides.length - 1)] ?? { kind: 'title' };

  // The view as it was, to give it back afterwards.
  const before = useRef(ui.getState().focusId);
  useEffect(
    () => () => {
      ui.setState({ focusId: before.current });
      if (document.fullscreenElement) {
        void document.exitFullscreen().catch(() => undefined);
      }
    },
    [ui],
  );

  // Every slide shows its own branch, as large as fits.
  const focusId = current.kind === 'branch' && current.depth > 0 ? current.nodeId : null;
  useEffect(() => {
    ui.setState(({ fitRequest }) => ({ focusId, fitRequest: fitRequest + 1 }));
  }, [ui, focusId, slide]);

  function go(step: number) {
    actions.setSlide(stepSlide(slide, slides.length, step));
  }
  function stop() {
    actions.setSlide(null);
  }

  const onKey = useEffectEvent((event: KeyboardEvent) => {
    if (event.ctrlKey || event.metaKey || event.altKey) {
      return;
    }
    if (forward.has(event.key)) {
      go(1);
    } else if (back.has(event.key)) {
      go(-1);
    } else if (event.key === 'Home') {
      go(-slides.length);
    } else if (event.key === 'End') {
      go(slides.length);
    } else if (event.key === 'Escape') {
      stop();
    } else {
      return;
    }
    // The canvas has its own use for these keys.
    event.preventDefault();
    event.stopPropagation();
  });
  const onFullscreenEnd = useEffectEvent(() => {
    stop();
  });

  useEffect(() => {
    // Leaving full screen with the browser's own key also ends the presentation.
    let wasFullscreen = document.fullscreenElement !== null;
    const onFullscreen = () => {
      if (wasFullscreen && !document.fullscreenElement) {
        onFullscreenEnd();
      }
      wasFullscreen = document.fullscreenElement !== null;
    };
    const onResize = () => {
      actions.fit();
    };
    window.addEventListener('keydown', onKey, true);
    document.addEventListener('fullscreenchange', onFullscreen);
    window.addEventListener('resize', onResize);
    return () => {
      window.removeEventListener('keydown', onKey, true);
      document.removeEventListener('fullscreenchange', onFullscreen);
      window.removeEventListener('resize', onResize);
    };
  }, [actions]);

  return (
    <>
      <SlideContent slide={current} state={state} />
      <div className={styles.controls} role="toolbar" aria-label={strings.present.label}>
        <Tooltip content={strings.present.previous} relationship="label">
          <Button
            appearance="subtle"
            icon={<ChevronLeftRegular />}
            disabled={slide === 0}
            onClick={() => {
              go(-1);
            }}
          />
        </Tooltip>
        <Caption1 className={styles.count} role="status">
          {strings.present.count(Math.min(slide, slides.length - 1) + 1, slides.length)}
        </Caption1>
        <Tooltip content={strings.present.next} relationship="label">
          <Button
            appearance="subtle"
            icon={<ChevronRightRegular />}
            disabled={slide >= slides.length - 1}
            onClick={() => {
              go(1);
            }}
          />
        </Tooltip>
        <Tooltip content={strings.present.stop} relationship="label">
          <Button
            appearance="subtle"
            icon={<DismissRegular />}
            onClick={() => {
              stop();
            }}
          />
        </Tooltip>
      </div>
    </>
  );
}

function SlideContent({ slide, state }: { readonly slide: Slide; readonly state: MapState }) {
  const styles = useStyles();
  const { info } = useRoom();

  if (slide.kind === 'title') {
    return (
      <div className={styles.backdrop}>
        <section className={styles.sheet} aria-label={strings.present.title}>
          <Caption1 className={styles.muted}>
            {strings.outcomeTypes[info.outcomeType]} · {strings.phases[state.phase].name}
          </Caption1>
          <Title1 as="h1" className={styles.heading}>
            {info.title}
          </Title1>
          {info.goal.trim() !== '' && <Subtitle1 as="p">{info.goal}</Subtitle1>}
          <Caption1 className={styles.muted}>{strings.present.hint}</Caption1>
        </section>
      </div>
    );
  }

  if (slide.kind === 'outcome') {
    const { outcome } = state;
    const sections: [OutcomeSection, readonly OutcomeItem[]][] = [
      ['KeyIdeas', outcome.keyIdeas],
      ['Decisions', outcome.decisions],
      ['OpenQuestions', outcome.openQuestions],
      ['NextSteps', outcome.nextSteps],
    ];
    return (
      <div className={styles.backdrop}>
        <section className={styles.sheet} aria-label={strings.room.tabs.outcome}>
          <Title1 as="h1" className={styles.heading}>
            {strings.room.tabs.outcome}
          </Title1>
          {outcome.summary.trim() !== '' && <Markdown text={outcome.summary} />}
          {sections
            .filter(([, items]) => items.length > 0)
            .map(([section, items]) => (
              <div key={section}>
                <Subtitle1 as="h2" className={styles.heading}>
                  {strings.outcome.sections[section]}
                </Subtitle1>
                <ul className={styles.list}>
                  {items.map((item) => (
                    <li key={item.id}>
                      {item.text}
                      {(item.owner || item.dueDate) && (
                        <span className={styles.muted}>
                          {' · '}
                          {[item.owner, item.dueDate && strings.outcome.due(item.dueDate)]
                            .filter(Boolean)
                            .join(' · ')}
                        </span>
                      )}
                    </li>
                  ))}
                </ul>
              </div>
            ))}
        </section>
      </div>
    );
  }

  const node = findNode(state, slide.nodeId);
  if (!node || (!node.body && node.tags.length === 0)) {
    return null;
  }
  return (
    <aside className={styles.notes} aria-label={node.label}>
      <Subtitle1 as="h2" className={styles.heading}>
        {node.label}
      </Subtitle1>
      {node.tags.length > 0 && (
        <div className={styles.tags}>
          {node.tags.map((tag) => (
            <span key={tag} className={styles.tag}>
              {tag}
            </span>
          ))}
        </div>
      )}
      {node.body && <Markdown text={node.body} />}
    </aside>
  );
}
