import { describe, expect, it } from 'vitest';
import type { Presence } from '../map/types';
import { openTestRoom, settings } from '../test/testRoom';

const person = (userId: string, isOnline = true): Presence => ({
  mapId: 'map',
  presenceId: `presence of ${userId}`,
  userId,
  displayName: userId,
  isOnline,
  isTyping: false,
});

describe('who is here', () => {
  it('follows people who come and go', async () => {
    const { room, events } = await openTestRoom();

    events().onPresence(person('bob'));
    events().onPresence(person('carol'));
    events().onPresence(person('bob', false));

    expect(room.live.getState().others).toEqual([person('carol')]);
  });

  it('keeps news that arrives before the answer about who was there', async () => {
    const { room, events } = await openTestRoom();

    events().onStatus('reconnecting');
    events().onPresence(person('carol'));
    events().onPresence(person('bob', false));
    events().onStatus('connected');
    events().onJoined({
      mapId: 'map',
      version: 0,
      myRole: 'Owner',
      presenceId: 'me',
      present: [person('bob')],
      writing: null,
      team: { activity: 'Idle', speaker: null, next: [], hasNothingToAdd: false },
      settings,
      usage: { mapId: 'map', mapCost: 0, currency: 'EUR' },
      run: null,
    });

    expect(room.live.getState().others).toEqual([person('carol')]);
  });
});
