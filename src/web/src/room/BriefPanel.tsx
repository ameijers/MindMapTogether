import {
  Button,
  Caption1,
  Field,
  makeStyles,
  Text,
  Textarea,
  tokens,
} from '@fluentui/react-components';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { explain } from '../documents/documents';
import { maxBriefLength } from '../map/types';
import { strings } from '../strings';
import { useCanEdit, useLive, useRoom } from './RoomContext';

const useStyles = makeStyles({
  panel: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  text: {
    whiteSpace: 'pre-wrap',
    overflowWrap: 'anywhere',
  },
  buttons: {
    display: 'flex',
    columnGap: tokens.spacingHorizontalS,
    alignItems: 'center',
  },
});

/**
 * The facts about the situation that every agent reads with every turn. Editors and the owner write it, and
 * the Facilitator adds what people tell; everybody sees it.
 */
export function BriefPanel() {
  const styles = useStyles();
  const { api } = useBackend();
  const { info, live } = useRoom();
  const brief = useLive((state) => state.settings.brief ?? '');
  const canEdit = useCanEdit();
  // Null while nobody is typing, so that what others or the Facilitator add shows at once.
  const [draft, setDraft] = useState<string | null>(null);
  const { mutate, isPending, isSuccess, error, reset } = useMutation({
    mutationFn: (next: string) => api.updateSettings(info.id, { brief: next }),
    onSuccess: (_, next) => {
      live.setState(({ settings }) => ({ settings: { ...settings, brief: next.trim() } }));
      setDraft(null);
    },
  });

  if (!canEdit) {
    return (
      <div className={styles.panel}>
        {brief.length > 0 ? (
          <Text className={styles.text}>{brief}</Text>
        ) : (
          <Caption1 className={styles.muted}>{strings.brief.empty}</Caption1>
        )}
      </div>
    );
  }

  const text = draft ?? brief;
  const isChanged = draft !== null && draft.trim() !== brief;
  const isTooLong = text.trim().length > maxBriefLength;
  return (
    <form
      className={styles.panel}
      onSubmit={(event) => {
        event.preventDefault();
        if (isChanged && !isTooLong) {
          mutate(text);
        }
      }}
    >
      <Caption1 className={styles.muted}>{strings.brief.intro}</Caption1>
      <Field
        validationState={isTooLong || error ? 'error' : 'none'}
        validationMessage={
          error ? explain(error) : strings.brief.length(text.trim().length, maxBriefLength)
        }
      >
        <Textarea
          aria-label={strings.brief.label}
          value={text}
          resize="vertical"
          rows={5}
          placeholder={strings.brief.placeholder}
          onChange={(_, { value }) => {
            reset();
            setDraft(value);
          }}
        />
      </Field>
      <div className={styles.buttons}>
        <Button
          type="submit"
          appearance="primary"
          size="small"
          disabled={!isChanged || isTooLong || isPending}
        >
          {strings.brief.save}
        </Button>
        {isChanged && (
          <Button
            size="small"
            disabled={isPending}
            onClick={() => {
              setDraft(null);
            }}
          >
            {strings.brief.undo}
          </Button>
        )}
        {isSuccess && !isChanged && (
          <Caption1 className={styles.muted} role="status">
            {strings.brief.saved}
          </Caption1>
        )}
      </div>
    </form>
  );
}
