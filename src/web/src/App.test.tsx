import { render, renderHook, screen } from '@testing-library/react';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import { strings } from './strings';
import { darkTheme, lightTheme } from './theme/themes';
import { useSystemTheme } from './theme/useSystemTheme';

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
  it('asks people to sign in before it shows anything', async () => {
    vi.stubGlobal('fetch', () =>
      Promise.resolve(
        Response.json({
          authority: 'https://login.microsoftonline.com/11111111-1111-1111-1111-111111111111',
          clientId: '22222222-2222-2222-2222-222222222222',
          scope: 'api://33333333-3333-3333-3333-333333333333/access_as_user',
        }),
      ),
    );

    render(<App />);

    expect(await screen.findByRole('button', { name: strings.signIn.signIn })).toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1, name: strings.appName })).toBeInTheDocument();
    expect(screen.queryByText(strings.maps.title)).not.toBeInTheDocument();
  });

  it('says so when the server cannot be reached', async () => {
    vi.stubGlobal('fetch', () => Promise.reject(new TypeError('Failed to fetch')));

    render(<App />);

    expect(
      await screen.findByText(strings.signIn.unavailable, {}, { timeout: 8_000 }),
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: strings.common.tryAgain })).toBeInTheDocument();
  }, 10_000);
});

describe('useSystemTheme', () => {
  it.each([
    { prefersDark: true, expected: darkTheme },
    { prefersDark: false, expected: lightTheme },
  ])('follows the system setting (dark: $prefersDark)', ({ prefersDark, expected }) => {
    stubSystemTheme(prefersDark);

    const { result } = renderHook(() => useSystemTheme());

    expect(result.current).toBe(expected);
  });
});
