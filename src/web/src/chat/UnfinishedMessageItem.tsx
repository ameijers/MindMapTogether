import { Caption1, makeStyles, mergeClasses, Text } from '@fluentui/react-components';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useLookOf } from '../agents/agents';
import { strings } from '../strings';
import type { UnfinishedMessage } from './chatStore';
import { Markdown } from './Markdown';
import type { Mentionable } from './mentions';
import { useMessageStyles } from './messageStyles';

const useStyles = makeStyles({
  thinking: {
    fontStyle: 'italic',
  },
});

interface UnfinishedMessageItemProps {
  readonly message: UnfinishedMessage;
  readonly people: readonly Mentionable[];
}

/** What an agent is writing now. The complete message takes its place. */
export function UnfinishedMessageItem({ message, people }: UnfinishedMessageItemProps) {
  const styles = useStyles();
  const shared = useMessageStyles();
  const look = useLookOf()(message.author);
  const name = message.author.displayName;
  return (
    // Busy: screen readers read the complete message, not every piece of it.
    <li className={shared.message} aria-busy>
      <ActorAvatar actor={message.author} />
      <div className={shared.content}>
        <div className={shared.header}>
          <Text weight="semibold" style={{ color: look.text }}>
            {name}
          </Text>
          {message.text !== '' && (
            <Caption1 className={shared.muted}>{strings.chat.writing}</Caption1>
          )}
        </div>
        {message.text === '' ? (
          <span className={mergeClasses(shared.muted, styles.thinking)}>
            {strings.chat.thinking(name)}
          </span>
        ) : (
          <Markdown text={message.text} people={people} />
        )}
      </div>
    </li>
  );
}
