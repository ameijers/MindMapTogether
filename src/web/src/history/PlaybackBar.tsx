import {
  Caption1,
  makeStyles,
  Slider,
  Spinner,
  Text,
  tokens,
  Toolbar,
  ToolbarButton,
  ToolbarDivider,
  ToolbarRadioButton,
  ToolbarRadioGroup,
  Tooltip,
} from '@fluentui/react-components';
import { DismissRegular, PauseRegular, PlayRegular } from '@fluentui/react-icons';
import { useEffect, useEffectEvent, useState } from 'react';
import { timeOf } from '../common/time';
import type { Operation } from '../map/types';
import { useOperationLog } from '../room/history';
import { useRoom } from '../room/RoomContext';
import { playbackSpeeds, type Playback } from '../room/uiStore';
import { strings } from '../strings';
import { buildTimeline, operationAt } from './timeline';

const useStyles = makeStyles({
  bar: {
    position: 'absolute',
    bottom: tokens.spacingVerticalL,
    left: '50%',
    transform: 'translateX(-50%)',
    zIndex: 5,
    display: 'flex',
    flexWrap: 'wrap',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    width: 'min(760px, calc(100% - 32px))',
    boxSizing: 'border-box',
    padding: tokens.spacingHorizontalXS,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow8,
  },
  slider: {
    flexGrow: 1,
    minWidth: '120px',
  },
  step: {
    display: 'flex',
    flexDirection: 'column',
    minWidth: 0,
    maxWidth: '220px',
    padding: `0 ${tokens.spacingHorizontalS}`,
  },
  line: {
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
  // Only when there is room.
  speeds: {
    '@container (max-width: 560px)': { display: 'none' },
  },
});

/** One step a second at 1×. */
const stepTime = 1000;

/**
 * Plays the history of the map back on a canvas that can only be looked at. It walks back from the map
 * as it is now, so that it also works for an imported map, whose start is not in the log.
 */
export function PlaybackBar({ playback }: { readonly playback: Playback }) {
  const styles = useStyles();
  const { actions, map } = useRoom();
  const { data: log, isError } = useOperationLog();
  // The map as it was when playback started; what happens meanwhile waits until it ends.
  const [now] = useState(() => map.getState().confirmed);
  const { timeline, version, isPlaying, speed } = playback;

  useEffect(() => {
    if (log && now && !timeline) {
      const built = buildTimeline(now, log);
      actions.setPlayback({
        timeline: built,
        version: built?.start ?? now.version,
        isPlaying: true,
      });
    }
  }, [log, now, timeline, actions]);

  const advance = useEffectEvent(() => {
    if (!timeline) {
      return;
    }
    const next = version + 1;
    actions.setPlayback({ version: Math.min(next, timeline.end), isPlaying: next < timeline.end });
  });
  useEffect(() => {
    if (!isPlaying) {
      return;
    }
    const timer = setInterval(advance, stepTime / speed);
    return () => {
      clearInterval(timer);
    };
  }, [isPlaying, speed]);

  const stop = useEffectEvent((event: KeyboardEvent) => {
    if (event.key === 'Escape') {
      actions.stopPlayback();
    }
  });
  useEffect(() => {
    window.addEventListener('keydown', stop);
    return () => {
      window.removeEventListener('keydown', stop);
    };
  }, []);

  const operation = timeline && operationAt(timeline, version);
  const isLoading = !timeline && !isError && log === undefined;

  return (
    <Toolbar
      className={styles.bar}
      aria-label={strings.playback.title}
      checkedValues={{ speed: [String(speed)] }}
      onCheckedValueChange={(_, { name, checkedItems }) => {
        const next = playbackSpeeds.find((item) => String(item) === checkedItems[0]);
        if (name === 'speed' && next) {
          actions.setPlayback({ speed: next });
        }
      }}
    >
      {timeline ? (
        <>
          <Tooltip
            content={isPlaying ? strings.playback.pause : strings.playback.play}
            relationship="label"
          >
            <ToolbarButton
              appearance="primary"
              icon={isPlaying ? <PauseRegular /> : <PlayRegular />}
              onClick={() => {
                // Playing at the end starts again.
                actions.setPlayback(
                  !isPlaying && version >= timeline.end
                    ? { version: timeline.start, isPlaying: true }
                    : { isPlaying: !isPlaying },
                );
              }}
            />
          </Tooltip>
          <Slider
            className={styles.slider}
            aria-label={strings.playback.slider}
            aria-valuetext={strings.playback.step(
              version - timeline.start,
              timeline.end - timeline.start,
            )}
            min={timeline.start}
            max={Math.max(timeline.end, timeline.start + 1)}
            disabled={timeline.end === timeline.start}
            value={version}
            onChange={(_, { value }) => {
              actions.setPlayback({ version: value, isPlaying: false });
            }}
          />
          <div className={styles.step}>
            <Text size={200} weight="semibold" className={styles.line}>
              {strings.playback.step(version - timeline.start, timeline.end - timeline.start)}
            </Text>
            <Caption1 className={styles.line}>{describe(operation)}</Caption1>
          </div>
          <ToolbarRadioGroup className={styles.speeds} aria-label={strings.playback.speed}>
            {playbackSpeeds.map((item) => (
              <ToolbarRadioButton key={item} name="speed" value={String(item)} appearance="subtle">
                {strings.playback.times(item)}
              </ToolbarRadioButton>
            ))}
          </ToolbarRadioGroup>
        </>
      ) : (
        <Text className={styles.step}>
          {isLoading ? (
            <Spinner size="tiny" label={strings.playback.loading} />
          ) : (
            strings.playback.unavailable
          )}
        </Text>
      )}
      <ToolbarDivider />
      <ToolbarButton icon={<DismissRegular />} onClick={actions.stopPlayback}>
        {strings.playback.close}
      </ToolbarButton>
    </Toolbar>
  );
}

function describe(operation: Operation | null | undefined): string {
  if (!operation) {
    return strings.playback.start;
  }
  const what =
    operation.type === 'AddNode' && operation.status === 'Proposed'
      ? strings.history.proposed
      : strings.history[operation.type];
  return `${operation.actor.displayName} ${what} · ${timeOf(operation.timestamp)}`;
}
