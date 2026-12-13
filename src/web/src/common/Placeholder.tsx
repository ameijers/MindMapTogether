import { Body1Strong, Caption1, makeStyles, tokens } from '@fluentui/react-components';
import type { FluentIcon } from '@fluentui/react-icons';
import type { ReactNode } from 'react';

const useStyles = makeStyles({
  box: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    justifyContent: 'center',
    rowGap: tokens.spacingVerticalS,
    padding: `${tokens.spacingVerticalXXXL} ${tokens.spacingHorizontalXXL}`,
    textAlign: 'center',
    color: tokens.colorNeutralForeground3,
  },
  icon: {
    fontSize: '32px',
    color: tokens.colorNeutralForeground4,
  },
  title: {
    color: tokens.colorNeutralForeground2,
  },
});

interface PlaceholderProps {
  readonly icon: FluentIcon;
  readonly title: string;
  readonly text: string;
  readonly children?: ReactNode;
}

/** Says why there is nothing here. */
export function Placeholder({ icon: Icon, title, text, children }: PlaceholderProps) {
  const styles = useStyles();
  return (
    <div className={styles.box}>
      <Icon className={styles.icon} aria-hidden />
      <Body1Strong className={styles.title}>{title}</Body1Strong>
      <Caption1>{text}</Caption1>
      {children}
    </div>
  );
}
