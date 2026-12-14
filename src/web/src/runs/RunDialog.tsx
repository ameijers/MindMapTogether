import {
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Field,
  Input,
  makeStyles,
  MessageBar,
  MessageBarBody,
  Radio,
  RadioGroup,
  Slider,
  Textarea,
  tokens,
} from '@fluentui/react-components';
import { keepPreviousData, useMutation, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { currencySign, money } from '../common/money';
import { messageOf, OfflineError } from '../map/mapStore';
import { findNode } from '../map/state';
import { limits, maxRunRounds, type AcceptancePolicy } from '../map/types';
import { useLive, useMapState, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  surface: {
    maxWidth: '480px',
  },
  fields: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalL,
    paddingTop: tokens.spacingVerticalS,
    paddingBottom: tokens.spacingVerticalS,
  },
  budget: {
    maxWidth: '140px',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
});

interface RunDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
}

/** Asks what the team should do by itself, and how far it can go. */
export function RunDialog({ isOpen, onClose }: RunDialogProps) {
  const styles = useStyles();
  return (
    <Dialog
      open={isOpen}
      onOpenChange={(_, { open }) => {
        if (!open) {
          onClose();
        }
      }}
    >
      <DialogSurface className={styles.surface}>
        <RunForm onClose={onClose} />
      </DialogSurface>
    </Dialog>
  );
}

/** Only exists while the dialog is open, so every time starts fresh. */
function RunForm({ onClose }: { readonly onClose: () => void }) {
  const styles = useStyles();
  const { info, startRun, actions } = useRoom();
  const { api } = useBackend();
  const state = useMapState();
  const maxRunBudget = useLive((live) => live.settings.runBudget);
  const currency = useLive((live) => live.usage?.currency ?? 'EUR');
  const selectedNodeId = useUi((ui) => ui.selectedNodeId);
  const selected = selectedNodeId === null ? undefined : findNode(state, selectedNodeId);
  // The team cannot work on something that is only a suggestion itself.
  const branch = selected?.status === 'Accepted' && selected.parentId !== null ? selected : null;

  const [goal, setGoal] = useState('');
  const [rounds, setRounds] = useState(Math.min(3, maxRunRounds));
  const [budget, setBudget] = useState(String(maxRunBudget));
  const [isBranchOnly, setIsBranchOnly] = useState(true);
  const [policy, setPolicy] = useState<AcceptancePolicy>('ReviewAtCheckpoint');

  const { data: estimate } = useQuery({
    queryKey: ['run-estimate', info.id, rounds],
    queryFn: () => api.estimateRun(info.id, rounds),
    placeholderData: keepPreviousData,
  });
  const { mutate, isPending, error } = useMutation({
    mutationFn: () =>
      startRun({
        rounds,
        budget: Number(budget),
        policy,
        focusNodeId: branch && isBranchOnly ? branch.id : null,
        goal: goal.trim() || null,
      }),
    onSuccess: () => {
      onClose();
      // There you can follow the team, and stop it.
      actions.showTab('chat');
    },
  });
  const isBudgetValid = Number(budget) > 0 && Number(budget) <= maxRunBudget;

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        if (isBudgetValid) {
          mutate();
        }
      }}
    >
      <DialogBody>
        <DialogTitle>{strings.runs.title}</DialogTitle>
        <DialogContent className={styles.fields}>
          <Caption1 className={styles.muted}>{strings.runs.intro}</Caption1>
          <Field label={strings.runs.goal}>
            <Textarea
              value={goal}
              maxLength={limits.runGoal}
              resize="vertical"
              placeholder={strings.runs.goalPlaceholder}
              onChange={(_, data) => {
                setGoal(data.value);
              }}
            />
          </Field>
          {branch ? (
            <Field label={strings.runs.where}>
              <RadioGroup
                value={isBranchOnly ? 'branch' : 'map'}
                onChange={(_, data) => {
                  setIsBranchOnly(data.value === 'branch');
                }}
              >
                <Radio value="branch" label={strings.runs.branchOnly(branch.label)} />
                <Radio value="map" label={strings.runs.wholeMap} />
              </RadioGroup>
            </Field>
          ) : (
            <Caption1 className={styles.muted}>{strings.runs.selectBranch}</Caption1>
          )}
          <Field label={strings.runs.rounds(rounds)} hint={strings.runs.roundsHint}>
            <Slider
              min={1}
              max={maxRunRounds}
              step={1}
              value={rounds}
              onChange={(_, data) => {
                setRounds(data.value);
              }}
            />
          </Field>
          <Field
            label={strings.runs.budget}
            hint={
              estimate &&
              strings.runs.estimate(
                money(estimate.low, estimate.currency),
                money(estimate.high, estimate.currency),
              )
            }
            validationState={isBudgetValid ? 'none' : 'error'}
            validationMessage={
              isBudgetValid ? undefined : strings.runs.wrongBudget(money(maxRunBudget, currency))
            }
          >
            <Input
              className={styles.budget}
              type="number"
              min={0}
              max={maxRunBudget}
              step="any"
              value={budget}
              contentBefore={currencySign(currency)}
              onChange={(_, data) => {
                setBudget(data.value);
              }}
            />
          </Field>
          <Field label={strings.runs.policy}>
            <RadioGroup
              value={policy}
              onChange={(_, data) => {
                setPolicy(data.value as AcceptancePolicy);
              }}
            >
              <Radio value="ReviewAtCheckpoint" label={strings.runs.review} />
              <Radio
                value="AutoAcceptLowRisk"
                label={
                  <>
                    {strings.runs.accept}
                    <br />
                    <Caption1 className={styles.muted}>{strings.runs.acceptHint}</Caption1>
                  </>
                }
              />
            </RadioGroup>
          </Field>
          {error && (
            <MessageBar intent="error">
              <MessageBarBody>
                {error instanceof OfflineError ? strings.runs.offline : messageOf(error)}
              </MessageBarBody>
            </MessageBar>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{strings.common.cancel}</Button>
          <Button type="submit" appearance="primary" disabled={!isBudgetValid || isPending}>
            {strings.runs.start}
          </Button>
        </DialogActions>
      </DialogBody>
    </form>
  );
}
