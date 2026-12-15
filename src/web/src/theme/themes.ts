import {
  createDarkTheme,
  createLightTheme,
  type BrandVariants,
  type Theme,
} from '@fluentui/react-components';

/** A muted indigo: calmer than the standard blue, and not the colour of any agent. */
const brand: BrandVariants = {
  10: '#05060d',
  20: '#151929',
  30: '#212a47',
  40: '#2b3760',
  50: '#364578',
  60: '#40528c',
  70: '#4a5d9a',
  80: '#5567a8',
  90: '#6577b5',
  100: '#7688c1',
  110: '#8799cc',
  120: '#98a9d6',
  130: '#aab9e0',
  140: '#bccaea',
  150: '#cfdaf3',
  160: '#e3eafa',
};

export const lightTheme: Theme = createLightTheme(brand);

export const darkTheme: Theme = {
  ...createDarkTheme(brand),
  // Lighter than the default, which is hard to read on a dark background with this brand colour.
  colorBrandForeground1: brand[110],
  colorBrandForeground2: brand[120],
  // Links too: the default is under the WCAG AA contrast of 4.5 on the dark backgrounds.
  colorBrandForegroundLink: brand[120],
  colorBrandForegroundLinkHover: brand[130],
  colorBrandForegroundLinkPressed: brand[110],
  colorBrandForegroundLinkSelected: brand[120],
};
