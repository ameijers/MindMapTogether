import {
  Button,
  Caption1,
  Checkbox,
  Field,
  Input,
  makeStyles,
  mergeClasses,
  Textarea,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { AddRegular, DeleteRegular, EditRegular, TargetRegular } from '@fluentui/react-icons';
import { useEffect, useRef, useState, type ReactElement } from 'react';
import { dateOf, timeAgo } from '../common/time';
import { itemsOf } from '../map/outcome';
import { findNode } from '../map/state';
import { limits, outcomeSections, type OutcomeItem, type OutcomeSection } from '../map/types';
import { useCanEdit, useMapState, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { isDone } from '../tasks/tasks';

const text = strings.outcome;

const useStyles = makeStyles({
  content: {
    flexGrow: 1,
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXL,
    padding: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalL} ${tokens.spacingVerticalXL}`,
  },
  section: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  header: {
    display: 'flex',
    alignItems: 'center',
    minHeight: '24px',
  },
  heading: {
    flexGrow: 1,
    margin: 0,
    fontSize: tokens.fontSizeBase300,
    fontWeight: tokens.fontWeightSemibold,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  done: {
    color: tokens.colorNeutralForeground3,
    textDecorationLine: 'line-through',
  },
  text: {
    margin: 0,
    whiteSpace: 'pre-wrap',
    overflowWrap: 'anywhere',
  },
  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  item: {
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalXS,
    paddingLeft: tokens.spacingHorizontalM,
    borderLeft: `3px solid ${tokens.colorNeutralStroke2}`,
  },
  itemText: {
    flexGrow: 1,
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
  },
  buttons: {
    flexShrink: 0,
    display: 'flex',
  },
  form: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    padding: tokens.spacingHorizontalM,
    borderRadius: tokens.borderRadiusLarge,
    backgroundColor: tokens.colorNeutralBackground2,
  },
  row: {
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
    columnGap: tokens.spacingHorizontalS,
  },
  input: {
    minWidth: 0,
  },
  formButtons: {
    display: 'flex',
    columnGap: tokens.spacingHorizontalS,
  },
});

/** The result of the map. The Builder keeps it up to date, and what people write stays. */
export function OutcomePanel() {
  const styles = useStyles();
  const { outcome } = useMapState();
  const isEmpty =
    !outcome.summary && outcomeSections.every((section) => itemsOf(outcome, section).length === 0);
  return (
    <div className={styles.content}>
      <Caption1 className={styles.muted}>
        {isEmpty ? text.emptyHint : text.updated(timeAgo(outcome.updatedAt))}
      </Caption1>
      <Summary />
      {outcomeSections.map((section) => (
        <ItemSection key={section} section={section} />
      ))}
    </div>
  );
}

function Summary() {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const { summary, summaryEditedBy } = useMapState().outcome;
  const [draft, setDraft] = useState<string | null>(null);
  // The button comes back after the form, and then gets the focus back too.
  const [wasEditing, setWasEditing] = useState(false);

  function close() {
    setDraft(null);
    setWasEditing(true);
  }

  return (
    <section className={styles.section} aria-label={text.summary}>
      <div className={styles.header}>
        <h2 className={styles.heading}>{text.summary}</h2>
        {canEdit && draft === null && (
          <IconButton
            label={text.editSummary}
            icon={<EditRegular />}
            hasFocus={wasEditing}
            onClick={() => {
              setDraft(summary);
            }}
          />
        )}
      </div>
      {draft === null ? (
        <>
          {summary ? (
            <p className={styles.text}>{summary}</p>
          ) : (
            <Caption1 className={styles.muted}>{text.nothing}</Caption1>
          )}
          {summaryEditedBy && (
            <Caption1 className={styles.muted}>
              {text.editedBy(summaryEditedBy.displayName)}
            </Caption1>
          )}
        </>
      ) : (
        <form
          className={styles.form}
          aria-label={text.editSummary}
          onSubmit={(event) => {
            event.preventDefault();
            if (draft.trim() !== summary) {
              actions.submit({ kind: 'UpdateOutcome', summary: draft.trim() });
            }
            close();
          }}
        >
          <Field label={text.summary} hint={text.summaryHint}>
            <Textarea
              autoFocus
              rows={7}
              resize="vertical"
              maxLength={limits.text}
              value={draft}
              onChange={(_, { value }) => {
                setDraft(value);
              }}
            />
          </Field>
          <FormButtons canSave onCancel={close} />
        </form>
      )}
    </section>
  );
}

interface IconButtonProps {
  readonly label: string;
  readonly icon: ReactElement;
  readonly hasFocus?: boolean;
  readonly onClick: () => void;
}

function IconButton({ label, icon, hasFocus = false, onClick }: IconButtonProps) {
  const button = useRef<HTMLButtonElement>(null);
  // Not with autoFocus, which comes before the tooltip is ready for it.
  useEffect(() => {
    if (hasFocus) {
      button.current?.focus();
    }
  }, [hasFocus]);
  return (
    <Tooltip content={label} relationship="label">
      <Button ref={button} appearance="subtle" size="small" icon={icon} onClick={onClick} />
    </Tooltip>
  );
}

const newItem = 'new';

function ItemSection({ section }: { readonly section: OutcomeSection }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const items = itemsOf(useMapState().outcome, section);
  const [isAdding, setIsAdding] = useState(false);
  // As they were when somebody started to edit. The Builder can take an item out meanwhile, and that
  // should not take away what this person is typing.
  const [edited, setEdited] = useState<readonly OutcomeItem[]>([]);
  // Where the focus goes: to the button that comes back, or to "add" after removing an item.
  const [lastClosed, setLastClosed] = useState<string | null>(null);

  const shown = [
    ...items,
    ...edited.filter((item) => !items.some((current) => current.id === item.id)),
  ];

  function closeForm(itemId: string) {
    setEdited(edited.filter((item) => item.id !== itemId));
    setLastClosed(itemId);
  }

  function save(itemId: string, { text: itemText, detail, owner, dueDate }: ItemDraft) {
    actions.submit({
      kind: 'SetOutcomeItem',
      section,
      itemId,
      text: itemText.trim(),
      ...(section === 'NextSteps'
        ? { owner: owner.trim() || null, dueDate: dueDate || null }
        : { detail: detail.trim() || null }),
    });
  }

  return (
    <section className={styles.section} aria-label={text.sections[section]}>
      <div className={styles.header}>
        <h2 className={styles.heading}>{text.sections[section]}</h2>
        {canEdit && !isAdding && (
          <IconButton
            label={text.add[section]}
            icon={<AddRegular />}
            hasFocus={lastClosed === newItem}
            onClick={() => {
              setIsAdding(true);
            }}
          />
        )}
      </div>
      {shown.length === 0 && !isAdding && (
        <Caption1 className={styles.muted}>{text.nothing}</Caption1>
      )}
      {shown.length > 0 && (
        <ul className={styles.list}>
          {shown.map((item) => {
            const original = edited.find(({ id }) => id === item.id);
            return (
              <li key={item.id}>
                {original ? (
                  <ItemForm
                    section={section}
                    item={original}
                    onCancel={() => {
                      closeForm(item.id);
                    }}
                    onSave={(draft) => {
                      save(item.id, draft);
                      closeForm(item.id);
                    }}
                  />
                ) : (
                  <Item
                    item={item}
                    hasFocus={lastClosed === item.id}
                    onEdit={() => {
                      setEdited([...edited, item]);
                    }}
                    onRemove={() => {
                      actions.submit({ kind: 'RemoveOutcomeItem', section, itemId: item.id });
                      setLastClosed(newItem);
                    }}
                  />
                )}
              </li>
            );
          })}
        </ul>
      )}
      {isAdding && (
        <ItemForm
          section={section}
          item={null}
          onCancel={() => {
            setIsAdding(false);
            setLastClosed(newItem);
          }}
          onSave={(draft) => {
            save(crypto.randomUUID(), draft);
            setIsAdding(false);
            setLastClosed(newItem);
          }}
        />
      )}
    </section>
  );
}

interface ItemProps {
  readonly item: OutcomeItem;
  readonly hasFocus: boolean;
  readonly onEdit: () => void;
  readonly onRemove: () => void;
}

function Item({ item, hasFocus, onEdit, onRemove }: ItemProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const state = useMapState();
  const node = item.nodeId ? findNode(state, item.nodeId) : undefined;
  // A next step that comes from an action is ticked off together with it.
  const task = node?.type === 'Action' && node.status === 'Accepted' ? node : undefined;
  const planned = [item.owner, item.dueDate ? text.due(dateOf(item.dueDate)) : null]
    .filter(Boolean)
    .join(' · ');

  return (
    <div className={styles.item}>
      {task && (
        <Checkbox
          checked={isDone(task)}
          disabled={!canEdit}
          aria-label={strings.tasks.doneLabel(item.text)}
          onChange={(_, { checked }) => {
            actions.setDone(task.id, checked === true);
          }}
        />
      )}
      <div className={styles.itemText}>
        <p className={mergeClasses(styles.text, task && isDone(task) && styles.done)}>
          {item.text}
        </p>
        {item.detail && <p className={`${styles.text} ${styles.muted}`}>{item.detail}</p>}
        {planned && <Caption1>{planned}</Caption1>}
        {item.editedBy && (
          <Caption1 className={styles.muted}>{text.editedBy(item.editedBy.displayName)}</Caption1>
        )}
      </div>
      <span className={styles.buttons}>
        {node && (
          <IconButton
            label={text.show(node.label)}
            icon={<TargetRegular />}
            onClick={() => {
              actions.reveal(node.id);
            }}
          />
        )}
        {canEdit && (
          <>
            <IconButton
              label={text.edit(item.text)}
              icon={<EditRegular />}
              hasFocus={hasFocus}
              onClick={onEdit}
            />
            <IconButton
              label={text.remove(item.text)}
              icon={<DeleteRegular />}
              onClick={onRemove}
            />
          </>
        )}
      </span>
    </div>
  );
}

interface ItemDraft {
  readonly text: string;
  readonly detail: string;
  readonly owner: string;
  readonly dueDate: string;
}

interface ItemFormProps {
  readonly section: OutcomeSection;
  /** Null for a new one. */
  readonly item: OutcomeItem | null;
  readonly onSave: (draft: ItemDraft) => void;
  readonly onCancel: () => void;
}

function ItemForm({ section, item, onSave, onCancel }: ItemFormProps) {
  const styles = useStyles();
  const [draft, setDraft] = useState<ItemDraft>({
    text: item?.text ?? '',
    detail: item?.detail ?? '',
    owner: item?.owner ?? '',
    dueDate: item?.dueDate ?? '',
  });
  const canSave = draft.text.trim() !== '';
  const change = (part: Partial<ItemDraft>) => {
    setDraft({ ...draft, ...part });
  };

  return (
    <form
      className={styles.form}
      aria-label={item ? text.edit(item.text) : text.add[section]}
      onSubmit={(event) => {
        event.preventDefault();
        if (canSave) {
          onSave(draft);
        }
      }}
    >
      <Field label={text.fields.text}>
        <Textarea
          autoFocus
          rows={2}
          resize="vertical"
          maxLength={limits.text}
          value={draft.text}
          onChange={(_, { value }) => {
            change({ text: value });
          }}
        />
      </Field>
      {section === 'NextSteps' ? (
        <div className={styles.row}>
          <Field label={text.fields.owner}>
            <Input
              className={styles.input}
              maxLength={limits.label}
              value={draft.owner}
              onChange={(_, { value }) => {
                change({ owner: value });
              }}
            />
          </Field>
          <Field label={text.fields.dueDate}>
            <Input
              className={styles.input}
              type="date"
              // Otherwise browsers accept a year of six digits.
              max="9999-12-31"
              value={draft.dueDate}
              onChange={(_, { value }) => {
                change({ dueDate: value });
              }}
            />
          </Field>
        </div>
      ) : (
        <Field label={text.fields.detail[section]}>
          <Textarea
            rows={2}
            resize="vertical"
            maxLength={limits.text}
            value={draft.detail}
            onChange={(_, { value }) => {
              change({ detail: value });
            }}
          />
        </Field>
      )}
      <Caption1 className={styles.muted}>{text.itemHint}</Caption1>
      <FormButtons canSave={canSave} onCancel={onCancel} />
    </form>
  );
}

function FormButtons({
  canSave,
  onCancel,
}: {
  readonly canSave: boolean;
  readonly onCancel: () => void;
}) {
  const styles = useStyles();
  return (
    <div className={styles.formButtons}>
      <Button type="submit" size="small" appearance="primary" disabledFocusable={!canSave}>
        {strings.common.save}
      </Button>
      <Button size="small" onClick={onCancel}>
        {strings.common.cancel}
      </Button>
    </div>
  );
}
