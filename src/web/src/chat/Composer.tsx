import {
  Button,
  Caption1,
  makeStyles,
  mergeClasses,
  Text,
  Textarea,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { DismissRegular, LinkRegular, SendRegular } from '@fluentui/react-icons';
import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { findNode } from '../map/state';
import { limits } from '../map/types';
import { useCanEdit, useMapState, useRoom, useUi } from '../room/RoomContext';
import type { Composer as ComposerState } from '../room/uiStore';
import { strings } from '../strings';
import { findQuery, mentionsIn, type Mentionable } from './mentions';
import { useTypingSignal } from './useTypingSignal';

const useStyles = makeStyles({
  composer: {
    position: 'relative',
    flexShrink: 0,
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    padding: `${tokens.spacingVerticalXS} ${tokens.spacingHorizontalM} ${tokens.spacingVerticalM}`,
  },
  row: {
    display: 'flex',
    alignItems: 'flex-end',
    columnGap: tokens.spacingHorizontalS,
  },
  input: {
    flexGrow: 1,
    minWidth: 0,
  },
  // As tall as its text, up to a point.
  textarea: {
    fieldSizing: 'content',
    minHeight: '32px',
    maxHeight: '160px',
  },
  chips: {
    display: 'flex',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalXS,
  },
  chip: {
    maxWidth: '100%',
    minWidth: 0,
    borderRadius: tokens.borderRadiusCircular,
    fontWeight: tokens.fontWeightRegular,
  },
  chipText: {
    overflow: 'hidden',
    textOverflow: 'ellipsis',
    whiteSpace: 'nowrap',
  },
  linked: {
    backgroundColor: tokens.colorBrandBackground2,
  },
  hint: {
    color: tokens.colorNeutralForeground3,
  },
  mentions: {
    position: 'absolute',
    left: tokens.spacingHorizontalM,
    right: tokens.spacingHorizontalM,
    bottom: '100%',
    zIndex: 10,
    maxHeight: '280px',
    overflowY: 'auto',
    margin: 0,
    padding: tokens.spacingHorizontalXS,
    listStyleType: 'none',
    borderRadius: tokens.borderRadiusLarge,
    backgroundColor: tokens.colorNeutralBackground1,
    boxShadow: tokens.shadow16,
  },
  mention: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    padding: '6px 8px',
    borderRadius: tokens.borderRadiusMedium,
    cursor: 'pointer',
  },
  active: {
    backgroundColor: tokens.colorNeutralBackground1Hover,
  },
});

