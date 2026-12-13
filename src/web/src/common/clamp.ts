import type { GriffelStyle } from '@fluentui/react-components';

/** At most this many lines of text, and then an ellipsis. */
export function clampLines(count: number): GriffelStyle {
  return {
    display: '-webkit-box',
    WebkitLineClamp: count,
    // Old, but line-clamp does not work without it in any browser.
    // eslint-disable-next-line @typescript-eslint/no-deprecated
    WebkitBoxOrient: 'vertical',
    overflow: 'hidden',
  };
}
