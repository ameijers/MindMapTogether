import { webDarkTheme, webLightTheme } from '@fluentui/react-components';
import { render, renderHook, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { strings } from './strings';
import { useSystemTheme } from './theme/useSystemTheme';

// jsdom does not implement matchMedia.
function stubSystemTheme(prefersDark: boolean) {
  vi.stubGlobal('matchMedia', () => ({
    matches: prefersDark,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  }));
}

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('App', () => {
  it('shows the application name and tagline', () => {
    stubSystemTheme(false);

    render(<App />);

    expect(screen.getByRole('heading', { level: 1, name: strings.appName })).toBeInTheDocument();
    expect(screen.getByText(strings.tagline)).toBeInTheDocument();
  });
});

describe('useSystemTheme', () => {
  it.each([
    { prefersDark: true, expected: webDarkTheme },
    { prefersDark: false, expected: webLightTheme },
  ])('follows the system setting (dark: $prefersDark)', ({ prefersDark, expected }) => {
    stubSystemTheme(prefersDark);

    const { result } = renderHook(() => useSystemTheme());

    expect(result.current).toBe(expected);
  });
});
