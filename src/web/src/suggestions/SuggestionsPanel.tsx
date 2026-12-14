import {
  Button,
  Caption1,
  Dropdown,
  makeStyles,
  Option,
  Text,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import {
  CheckmarkCircleRegular,
  CheckmarkRegular,
  DismissRegular,
  EditRegular,
  LinkRegular,
} from '@fluentui/react-icons';
import { useState } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { nodeLook } from '../canvas/nodeLook';
import { Placeholder } from '../common/Placeholder';
import { useCanEdit, useMapState, useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { groupByRun, openSuggestions, type Run, type Suggestion } from './suggestions';

const useStyles = makeStyles({
  filters: {
    flexShrink: 0,
    display: 'grid',
    gridTemplateColumns: '1fr 1fr',
    columnGap: tokens.spacingHorizontalS,
    padding: `${tokens.spacingVerticalM} ${tokens.spacingHorizontalM} ${tokens.spacingVerticalS}`,
  },
  dropdown: {
    minWidth: 0,
  },
  list: {
    flexGrow: 1,
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalL,
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalM} ${tokens.spacingVerticalL}`,
  },
  run: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
  },
  runHeader: {
    display: 'flex',
    alignItems: 'center',
    minHeight: '24px',
    paddingRight: '9px',
  },
  runName: {
    flexGrow: 1,
    color: tokens.colorNeutralForeground3,
  },
  items: {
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
    columnGap: tokens.spacingHorizontalS,
    padding: tokens.spacingHorizontalS,
    border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    borderRadius: tokens.borderRadiusLarge,
    ':hover': {
      border: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke1Hover}`,
    },
  },
  text: {
    flexGrow: 1,
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'flex-start',
    padding: 0,
    border: 'none',
    borderRadius: tokens.borderRadiusSmall,
    backgroundColor: 'transparent',
    color: 'inherit',
    font: 'inherit',
    textAlign: 'left',
    overflowWrap: 'anywhere',
    cursor: 'pointer',
    ':focus-visible': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
  detail: {
    color: tokens.colorNeutralForeground3,
  },
  icon: {
    marginRight: '4px',
    verticalAlign: '-2px',
  },
  buttons: {
    flexShrink: 0,
    display: 'flex',
  },
});

const all = 'all';

/** Everything that waits for a decision, also what is hard to find on a large map. */
export function SuggestionsPanel() {
  const styles = useStyles();
  const state = useMapState();
  const [agentId, setAgentId] = useState(all);
  const runId = useUi((ui) => ui.reviewedRunId) ?? all;
  const { actions } = useRoom();

  const suggestions = openSuggestions(state);
  if (suggestions.length === 0) {
    return (
      <Placeholder
        icon={CheckmarkCircleRegular}
        title={strings.suggestions.empty}
        text={strings.suggestions.emptyHint}
      />
    );
  }

  const runs = groupByRun(suggestions);
  const runOptions = [
    { value: all, text: strings.suggestions.allRuns },
    ...runs.flatMap(({ id, name }) => (id === null ? [] : [{ value: id, text: name }])),
  ];
  const agentOptions = [
    { value: all, text: strings.suggestions.allAgents },
    ...[...new Map(suggestions.map(({ agent }) => [agent.id, agent])).values()].map((agent) => ({
      value: agent.id,
      text: agent.displayName,
    })),
  ];
  const shown = runs
    .filter((run) => runId === all || run.id === runId)
    .map((run) => ({
      ...run,
      suggestions: run.suggestions.filter(({ agent }) => agentId === all || agent.id === agentId),
    }))
    .filter((run) => run.suggestions.length > 0);

  return (
    <>
      <div className={styles.filters}>
        <Filter
          label={strings.suggestions.agent}
          options={agentOptions}
          value={agentId}
          onChange={setAgentId}
        />
        <Filter
          label={strings.suggestions.run}
          options={runOptions}
          value={runId}
          onChange={(value) => {
            actions.setUi({ reviewedRunId: value === all ? null : value });
          }}
        />
      </div>
      <div className={styles.list}>
        {shown.length === 0 && (
          <Caption1 className={styles.detail}>{strings.suggestions.nothingMatches}</Caption1>
        )}
        {shown.map((run) => (
          <RunSection
            key={run.id}
            run={run}
            isComplete={
              run.suggestions.length === runs.find(({ id }) => id === run.id)?.suggestions.length
            }
          />
        ))}
      </div>
    </>
  );
}

interface FilterProps {
  readonly label: string;
  readonly options: readonly { readonly value: string; readonly text: string }[];
  readonly value: string;
  readonly onChange: (value: string) => void;
}

function Filter({ label, options, value, onChange }: FilterProps) {
  const styles = useStyles();
  return (
    <Dropdown
      className={styles.dropdown}
      size="small"
      aria-label={label}
      // The chosen agent or run may have nothing left to review.
      value={options.find((option) => option.value === value)?.text ?? label}
      selectedOptions={[value]}
      onOptionSelect={(_, { optionValue }) => {
        if (optionValue) {
          onChange(optionValue);
        }
      }}
    >
      {options.map((option) => (
        <Option key={option.value} value={option.value}>
          {option.text}
        </Option>
      ))}
    </Dropdown>
  );
}

interface RunSectionProps {
  readonly run: Run;
  /** False when a filter hides a part of the run; "accept all" would then do more than it seems. */
  readonly isComplete: boolean;
}

function RunSection({ run: { id, name, suggestions }, isComplete }: RunSectionProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  return (
    <section className={styles.run} aria-label={name}>
      <div className={styles.runHeader}>
        <Caption1 className={styles.runName}>{name}</Caption1>
        {canEdit && isComplete && id !== null && suggestions.length > 1 && (
          <AcceptOrReject
            acceptLabel={strings.suggestions.acceptRun}
            rejectLabel={strings.suggestions.rejectRun}
            onAccept={() => {
              actions.submit({ kind: 'AcceptRun', runId: id });
            }}
            onReject={() => {
              actions.submit({ kind: 'RejectRun', runId: id });
            }}
          />
        )}
      </div>
      <ul className={styles.items}>
        {suggestions.map((suggestion) => (
          <SuggestionItem key={suggestion.id} suggestion={suggestion} />
        ))}
      </ul>
    </section>
  );
}

function SuggestionItem({ suggestion }: { readonly suggestion: Suggestion }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const canEdit = useCanEdit();
  const { id, agent, nodeType, kind, title, detail, nodeIds } = suggestion;
  const look = nodeType && nodeLook[nodeType];
  const Icon = look?.icon ?? (kind === 'link' ? LinkRegular : EditRegular);
  const target = nodeIds[0];

  return (
    <li
      className={styles.item}
      onMouseEnter={() => {
        actions.highlight(nodeIds);
      }}
      onMouseLeave={() => {
        actions.highlight([]);
      }}
    >
      <ActorAvatar actor={agent} size={24} />
      <button
        type="button"
        className={styles.text}
        title={strings.suggestions.show}
        onClick={() => {
          if (target !== undefined) {
            actions.reveal(target);
          }
        }}
      >
        <Text>
          <Icon className={styles.icon} style={{ color: look?.color }} aria-hidden />
          {title}
        </Text>
        {detail && <Caption1 className={styles.detail}>{detail}</Caption1>}
      </button>
      {canEdit && (
        <AcceptOrReject
          acceptLabel={strings.canvas.accept}
          rejectLabel={strings.canvas.reject}
          onAccept={() => {
            actions.highlight([]);
            actions.accept(id);
          }}
          onReject={() => {
            actions.highlight([]);
            actions.reject(id);
          }}
        />
      )}
    </li>
  );
}

interface AcceptOrRejectProps {
  readonly acceptLabel: string;
  readonly rejectLabel: string;
  readonly onAccept: () => void;
  readonly onReject: () => void;
}

function AcceptOrReject({ acceptLabel, rejectLabel, onAccept, onReject }: AcceptOrRejectProps) {
  const styles = useStyles();
  return (
    <span className={styles.buttons}>
      <Tooltip content={acceptLabel} relationship="label">
        <Button appearance="subtle" size="small" icon={<CheckmarkRegular />} onClick={onAccept} />
      </Tooltip>
      <Tooltip content={rejectLabel} relationship="label">
        <Button appearance="subtle" size="small" icon={<DismissRegular />} onClick={onReject} />
      </Tooltip>
    </span>
  );
}
