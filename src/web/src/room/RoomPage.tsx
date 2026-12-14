import { Button } from '@fluentui/react-components';
import { useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useNavigate, useParams } from 'react-router';
import { AgentsContext } from '../agents/agents';
import { useBackend } from '../api/backend';
import { ApiError } from '../api/httpApi';
import { SignInNeededError } from '../api/hubConnection';
import { Splash } from '../common/Splash';
import type { MapInfo } from '../map/types';
import { strings } from '../strings';
import { useIsWide } from '../theme/useSystemTheme';
import { Room } from './Room';
import { RoomContext } from './RoomContext';
import { createRoomSession } from './session';

export function RoomPage() {
  const { mapId = '' } = useParams();
  const { api, signIn } = useBackend();
  const navigate = useNavigate();
  const {
    data: info,
    error,
    refetch,
  } = useQuery({ queryKey: ['map', mapId], queryFn: () => api.getMap(mapId) });

  // Known from before, so there is no need to wait. Being offline for a moment is no problem then.
  if (info) {
    return <OpenRoom key={info.id} info={info} />;
  }
  if (!error) {
    return <Splash text={strings.common.loading} />;
  }

  const isSignedOut = error instanceof SignInNeededError;
  const isGone = error instanceof ApiError && error.status < 500;
  return (
    <Splash
      text={
        isSignedOut
          ? strings.signIn.expired
          : isGone
            ? strings.room.notFound
            : strings.room.loadFailed
      }
    >
      <Button
        appearance="primary"
        onClick={() => {
          if (isSignedOut) {
            signIn();
          } else if (isGone) {
            void navigate('/');
          } else {
            void refetch();
          }
        }}
      >
        {isSignedOut ? strings.signIn.signIn : isGone ? strings.room.back : strings.common.tryAgain}
      </Button>
    </Splash>
  );
}

function OpenRoom({ info }: { readonly info: MapInfo }) {
  const backend = useBackend();
  const isWide = useIsWide();
  // Without an answer the room works too: then there is nobody to ask.
  const { data: agents = [] } = useQuery({
    queryKey: ['agents'],
    queryFn: backend.api.listAgents,
    staleTime: Infinity,
  });
  // One session for as long as the room is open.
  const [session] = useState(() => createRoomSession(backend, info, isWide));

  useEffect(() => {
    session.start();
    return session.stop;
  }, [session]);

  return (
    <AgentsContext value={agents}>
      <RoomContext value={session}>
        <Room />
      </RoomContext>
    </AgentsContext>
  );
}
