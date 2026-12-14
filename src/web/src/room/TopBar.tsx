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
  ArrowExportRegular,
  ArrowLeftRegular,
  PanelLeftContractRegular,
  PanelLeftExpandRegular,
  PanelRightContractRegular,
  PanelRightExpandRegular,
} from '@fluentui/react-icons';
import { useNavigate } from 'react-router';
import { CostMeter } from '../cost/CostMeter';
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
});

export function TopBar() {
  const styles = useStyles();
  const { info, actions } = useRoom();
  const navigate = useNavigate();
  const isLoaded = useMapStore((state) => state.view !== null);
  const role = useLive((live) => live.role);
  const isLeftOpen = useUi((ui) => ui.isLeftOpen);
  const isRightOpen = useUi((ui) => ui.isRightOpen);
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
        <CostMeter />
        <span className={styles.optional}>
          <Tooltip content={strings.common.comingLater} relationship="description">
            <Button appearance="subtle" icon={<ArrowExportRegular />} disabledFocusable>
              {strings.room.export}
            </Button>
          </Tooltip>
        </span>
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
