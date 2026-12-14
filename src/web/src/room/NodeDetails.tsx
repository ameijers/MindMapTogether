import {
  Button,
  Caption1,
  Dropdown,
  Field,
  Link,
  makeStyles,
  Menu,
  MenuItem,
  MenuList,
  MenuPopover,
  MenuTrigger,
  Option,
  Subtitle2,
  Textarea,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { ChatRegular, DismissRegular } from '@fluentui/react-icons';
import { useState, type ReactNode } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { agentsOn, useAgents, useLookOf } from '../agents/agents';
import { timeAgo, timeOf } from '../common/time';
import {
  limits,
  nodeTypes,
  priorities,
  type MapNode,
  type NodeType,
  type Operation,
  type Priority,
  type SourceRef,
} from '../map/types';
import { strings } from '../strings';
import { useHistory } from './history';
import { useCanEdit, useRoom } from './RoomContext';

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
  heading: {
    margin: 0,
    fontSize: tokens.fontSizeBase300,
    fontWeight: tokens.fontWeightSemibold,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  text: {
    margin: 0,
    whiteSpace: 'pre-wrap',
    overflowWrap: 'anywhere',
  },
  source: {
    paddingLeft: tokens.spacingHorizontalM,
    borderLeft: `3px solid ${tokens.colorNeutralStroke2}`,
    display: 'flex',
    flexDirection: 'column',
  },
  quote: {
    margin: `${tokens.spacingVerticalXXS} 0 0`,
    fontStyle: 'italic',
    color: tokens.colorNeutralForeground2,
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
        {canEdit ? (
          // A new text from somebody else replaces what is in the box.
          <BodyEditor key={node.body} node={node} />
        ) : (
          <Section title={strings.details.text}>
            <p className={styles.text}>{node.body ?? strings.details.noText}</p>
          </Section>
        )}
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

function Section({ title, children }: { readonly title: string; readonly children: ReactNode }) {
  const styles = useStyles();
  return (
    <section className={styles.section}>
      <h3 className={styles.heading}>{title}</h3>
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

/** Saves when somebody leaves the box, like every other change on the map. */
function BodyEditor({ node }: { readonly node: MapNode }) {
  const { actions } = useRoom();
  const [text, setText] = useState(node.body ?? '');
  return (
    <Field label={strings.details.text}>
      <Textarea
        value={text}
        rows={5}
        resize="vertical"
        maxLength={limits.text}
        placeholder={strings.details.textPlaceholder}
        onChange={(_, { value }) => {
          setText(value);
        }}
        onBlur={() => {
          if (text.trim() !== (node.body ?? '').trim()) {
            actions.submit({ kind: 'UpdateNode', nodeId: node.id, body: text.trim() });
          }
        }}
      />
    </Field>
  );
}

function Source({ source }: { readonly source: SourceRef }) {
  const styles = useStyles();
  // Only web addresses: an agent may have found this one in a document.
  const url = source.url && /^https?:\/\//i.test(source.url) ? source.url : null;
  return (
    <div className={styles.source}>
      {url ? (
        <Link href={url} target="_blank" rel="noopener noreferrer">
          {source.title}
        </Link>
      ) : (
        <span>{source.title}</span>
      )}
      {source.location && <Caption1 className={styles.muted}>{source.location}</Caption1>}
      {source.snippet && <blockquote className={styles.quote}>{source.snippet}</blockquote>}
    </div>
  );
}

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
