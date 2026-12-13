import { Button, makeStyles, tokens, Tooltip } from '@fluentui/react-components';
import { FullScreenMaximizeRegular, ZoomInRegular, ZoomOutRegular } from '@fluentui/react-icons';
import { useReactFlow } from '@xyflow/react';
import { useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  controls: {
    position: 'absolute',
    bottom: tokens.spacingVerticalL,
    left: tokens.spacingHorizontalL,
    zIndex: 5,
    // Above the bar at the bottom when there is no room next to it.
    '@container (max-width: 560px)': { bottom: '72px' },
    display: 'flex',
    flexDirection: 'column',
    padding: '2px',
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
  },
});

export function ZoomControls() {
  const styles = useStyles();
  const { actions } = useRoom();
  const { zoomIn, zoomOut } = useReactFlow();
  const controls = [
    {
      label: strings.canvas.zoomIn,
      icon: <ZoomInRegular />,
      onClick: () => void zoomIn({ duration: 150 }),
    },
    {
      label: strings.canvas.zoomOut,
      icon: <ZoomOutRegular />,
      onClick: () => void zoomOut({ duration: 150 }),
    },
    { label: strings.canvas.fit, icon: <FullScreenMaximizeRegular />, onClick: actions.fit },
  ];
  return (
    <div className={styles.controls}>
      {controls.map(({ label, icon, onClick }) => (
        <Tooltip key={label} content={label} relationship="label" positioning="after">
          <Button appearance="subtle" size="small" icon={icon} onClick={onClick} />
        </Tooltip>
      ))}
    </div>
  );
}
