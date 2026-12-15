import {
  Button,
  Caption1,
  Dropdown,
  Field,
  makeStyles,
  Menu,
  MenuItem,
  MenuList,
  MenuPopover,
  MenuTrigger,
  Option,
  Subtitle2,
  Tag,
  TagPicker,
  TagPickerControl,
  TagPickerGroup,
  TagPickerInput,
  TagPickerList,
  TagPickerOption,
  Textarea,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { ChatRegular, DismissRegular, EditRegular } from '@fluentui/react-icons';
import { useState, type ReactNode } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { agentsOn, useAgents, useLookOf } from '../agents/agents';
import { timeAgo, timeOf } from '../common/time';
import { Markdown } from '../chat/Markdown';
import { Source } from '../documents/Source';
import {
  limits,
  nodeTypes,
  priorities,
  type MapNode,
  type NodeType,
  type Operation,
  type Priority,
} from '../map/types';
import { strings } from '../strings';
import { allTags, maxTagLength, tagOptions, withTag } from '../tags/tags';
import { useHistory } from './history';
import { LookFields } from './LookFields';
import { AlsoUnderFields, GroupFields } from './StructureFields';
import { TaskFields } from './TaskFields';
import { useCanEdit, useMapState, useRoom } from './RoomContext';

const useStyles = makeStyles({
  header: {
    flexShrink: 0,
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalS,
    padding: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalS} ${tokens.spacingVerticalS} ${tokens.spacingHorizontalL}`,
  },
  title: {
    flexGrow: 1,
    margin: 0,
    paddingTop: '3px',
    overflowWrap: 'anywhere',
  },
  content: {
    flexGrow: 1,
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalL,
    padding: `0 ${tokens.spacingHorizontalL} ${tokens.spacingVerticalL}`,
    // The panel scrolls; its parts keep their own height instead of being squeezed.
    '& > *': { flexShrink: 0 },
  },
  row: {
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
    columnGap: tokens.spacingHorizontalM,
  },
  dropdown: {
    minWidth: 0,
  },
  section: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  sectionHeader: {
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    minHeight: '24px',
  },
  heading: {
    margin: 0,
    fontSize: tokens.fontSizeBase300,
    fontWeight: tokens.fontWeightSemibold,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },

  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  event: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
    fontSize: tokens.fontSizeBase200,
  },
  eventText: {
    flexGrow: 1,
  },
});

/** Everything about one node. Opens over the tabs on the right. */
export function NodeDetails({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();

  return (
    <>
      <header className={styles.header}>
        <Subtitle2 as="h2" className={styles.title}>
          {node.label}
        </Subtitle2>
        <Tooltip content={strings.common.close} relationship="label">
          <Button
            appearance="subtle"
            icon={<DismissRegular />}
            onClick={() => {
              actions.openDetails(null);
            }}
          />
        </Tooltip>
      </header>
      <div className={styles.content}>
        <Caption1 className={styles.muted}>
          {strings.statuses[node.status]} · {strings.details.createdBy(node.createdBy.displayName)}
        </Caption1>
        <AskAgent node={node} />
        <div className={styles.row}>
          <Field label={strings.details.type}>
            <Dropdown
              className={styles.dropdown}
              disabled={!canEdit}
              value={strings.nodeTypes[node.type]}
              selectedOptions={[node.type]}
              onOptionSelect={(_, { optionValue }) => {
                if (optionValue && optionValue !== node.type) {
                  actions.setType(node.id, optionValue as NodeType);
                }
              }}
            >
              {nodeTypes.map((type) => (
                <Option key={type} value={type}>
                  {strings.nodeTypes[type]}
                </Option>
              ))}
            </Dropdown>
          </Field>
          <Field label={strings.details.priority}>
            <Dropdown
              className={styles.dropdown}
              disabled={!canEdit}
              value={node.priority ? strings.priorities[node.priority] : strings.details.noPriority}
              selectedOptions={[node.priority ?? noPriority]}
              onOptionSelect={(_, { optionValue }) => {
                actions.setPriority(
                  node.id,
                  optionValue === noPriority ? null : (optionValue as Priority),
                );
              }}
            >
              <Option value={noPriority}>{strings.details.noPriority}</Option>
              {priorities.map((priority) => (
                <Option key={priority} value={priority}>
                  {strings.priorities[priority]}
                </Option>
              ))}
            </Dropdown>
          </Field>
        </div>
        {node.type === 'Action' && node.status === 'Accepted' && (
          <TaskFields key={node.task?.owner ?? ''} node={node} />
        )}
        <TagField node={node} />
        {node.status === 'Accepted' && node.parentId !== null && (
          <>
            <LookFields node={node} />
            <GroupFields node={node} />
            <AlsoUnderFields node={node} />
          </>
        )}
        {/* A new text from somebody else replaces what is in the box. */}
        <Notes key={node.body} node={node} />
        <Section title={strings.details.sources}>
          {node.sources.length === 0 ? (
            <Caption1 className={styles.muted}>{strings.details.noSources}</Caption1>
          ) : (
            node.sources.map((source, index) => <Source key={index} source={source} />)
          )}
        </Section>
        <History nodeId={node.id} />
      </div>
    </>
  );
}

const noPriority = 'None';

interface SectionProps {
  readonly title: string;
  readonly children: ReactNode;
  /** A button next to the title. */
  readonly action?: ReactNode;
}

function Section({ title, children, action }: SectionProps) {
  const styles = useStyles();
  return (
    <section className={styles.section}>
      <div className={styles.sectionHeader}>
        <h3 className={styles.heading}>{title}</h3>
        {action}
      </div>
      {children}
    </section>
  );
}

function AskAgent({ node }: { readonly node: MapNode }) {
  const { info, actions } = useRoom();
  const lookOf = useLookOf();
  const canEdit = useCanEdit();
  const agents = agentsOn(info, useAgents()).map((agent) => ({ ...agent, ...lookOf(agent) }));
  // Agents do not react to somebody who may only read.
  return canEdit && agents.length > 0 ? (
    <Menu>
      <MenuTrigger disableButtonEnhancement>
        <Button icon={<ChatRegular />}>{strings.details.ask}</Button>
      </MenuTrigger>
      <MenuPopover>
        <MenuList>
          {agents.map(({ id, name, role, icon: Icon, text }) => (
            <MenuItem
              key={id}
              icon={<Icon style={{ color: text }} />}
              secondaryContent={role}
              onClick={() => {
                actions.askAbout(node.id, name, strings.details.askAbout(node.label));
              }}
            >
              {name}
            </MenuItem>
          ))}
        </MenuList>
      </MenuPopover>
    </Menu>
  ) : null;
}

/**
 * The explanation, shown as Markdown. Editing is plain text, and it saves when somebody leaves the
 * box, like every other change on the map.
 */
function Notes({ node }: { readonly node: MapNode }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const [text, setText] = useState(node.body ?? '');
  const [isEditing, setEditing] = useState(false);

  if (canEdit && isEditing) {
    return (
      <Field label={strings.details.text} hint={strings.details.markdownHint}>
        <Textarea
          autoFocus
          value={text}
          rows={6}
          resize="vertical"
          maxLength={limits.text}
          placeholder={strings.details.textPlaceholder}
          onChange={(_, { value }) => {
            setText(value);
          }}
          onBlur={() => {
            setEditing(false);
            if (text.trim() !== (node.body ?? '').trim()) {
              actions.submit({ kind: 'UpdateNode', nodeId: node.id, body: text.trim() });
            }
          }}
        />
      </Field>
    );
  }

  const edit = canEdit && (
    <Button
      size="small"
      appearance="subtle"
      icon={<EditRegular />}
      onClick={() => {
        setEditing(true);
      }}
    >
      {node.body ? strings.details.editText : strings.details.addText}
    </Button>
  );
  return (
    <Section title={strings.details.text} action={edit}>
      {node.body ? (
        <Markdown text={node.body} />
      ) : (
        <Caption1 className={styles.muted}>{strings.details.noText}</Caption1>
      )}
    </Section>
  );
}

/** Tags of the node. A new one is typed and added with Enter; tags already on the map are offered. */
function TagField({ node }: { readonly node: MapNode }) {
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const state = useMapState();
  const [query, setQuery] = useState('');
  const { options, isNew } = tagOptions(allTags(state), node.tags, query);

  function change(tags: readonly string[]) {
    setQuery('');
    actions.setTags(node.id, tags);
  }

  return (
    <Field label={strings.tags.title}>
      <TagPicker
        disabled={!canEdit}
        selectedOptions={[...node.tags]}
        onOptionSelect={(_, { value, selectedOptions }) => {
          if (value === noOptions) {
            return;
          }
          // Removing a tag gives the list without it; choosing one gives the list with it.
          change(node.tags.includes(value) ? selectedOptions : withTag(node.tags, value));
        }}
      >
        <TagPickerControl>
          <TagPickerGroup aria-label={strings.tags.title}>
            {node.tags.map((tag) => (
              <Tag key={tag} shape="rounded" value={tag}>
                {tag}
              </Tag>
            ))}
          </TagPickerGroup>
          <TagPickerInput
            aria-label={strings.tags.add}
            placeholder={node.tags.length === 0 ? strings.tags.add : undefined}
            value={query}
            maxLength={maxTagLength}
            onChange={(event) => {
              setQuery(event.target.value);
            }}
          />
        </TagPickerControl>
        <TagPickerList>
          {options.length > 0 ? (
            options.map((option, index) => (
              <TagPickerOption key={option} value={option}>
                {index === 0 && isNew ? strings.tags.create(option) : option}
              </TagPickerOption>
            ))
          ) : (
            <TagPickerOption value={noOptions}>{strings.tags.typeOne}</TagPickerOption>
          )}
        </TagPickerList>
      </TagPicker>
    </Field>
  );
}

const noOptions = 'no-options';

function History({ nodeId }: { readonly nodeId: string }) {
  const styles = useStyles();
  const { operations, isError } = useHistory(nodeId);
  return (
    <Section title={strings.details.history}>
      {!operations && (
        <Caption1 className={styles.muted}>
          {isError ? strings.details.historyFailed : strings.common.loading}
        </Caption1>
      )}
      <ul className={styles.list}>
        {operations?.map((operation) => (
          <li key={operation.id} className={styles.event}>
            <ActorAvatar actor={operation.actor} size={20} />
            <span className={styles.eventText}>
              {operation.actor.displayName} {describe(operation)}
            </span>
            <span className={styles.muted} title={timeOf(operation.timestamp)}>
              {timeAgo(operation.timestamp)}
            </span>
          </li>
        ))}
      </ul>
    </Section>
  );
}

function describe({ type, status }: Operation): string {
  return type === 'AddNode' && status === 'Proposed'
    ? strings.history.proposed
    : strings.history[type];
}
