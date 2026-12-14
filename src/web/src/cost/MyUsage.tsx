import { Caption1, makeStyles, ProgressBar, tokens } from '@fluentui/react-components';
import { useQuery } from '@tanstack/react-query';
import { useBackend } from '../api/backend';
import { money } from '../common/money';
import { strings } from '../strings';
import { budgetState } from './overview';

const useStyles = makeStyles({
  box: {
    alignSelf: 'flex-start',
    width: '280px',
    maxWidth: '100%',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
    color: tokens.colorNeutralForeground2,
  },
});

/** What the agents did for this person, on all maps together. Nobody else can see it. */
export function MyUsage() {
  const styles = useStyles();
  const { api } = useBackend();
  const { data } = useQuery({
    queryKey: ['my-usage'],
    queryFn: () => api.getMyUsage(),
    // Somebody who comes back from a map wants to see what it has cost.
    staleTime: 0,
  });
  // The maps are what people come for, so a problem here is not worth a message.
  if (!data) {
    return null;
  }
  const { total, budget, currency } = data;
  const state = budgetState(total, budget);
  return (
    <section className={styles.box} aria-label={strings.cost.mine}>
      <Caption1>
        {strings.cost.mine}:{' '}
        {strings.cost.ofBudget(money(total, currency), money(budget, currency))}
      </Caption1>
      <ProgressBar
        aria-label={strings.cost.mine}
        value={budget > 0 ? Math.min(total / budget, 1) : 1}
        color={state === 'fine' ? 'brand' : state === 'used' ? 'error' : 'warning'}
      />
      {state === 'used' && <Caption1>{strings.cost.mineUsed}</Caption1>}
    </section>
  );
}
