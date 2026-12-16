import { Body1, Button, Caption1, makeStyles, tokens } from '@fluentui/react-components';
import { PlayRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useAgents } from '../agents/agents';
import { useBackend } from '../api/backend';
import { explain } from '../documents/documents';
import type { ChatMessage } from '../map/types';
import { useCanEdit, useChat, useMapState, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  card: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'flex-start',
    rowGap: tokens.spacingVerticalS,
    margin: `0 ${tokens.spacingHorizontalM} ${tokens.spacingVerticalS}`,
    padding: tokens.spacingHorizontalM,
    borderRadius: tokens.borderRadiusLarge,
    backgroundColor: tokens.colorBrandBackground2,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
});

/**
 * On a new map the agents wait until people have put something on it. This card says so and lets
 * them start; the first message does the same.
 */
export function StartAgents({ messages }: { readonly messages: readonly ChatMessage[] }) {
  const styles = useStyles();
  const { api } = useBackend();
  const { info } = useRoom();
  const { phase } = useMapState();
  const canEdit = useCanEdit();
  const hasAgents = useAgents().length > 0;
  const hasOlder = useChat((state) => state.hasOlder);
  const isLoading = useChat((state) => state.isLoading);
  const [isStarted, setIsStarted] = useState(false);
  const { mutate, isPending, error } = useMutation({
    mutationFn: () => api.startAgents(info.id),
    onSuccess: () => {
      setIsStarted(true);
    },
  });

  const hasStarted = messages.some((message) => message.author.kind === 'Agent');
  if (
    isStarted ||
    hasStarted ||
    phase !== 'Seed' ||
    !canEdit ||
    !hasAgents ||
    hasOlder ||
    isLoading
  ) {
    return null;
  }

  return (
    <section className={styles.card} aria-label={strings.chat.start.title}>
      <Body1>
        <strong>{strings.chat.start.title}</strong>
      </Body1>
      <Caption1>{strings.chat.start.text}</Caption1>
      <Button
        appearance="primary"
        icon={<PlayRegular />}
        disabled={isPending}
        onClick={() => {
          mutate();
        }}
      >
        {strings.chat.start.button}
      </Button>
      {error && (
        <Caption1 className={styles.error} role="alert">
          {explain(error)}
        </Caption1>
      )}
    </section>
  );
}
