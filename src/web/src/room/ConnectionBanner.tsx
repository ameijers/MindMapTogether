import { Button, MessageBar, MessageBarActions, MessageBarBody } from '@fluentui/react-components';
import { useEffect, useState } from 'react';
import { useBackend } from '../api/backend';
import { strings } from '../strings';
import { useLive, useMapStore } from './RoomContext';

/** How long "Connected again" stays, in milliseconds. */
export const backAgainTime = 4000;

type Problem = 'signedOut' | 'refused' | 'reconnecting' | 'behind';

/**
 * Only there when something is wrong with the connection, and shortly after it is right again. A
 * message bar is read out when it appears, so each message is a new one.
 */
export function ConnectionBanner() {
  const { signIn } = useBackend();
  const status = useLive((live) => live.status);
  const isBehind = useMapStore((state) => state.isBehind);
  const problem: Problem | null =
    status === 'signedOut' || status === 'refused' || status === 'reconnecting'
      ? status
      : isBehind
        ? 'behind'
        : null;
  const [hadProblem, setHadProblem] = useState(false);
  const [isBack, setIsBack] = useState(false);

  // Adjusting state while rendering, as React advises for state that follows a prop.
  if (problem && !hadProblem) {
    setHadProblem(true);
    setIsBack(false);
  } else if (!problem && hadProblem) {
    setHadProblem(false);
    setIsBack(true);
  }

  useEffect(() => {
    if (!isBack) {
      return;
    }
    const timer = setTimeout(() => {
      setIsBack(false);
    }, backAgainTime);
    return () => {
      clearTimeout(timer);
    };
  }, [isBack]);

  if (problem === 'signedOut' || problem === 'refused') {
    return (
      <MessageBar key={problem} intent="error" shape="square">
        <MessageBarBody>{strings.room.status[problem]}</MessageBarBody>
        {problem === 'signedOut' && (
          <MessageBarActions>
            <Button onClick={signIn}>{strings.signIn.signIn}</Button>
          </MessageBarActions>
        )}
      </MessageBar>
    );
  }
  if (problem) {
    return (
      <MessageBar key={problem} intent="warning" shape="square">
        <MessageBarBody>{strings.room.status[problem]}</MessageBarBody>
      </MessageBar>
    );
  }
  if (isBack) {
    return (
      <MessageBar key="back" intent="success" shape="square" politeness="polite">
        <MessageBarBody>{strings.room.status.back}</MessageBarBody>
      </MessageBar>
    );
  }
  return null;
}
