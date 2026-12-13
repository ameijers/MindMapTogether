import { webDarkTheme, webLightTheme, type Theme } from '@fluentui/react-components';
import { useSyncExternalStore } from 'react';

const darkModeQuery = '(prefers-color-scheme: dark)';

function subscribe(onChange: () => void): () => void {
  const query = window.matchMedia(darkModeQuery);
  query.addEventListener('change', onChange);
  return () => {
    query.removeEventListener('change', onChange);
  };
}

function prefersDark(): boolean {
  return window.matchMedia(darkModeQuery).matches;
}

/** Returns the Fluent theme that matches the operating system setting and follows changes to it. */
export function useSystemTheme(): Theme {
  return useSyncExternalStore(subscribe, prefersDark) ? webDarkTheme : webLightTheme;
}
