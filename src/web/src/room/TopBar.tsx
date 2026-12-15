import {
  AvatarGroup,
  AvatarGroupItem,
  AvatarGroupPopover,
  Badge,
  Button,
  makeStyles,
  mergeClasses,
  partitionAvatarGroupItems,
  Text,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import {
  ArrowLeftRegular,
  PanelLeftContractRegular,
  PanelLeftExpandRegular,
  PanelRightContractRegular,
  PanelRightExpandRegular,
  SearchRegular,
  SlidePlayRegular,
  HistoryRegular,
} from '@fluentui/react-icons';
import { useNavigate } from 'react-router';
import { CostMeter } from '../cost/CostMeter';
import { ExportMenu } from '../export/ExportMenu';
import { strings } from '../strings';
import { PhaseStepper } from './PhaseStepper';
import { useLive, useMapStore, useRoom, useUi } from './RoomContext';

const useStyles = makeStyles({
  bar: {
    flexShrink: 0,
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    height: '52px',
    padding: `0 ${tokens.spacingHorizontalM}`,
    backgroundColor: tokens.colorNeutralBackground1,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  // Both sides are equally wide, so that the phases are in the middle.
  side: {
    flex: '1 1 0',
    minWidth: 0,
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
  end: {
    justifyContent: 'flex-end',
  },
  title: {
    margin: 0,
    minWidth: 0,
  },
  optional: {
    '@media (max-width: 700px)': { display: 'none' },
  },
  // On a phone, Ctrl+F is not at hand, but there is no room either.
  search: {
    '@media (max-width: 480px)': { display: 'none' },
  },
});

export function TopBar() {
  const styles = useStyles();
  const { info, actions } = useRoom();
  const navigate = useNavigate();
  const isLoaded = useMapStore((state) => state.view !== null);
  const role = useLive((live) => live.role);
  const isLeftOpen = useUi((ui) => ui.isLeftOpen);
  const isRightOpen = useUi((ui) => ui.isRightOpen);
  const isReplaying = useUi((ui) => ui.playback !== null);
  const leftLabel = isLeftOpen ? strings.room.hideLeft : strings.room.showLeft;
  const rightLabel = isRightOpen ? strings.room.hideRight : strings.room.showRight;

  return (
    <header className={styles.bar}>
      <div className={styles.side}>
        <Tooltip content={strings.room.back} relationship="label">
          <Button
            appearance="subtle"
            icon={<ArrowLeftRegular />}
            onClick={() => void navigate('/')}
          />
        </Tooltip>
        <Tooltip content={leftLabel} relationship="label">
          <Button
            appearance="subtle"
            icon={isLeftOpen ? <PanelLeftContractRegular /> : <PanelLeftExpandRegular />}
            onClick={() => {
              actions.setUi({ isLeftOpen: !isLeftOpen });
            }}
          />
        </Tooltip>
        <Text as="h1" weight="semibold" truncate wrap={false} block className={styles.title}>
          {info.title}
        </Text>
        {role === 'Viewer' && (
          <Badge appearance="tint" color="informative">
            {strings.room.viewer}
          </Badge>
        )}
      </div>
      {isLoaded && <PhaseStepper />}
      <div className={mergeClasses(styles.side, styles.end)}>
        <span className={styles.optional}>
          <People />
        </span>
        <Tooltip content={strings.search.open} relationship="label">
          <Button
            className={styles.search}
            appearance="subtle"
            icon={<SearchRegular />}
            onClick={actions.openSearch}
          />
        </Tooltip>
        <CostMeter />
        {isLoaded && (
          <span className={styles.optional}>
            <Tooltip content={strings.present.start} relationship="label">
              <Button
                appearance="subtle"
                icon={<SlidePlayRegular />}
                onClick={() => {
                  // Full screen is only allowed right after a click. Some browsers do not have it.
                  const page: Partial<Pick<HTMLElement, 'requestFullscreen'>> =
                    document.documentElement;
                  void page.requestFullscreen?.().catch(() => undefined);
                  actions.setSlide(0);
                }}
              />
            </Tooltip>
          </span>
        )}
        {isLoaded && (
          <span className={styles.optional}>
            <Tooltip content={strings.playback.open} relationship="label">
              <Button
                appearance="subtle"
                icon={<HistoryRegular />}
                aria-pressed={isReplaying}
                onClick={isReplaying ? actions.stopPlayback : actions.startPlayback}
              />
            </Tooltip>
          </span>
        )}
        <ExportMenu />
        <Tooltip content={rightLabel} relationship="label">
          <Button
            appearance="subtle"
            icon={isRightOpen ? <PanelRightContractRegular /> : <PanelRightExpandRegular />}
            onClick={() => {
              actions.setUi({ isRightOpen: !isRightOpen });
            }}
          />
        </Tooltip>
      </div>
    </header>
  );
}

/** Who has this map open, and whether we are connected. */
function People() {
  const { me } = useRoom();
  const others = useLive((live) => live.others);
  const status = useLive((live) => live.status);
  const names = new Map([[me.id, me.displayName]]);
  for (const other of others) {
    names.set(other.userId, other.displayName);
  }
  const people = [...names].map(([id, name]) => ({ id, name }));
  const { inlineItems, overflowItems } = partitionAvatarGroupItems({
    items: people,
    maxInlineItems: 4,
  });
  const isConnected = status === 'connected';

  return (
    <Tooltip
      content={
        isConnected
          ? strings.room.peopleHere(people.map((person) => person.name).join(', '))
          : strings.room.status[status]
      }
      relationship="description"
    >
      <AvatarGroup size={28} layout="stack" aria-label={strings.room.people}>
        {inlineItems.map(({ id, name }) => (
          <AvatarGroupItem
            key={id}
            name={name}
            color="colorful"
            idForColor={id}
            badge={
              id === me.id
                ? {
                    status: isConnected ? 'available' : 'offline',
                    'aria-label': strings.room.status[status],
                  }
                : undefined
            }
          />
        ))}
        {overflowItems && overflowItems.length > 0 && (
          <AvatarGroupPopover>
            {overflowItems.map(({ id, name }) => (
              <AvatarGroupItem key={id} name={name} color="colorful" idForColor={id} />
            ))}
          </AvatarGroupPopover>
        )}
      </AvatarGroup>
    </Tooltip>
  );
}
