import {
  makeStyles,
  mergeClasses,
  tokens,
  Toolbar,
  ToolbarButton,
  ToolbarDivider,
  Tooltip,
} from '@fluentui/react-components';
import {
  AddRegular,
  ArrowRedoRegular,
  ArrowUndoRegular,
  ColorRegular,
  OrganizationRegular,
  TargetRegular,
} from '@fluentui/react-icons';
import { useCanEdit, useMapState, useMapStore, useRoom, useUi } from '../room/RoomContext';
import { RunButton } from '../runs/RunButton';
import { strings } from '../strings';

const useStyles = makeStyles({
  bar: {
    position: 'absolute',
    bottom: tokens.spacingVerticalL,
    left: '50%',
    transform: 'translateX(-50%)',
    zIndex: 5,
    width: 'max-content',
    padding: tokens.spacingHorizontalXS,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow8,
  },
  button: {
    '@container (max-width: 900px)': { minWidth: 'auto' },
  },
  // The most important one keeps its text for longer.
  main: {
    '@container (max-width: 560px)': { minWidth: 'auto' },
  },
  mainText: {
    '@container (max-width: 560px)': { display: 'none' },
  },
  // A personal preference; on a phone the room is for the rest.
  wideOnly: {
    '@container (max-width: 560px)': { display: 'none' },
  },
  // Only the icons when there is little room.
  text: {
    '@container (max-width: 900px)': { display: 'none' },
  },
});

export function BottomBar() {
  const styles = useStyles();
  const { actions } = useRoom();
  const { rootNodeId } = useMapState();
  const canEdit = useCanEdit();
  const canUndo = useMapStore((state) => state.undoable.length > 0);
  const canRedo = useMapStore((state) => state.redoable.length > 0);
  const selectedNodeId = useUi((ui) => ui.selectedNodeId);
  const isFocused = useUi((ui) => ui.focusId !== null);
  const canFocus = isFocused || (selectedNodeId !== null && selectedNodeId !== rootNodeId);
  const focusLabel = isFocused ? strings.canvas.leaveFocus : strings.canvas.focus;
  const branchColors = useUi((ui) => ui.branchColors);

  return (
    <Toolbar className={styles.bar} aria-label={strings.canvas.label}>
      {canEdit && (
        <>
          <ToolbarButton
            icon={<AddRegular />}
            onClick={() => {
              actions.addChild(selectedNodeId);
            }}
          >
            {strings.canvas.addNode}
          </ToolbarButton>
          <Tooltip content={strings.canvas.undo} relationship="label">
            <ToolbarButton
              icon={<ArrowUndoRegular />}
              disabledFocusable={!canUndo}
              onClick={actions.undo}
            />
          </Tooltip>
          <Tooltip content={strings.canvas.redo} relationship="label">
            <ToolbarButton
              icon={<ArrowRedoRegular />}
              disabledFocusable={!canRedo}
              onClick={actions.redo}
            />
          </Tooltip>
          <ToolbarDivider />
          <Tooltip content={strings.canvas.autoLayoutHint} relationship="description">
            <ToolbarButton
              className={styles.button}
              aria-label={strings.canvas.autoLayout}
              icon={<OrganizationRegular />}
              onClick={actions.resetLayout}
            >
              <span className={styles.text}>{strings.canvas.autoLayout}</span>
            </ToolbarButton>
          </Tooltip>
        </>
      )}
      <Tooltip
        content={canFocus ? focusLabel : strings.canvas.focusHint}
        relationship="description"
      >
        <ToolbarButton
          className={styles.button}
          aria-label={focusLabel}
          aria-pressed={isFocused}
          icon={<TargetRegular />}
          disabledFocusable={!canFocus}
          appearance={isFocused ? 'primary' : 'subtle'}
          onClick={actions.toggleFocus}
        >
          <span className={styles.text}>{focusLabel}</span>
        </ToolbarButton>
      </Tooltip>
      <Tooltip content={strings.canvas.branchColors} relationship="label">
        <ToolbarButton
          className={mergeClasses(styles.button, styles.wideOnly)}
          aria-pressed={branchColors}
          icon={<ColorRegular />}
          appearance={branchColors ? 'primary' : 'subtle'}
          onClick={actions.toggleBranchColors}
        />
      </Tooltip>
      {canEdit && (
        <>
          <ToolbarDivider />
          <RunButton className={styles.main} textClassName={styles.mainText} />
        </>
      )}
    </Toolbar>
  );
}
