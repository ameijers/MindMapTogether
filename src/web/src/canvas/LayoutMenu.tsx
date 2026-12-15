import {
  Button,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Menu,
  MenuDivider,
  MenuItem,
  MenuItemRadio,
  MenuList,
  MenuPopover,
  MenuTrigger,
  ToolbarButton,
  Tooltip,
} from '@fluentui/react-components';
import { ArrowResetRegular, OrganizationRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { mapLayouts, type MapLayout } from '../map/types';
import { useLive, useMapStore, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

interface LayoutMenuProps {
  readonly className?: string;
  readonly textClassName?: string;
}

/**
 * The layout is the same for everybody on the map. Places set by hand only fit the layout they were set
 * in, so they go back to automatic places, after a question.
 */
export function LayoutMenu({ className, textClassName }: LayoutMenuProps) {
  const { api } = useBackend();
  const { actions, info, live } = useRoom();
  const layout = useLive((state) => state.settings.layout ?? 'Balanced');
  const hasManual = useMapStore((state) =>
    Object.values(state.view?.nodes ?? {}).some(
      (node) => !node.isDeleted && node.manualPosition !== null,
    ),
  );
  const [asked, setAsked] = useState<MapLayout | null>(null);
  const change = useMutation({
    mutationFn: (next: MapLayout) => api.updateSettings(info.id, { layout: next }),
    onMutate: (next) => {
      const before = live.getState().settings.layout;
      live.setState((state) => ({ settings: { ...state.settings, layout: next } }));
      return before;
    },
    onError: (_, __, before) => {
      live.setState((state) => ({ settings: { ...state.settings, layout: before } }));
      actions.notify(strings.canvas.layoutFailed);
    },
    onSettled: () => {
      actions.fit();
    },
  });

  function choose(next: MapLayout): void {
    if (next === layout) {
      return;
    }
    if (hasManual) {
      setAsked(next);
    } else {
      change.mutate(next);
    }
  }

  return (
    <>
      <Menu
        checkedValues={{ layout: [layout] }}
        onCheckedValueChange={(_, { checkedItems }) => {
          const next = mapLayouts.find((item) => item === checkedItems[0]);
          if (next) {
            choose(next);
          }
        }}
      >
        <MenuTrigger disableButtonEnhancement>
          <Tooltip content={strings.canvas.layoutHint} relationship="description">
            <ToolbarButton
              className={className}
              aria-label={strings.canvas.layout}
              icon={<OrganizationRegular />}
            >
              <span className={textClassName}>{strings.canvas.layout}</span>
            </ToolbarButton>
          </Tooltip>
        </MenuTrigger>
        <MenuPopover>
          <MenuList>
            {mapLayouts.map((item) => (
              <MenuItemRadio key={item} name="layout" value={item}>
                {strings.canvas.layouts[item]}
              </MenuItemRadio>
            ))}
            <MenuDivider />
            <MenuItem
              icon={<ArrowResetRegular />}
              disabled={!hasManual}
              onClick={actions.resetLayout}
            >
              {strings.canvas.autoLayout}
            </MenuItem>
          </MenuList>
        </MenuPopover>
      </Menu>

      <Dialog
        open={asked !== null}
        onOpenChange={(_, { open }) => {
          if (!open) {
            setAsked(null);
          }
        }}
      >
        <DialogSurface>
          <DialogBody>
            <DialogTitle>{strings.canvas.changeLayoutTitle}</DialogTitle>
            <DialogContent>{strings.canvas.changeLayoutText}</DialogContent>
            <DialogActions>
              <Button
                appearance="primary"
                onClick={() => {
                  if (asked) {
                    actions.resetLayout();
                    change.mutate(asked);
                  }
                  setAsked(null);
                }}
              >
                {strings.canvas.changeLayout}
              </Button>
              <Button
                onClick={() => {
                  setAsked(null);
                }}
              >
                {strings.common.cancel}
              </Button>
            </DialogActions>
          </DialogBody>
        </DialogSurface>
      </Dialog>
    </>
  );
}
