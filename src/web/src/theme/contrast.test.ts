import { tokens, type Theme } from '@fluentui/react-components';
import { describe, expect, it } from 'vitest';
import { branchPalette } from '../canvas/emphasis';
import { nodeLook } from '../canvas/nodeLook';
import { colorLook } from '../look/look';
import { darkTheme, lightTheme } from './themes';

/** WCAG AA: text needs 4.5, lines and icons that carry meaning need 3. */
const forText = 4.5;
const forGraphics = 3;

type Rgb = readonly [number, number, number];

function hex(value: string): Rgb {
  const digits = value.replace('#', '');
  const full =
    digits.length === 3 ? digits.replace(/./g, (digit) => digit + digit) : digits.slice(0, 6);
  return [0, 2, 4].map((at) => parseInt(full.slice(at, at + 2), 16)) as unknown as Rgb;
}

/** A token such as var(--colorNeutralBackground1), as the theme has it. */
function valueOf(theme: Theme, token: string): Rgb {
  const name = /var\(--(\w+)\)/.exec(token)?.[1] ?? token;
  const value = (theme as unknown as Record<string, string | undefined>)[name];
  if (!value?.startsWith('#')) {
    throw new Error(`${name} is not a colour in this theme: ${String(value)}`);
  }
  return hex(value);
}

/** What color-mix(in srgb, a share%, b) gives. */
function mix(a: Rgb, share: number, b: Rgb): Rgb {
  return a.map((channel, i) => channel * share + (b[i] ?? 0) * (1 - share)) as unknown as Rgb;
}

function luminance(color: Rgb): number {
  const [r, g, b] = color.map((channel) => {
    const value = channel / 255;
    return value <= 0.03928 ? value / 12.92 : ((value + 0.055) / 1.055) ** 2.4;
  });
  return 0.2126 * (r ?? 0) + 0.7152 * (g ?? 0) + 0.0722 * (b ?? 0);
}

function contrast(a: Rgb, b: Rgb): number {
  const [light, dark] = [luminance(a), luminance(b)].sort((x, y) => y - x);
  return ((light ?? 0) + 0.05) / ((dark ?? 0) + 0.05);
}

const themes = [
  ['light', lightTheme],
  ['dark', darkTheme],
] as const;

/** Everything that falls short, so that one run shows all of it. */
function shortfalls(
  pairs: readonly (readonly [string, Rgb, Rgb])[],
  minimum: number,
): readonly string[] {
  return pairs
    .map(([name, front, back]) => [name, contrast(front, back)] as const)
    .filter(([, ratio]) => ratio < minimum)
    .map(([name, ratio]) => `${name}: ${ratio.toFixed(2)}`);
}

describe.each(themes)('the %s theme', (_, theme) => {
  const page = [
    tokens.colorNeutralBackground1,
    tokens.colorNeutralBackground2,
    tokens.colorNeutralBackground3,
  ].map((token) => [token, valueOf(theme, token)] as const);

  it('has readable links, brand text and messages on every background', () => {
    const texts = [
      tokens.colorBrandForegroundLink,
      tokens.colorBrandForeground1,
      tokens.colorNeutralForeground3,
      tokens.colorPaletteRedForeground1,
      tokens.colorPaletteDarkOrangeForeground1,
      tokens.colorPaletteGreenForeground1,
    ];
    const pairs = texts.flatMap((text) =>
      page.map(([name, back]) => [`${text} on ${name}`, valueOf(theme, text), back] as const),
    );

    expect(shortfalls(pairs, forText)).toEqual([]);
  });

  it('has readable text on nodes and group names in every colour', () => {
    const canvas = valueOf(theme, tokens.colorNeutralBackground2);
    const pairs = Object.entries(colorLook).flatMap(([color, look]) => {
      const tint = valueOf(theme, look.tint);
      const text = valueOf(theme, look.text);
      return [
        [`label on a ${color} node`, valueOf(theme, tokens.colorNeutralForeground1), tint],
        // A group frame mixes the tint into the canvas; see GroupFrame.
        [`${color} group name`, text, mix(tint, 0.45, canvas)],
      ] as const;
    });

    expect(shortfalls(pairs, forText)).toEqual([]);
  });

  it('has branch lines, node lines and type icons that stand out', () => {
    const lines = [
      ...branchPalette.map((line, i) => [`branch ${String(i + 1)}`, line] as const),
      ...Object.entries(colorLook).map(([color, look]) => [`${color} line`, look.line] as const),
      ...Object.entries(nodeLook).map(([type, look]) => [`${type} icon`, look.color] as const),
    ];
    // An icon in a colour of its own, on a node in that colour or on a plain one.
    const icons = Object.entries(colorLook).flatMap(([color, look]) => [
      [`${color} icon on its node`, valueOf(theme, look.text), valueOf(theme, look.tint)] as const,
      [
        `${color} icon`,
        valueOf(theme, look.text),
        valueOf(theme, tokens.colorNeutralBackground1),
      ] as const,
    ]);
    const pairs = lines.flatMap(([name, line]) =>
      page
        .slice(0, 2)
        .map(([back, value]) => [`${name} on ${back}`, valueOf(theme, line), value] as const),
    );

    expect(shortfalls([...pairs, ...icons], forGraphics)).toEqual([]);
  });
});
