import {
  Badge,
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  Menu,
  MenuItem,
  MenuList,
  MenuPopover,
  MenuTrigger,
  MessageBar,
  Subtitle2,
  tokens,
  useRestoreFocusTarget,
} from '@fluentui/react-components';
import { DeleteRegular, MoreHorizontalRegular } from '@fluentui/react-icons';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Link } from 'react-router';
import { useBackend } from '../api/backend';
import { clampLines } from '../common/clamp';
import { timeAgo } from '../common/time';
import type { MapInfo } from '../map/types';
import { strings } from '../strings';

const useStyles = makeStyles({
  card: {
    position: 'relative',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    height: '100%',
    minHeight: '168px',
    boxSizing: 'border-box',
    padding: tokens.spacingHorizontalL,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    transitionProperty: 'border-color, box-shadow',
    transitionDuration: tokens.durationFast,
    ':hover': {
      border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke1Hover}`,
      boxShadow: tokens.shadow4,
    },
    ':focus-within': {
      border: `${tokens.strokeWidthThin} solid ${tokens.colorBrandStroke1}`,
    },
  },
  link: {
    color: tokens.colorNeutralForeground1,
    textDecorationLine: 'none',
    paddingRight: '32px',
    outlineStyle: 'none',
    // The whole card opens the map.
    '::after': {
      content: '""',
      position: 'absolute',
      inset: 0,
      borderRadius: tokens.borderRadiusXLarge,
    },
    ':focus-visible::after': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
  menu: {
    position: 'absolute',
    top: tokens.spacingVerticalM,
    right: tokens.spacingHorizontalM,
    zIndex: 1,
  },
  goal: {
    flexGrow: 1,
    color: tokens.colorNeutralForeground2,
    ...clampLines(3),
    alignSelf: 'stretch',
  },
  badges: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalXS,
  },
  changed: {
    color: tokens.colorNeutralForeground3,
  },
});

export function MapCard({ map }: { readonly map: MapInfo }) {
  const styles = useStyles();
  const restoreFocus = useRestoreFocusTarget();
  const [isDeleting, setIsDeleting] = useState(false);
  return (
    <article className={styles.card}>
      <Link to={`/maps/${map.id}`} className={styles.link}>
        <Subtitle2>{map.title}</Subtitle2>
      </Link>
      {map.myRole === 'Owner' && (
        <div className={styles.menu}>
          <Menu>
            <MenuTrigger disableButtonEnhancement>
              <Button
                {...restoreFocus}
                appearance="subtle"
                size="small"
                icon={<MoreHorizontalRegular />}
                aria-label={strings.maps.more(map.title)}
              />
            </MenuTrigger>
            <MenuPopover>
              <MenuList>
                <MenuItem
                  icon={<DeleteRegular />}
                  onClick={() => {
                    setIsDeleting(true);
                  }}
                >
                  {strings.maps.delete}
                </MenuItem>
              </MenuList>
            </MenuPopover>
          </Menu>
        </div>
      )}
      <div className={styles.goal}>{map.goal}</div>
      <div className={styles.badges}>
        <Badge appearance="tint" color="brand">
          {strings.phases[map.phase].name}
        </Badge>
        <Badge appearance="tint" color="informative">
          {strings.outcomeTypes[map.outcomeType]}
        </Badge>
      </div>
      <Caption1 className={styles.changed}>{strings.maps.changed(timeAgo(map.updatedAt))}</Caption1>
      <DeleteMapDialog
        map={map}
        isOpen={isDeleting}
        onClose={() => {
          setIsDeleting(false);
        }}
      />
    </article>
  );
}

interface DeleteMapDialogProps {
  readonly map: MapInfo;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}

function DeleteMapDialog({ map, isOpen, onClose }: DeleteMapDialogProps) {
  const { api } = useBackend();
  const queryClient = useQueryClient();
  const { mutate, isPending, isError } = useMutation({
    mutationFn: () => api.deleteMap(map.id),
    onSuccess: () => {
      // The dialog first lets go of the rest of the page, which it hides from screen readers.
      onClose();
      setTimeout(() => {
        queryClient.setQueryData<readonly MapInfo[]>(['maps'], (maps) =>
          maps?.filter((item) => item.id !== map.id),
        );
        queryClient.removeQueries({ queryKey: ['map', map.id] });
        void queryClient.invalidateQueries({ queryKey: ['maps', 'deleted'] });
      });
    },
  });

  return (
    <Dialog
      open={isOpen}
      modalType="alert"
      onOpenChange={(_, { open }) => {
        if (!open) {
          onClose();
        }
      }}
    >
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{strings.maps.deleteTitle}</DialogTitle>
          <DialogContent>
            {strings.maps.deleteText(map.title)}
            {isError && <MessageBar intent="error">{strings.maps.deleteFailed}</MessageBar>}
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{strings.common.cancel}</Button>
            <Button
              appearance="primary"
              disabled={isPending}
              onClick={() => {
                mutate();
              }}
            >
              {strings.maps.delete}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