/** Where messages are written. The text is kept while another tab is open. */
export function Composer({ people }: { readonly people: readonly Mentionable[] }) {
  const styles = useStyles();
  const { ui, chat } = useRoom();
  const canEdit = useCanEdit();
  const signalTyping = useTypingSignal();
  const state = useMapState();
  const composer = useUi((value) => value.composer);
  const selectedNodeId = useUi((value) => value.selectedNodeId);
  const { text, linkedNodeIds } = composer;

  const input = useRef<HTMLTextAreaElement>(null);
  const listId = useId();
  const [caret, setCaret] = useState(0);
  const [active, setActive] = useState(0);
  const [isClosed, setIsClosed] = useState(false);

  const query = isClosed ? null : findQuery(text, caret, people);
  const activeIndex = query ? Math.min(active, query.matches.length - 1) : 0;
  const selected = selectedNodeId === null ? undefined : findNode(state, selectedNodeId);
  const linked = linkedNodeIds.flatMap((id) => findNode(state, id) ?? []);
  const mentioned = mentionsIn(text, people);
  const mentionsAgent = people.some(
    ({ actor }) => actor.kind === 'Agent' && mentioned.includes(actor.id),
  );

  // "Ask an agent about this" fills in a question from outside; go on at the end of it.
  const ownText = useRef('');
  useEffect(() => {
    const element = input.current;
    if (element && text !== '' && text !== ownText.current) {
      ownText.current = text;
      element.focus();
      element.setSelectionRange(text.length, text.length);
    }
  }, [text]);

  // Right after the new text is there, so that the next letter ends up in the right place.
  const caretAfter = useRef<number | null>(null);
  useLayoutEffect(() => {
    if (caretAfter.current !== null) {
      input.current?.focus();
      input.current?.setSelectionRange(caretAfter.current, caretAfter.current);
      caretAfter.current = null;
    }
  }, [text]);

  function change(part: Partial<ComposerState>) {
    ownText.current = part.text ?? text;
    ui.setState({ composer: { ...composer, ...part } });
  }

  function choose(person: Mentionable) {
    if (!query) {
      return;
    }
    const before = `${text.slice(0, query.start)}@${person.name} `;
    change({ text: before + text.slice(caret) });
    setCaret(before.length);
    setActive(0);
    caretAfter.current = before.length;
  }

  function send() {
    const content = text.trim();
    if (!content) {
      return;
    }
    chat.send({
      content,
      mentions: mentionsIn(content, people),
      linkedNodeIds: linked.map((node) => node.id),
    });
    change({ text: '', linkedNodeIds: [] });
    setCaret(0);
    signalTyping(false);
  }

  function onKeyDown(event: KeyboardEvent) {
    if (event.nativeEvent.isComposing) {
      return;
    }
    const { key } = event;
    if (query) {
      const { matches } = query;
      const person = matches[activeIndex];
      if (key === 'ArrowDown' || key === 'ArrowUp') {
        event.preventDefault();
        const step = key === 'ArrowDown' ? 1 : matches.length - 1;
        setActive((activeIndex + step) % matches.length);
        return;
      }
      if ((key === 'Enter' || key === 'Tab') && person) {
        event.preventDefault();
        choose(person);
        return;
      }
      if (key === 'Escape') {
        event.preventDefault();
        setIsClosed(true);
        return;
      }
    }
    if (key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      send();
    }
  }

  return (
    <div className={styles.composer}>
      {query && (
        <ul
          className={styles.mentions}
          id={listId}
          role="listbox"
          aria-label={strings.chat.mentions}
        >
          {query.matches.map((person, index) => (
            <li
              key={person.actor.id}
              id={`${listId}-${String(index)}`}
              role="option"
              aria-selected={index === activeIndex}
              className={mergeClasses(styles.mention, index === activeIndex && styles.active)}
              // Before the text box loses the focus.
              onMouseDown={(event) => {
                event.preventDefault();
                choose(person);
              }}
            >
              <ActorAvatar actor={person.actor} size={24} />
              <Text>{person.name}</Text>
              <Caption1 className={styles.hint}>{person.role}</Caption1>
            </li>
          ))}
        </ul>
      )}
      {(linked.length > 0 || selected) && (
        <div className={styles.chips}>
          {linked.map((node) => (
            <Button
              key={node.id}
              size="small"
              className={mergeClasses(styles.chip, styles.linked)}
              icon={<DismissRegular />}
              iconPosition="after"
              aria-label={strings.chat.removeLink(node.label)}
              onClick={() => {
                change({ linkedNodeIds: linkedNodeIds.filter((id) => id !== node.id) });
              }}
            >
              <span className={styles.chipText}>{node.label}</span>
            </Button>
          ))}
          {selected && !linkedNodeIds.includes(selected.id) && (
            <Button
              size="small"
              appearance="subtle"
              className={styles.chip}
              icon={<LinkRegular />}
              onClick={() => {
                change({ linkedNodeIds: [...linkedNodeIds, selected.id] });
              }}
            >
              <span className={styles.chipText}>{strings.chat.linkSelected(selected.label)}</span>
            </Button>
          )}
        </div>
      )}
      {mentionsAgent && !canEdit && (
        <Caption1 className={styles.hint}>{strings.chat.agentsNeedEditor}</Caption1>
      )}
      <div className={styles.row}>
        <Textarea
          ref={input}
          className={styles.input}
          textarea={{ className: styles.textarea }}
          rows={1}
          value={text}
          maxLength={limits.message}
          placeholder={strings.chat.placeholder}
          aria-label={strings.chat.placeholder}
          aria-autocomplete="list"
          aria-controls={query ? listId : undefined}
          aria-activedescendant={query ? `${listId}-${String(activeIndex)}` : undefined}
          onChange={(event, { value }) => {
            change({ text: value });
            setCaret(event.target.selectionStart);
            setActive(0);
            setIsClosed(false);
            signalTyping(value !== '');
          }}
          onSelect={(event) => {
            setCaret(event.currentTarget.selectionStart);
          }}
          onBlur={() => {
            setIsClosed(true);
          }}
          onKeyDown={onKeyDown}
        />
        <Tooltip content={strings.chat.send} relationship="label">
          <Button
            appearance="primary"
            icon={<SendRegular />}
            disabledFocusable={!text.trim()}
            onClick={send}
          />
        </Tooltip>
      </div>
    </div>
  );
}
