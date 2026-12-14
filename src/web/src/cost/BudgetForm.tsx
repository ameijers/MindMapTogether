import {
  Button,
  Caption1,
  Caption1Strong,
  Field,
  Input,
  makeStyles,
  tokens,
} from '@fluentui/react-components';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { currencySign } from '../common/money';
import { explain } from '../documents/documents';
import { maxBudget } from '../map/types';
import { useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  form: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    paddingTop: tokens.spacingVerticalM,
    borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  fields: {
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
    columnGap: tokens.spacingHorizontalM,
  },
  input: {
    minWidth: 0,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
  save: {
    alignSelf: 'flex-start',
  },
});

const isBudget = (text: string) =>
  text.trim() !== '' && Number(text) >= 0 && Number(text) <= maxBudget;

/** The owner decides how far the agents can go. */
export function BudgetForm({ currency }: { readonly currency: string }) {
  const styles = useStyles();
  const { api } = useBackend();
  const { info, live } = useRoom();
  const settings = useLive((state) => state.settings);
  const [mapBudget, setMapBudget] = useState(String(settings.mapBudget));
  const [runBudget, setRunBudget] = useState(String(settings.runBudget));
  const { mutate, isPending, error } = useMutation({
    mutationFn: (change: { mapBudget: number; runBudget: number }) =>
      api.updateSettings(info.id, change),
    onSuccess: (_, change) => {
      live.setState((state) => ({ settings: { ...state.settings, ...change } }));
    },
  });
  const isChanged =
    Number(mapBudget) !== settings.mapBudget || Number(runBudget) !== settings.runBudget;
  const isValid = isBudget(mapBudget) && isBudget(runBudget);

  const field = (label: string, value: string, onChange: (value: string) => void) => (
    <Field
      label={label}
      size="small"
      validationState={isBudget(value) ? 'none' : 'error'}
      validationMessage={isBudget(value) ? undefined : strings.cost.wrongBudget(maxBudget)}
    >
      <Input
        className={styles.input}
        input={{ className: styles.input }}
        type="number"
        min={0}
        max={maxBudget}
        step="any"
        value={value}
        contentBefore={currencySign(currency)}
        onChange={(_, data) => {
          onChange(data.value);
        }}
      />
    </Field>
  );

  return (
    <form
      className={styles.form}
      onSubmit={(event) => {
        event.preventDefault();
        if (isValid) {
          mutate({ mapBudget: Number(mapBudget), runBudget: Number(runBudget) });
        }
      }}
    >
      <Caption1Strong>{strings.cost.budgets}</Caption1Strong>
      <div className={styles.fields}>
        {field(strings.cost.mapBudget, mapBudget, setMapBudget)}
        {field(strings.cost.runBudget, runBudget, setRunBudget)}
      </div>
      <Caption1 className={styles.muted}>{strings.cost.budgetHint}</Caption1>
      {error && (
        <Caption1 className={styles.error} role="alert">
          {explain(error)}
        </Caption1>
      )}
      <Button
        type="submit"
        size="small"
        className={styles.save}
        disabled={!isChanged || !isValid || isPending}
      >
        {strings.common.save}
      </Button>
    </form>
  );
}
