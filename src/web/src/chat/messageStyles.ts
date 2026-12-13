import { makeStyles, tokens } from '@fluentui/react-components';

/** What messages have in common, whether they have been sent or not. */
export const useMessageStyles = makeStyles({
  message: {
    display: 'grid',
    gridTemplateColumns: '28px minmax(0, 1fr)',
    columnGap: tokens.spacingHorizontalM,
    padding: `${tokens.spacingVerticalXS} ${tokens.spacingHorizontalL}`,
    marginTop: tokens.spacingVerticalS,
    transitionProperty: 'background-color',
    transitionDuration: tokens.durationSlow,
  },
  content: {
    gridColumnStart: 2,
    minWidth: 0,
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
  },
  header: {
    display: 'flex',
    alignItems: 'baseline',
    columnGap: tokens.spacingHorizontalS,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
});
