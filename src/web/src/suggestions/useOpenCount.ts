import { useMapStore } from '../room/RoomContext';
import { openSuggestions } from './suggestions';

/** How many suggestions of a run still wait for a decision. */
export function useOpenCount(runId: string | null): number {
  return useMapStore(({ view }) =>
    view && runId !== null
      ? openSuggestions(view).filter((suggestion) => suggestion.runId === runId).length
      : 0,
  );
}
