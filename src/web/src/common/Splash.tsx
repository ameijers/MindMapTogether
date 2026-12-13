import { Body1, makeStyles, Title1, tokens } from '@fluentui/react-components';
import type { ReactNode } from 'react';
import { strings } from '../strings';

const useStyles = makeStyles({
  page: {
    minHeight: '100vh',
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    justifyContent: 'center',
    rowGap: tokens.spacingVerticalL,
    padding: tokens.spacingHorizontalXXL,
    boxSizing: 'border-box',
    textAlign: 'center',
    backgroundColor: tokens.colorNeutralBackground2,
  },
  logo: {
    width: '56px',
    height: '56px',
  },
  text: {
    maxWidth: '420px',
    color: tokens.colorNeutralForeground2,
  },
});

interface SplashProps {
  readonly title?: string;
  readonly text: string;
  readonly children?: ReactNode;
}

/** A whole page with one message: signing in, loading or an error. */
export function Splash({ title = strings.appName, text, children }: SplashProps) {
  const styles = useStyles();
  return (
    <main className={styles.page}>
      <img src="/favicon.svg" alt="" className={styles.logo} />
      <Title1 as="h1">{title}</Title1>
      <Body1 as="p" className={styles.text} role="status">
        {text}
      </Body1>
      {children}
    </main>
  );
}
