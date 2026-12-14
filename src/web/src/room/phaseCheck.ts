import { childrenOf, openChanges, activeLinks, type MapState } from '../map/state';
import { phases, type MapNode, type Phase } from '../map/types';
import { strings } from '../strings';

/** Something that is usually there at the end of a phase. It never stops anybody. */
export interface PhaseCheck {
  readonly text: string;
  readonly isDone: boolean;
}

const minBranches = 3;
const text = strings.phaseCheck;

export function nextPhase(phase: Phase): Phase | null {
  return phases[phases.indexOf(phase) + 1] ?? null;
}

/** What is done and what is still open in the phase where the map is now. */
export function checkPhase(state: MapState, openQuestions: number): readonly PhaseCheck[] {
  const suggestions = countSuggestions(state);
  return [
    ...checksOf(state),
    { text: text.questions(openQuestions), isDone: openQuestions === 0 },
    { text: text.suggestions(suggestions), isDone: suggestions === 0 },
  ];
}

function checksOf(state: MapState): readonly PhaseCheck[] {
  const branches = acceptedBelow(state, state.rootNodeId);
  const nodes = Object.values(state.nodes).filter(
    (node) => node.status === 'Accepted' && !node.isDeleted,
  );
  switch (state.phase) {
    case 'Seed':
      return [{ text: text.branches(branches.length), isDone: branches.length >= minBranches }];
    case 'Diverge': {
      const empty = branches.filter((branch) => acceptedBelow(state, branch.id).length === 0);
      return [
        {
          text: text.ideas(empty.map((branch) => branch.label)),
          isDone: branches.length > 0 && empty.length === 0,
        },
      ];
    }
    case 'Ground': {
      const count = nodes.filter((node) => node.sources.length > 0).length;
      return [{ text: text.evidence(count), isDone: count > 0 }];
    }
    case 'Challenge': {
      const count = nodes.filter((node) => node.type === 'Risk').length;
      return [{ text: text.risks(count), isDone: count > 0 }];
    }
    case 'Converge': {
      const count = nodes.filter((node) => node.priority !== null).length;
      return [{ text: text.priorities(count), isDone: count > 0 }];
    }
    case 'Shape': {
      const steps = state.outcome.nextSteps;
      const incomplete = steps.filter((step) => !step.owner || !step.dueDate).length;
      return [
        { text: text.nextSteps(steps.length), isDone: steps.length > 0 },
        { text: text.owners(incomplete), isDone: steps.length > 0 && incomplete === 0 },
      ];
    }
  }
}

const acceptedBelow = (state: MapState, id: string): readonly MapNode[] =>
  childrenOf(state, id).filter((node) => node.status === 'Accepted');

/** Without the advice to go to another phase: that is what this is about. */
function countSuggestions(state: MapState): number {
  return (
    Object.values(state.nodes).filter((node) => node.status === 'Proposed' && !node.isDeleted)
      .length +
    activeLinks(state).filter((link) => link.status === 'Proposed').length +
    openChanges(state).filter((change) => change.payload.kind !== 'SetPhase').length
  );
}
