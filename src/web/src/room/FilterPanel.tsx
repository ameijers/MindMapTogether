import { Button, Caption1, Checkbox, makeStyles, tokens } from '@fluentui/react-components';
import type { ReactNode } from 'react';
import { useAgents } from '../agents/agents';
import { nodeTypes } from '../map/types';
import { strings } from '../strings';
import { allTags } from '../tags/tags';
import { useMapState, useRoom, useUi } from './RoomContext';
import { noFilters, type Filters } from './uiStore';

const useStyles = makeStyles({
  panel: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
    paddingBottom: tokens.spacingVerticalM,
  },
  hint: {
    color: tokens.colorNeutralForeground3,
  },
  group: {
    margin: 0,
    padding: 0,
    border: 'none',
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
  },
  legend: {
    padding: 0,
    fontSize: tokens.fontSizeBase200,
    fontWeight: tokens.fontWeightSemibold,
    color: tokens.colorNeutralForeground2,
  },
});

export function FilterPanel() {
  const styles = useStyles();
  const { actions } = useRoom();
  const filters = useUi((ui) => ui.filters);
  const agents = useAgents();
  const tags = allTags(useMapState());

  function change(part: Partial<Filters>) {
    actions.setUi({ filters: { ...filters, ...part } });
  }

  return (
    <div className={styles.panel}>
      <Caption1 className={styles.hint}>{strings.left.filtersHint}</Caption1>
      <Group title={strings.left.types}>
        {nodeTypes.map((type) => (
          <Checkbox
            key={type}
            label={strings.nodeTypes[type]}
            checked={filters.types.has(type)}
            onChange={() => {
              change({ types: toggled(filters.types, type) });
            }}
          />
        ))}
      </Group>
      <Group title={strings.left.status}>
        <Checkbox
          label={strings.statuses.Accepted}
          checked={filters.showAccepted}
          onChange={(_, { checked }) => {
            change({ showAccepted: checked === true });
          }}
        />
        <Checkbox
          label={strings.statuses.Proposed}
          checked={filters.showSuggestions}
          onChange={(_, { checked }) => {
            change({ showSuggestions: checked === true });
          }}
        />
      </Group>
      {agents.length > 0 && (
        <Group title={strings.left.agents}>
          {agents.map(({ id, name }) => (
            <Checkbox
              key={id}
              label={name}
              checked={!filters.hiddenAgents.has(id)}
              onChange={() => {
                change({ hiddenAgents: toggled(filters.hiddenAgents, id) });
              }}
            />
          ))}
        </Group>
      )}
      {tags.length > 0 && (
        <Group title={strings.tags.title}>
          {tags.map((tag) => (
            <Checkbox
              key={tag}
              label={tag}
              checked={filters.tags.has(tag)}
              onChange={() => {
                change({ tags: toggled(filters.tags, tag) });
              }}
            />
          ))}
        </Group>
      )}
      <Button
        size="small"
        disabled={filters === noFilters}
        onClick={() => {
          actions.setUi({ filters: noFilters });
        }}
      >
        {strings.left.resetFilters}
      </Button>
    </div>
  );
}

function Group({ title, children }: { readonly title: string; readonly children: ReactNode }) {
  const styles = useStyles();
  return (
    <fieldset className={styles.group}>
      <legend className={styles.legend}>{title}</legend>
      {children}
    </fieldset>
  );
}

function toggled<T>(items: ReadonlySet<T>, item: T): ReadonlySet<T> {
  const result = new Set(items);
  if (!result.delete(item)) {
    result.add(item);
  }
  return result;
}
