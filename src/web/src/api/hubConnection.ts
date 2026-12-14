import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import { messageOf, OfflineError } from '../map/mapStore';
import type { ChatMessage, JoinedMap, TeamRun } from '../map/types';
import type { MapConnection, MapEvents } from './backend';
import type { GetToken } from './httpApi';

/** Only the person can solve this, by signing in again. */
export class SignInNeededError extends Error {}

const retryDelays = [0, 1_000, 2_000, 5_000, 10_000, 20_000] as const;
const maxRefusals = 3;

/**
 * A SignalR connection that stays on one map. The server closes it when the token expires, and then
 * the automatic reconnect of SignalR does not work, so every lost connection is replaced here.
 */
export function createHubConnection(
  mapId: string,
  events: MapEvents,
  getToken: GetToken,
  baseUrl = '',
): MapConnection {
  let signInNeeded = false;
  const hub = new HubConnectionBuilder()
    .withUrl(`${baseUrl}/hubs/map`, {
      accessTokenFactory: async () => {
        try {
          return await getToken();
        } catch (error) {
          signInNeeded = error instanceof SignInNeededError;
          throw error;
        }
      },
    })
    .configureLogging(LogLevel.None)
    .build();

  hub.on('OperationApplied', events.onOperation);
  hub.on('OperationRejected', events.onRejected);
  hub.on('ChatMessagePosted', events.onMessage);
  hub.on('ChatMessageDelta', events.onMessageDelta);
  hub.on('PresenceChanged', events.onPresence);
  hub.on('DocumentStatusChanged', events.onDocument);
  hub.on('TeamStatusChanged', events.onTeam);
  hub.on('MapSettingsChanged', events.onSettings);
  hub.on('RunStatusChanged', events.onRun);
  hub.on('UsageUpdated', events.onUsage);

  /** Changes with every start and stop, so that an attempt of an earlier start knows that it is over. */
  let run = 0;
  let isRunning = false;
  let stopping = Promise.resolve();

  hub.onclose(() => {
    if (isRunning) {
      events.onStatus('reconnecting');
      void connect(run);
    }
  });

  async function connect(currentRun: number): Promise<void> {
    const isCurrent = () => currentRun === run;
    let refusals = 0;
    for (let attempt = 0; isCurrent(); attempt++) {
      await wait(retryDelays[Math.min(attempt, retryDelays.length - 1)] ?? 0);
      try {
        if (hub.state === HubConnectionState.Disconnected && isCurrent()) {
          signInNeeded = false;
          await hub.start();
        }
        if (!isCurrent()) {
          return;
        }
        const joined = await hub.invoke<JoinedMap>('JoinMap', mapId);
        if (isCurrent()) {
          events.onStatus('connected');
          events.onJoined(joined);
        }
        return;
      } catch {
        if (!isCurrent()) {
          return;
        }
        if (signInNeeded) {
          events.onStatus('signedOut');
          return;
        }
        // Still connected means that the server refused: no access, or too many requests.
        refusals += hub.state === HubConnectionState.Connected ? 1 : 0;
        if (refusals >= maxRefusals) {
          events.onStatus('refused');
          return;
        }
      }
    }
  }

  async function invoke<T>(method: string, ...args: unknown[]): Promise<T> {
    try {
      return await hub.invoke<T>(method, ...args);
    } catch (error) {
      if (hub.state !== HubConnectionState.Connected) {
        throw new OfflineError();
      }
      // "An unexpected error occurred invoking '...' on the server. HubException: <our text>"
      throw new Error(messageOf(error).split('HubException: ').at(-1), { cause: error });
    }
  }

  return {
    start: () => {
      run += 1;
      isRunning = true;
      const currentRun = run;
      events.onStatus('connecting');
      void stopping.then(() => connect(currentRun));
    },
    stop: () => {
      run += 1;
      isRunning = false;
      stopping = hub.stop();
    },
    submit: (clientOpId, baseVersion, payload) =>
      invoke('SubmitOperation', mapId, clientOpId, baseVersion, payload),
    sendMessage: (message) => invoke<ChatMessage>('SendChatMessage', mapId, message),
    sendTyping: (isTyping) => {
      // Not worth telling anybody when it fails.
      hub.send('Typing', mapId, isTyping).catch(() => undefined);
    },
    startRun: (newRun) => invoke<TeamRun>('StartRun', mapId, newRun),
    stopRun: () => invoke('StopRun', mapId),
  };
}

function wait(milliseconds: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}
