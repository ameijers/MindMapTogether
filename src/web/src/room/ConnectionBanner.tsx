import { Button, MessageBar, MessageBarActions, MessageBarBody } from '@fluentui/react-components';
import { useBackend } from '../api/backend';
import { strings } from '../strings';
import { useLive, useMapStore } from './RoomContext';

/** Only there when something is wrong with the connection. */
export function ConnectionBanner() {
  const { signIn } = useBackend();
  const status = useLive((live) => live.status);
  const isBehind = useMapStore((state) => state.isBehind);

  if (status === 'signedOut' || status === 'refused') {
    return (
      <MessageBar intent="error" shape="square">
        <MessageBarBody>{strings.room.status[status]}</MessageBarBody>
        {status === 'signedOut' && (
          <MessageBarActions>
            <Button onClick={signIn}>{strings.signIn.signIn}</Button>
          </MessageBarActions>
        )}
      </MessageBar>
    );
  }
  if (status === 'reconnecting' || isBehind) {
    return (
      <MessageBar intent="warning" shape="square">
        <MessageBarBody>
          {strings.room.status[status === 'reconnecting' ? 'reconnecting' : 'behind']}
        </MessageBarBody>
      </MessageBar>
    );
  }
  return null;
}
