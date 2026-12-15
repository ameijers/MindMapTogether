import { Checkbox, Field, Input, makeStyles, tokens } from '@fluentui/react-components';
import { useState } from 'react';
import { limits, type MapNode, type NodeTask } from '../map/types';
import { strings } from '../strings';
import { taskOf } from '../tasks/tasks';
import { useCanEdit, useRoom } from './RoomContext';

const useStyles = makeStyles({
  fields: {
    display: 'grid',
    gridTemplateColumns: '1fr auto',
    gap: tokens.spacingHorizontalS,
  },
});

const noTask: NodeTask = { done: false, owner: null, dueDate: null };

/** Done, who does it and when. Only on actions, and only people set it. */
export function TaskFields({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const task = taskOf(node) ?? noTask;
  // A new owner from somebody else replaces what is in the box (the key of this component).
  const [owner, setOwner] = useState(task.owner ?? '');

  function change(next: Partial<NodeTask>) {
    actions.setTask(node.id, { ...task, ...next });
  }

  return (
    <Field label={strings.tasks.title}>
      <Checkbox
        label={strings.tasks.done}
        checked={task.done}
        disabled={!canEdit}
        onChange={(_, { checked }) => {
          change({ done: checked === true });
        }}
      />
      <div className={styles.fields}>
        <Field label={strings.tasks.owner} size="small">
          <Input
            size="small"
            value={owner}
            disabled={!canEdit}
            maxLength={limits.label}
            placeholder={strings.tasks.ownerPlaceholder}
            onChange={(_, { value }) => {
              setOwner(value);
            }}
            onBlur={() => {
              const next = owner.trim() || null;
              if (next !== task.owner) {
                change({ owner: next });
              }
            }}
            onKeyDown={(event) => {
              if (event.key === 'Enter') {
                event.currentTarget.blur();
              }
            }}
          />
        </Field>
        <Field label={strings.tasks.due} size="small">
          <Input
            size="small"
            type="date"
            value={task.dueDate ?? ''}
            disabled={!canEdit}
            onChange={(_, { value }) => {
              change({ dueDate: value || null });
            }}
          />
        </Field>
      </div>
    </Field>
  );
}
