import {
  Button,
  Caption1,
  Caption1Strong,
  Link,
  makeStyles,
  mergeClasses,
  Popover,
  PopoverSurface,
  PopoverTrigger,
  ProgressBar,
  Spinner,
  Text,
  tokens,
} from '@fluentui/react-components';
import { BrainCircuitRegular, MoneyRegular } from '@fluentui/react-icons';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { useAgents, useChoosableAgents } from '../agents/agents';
import { useBackend } from '../api/backend';
import { money } from '../common/money';
import { explain } from '../documents/documents';
import { useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { AgentModelsDialog } from './AgentModelsDialog';
import { BudgetForm } from './BudgetForm';
import { ReachChoice } from './ReachChoice';
import { budgetState, sumBy, type CostRow } from './overview';

const useStyles = makeStyles({
  // On a phone the amount says enough, and the top bar needs the room.
  icon: {
    '@media (max-width: 480px)': { display: 'none' },
  },
  nearlyUsed: {
    color: tokens.colorPaletteDarkOrangeForeground1,
  },
  used: {
    color: tokens.colorPaletteRedForeground1,
  },
  surface: {
    width: '300px',
    maxHeight: 'calc(100vh - 100px)',
    overflowY: 'auto',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
  },
  section: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  rows: {
    margin: 0,
    display: 'grid',
    gridTemplateColumns: '1fr auto',
    columnGap: tokens.spacingHorizontalM,
    rowGap: tokens.spacingVerticalXXS,
    fontSize: tokens.fontSizeBase200,
    lineHeight: tokens.lineHeightBase200,
    '& dd': { margin: 0, textAlign: 'right', fontVariantNumeric: 'tabular-nums' },
  },
});

/** What the agents have cost on this map. */
export function CostMeter() {
  const styles = useStyles();
  const usage = useLive((live) => live.usage);
  const budget = useLive((live) => live.settings.mapBudget);
  const [isOpen, setIsOpen] = useState(false);
  const [isModelsOpen, setIsModelsOpen] = useState(false);
  if (!usage) {
    return null;
  }

  const state = budgetState(usage.mapCost, budget);
  const amount = money(usage.mapCost, usage.currency);
  return (
    <>
      <Popover
        open={isOpen}
        trapFocus
        onOpenChange={(_, { open }) => {
          setIsOpen(open);
        }}
      >
        <PopoverTrigger disableButtonEnhancement>
          <Button
            appearance="subtle"
            icon={{ children: <MoneyRegular />, className: styles.icon }}
            className={mergeClasses(state !== 'fine' && styles[state])}
            aria-label={strings.cost.button(amount, strings.cost.states[state])}
          >
            {amount}
          </Button>
        </PopoverTrigger>
        <PopoverSurface className={styles.surface} aria-label={strings.cost.title}>
          <Overview
            cost={usage.mapCost}
            currency={usage.currency}
            onClose={() => {
              setIsOpen(false);
            }}
            onOpenModels={() => {
              setIsOpen(false);
              setIsModelsOpen(true);
            }}
          />
        </PopoverSurface>
      </Popover>
      <AgentModelsDialog
        open={isModelsOpen}
        onClose={() => {
          setIsModelsOpen(false);
        }}
      />
    </>
  );
}

interface OverviewProps {
  readonly cost: number;
  readonly currency: string;
  readonly onClose: () => void;
  readonly onOpenModels: () => void;
}

function Overview({ cost, currency, onClose, onOpenModels }: OverviewProps) {
  const styles = useStyles();
  const { info, actions } = useRoom();
  const { api } = useBackend();
  const agents = useAgents();
  const canChooseModels = useChoosableAgents().length > 0;
  const isOwner = useLive((live) => live.role === 'Owner');
  const budget = useLive((live) => live.settings.mapBudget);
  const state = budgetState(cost, budget);
  const { data, error } = useQuery({
    queryKey: ['usage', info.id, cost],
    queryFn: () => api.getMapUsage(info.id),
    placeholderData: keepPreviousData,
  });

  return (
    <>
      <div className={styles.section}>
        <Text weight="semibold">{strings.cost.title}</Text>
        <Text>{strings.cost.ofBudget(money(cost, currency), money(budget, currency))}</Text>
        <ProgressBar
          aria-label={strings.cost.title}
          value={budget > 0 ? Math.min(cost / budget, 1) : 1}
          thickness="large"
          color={state === 'fine' ? 'brand' : state === 'used' ? 'error' : 'warning'}
        />
        {state !== 'fine' && (
          <Caption1 className={styles[state]}>{strings.cost.states[state]}</Caption1>
        )}
      </div>
      {error ? (
        <Caption1 className={styles.used} role="alert">
          {explain(error)}
        </Caption1>
      ) : data ? (
        data.items.length > 0 && (
          <>
            <Split
              title={strings.cost.byAgent}
              rows={sumBy(data.items, 'agent', agents)}
              currency={currency}
            />
            <Split
              title={strings.cost.byService}
              rows={sumBy(data.items, 'service', agents)}
              currency={currency}
            />
          </>
        )
      ) : (
        <Spinner size="tiny" aria-label={strings.common.loading} />
      )}
      <Caption1 className={styles.muted}>
        {strings.cost.estimated}{' '}
        <Link
          as="button"
          inline
          onClick={() => {
            onClose();
            actions.showTab('activity');
          }}
        >
          {strings.cost.perRun}
        </Link>
      </Caption1>
      <ReachChoice />
      {canChooseModels &&
        (isOwner ? (
          <Button size="small" icon={<BrainCircuitRegular />} onClick={onOpenModels}>
            {strings.cost.models.open}
          </Button>
        ) : (
          <Caption1 className={styles.muted}>{strings.cost.models.onlyOwner}</Caption1>
        ))}
      {isOwner ? (
        <BudgetForm currency={currency} />
      ) : (
        <Caption1 className={styles.muted}>{strings.cost.onlyOwner}</Caption1>
      )}
    </>
  );
}

interface SplitProps {
  readonly title: string;
  readonly rows: readonly CostRow[];
  readonly currency: string;
}

function Split({ title, rows, currency }: SplitProps) {
  const styles = useStyles();
  return (
    <section className={styles.section} aria-label={title}>
      <Caption1Strong>{title}</Caption1Strong>
      <dl className={styles.rows}>
        {rows.map((row) => (
          <div key={row.name} style={{ display: 'contents' }}>
            <dt>{row.name}</dt>
            <dd>{money(row.cost, currency)}</dd>
          </div>
        ))}
      </dl>
    </section>
  );
}
