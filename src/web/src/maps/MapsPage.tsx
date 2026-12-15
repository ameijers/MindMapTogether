import {
  Button,
  Menu,
  MenuItem,
  MenuList,
  MenuPopover,
  MenuTrigger,
  MessageBar,
  MessageBarActions,
  MessageBarBody,
  makeStyles,
  Skeleton,
  SkeletonItem,
  Text,
  Title2,
  tokens,
  useRestoreFocusTarget,
} from '@fluentui/react-components';
import { AddRegular, LightbulbRegular, SignOutRegular } from '@fluentui/react-icons';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { ActorAvatar } from '../agents/ActorAvatar';
import { useBackend } from '../api/backend';
import { SignInNeededError } from '../api/hubConnection';
import { Placeholder } from '../common/Placeholder';
import { MyUsage } from '../cost/MyUsage';
import { strings } from '../strings';
import { DeletedMaps } from './DeletedMaps';
import { ImportButton } from './ImportButton';
import { MapCard } from './MapCard';
import { NewMapDialog } from './NewMapDialog';

const useStyles = makeStyles({
  page: {
    minHeight: '100vh',
    backgroundColor: tokens.colorNeutralBackground2,
  },
  topBar: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalM,
    height: '52px',
    padding: `0 ${tokens.spacingHorizontalXL}`,
    backgroundColor: tokens.colorNeutralBackground1,
    borderBottom: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
  },
  logo: {
    width: '24px',
    height: '24px',
  },
  spacer: {
    flexGrow: 1,
  },
  content: {
    maxWidth: '1080px',
    margin: '0 auto',
    padding: `${tokens.spacingVerticalXXXL} ${tokens.spacingHorizontalXL}`,
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXXL,
  },
  heading: {
    display: 'flex',
    alignItems: 'center',
    justifyContent: 'space-between',
    flexWrap: 'wrap',
    gap: tokens.spacingHorizontalS,
  },
  buttons: {
    display: 'flex',
    columnGap: tokens.spacingHorizontalS,
  },
  grid: {
    display: 'grid',
    gridTemplateColumns: 'repeat(auto-fill, minmax(280px, 1fr))',
    gap: tokens.spacingHorizontalL,
    margin: 0,
    padding: 0,
    listStyleType: 'none',
  },
  skeleton: {
    height: '168px',
    borderRadius: tokens.borderRadiusXLarge,
  },
});

export function MapsPage() {
  const styles = useStyles();
  const { me, api, signIn, signOut } = useBackend();
  const restoreFocus = useRestoreFocusTarget();
  const [isCreating, setIsCreating] = useState(false);
  const [importError, setImportError] = useState<string | null>(null);
  const {
    data: maps,
    error,
    refetch,
  } = useQuery({ queryKey: ['maps'], queryFn: () => api.listMaps() });
  const isSignedOut = error instanceof SignInNeededError;

  return (
    <div className={styles.page}>
      <header className={styles.topBar}>
        <img src="/favicon.svg" alt="" className={styles.logo} />
        <Text weight="semibold">{strings.appName}</Text>
        <span className={styles.spacer} />
        <Menu>
          <MenuTrigger disableButtonEnhancement>
            <Button appearance="subtle" icon={<ActorAvatar actor={me} size={24} />}>
              {me.displayName}
            </Button>
          </MenuTrigger>
          <MenuPopover>
            <MenuList>
              <MenuItem icon={<SignOutRegular />} onClick={signOut}>
                {strings.signIn.signOut}
              </MenuItem>
            </MenuList>
          </MenuPopover>
        </Menu>
      </header>

      <main className={styles.content}>
        <div className={styles.heading}>
          <Title2 as="h1">{strings.maps.title}</Title2>
          <div className={styles.buttons}>
            <ImportButton onError={setImportError} />
            <Button
              {...restoreFocus}
              appearance="primary"
              icon={<AddRegular />}
              onClick={() => {
                setIsCreating(true);
              }}
            >
              {strings.maps.newMap}
            </Button>
          </div>
        </div>

        {importError && (
          <MessageBar intent="error">
            <MessageBarBody>{importError}</MessageBarBody>
          </MessageBar>
        )}

        {error && (
          <MessageBar intent="error">
            <MessageBarBody>
              {isSignedOut ? strings.signIn.expired : strings.maps.loadFailed}
            </MessageBarBody>
            <MessageBarActions>
              <Button
                onClick={() => {
                  if (isSignedOut) {
                    signIn();
                  } else {
                    void refetch();
                  }
                }}
              >
                {isSignedOut ? strings.signIn.signIn : strings.common.tryAgain}
              </Button>
            </MessageBarActions>
          </MessageBar>
        )}

        {!maps && !error && (
          <Skeleton aria-label={strings.common.loading} className={styles.grid}>
            <SkeletonItem className={styles.skeleton} />
            <SkeletonItem className={styles.skeleton} />
            <SkeletonItem className={styles.skeleton} />
          </Skeleton>
        )}

        {maps?.length === 0 && (
          <Placeholder
            icon={LightbulbRegular}
            title={strings.maps.empty}
            text={strings.maps.emptyHint}
          />
        )}

        {maps && maps.length > 0 && (
          <ul className={styles.grid}>
            {maps.map((map) => (
              <li key={map.id}>
                <MapCard map={map} />
              </li>
            ))}
          </ul>
        )}

        {maps && <DeletedMaps />}

        {maps && <MyUsage />}
      </main>

      <NewMapDialog
        isOpen={isCreating}
        onClose={() => {
          setIsCreating(false);
        }}
      />
    </div>
  );
}
