import {
  Button,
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
  Select,
  Textarea,
  tokens,
} from '@fluentui/react-components';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useNavigate } from 'react-router';
import { useBackend } from '../api/backend';
import { limits, outcomeTypes, type OutcomeType } from '../map/types';
import { strings } from '../strings';

const useStyles = makeStyles({
  fields: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalL,
    paddingTop: tokens.spacingVerticalM,
    paddingBottom: tokens.spacingVerticalM,
  },
});

interface NewMapDialogProps {
  readonly isOpen: boolean;
  readonly onClose: () => void;
}

export function NewMapDialog({ isOpen, onClose }: NewMapDialogProps) {
  return (
    <Dialog
      open={isOpen}
      onOpenChange={(_, { open }) => {
        if (!open) {
          onClose();
        }
      }}
    >
      <DialogSurface>
        <NewMapForm onClose={onClose} />
      </DialogSurface>
    </Dialog>
  );
}

function NewMapForm({ onClose }: Pick<NewMapDialogProps, 'onClose'>) {
  const styles = useStyles();
  const { api } = useBackend();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [title, setTitle] = useState('');
  const [goal, setGoal] = useState('');
  const [outcomeType, setOutcomeType] = useState<OutcomeType>('Free');

  const { mutate, isPending, isError } = useMutation({
    mutationFn: () => api.createMap({ title: title.trim(), goal: goal.trim(), outcomeType }),
    onSuccess: (map) => {
      queryClient.setQueryData(['map', map.id], map);
      void queryClient.invalidateQueries({ queryKey: ['maps'] });
      // The dialog first lets go of the rest of the page, which it hides from screen readers.
      onClose();
      setTimeout(() => void navigate(`/maps/${map.id}`));
    },
  });

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        mutate();
      }}
    >
      <DialogBody>
        <DialogTitle>{strings.maps.createTitle}</DialogTitle>
        <DialogContent className={styles.fields}>
          <Field label={strings.maps.topic} required>
            <Input
              value={title}
              maxLength={limits.label}
              placeholder={strings.maps.topicPlaceholder}
              onChange={(_, data) => {
                setTitle(data.value);
              }}
            />
          </Field>
          <Field label={strings.maps.goal}>
            <Textarea
              value={goal}
              maxLength={limits.text}
              resize="vertical"
              placeholder={strings.maps.goalPlaceholder}
              onChange={(_, data) => {
                setGoal(data.value);
              }}
            />
          </Field>
          <Field label={strings.maps.outcomeType}>
            <Select
              value={outcomeType}
              onChange={(_, data) => {
                setOutcomeType(data.value as OutcomeType);
              }}
            >
              {outcomeTypes.map((type) => (
                <option key={type} value={type}>
                  {strings.outcomeTypes[type]}
                </option>
              ))}
            </Select>
          </Field>
          {isError && <MessageBar intent="error">{strings.maps.createFailed}</MessageBar>}
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose}>{strings.common.cancel}</Button>
          <Button type="submit" appearance="primary" disabled={!title.trim() || isPending}>
            {strings.maps.create}
          </Button>
        </DialogActions>
      </DialogBody>
    </form>
  );
}
