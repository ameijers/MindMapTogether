import { Caption1, makeStyles, Switch, tokens } from '@fluentui/react-components';
import { GlobeProhibitedRegular, GlobeRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { useId } from 'react';
import { useBackend } from '../api/backend';
import { useLive, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { explain } from './documents';

const useStyles = makeStyles({
  box: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXXS,
    paddingTop: tokens.spacingVerticalS,
    borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  switch: {
    // In line with the texts of the panel.
    marginLeft: `calc(-1 * ${tokens.spacingHorizontalS})`,
  },
  state: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalS,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
});

/**
 * Lets the agents search the internet. Everybody sees whether it is on, because it decides where their
 * questions can go; only the owner can change it.
 */
export function InternetSwitch({ isAvailable }: { readonly isAvailable: boolean }) {
  const styles = useStyles();
  const { api } = useBackend();
  const { info, live } = useRoom();
  const isOwner = useLive((state) => state.role === 'Owner');
  const isOn = useLive((state) => state.settings.webResearchEnabled);
  const hintId = useId();
  const { mutate, isPending, error } = useMutation({
    mutationFn: (webResearchEnabled: boolean) =>
      api.updateSettings(info.id, { webResearchEnabled }),
    onSuccess: (_, webResearchEnabled) => {
      live.setState(({ settings }) => ({ settings: { ...settings, webResearchEnabled } }));
    },
  });

  return (
    <div className={styles.box}>
      {isOwner && isAvailable ? (
        <Switch
          className={styles.switch}
          label={strings.internet.label}
          checked={isOn}
          disabled={isPending}
          aria-describedby={hintId}
          onChange={(_, { checked }) => {
            mutate(checked);
          }}
        />
      ) : (
        <span className={styles.state}>
          {isOn && isAvailable ? (
            <GlobeRegular aria-hidden />
          ) : (
            <GlobeProhibitedRegular aria-hidden />
          )}
          {isOn && isAvailable ? strings.internet.isOn : strings.internet.isOff}
        </span>
      )}
      <Caption1 id={hintId} className={styles.muted}>
        {!isAvailable
          ? strings.internet.notAvailable
          : isOwner
            ? strings.internet.hint
            : isOn
              ? strings.internet.hintForOthers
              : strings.internet.onlyOwner}
      </Caption1>
      {error && (
        <Caption1 className={styles.error} role="alert">
          {explain(error)}
        </Caption1>
      )}
    </div>
  );
}
