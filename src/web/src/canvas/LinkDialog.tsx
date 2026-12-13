import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  tokens,
} from '@fluentui/react-components';
import { findNode } from '../map/state';
import { relations } from '../map/types';
import { useMapState, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  surface: {
    maxWidth: '440px',
  },
  choices: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    paddingTop: tokens.spacingVerticalS,
    paddingBottom: tokens.spacingVerticalS,
  },
  choice: {
    justifyContent: 'flex-start',
    textAlign: 'left',
    fontWeight: tokens.fontWeightRegular,
  },
});

/** Asks how two nodes are related, after somebody has drawn a line between them. */
export function LinkDialog() {
  const styles = useStyles();
  const { actions } = useRoom();
  const state = useMapState();
  const newLink = useUi((ui) => ui.newLink);
  const from = newLink && findNode(state, newLink.fromId);
  const to = newLink && findNode(state, newLink.toId);

  function cancel() {
    actions.finishLink(null);
  }

  return (
    <Dialog
      open={Boolean(from && to)}
      onOpenChange={(_, { open }) => {
        if (!open) {
          cancel();
        }
      }}
    >
      <DialogSurface className={styles.surface}>
        <DialogBody>
          <DialogTitle>{strings.canvas.linkTitle}</DialogTitle>
          <DialogContent className={styles.choices}>
            {from &&
              to &&
              relations.map((relation) => (
                <Button
                  key={relation}
                  className={styles.choice}
                  onClick={() => {
                    actions.finishLink(relation);
                  }}
                >
                  <span>
                    {from.label} <strong>{strings.relations[relation]}</strong> {to.label}
                  </span>
                </Button>
              ))}
          </DialogContent>
          <DialogActions>
            <Button appearance="subtle" onClick={cancel}>
              {strings.common.cancel}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
