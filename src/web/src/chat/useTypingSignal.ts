import { useCallback, useEffect, useRef } from 'react';
import { useRoom } from '../room/RoomContext';

/** Say it again now and then, for people who have opened the map in the meantime. */
const repeatAfter = 10_000;
const stopAfter = 4_000;

/** Tells the others that somebody is typing, until they stop for a while. */
export function useTypingSignal(): (isTyping: boolean) => void {
  const { setTyping } = useRoom();
  const signalledAt = useRef(0);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);

  const stop = useCallback(() => {
    clearTimeout(timer.current);
    if (signalledAt.current > 0) {
      signalledAt.current = 0;
      setTyping(false);
    }
  }, [setTyping]);

  useEffect(() => stop, [stop]);

  return useCallback(
    (isTyping: boolean) => {
      if (!isTyping) {
        stop();
        return;
      }
      if (Date.now() - signalledAt.current > repeatAfter) {
        signalledAt.current = Date.now();
        setTyping(true);
      }
      clearTimeout(timer.current);
      timer.current = setTimeout(stop, stopAfter);
    },
    [setTyping, stop],
  );
}
