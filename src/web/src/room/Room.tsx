import {
  Button,
  makeStyles,
  mergeClasses,
  Spinner,
  Toast,
  Toaster,
  ToastTitle,
  tokens,
  useId,
  useToastController,
} from '@fluentui/react-components';
import { ReactFlowProvider } from '@xyflow/react';
import { useEffect } from 'react';
import { BottomBar } from '../canvas/BottomBar';
import { LinkDialog } from '../canvas/LinkDialog';
import { MapCanvas } from '../canvas/MapCanvas';
import { DocumentPreview } from '../documents/DocumentPreview';
import { useDocumentUpdates } from '../documents/documents';
import { PlaybackBar } from '../history/PlaybackBar';
import { Presenter } from '../present/Presenter';
import { SearchBox } from '../search/SearchBox';
import { strings } from '../strings';
import { wideScreen } from '../theme/useSystemTheme';
import { ConnectionBanner } from './ConnectionBanner';
import { LeftPanel } from './LeftPanel';
import { RightPanel } from './RightPanel';
import { PhaseSuggestion } from './PhaseSuggestion';
import { useMapStore, useUi } from './RoomContext';
import { TopBar } from './TopBar';
import { isPresenting } from './uiStore';

const wide = `@media ${wideScreen}`;
const line = `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`;

const useStyles = makeStyles({
  room: {
    display: 'flex',
    flexDirection: 'column',
    height: '100dvh',
    overflow: 'hidden',
    backgroundColor: tokens.colorNeutralBackground1,
  },
  body: {
    position: 'relative',
    flexGrow: 1,
    display: 'flex',
    minHeight: 0,
  },
  middle: {
    position: 'relative',
    flexGrow: 1,
    minWidth: 0,
    containerType: 'inline-size',
    backgroundColor: tokens.colorNeutralBackground2,
  },
  loading: {
    position: 'absolute',
    inset: 0,
  },
  // Slides over the canvas, unless there is room next to it.
  panel: {
    position: 'absolute',
    top: 0,
    bottom: 0,
    zIndex: 20,
    boxSizing: 'border-box',
    display: 'flex',
    flexDirection: 'column',
    backgroundColor: tokens.colorNeutralBackground1,
    boxShadow: tokens.shadow16,
    [wide]: {
      position: 'relative',
      flexShrink: 0,
      boxShadow: 'none',
    },
  },
  left: {
    left: 0,
    width: 'min(272px, 88vw)',
    borderRight: line,
  },
  right: {
    right: 0,
    width: 'min(368px, 92vw)',
    borderLeft: line,
  },
  closed: {
    display: 'none',
  },
});

export function Room() {
  const styles = useStyles();
  const isLoaded = useMapStore((state) => state.view !== null);
  const isLeftOpen = useUi((ui) => ui.isLeftOpen);
  const isRightOpen = useUi((ui) => ui.isRightOpen);
  const presenting = useUi(isPresenting);
  const playback = useUi((ui) => ui.playback);
  useDocumentUpdates();

  return (
    <div className={styles.room}>
      {!presenting && <TopBar />}
      <section aria-label={strings.room.notices}>
        <ConnectionBanner />
        {isLoaded && !presenting && <PhaseSuggestion />}
      </section>
      <div className={styles.body}>
        {isLoaded ? (
          <>
            <aside
              className={mergeClasses(
                styles.panel,
                styles.left,
                (!isLeftOpen || presenting) && styles.closed,
              )}
              aria-label={`${strings.left.documents}, ${strings.left.outline}`}
            >
              {isLeftOpen && !presenting && <LeftPanel />}
            </aside>
            <main className={styles.middle}>
              <ReactFlowProvider>
                <MapCanvas />
              </ReactFlowProvider>
              {presenting && <Presenter />}
              {!presenting && playback && <PlaybackBar playback={playback} />}
              {!presenting && !playback && (
                <>
                  <SearchBox />
                  <BottomBar />
                </>
              )}
            </main>
            <aside
              className={mergeClasses(
                styles.panel,
                styles.right,
                (!isRightOpen || presenting) && styles.closed,
              )}
              aria-label={strings.room.tabs.chat}
            >
              {isRightOpen && !presenting && <RightPanel />}
            </aside>
            <LinkDialog />
            <DocumentPreview />
          </>
        ) : (
          <main className={styles.middle}>
            <Spinner className={styles.loading} label={strings.common.loading} />
          </main>
        )}
      </div>
      <Notices />
    </div>
  );
}

/** Short messages, for example when a change was not possible. */
function Notices() {
  const toasterId = useId('notices');
  const { dispatchToast, dismissToast } = useToastController(toasterId);
  const notice = useUi((ui) => ui.notice);

  useEffect(() => {
    if (notice) {
      const toastId = `notice-${String(notice.id)}`;
      dispatchToast(
        <Toast>
          <ToastTitle
            action={
              <Button
                appearance="transparent"
                size="small"
                onClick={() => {
                  dismissToast(toastId);
                }}
              >
                {strings.common.close}
              </Button>
            }
          >
            {notice.text}
          </ToastTitle>
        </Toast>,
        { toastId, intent: notice.intent, timeout: 8_000 },
      );
    }
  }, [notice, dispatchToast, dismissToast]);

  return <Toaster toasterId={toasterId} position="top" limit={3} />;
}
