import { createContext, use } from 'react';
import { useStore } from 'zustand';
import type { ChatStoreState } from '../chat/chatStore';
import type { MapStoreState } from '../map/mapStore';
import type { MapState } from '../map/state';
import type { LiveState, RoomSession } from './session';
import { isPresenting, type UiState } from './uiStore';

export const RoomContext = createContext<RoomSession | null>(null);

export function useRoom(): RoomSession {
  const room = use(RoomContext);
  if (!room) {
    throw new Error('There is no RoomContext around this component.');
  }
  return room;
}

export function useUi<T>(selector: (state: UiState) => T): T {
  return useStore(useRoom().ui, selector);
}

export function useLive<T>(selector: (state: LiveState) => T): T {
  return useStore(useRoom().live, selector);
}

export function useChat<T>(selector: (state: ChatStoreState) => T): T {
  return useStore(useRoom().chat, selector);
}

export function useMapStore<T>(selector: (state: MapStoreState) => T): T {
  return useStore(useRoom().map, selector);
}

/** The map as it is shown now. Only for components below the place where loading is handled. */
export function useMapState(): MapState {
  const view = useMapStore((state) => state.view);
  if (!view) {
    throw new Error('The map has not been loaded yet.');
  }
  return view;
}

/** Whether this person can change the map now. Not while the map is presented. */
export function useCanEdit(): boolean {
  const isViewer = useLive((state) => state.role === 'Viewer');
  const presenting = useUi(isPresenting);
  return !isViewer && !presenting;
}
