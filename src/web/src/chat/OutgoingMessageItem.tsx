import {
  Button,
  Caption1,
  makeStyles,
  mergeClasses,
  Text,
  tokens,
} from '@fluentui/react-components';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import type { OutgoingMessage } from './chatStore';
import { Markdown } from './Markdown';
import type { Mentionable } from './mentions';
import { useMessageStyles } from './messageStyles';

const useStyles = makeStyles({
  pending: {
    opacity: 0.6,
  },
  failed: {
    display: 'flex',
    alignItems: 'center',
    color: tokens.colorPaletteRedForeground1,
  },
});

interface OutgoingMessageItemProps {
  readonly message: OutgoingMessage;
  readonly people: readonly Mentionable[];
}

/** An own message that the server has not stored yet. */
export function OutgoingMessageItem({ message, people }: OutgoingMessageItemProps) {
  const styles = useStyles();
  const shared = useMessageStyles();
  const { me, chat } = useRoom();
  const { clientMessageId, content, hasFailed } = message;
  return (
    <li className={shared.message}>
      <ActorAvatar actor={me} />
      <div className={shared.content}>
        <div className={shared.header}>
          <Text weight="semibold">{me.displayName}</Text>
          {!hasFailed && <Caption1 className={shared.muted}>{strings.chat.sending}</Caption1>}
        </div>
        <div className={mergeClasses(!hasFailed && styles.pending)}>
          <Markdown text={content} people={people} />
        </div>
        {hasFailed && (
          <Caption1 className={styles.failed}>
            {strings.chat.notSent}
            <Button
              appearance="transparent"
              size="small"
              onClick={() => {
                chat.resend(clientMessageId);
              }}
            >
              {strings.common.tryAgain}
            </Button>
            <Button
              appearance="transparent"
              size="small"
              onClick={() => {
                chat.discard(clientMessageId);
              }}
            >
              {strings.chat.discard}
            </Button>
          </Caption1>
        )}
      </div>
    </li>
  );
}
