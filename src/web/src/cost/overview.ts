import type { AgentInfo } from '../agents/agents';
import type { CostItem } from '../map/types';
import { strings } from '../strings';

/** From here on, people should know that the budget is nearly used up. */
const warnFrom = 0.8;

export type BudgetState = 'fine' | 'nearlyUsed' | 'used';

export function budgetState(cost: number, budget: number): BudgetState {
  return cost >= budget ? 'used' : cost >= budget * warnFrom ? 'nearlyUsed' : 'fine';
}

export interface CostRow {
  readonly name: string;
  readonly cost: number;
}

/** Adds up what belongs to the same agent or service. The most expensive comes first. */
export function sumBy(
  items: readonly CostItem[],
  key: 'agent' | 'service',
  agents: readonly AgentInfo[],
): readonly CostRow[] {
  const sums = new Map<string, number>();
  for (const item of items) {
    const name =
      key === 'service'
        ? (services.get(item.service) ?? item.service)
        : item.agent === 'documents'
          ? strings.cost.documents
          : (agents.find(({ id }) => id === item.agent)?.name ?? item.agent);
    sums.set(name, (sums.get(name) ?? 0) + item.cost);
  }
  return [...sums]
    .map(([name, cost]) => ({ name, cost }))
    .sort((left, right) => right.cost - left.cost);
}

/** The deployments and services that the server has a price for. */
const services = new Map<string, string>(Object.entries(strings.cost.services));
