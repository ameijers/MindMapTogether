import {
  createStandardPublicClientApplication,
  InteractionRequiredAuthError,
  type AccountInfo,
  type IPublicClientApplication,
} from '@azure/msal-browser';
import { SignInNeededError } from '../api/hubConnection';
import type { GetToken } from '../api/httpApi';
import type { Actor } from '../map/types';

/** The answer of GET /api/config. */
export interface SignInConfig {
  readonly authority: string;
  readonly clientId: string;
  readonly scope: string;
}

export async function fetchSignInConfig(): Promise<SignInConfig> {
  const response = await fetch('/api/config');
  if (!response.ok) {
    throw new Error(`The API answered ${String(response.status)}.`);
  }
  return (await response.json()) as SignInConfig;
}

export async function createSignIn(config: SignInConfig): Promise<IPublicClientApplication> {
  const app = await createStandardPublicClientApplication({
    auth: {
      clientId: config.clientId,
      authority: config.authority,
      // A page of its own (redirect.html). Registered in Entra ID, see docs/setup-entra.md.
      redirectUri: `${window.location.origin}/redirect.html`,
      postLogoutRedirectUri: window.location.origin,
    },
    // Per browser tab, and gone when the tab closes.
    cache: { cacheLocation: 'sessionStorage' },
  });

  // Comes back here after signing in, on the page where it started.
  const result = await app.handleRedirectPromise();
  app.setActiveAccount(
    result?.account ?? app.getActiveAccount() ?? app.getAllAccounts()[0] ?? null,
  );
  return app;
}

export function createGetToken(app: IPublicClientApplication, scope: string): GetToken {
  return async () => {
    const account = app.getActiveAccount();
    if (!account) {
      throw new SignInNeededError('Nobody is signed in.');
    }
    try {
      return (await app.acquireTokenSilent({ scopes: [scope], account })).accessToken;
    } catch (error) {
      throw error instanceof InteractionRequiredAuthError
        ? new SignInNeededError('The sign-in has expired.')
        : error;
    }
  };
}

/** The same identity as the server reads from the token: the object id and the name. */
export function toActor(account: AccountInfo): Actor {
  return {
    kind: 'Human',
    id: account.idTokenClaims?.oid ?? account.localAccountId,
    displayName: account.name ?? account.username,
  };
}
