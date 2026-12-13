import { Button, Caption1, makeStyles, tokens } from '@fluentui/react-components';
import { ChatRegular } from '@fluentui/react-icons';
import { useEffect, useLayoutEffect, useMemo, useRef } from 'react';
import { Placeholder } from '../common/Placeholder';
import type { ChatMessage } from '../map/types';
import { useChat, useLive, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { Composer } from './Composer';
import { mentionablesOf } from './mentions';
import { Message } from './Message';
import { OutgoingMessageItem } from './OutgoingMessageItem';

const useStyles = makeStyles({
  scroller: {
    flexGrow: 1,
    overflowY: 'auto',
    // Done by hand below, because not every browser has it.
    overflowAnchor: 'none',
    padding: `${tokens.spacingVerticalS} 0`,
  },
  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
  },
  older: {
    display: 'flex',
    justifyContent: 'center',
  },
  typing: {
    flexShrink: 0,
    minHeight: '20px',
    padding: `0 ${tokens.spacingHorizontalL}`,
    color: tokens.colorNeutralForeground3,
  },
});

export function ChatPanel() {
  const styles = useStyles();
  const { info, me, chat, ui } = useRoom();
  const messages = useChat((state) => state.messages);
  const outgoing = useChat((state) => state.outgoing);
  const hasOlder = useChat((state) => state.hasOlder);
  const isLoading = useChat((state) => state.isLoading);
  const messageToShow = useUi((state) => state.messageToShow);
  // Nobody mentions themselves, but others do, so the messages need the full list.
  const everybody = useMemo(() => mentionablesOf(info), [info]);
  const others = useMemo(
    () => everybody.filter((person) => person.actor.id !== me.id),
    [everybody, me.id],
  );

  const scroller = useRef<HTMLDivElement>(null);
  const isAtBottom = useRef(true);
  const heightBefore = useRef(0);
  const firstBefore = useRef<string | undefined>(undefined);

  useLayoutEffect(() => {
    const element = scroller.current;
    if (!element) {
      return;
    }
    const first = messages[0]?.id;
    if (isAtBottom.current) {
      element.scrollTop = element.scrollHeight;
    } else if (first !== firstBefore.current) {
      // Older messages came in above; keep looking at the same one.
      element.scrollTop += element.scrollHeight - heightBefore.current;
    }
    firstBefore.current = first;
    heightBefore.current = element.scrollHeight;
  }, [messages, outgoing]);

  useEffect(() => {
    if (messageToShow === null) {
      return;
    }
    const message = scroller.current?.querySelector(
      `[data-message="${CSS.escape(messageToShow)}"]`,
    );
    message?.scrollIntoView({ block: 'center' });
    const timer = setTimeout(() => {
      ui.setState({ messageToShow: null });
    }, 2_500);
    return () => {
      clearTimeout(timer);
    };
  }, [messageToShow, ui]);

  return (
    <>
      <div
        ref={scroller}
        className={styles.scroller}
        role="log"
        aria-label={strings.chat.label}
        tabIndex={0}
        onScroll={({ currentTarget: element }) => {
          isAtBottom.current = element.scrollHeight - element.scrollTop - element.clientHeight < 48;
          if (element.scrollTop < 40) {
            void chat.loadOlder();
          }
        }}
      >
        {messages.length === 0 && outgoing.length === 0 && !isLoading && (
          <Placeholder
            icon={ChatRegular}
            title={strings.chat.empty}
            text={strings.chat.emptyHint}
          />
        )}
        {hasOlder && (
          <div className={styles.older}>
            <Button
              appearance="subtle"
              size="small"
              disabled={isLoading}
              onClick={() => void chat.loadOlder()}
            >
              {strings.chat.older}
            </Button>
          </div>
        )}
        <ol className={styles.list}>
          {messages.map((message, index) => (
            <Message
              key={message.id}
              message={message}
              isContinued={isContinuation(messages[index - 1], message)}
              isShown={message.id === messageToShow}
              people={everybody}
            />
          ))}
          {outgoing.map((message) => (
            <OutgoingMessageItem
              key={message.clientMessageId}
              message={message}
              people={everybody}
            />
          ))}
        </ol>
      </div>
      <Typing />
      <Composer people={others} />
    </>
  );
}

const sameMoment = 5 * 60_000;

/** Right after another message of the same person, so the name does not have to be repeated. */
function isContinuation(previous: ChatMessage | undefined, message: ChatMessage): boolean {
  return (
    previous?.author.id === message.author.id &&
    previous.kind === 'Message' &&
    message.kind === 'Message' &&
    Date.parse(message.createdAt) - Date.parse(previous.createdAt) < sameMoment
  );
}

function Typing() {
  const styles = useStyles();
  const { me } = useRoom();
  const others = useLive((live) => live.others);
  const typing = others.filter((other) => other.isTyping && other.userId !== me.id);
  // Somebody can have the map open twice.
  const names = [...new Map(typing.map((other) => [other.userId, other.displayName])).values()];
  return (
    <Caption1 className={styles.typing} role="status">
      {names.length > 0 && strings.chat.typing(names)}
    </Caption1>
  );
}
