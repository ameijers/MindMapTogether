import type { Theme } from '@fluentui/react-components';
import { useSyncExternalStore } from 'react';
import { darkTheme, lightTheme } from './themes';

function useMediaQuery(media: string): boolean {
  return useSyncExternalStore(
    (onChange) => {
      const query = window.matchMedia(media);
      query.addEventListener('change', onChange);
      return () => {
        query.removeEventListener('change', onChange);
      };
    },
    () => window.matchMedia(media).matches,
  );
}

/** Returns the theme that matches the operating system setting and follows changes to it. */
export function useSystemTheme(): Theme {
  return useMediaQuery('(prefers-color-scheme: dark)') ? darkTheme : lightTheme;
}

export function usePrefersReducedMotion(): boolean {
  return useMediaQuery('(prefers-reduced-motion: reduce)');
}

/** Room for the panels next to the canvas. On a narrow screen they slide over it. */
export const wideScreen = '(min-width: 1100px)';

export function useIsWide(): boolean {
  return useMediaQuery(wideScreen);
}
