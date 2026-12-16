import {
  Badge,
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Dropdown,
  makeStyles,
  Option,
  Text,
  tokens,
} from '@fluentui/react-components';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useChoosableAgents, type AgentInfo } from '../agents/agents';
import { useBackend } from '../api/backend';
import { explain } from '../documents/documents';
import { thinkingLevels, type AgentModelChoice, type ThinkingLevel } from '../map/types';
import { useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  content: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
  },
  grid: {
    display: 'grid',
    gridTemplateColumns: 'minmax(0, 1fr) minmax(0, 1.4fr) minmax(0, 1fr)',
    columnGap: tokens.spacingHorizontalM,
    rowGap: tokens.spacingVerticalS,
    alignItems: 'center',
  },
  name: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'flex-start',
    rowGap: tokens.spacingVerticalXXS,
  },
  dropdown: {
    minWidth: 0,
    width: '100%',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
});

type Choices = Readonly<Record<string, AgentModelChoice>>;

function defaultOf(agent: AgentInfo): AgentModelChoice {
  return {
    agentId: agent.id,
    deployment: agent.model ?? '',
    thinking: agent.thinking ?? 'Low',
  };
}

function isDefault(agent: AgentInfo, choice: AgentModelChoice): boolean {
  const standard = defaultOf(agent);
  return choice.deployment === standard.deployment && choice.thinking === standard.thinking;
}

function modelName(deployment: string): string {
  return (strings.cost.services as Readonly<Record<string, string>>)[deployment] ?? deployment;
}

interface Props {
  readonly open: boolean;
  readonly onClose: () => void;
}

/** The owner chooses per agent the model and how much it thinks, for this map only. */
export function AgentModelsDialog({ open, onClose }: Props) {
  return (
    <Dialog
      open={open}
      onOpenChange={(_, data) => {
        if (!data.open) {
          onClose();
        }
      }}
    >
      <DialogSurface>{open && <ModelsForm onClose={onClose} />}</DialogSurface>
    </Dialog>
  );
}

function ModelsForm({ onClose }: { readonly onClose: () => void }) {
  const styles = useStyles();
  const { api } = useBackend();
  const { info, live } = useRoom();
  const agents = useChoosableAgents();
  const chosen = useLive((state) => state.settings.agentModels);
  const [choices, setChoices] = useState<Choices>(() =>
    Object.fromEntries(
      agents.map((agent) => [
        agent.id,
        chosen?.find((choice) => choice.agentId === agent.id) ?? defaultOf(agent),
      ]),
    ),
  );
  const { mutate, isPending, error } = useMutation({
    mutationFn: (next: readonly AgentModelChoice[]) =>
      api.updateSettings(info.id, { agentModels: next }),
    onSuccess: (_, next) => {
      live.setState(({ settings }) => ({ settings: { ...settings, agentModels: next } }));
      onClose();
    },
  });

  const change = (agentId: string, part: Partial<AgentModelChoice>) => {
    setChoices((current) => {
      const choice = current[agentId];
      return choice ? { ...current, [agentId]: { ...choice, ...part } } : current;
    });
  };

  const changed = agents.flatMap((agent) => {
    const choice = choices[agent.id];
    return choice && !isDefault(agent, choice) ? [choice] : [];
  });

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        mutate(changed);
      }}
    >
      <DialogBody>
        <DialogTitle>{strings.cost.models.title}</DialogTitle>
        <DialogContent className={styles.content}>
          <Text>{strings.cost.models.intro}</Text>
          <div className={styles.grid}>
            <Caption1 className={styles.muted}>{strings.cost.models.agent}</Caption1>
            <Caption1 className={styles.muted}>{strings.cost.models.model}</Caption1>
            <Caption1 className={styles.muted}>{strings.cost.models.thinking}</Caption1>
            {agents.map((agent) => {
              const choice = choices[agent.id] ?? defaultOf(agent);
              return (
                <AgentRow
                  key={agent.id}
                  agent={agent}
                  choice={choice}
                  disabled={isPending}
                  onModel={(deployment) => {
                    change(agent.id, { deployment });
                  }}
                  onThinking={(thinking) => {
                    change(agent.id, { thinking });
                  }}
                />
              );
            })}
          </div>
          <Caption1 className={styles.muted}>{strings.cost.models.hint}</Caption1>
          {error && (
            <Caption1 className={styles.error} role="alert">
              {explain(error)}
            </Caption1>
          )}
        </DialogContent>
        <DialogActions position="start">
          <Button
            appearance="subtle"
            disabled={isPending || changed.length === 0}
            onClick={() => {
              setChoices(Object.fromEntries(agents.map((agent) => [agent.id, defaultOf(agent)])));
            }}
          >
            {strings.cost.models.reset}
          </Button>
        </DialogActions>
        <DialogActions position="end">
          <Button disabled={isPending} onClick={onClose}>
            {strings.cost.models.cancel}
          </Button>
          <Button type="submit" appearance="primary" disabled={isPending}>
            {strings.cost.models.save}
          </Button>
        </DialogActions>
      </DialogBody>
    </form>
  );
}

interface RowProps {
  readonly agent: AgentInfo;
  readonly choice: AgentModelChoice;
  readonly disabled: boolean;
  readonly onModel: (deployment: string) => void;
  readonly onThinking: (thinking: ThinkingLevel) => void;
}

function AgentRow({ agent, choice, disabled, onModel, onThinking }: RowProps) {
  const styles = useStyles();
  return (
    <>
      <span className={styles.name}>
        <Text>{agent.name}</Text>
        {!isDefault(agent, choice) && (
          <Badge appearance="tint" size="small">
            {strings.cost.models.changed}
          </Badge>
        )}
      </span>
      <Dropdown
        className={styles.dropdown}
        aria-label={strings.cost.models.modelOf(agent.name)}
        value={modelName(choice.deployment)}
        selectedOptions={[choice.deployment]}
        disabled={disabled}
        onOptionSelect={(_, { optionValue }) => {
          if (optionValue) {
            onModel(optionValue);
          }
        }}
      >
        {(agent.models ?? []).map((model) => (
          <Option key={model} value={model}>
            {modelName(model)}
          </Option>
        ))}
      </Dropdown>
      <Dropdown
        className={styles.dropdown}
        aria-label={strings.cost.models.thinkingOf(agent.name)}
        value={strings.cost.models.levels[choice.thinking]}
        selectedOptions={[choice.thinking]}
        disabled={disabled}
        onOptionSelect={(_, { optionValue }) => {
          const level = thinkingLevels.find((item) => item === optionValue);
          if (level) {
            onThinking(level);
          }
        }}
      >
        {thinkingLevels.map((level) => (
          <Option key={level} value={level}>
            {strings.cost.models.levels[level]}
          </Option>
        ))}
      </Dropdown>
    </>
  );
}
