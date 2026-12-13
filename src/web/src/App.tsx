import {
  Body1,
  FluentProvider,
  makeStyles,
  Subtitle2,
  Title1,
  tokens,
} from '@fluentui/react-components';
import { strings } from './strings';
import { useSystemTheme } from './theme/useSystemTheme';

const useStyles = makeStyles({
  page: {
    minHeight: '100vh',
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    justifyContent: 'center',
    rowGap: tokens.spacingVerticalM,
    padding: tokens.spacingHorizontalXXL,
    boxSizing: 'border-box',
    textAlign: 'center',
    backgroundColor: tokens.colorNeutralBackground2,
  },
  status: {
    color: tokens.colorNeutralForeground3,
  },
});

export function App() {
  const styles = useStyles();
  const theme = useSystemTheme();

  return (
    <FluentProvider theme={theme}>
      <main className={styles.page}>
        <Title1 as="h1">{strings.appName}</Title1>
        <Subtitle2 as="p">{strings.tagline}</Subtitle2>
        <Body1 as="p" className={styles.status}>
          {strings.placeholder.status}
        </Body1>
      </main>
    </FluentProvider>
  );
}
