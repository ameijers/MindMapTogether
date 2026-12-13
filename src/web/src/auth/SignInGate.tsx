import type { IPublicClientApplication } from '@azure/msal-browser';
import { MsalProvider, useMsal } from '@azure/msal-react';
import { Button } from '@fluentui/react-components';
import { useQuery } from '@tanstack/react-query';
import { useMemo, type ReactNode } from 'react';
import { BackendContext, type Backend } from '../api/backend';
import { createHttpApi } from '../api/httpApi';
import { createHubConnection } from '../api/hubConnection';
import { Splash } from '../common/Splash';
import { strings } from '../strings';
import { createGetToken, createSignIn, fetchSignInConfig, toActor } from './signIn';

/** Shows the app to people who have signed in, and the sign-in page to everybody else. */
export function SignInGate({ children }: { readonly children: ReactNode }) {
  const { data, isError, refetch } = useQuery({
    queryKey: ['sign-in'],
    queryFn: async () => {
      const config = await fetchSignInConfig();
      return { app: await createSignIn(config), scope: config.scope };
    },
    staleTime: Infinity,
    gcTime: Infinity,
  });

  if (isError) {
    return (
      <Splash title={strings.signIn.unavailable} text={strings.signIn.unavailableHint}>
        <Button appearance="primary" onClick={() => void refetch()}>
          {strings.common.tryAgain}
        </Button>
      </Splash>
    );
  }
  if (!data) {
    return <Splash text={strings.signIn.starting} />;
  }
  return (
    <MsalProvider instance={data.app}>
      <SignedIn app={data.app} scope={data.scope}>
        {children}
      </SignedIn>
    </MsalProvider>
  );
}

interface SignedInProps {
  readonly app: IPublicClientApplication;
  readonly scope: string;
  readonly children: ReactNode;
}

function SignedIn({ app, scope, children }: SignedInProps) {
  const { accounts } = useMsal();
  const account = app.getActiveAccount() ?? accounts[0];
  const { id, displayName } = account ? toActor(account) : { id: null, displayName: '' };

  const signIn = useMemo(
    () => () => {
      void app.loginRedirect({ scopes: [scope] });
    },
    [app, scope],
  );

  const backend = useMemo<Backend | null>(() => {
    if (id === null) {
      return null;
    }
    const getToken = createGetToken(app, scope);
    return {
      me: { kind: 'Human', id, displayName },
      api: createHttpApi(getToken),
      connect: (mapId, events) => createHubConnection(mapId, events, getToken),
      signIn,
      signOut: () => {
        void app.logoutRedirect();
      },
    };
  }, [app, scope, id, displayName, signIn]);

  return backend ? (
    <BackendContext value={backend}>{children}</BackendContext>
  ) : (
    <Splash text={`${strings.tagline} ${strings.signIn.intro}`}>
      <Button appearance="primary" size="large" onClick={signIn}>
        {strings.signIn.signIn}
      </Button>
    </Splash>
  );
}
