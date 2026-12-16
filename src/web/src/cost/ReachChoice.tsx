import { Caption1, makeStyles, Radio, RadioGroup, Text, tokens } from '@fluentui/react-components';
import { useMutation } from '@tanstack/react-query';
import { useBackend } from '../api/backend';
import { explain } from '../documents/documents';
import { agentReaches, type AgentReach } from '../map/types';
import { useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const useStyles = makeStyles({
  section: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
  },
  label: {
    display: 'flex',
    flexDirection: 'column',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
});

/** How far the agents go on this map. The owner chooses; everybody sees the choice. */
export function ReachChoice() {
  const styles = useStyles();
  const { api } = useBackend();
  const { info, live } = useRoom();
  const reach = useLive((state) => state.settings.reach ?? 'Thorough');
  const isOwner = useLive((state) => state.role === 'Owner');
  const { mutate, isPending, error } = useMutation({
    mutationFn: (next: AgentReach) => api.updateSettings(info.id, { reach: next }),
    onSuccess: (_, next) => {
      live.setState(({ settings }) => ({ settings: { ...settings, reach: next } }));
    },
  });

  if (!isOwner) {
    const { name, description } = strings.cost.reach.choices[reach];
    return (
      <div className={styles.section}>
        <Text weight="semibold">{strings.cost.reach.title}</Text>
        <Text>
          {name}: {description}
        </Text>
        <Caption1 className={styles.muted}>{strings.cost.reach.onlyOwner}</Caption1>
      </div>
    );
  }

  return (
    <div className={styles.section}>
      <Text weight="semibold" id="reach-title">
        {strings.cost.reach.title}
      </Text>
      <RadioGroup
        aria-labelledby="reach-title"
        value={reach}
        disabled={isPending}
        onChange={(_, { value }) => {
          const next = agentReaches.find((item) => item === value);
          if (next && next !== reach) {
            mutate(next);
          }
        }}
      >
        {agentReaches.map((item) => {
          const { name, description } = strings.cost.reach.choices[item];
          return (
            <Radio
              key={item}
              value={item}
              label={
                <span className={styles.label}>
                  <span>{name}</span>
                  <Caption1 className={styles.muted}>{description}</Caption1>
                </span>
              }
            />
          );
        })}
      </RadioGroup>
      <Caption1 className={styles.muted}>{strings.cost.reach.hint}</Caption1>
      {error && (
        <Caption1 className={styles.error} role="alert">
          {explain(error)}
        </Caption1>
      )}
    </div>
  );
}
