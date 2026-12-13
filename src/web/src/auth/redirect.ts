import { broadcastResponseToMainFrame } from '@azure/msal-browser/redirect-bridge';

broadcastResponseToMainFrame().catch(() => {
  // Opened without an answer from Entra ID, for example from a bookmark.
  window.location.replace('/');
});
