import { Button, Caption1, Input, makeStyles, tokens, Tooltip } from '@fluentui/react-components';
import {
  ArrowDownRegular,
  ArrowUpRegular,
  DismissRegular,
  SearchRegular,
} from '@fluentui/react-icons';
import { useEffect, useMemo, useRef } from 'react';
import { useMapState, useRoom, useUi } from '../room/RoomContext';
import { isPresenting } from '../room/uiStore';
import { strings } from '../strings';
import { findMatches, stepIndex } from './search';

const useStyles = makeStyles({
  box: {
    position: 'absolute',
    top: tokens.spacingVerticalM,
    left: '50%',
    transform: 'translateX(-50%)',
    zIndex: 6,
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalXS,
    width: 'min(420px, calc(100% - 24px))',
    boxSizing: 'border-box',
    padding: tokens.spacingHorizontalXS,
    backgroundColor: tokens.colorNeutralBackground1,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusXLarge,
    boxShadow: tokens.shadow8,
  },
  input: {
    flexGrow: 1,
    minWidth: 0,
  },
  count: {
    flexShrink: 0,
    color: tokens.colorNeutralForeground3,
    whiteSpace: 'nowrap',
    paddingLeft: tokens.spacingHorizontalXS,
  },
});

/** Finds text on the map. Ctrl+F opens it, Enter goes to the next match, Escape closes it. */
export function SearchBox() {
  const styles = useStyles();
  const { ui, actions } = useRoom();
  const state = useMapState();
  const search = useUi((current) => current.search);
  const input = useRef<HTMLInputElement>(null);
  const matches = useMemo(() => (search ? findMatches(state, search.query) : []), [state, search]);

  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'f') {
        if (isPresenting(ui.getState())) {
          return;
        }
        event.preventDefault();
        actions.openSearch();
        requestAnimationFrame(() => {
          input.current?.focus();
          input.current?.select();
        });
      }
    };
    window.addEventListener('keydown', onKey);
    return () => {
      window.removeEventListener('keydown', onKey);
    };
  }, [ui, actions]);

  if (!search) {
    return null;
  }
  const count = matches.length;
  const index = Math.min(search.index, Math.max(count - 1, 0));

  function show(next: number) {
    const id = matches[next];
    actions.setSearch({ query: search?.query ?? '', index: next });
    if (id !== undefined) {
      actions.reveal(id);
    }
  }

  function close() {
    actions.closeSearch();
    document.querySelector<HTMLElement>('[role="application"]')?.focus({ preventScroll: true });
  }

  function step(direction: 1 | -1) {
    show(stepIndex(index, count, direction));
  }

  return (
    <div className={styles.box} role="search">
      <Input
        ref={input}
        className={styles.input}
        type="search"
        appearance="filled-lighter"
        autoFocus
        value={search.query}
        placeholder={strings.search.placeholder}
        aria-label={strings.search.label}
        contentBefore={<SearchRegular />}
        onChange={(_, { value }) => {
          actions.setSearch({ query: value, index: 0 });
          const first = findMatches(state, value)[0];
          if (first !== undefined) {
            actions.reveal(first);
          }
        }}
        onKeyDown={(event) => {
          if (event.key === 'Enter') {
            event.preventDefault();
            step(event.shiftKey ? -1 : 1);
          } else if (event.key === 'Escape') {
            event.preventDefault();
            close();
          }
        }}
      />
      <Caption1 className={styles.count} role="status">
        {search.query.trim() === ''
          ? ''
          : count === 0
            ? strings.search.none
            : strings.search.count(index + 1, count)}
      </Caption1>
      <Tooltip content={strings.search.previous} relationship="label">
        <Button
          appearance="subtle"
          size="small"
          icon={<ArrowUpRegular />}
          disabled={count === 0}
          onClick={() => {
            step(-1);
          }}
        />
      </Tooltip>
      <Tooltip content={strings.search.next} relationship="label">
        <Button
          appearance="subtle"
          size="small"
          icon={<ArrowDownRegular />}
          disabled={count === 0}
          onClick={() => {
            step(1);
          }}
        />
      </Tooltip>
      <Tooltip content={strings.common.close} relationship="label">
        <Button appearance="subtle" size="small" icon={<DismissRegular />} onClick={close} />
      </Tooltip>
    </div>
  );
}
