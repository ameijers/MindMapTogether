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
  Spinner,
  Switch,
  tokens,
} from '@fluentui/react-components';
import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useRef } from 'react';
import { useBackend } from '../api/backend';
import { findNode } from '../map/state';
import { canAddParent } from '../map/structure';
import { relations } from '../map/types';
import type { LinkChoice } from '../room/actions';
import { useLive, useMapState, useRoom, useUi } from '../room/RoomContext';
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
  hint: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    minHeight: '20px',
    color: tokens.colorNeutralForeground3,
  },
  switch: {
    marginLeft: `calc(-1 * ${tokens.spacingHorizontalS})`,
  },
  choice: {
    justifyContent: 'space-between',
    columnGap: tokens.spacingHorizontalS,
    textAlign: 'left',
    fontWeight: tokens.fontWeightRegular,
  },
});

/**
 * Asks how two nodes are related, after somebody has drawn a line between them. Meanwhile the
 * Facilitator suggests an answer; the choices work without waiting for it.
 */
export function LinkDialog() {
  const styles = useStyles();
  const { api } = useBackend();
  const { actions, info, live } = useRoom();
  const isOwner = useLive((state) => state.role === 'Owner');
  const state = useMapState();
  const newLink = useUi((ui) => ui.newLink);
  const suggests = useLive((live) => live.settings.suggestRelations ?? true);
  const from = newLink && findNode(state, newLink.fromId);
  const to = newLink && findNode(state, newLink.toId);
  const isOpen = Boolean(from && to);
  const buttons = useRef(new Map<LinkChoice, HTMLElement>());
  const choices: readonly LinkChoice[] =
    from && to && canAddParent(state, to.id, from.id) ? [...relations, 'Under'] : relations;

  const { data: suggestion, isFetching } = useQuery({
    queryKey: ['relation', info.id, newLink?.fromId, newLink?.toId],
    queryFn: () =>
      newLink ? api.suggestRelation(info.id, newLink.fromId, newLink.toId) : Promise.resolve(null),
    enabled: isOpen && suggests,
    // Each line is asked about once; a failure means choosing without help.
    staleTime: Infinity,
    retry: false,
  });
  const suggested: LinkChoice | undefined = !isOpen
    ? undefined
    : suggestion?.under
      ? choices.includes('Under')
        ? 'Under'
        : undefined
      : (suggestion?.relation ?? undefined);
  const setting = useMutation({
    mutationFn: (suggestRelations: boolean) => api.updateSettings(info.id, { suggestRelations }),
    onSuccess: (_, suggestRelations) => {
      live.setState(({ settings }) => ({ settings: { ...settings, suggestRelations } }));
    },
  });

  // The suggestion gets the focus, so that Enter takes it.
  useEffect(() => {
    if (suggested) {
      buttons.current.get(suggested)?.focus();
    }
  }, [suggested]);

  function cancel() {
    actions.finishLink(null);
  }

  return (
    <Dialog
      open={isOpen}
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
            {suggests && (
              <Caption1 className={styles.hint} aria-live="polite">
                {isFetching ? (
                  <>
                    <Spinner size="extra-tiny" />
                    {strings.canvas.linkThinking}
                  </>
                ) : (
                  suggestion && strings.canvas.linkSuggested(suggestion.reason)
                )}
              </Caption1>
            )}
            {from &&
              to &&
              choices.map((relation) => (
                <Button
                  key={relation}
                  ref={(element) => {
                    if (element) {
                      buttons.current.set(relation, element);
                    } else {
                      buttons.current.delete(relation);
                    }
                  }}
                  className={styles.choice}
                  appearance={relation === suggested ? 'primary' : 'secondary'}
                  onClick={() => {
                    actions.finishLink(relation);
                  }}
                >
                  {relation === 'Under' ? (
                    <span>
                      {to.label} <strong>{strings.canvas.linkUnder}</strong> {from.label}
                    </span>
                  ) : (
                    <span>
                      {from.label} <strong>{strings.relations[relation]}</strong> {to.label}
                    </span>
                  )}
                  {relation === suggested && (
                    <Badge appearance="tint" color="informative">
                      {strings.canvas.linkSuggestion}
                    </Badge>
                  )}
                </Button>
              ))}
          </DialogContent>
          {isOwner && (
            <DialogActions position="start">
              <Switch
                className={styles.switch}
                label={strings.canvas.linkSuggestSetting}
                checked={suggests}
                disabled={setting.isPending}
                onChange={(_, { checked }) => {
                  setting.mutate(checked);
                }}
              />
            </DialogActions>
          )}
          <DialogActions position="end">
            <Button appearance="subtle" onClick={cancel}>
              {strings.common.cancel}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
