import {
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  Link,
  makeStyles,
  mergeClasses,
  MessageBar,
  MessageBarBody,
  Spinner,
  tokens,
} from '@fluentui/react-components';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { Markdown } from '../chat/Markdown';
import type { DocumentPassage, MapDocument, SourceRef } from '../map/types';
import { useRoom, useUi } from '../room/RoomContext';
import { strings } from '../strings';
import { findPassage, useDocument, useDocumentText, webAddress } from './documents';

const useStyles = makeStyles({
  surface: {
    maxWidth: '760px',
  },
  content: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
    // Room for the marked passage, which is a little wider than the text.
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalM}`,
  },
  title: {
    overflowWrap: 'anywhere',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  page: {
    margin: 0,
    paddingTop: tokens.spacingVerticalS,
    borderTop: `${tokens.strokeWidthThin} solid ${tokens.colorNeutralStroke2}`,
    color: tokens.colorNeutralForeground3,
    fontSize: tokens.fontSizeBase200,
    fontWeight: tokens.fontWeightRegular,
  },
  used: {
    margin: `0 calc(-1 * ${tokens.spacingHorizontalM})`,
    padding: `${tokens.spacingVerticalS} ${tokens.spacingHorizontalM}`,
    borderLeft: `3px solid ${tokens.colorBrandStroke1}`,
    borderRadius: tokens.borderRadiusMedium,
    backgroundColor: tokens.colorBrandBackground2,
  },
  more: {
    alignSelf: 'center',
  },
});

/** The text of a document, with the passage marked that a node is based on. */
export function DocumentPreview() {
  const styles = useStyles();
  const { actions } = useRoom();
  const open = useUi((ui) => ui.openDocument);

  function close() {
    actions.setUi({ openDocument: null });
  }

  return (
    <Dialog
      open={open !== null}
      onOpenChange={(_, data) => {
        if (!data.open) {
          close();
        }
      }}
    >
      <DialogSurface className={styles.surface}>
        {open && <Preview {...open} onClose={close} />}
      </DialogSurface>
    </Dialog>
  );
}

interface PreviewProps {
  readonly documentId: string;
  readonly source: SourceRef | null;
  readonly onClose: () => void;
}

function Preview({ documentId, source, onClose }: PreviewProps) {
  const styles = useStyles();
  const document = useDocument(documentId);
  const url = webAddress(document?.url ?? null);
  return (
    <DialogBody>
      <DialogTitle className={styles.title}>
        {document?.title ?? source?.title ?? strings.documents.document}
      </DialogTitle>
      <DialogContent className={styles.content}>
        {url && (
          <Link href={url} target="_blank" rel="noopener noreferrer">
            {strings.documents.openPage}
          </Link>
        )}
        {document ? (
          <Content document={document} source={source} />
        ) : document === null ? (
          <Note>{strings.documents.removed}</Note>
        ) : (
          <Spinner label={strings.common.loading} />
        )}
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose}>{strings.common.close}</Button>
      </DialogActions>
    </DialogBody>
  );
}

function Note({ children }: { readonly children: ReactNode }) {
  return (
    <MessageBar intent="info" layout="multiline">
      <MessageBarBody>{children}</MessageBarBody>
    </MessageBar>
  );
}

interface ContentProps {
  readonly document: MapDocument;
  readonly source: SourceRef | null;
}

function Content({ document, source }: ContentProps) {
  const styles = useStyles();
  const { data, isError, refetch } = useDocumentText(document);
  if (!data) {
    return isError ? (
      <div>
        <Note>{strings.documents.textFailed}</Note>
        <Button
          appearance="transparent"
          onClick={() => {
            void refetch();
          }}
        >
          {strings.common.tryAgain}
        </Button>
      </div>
    ) : (
      <Spinner label={strings.common.loading} />
    );
  }

  const used = source ? findPassage(data.passages, source) : -1;
  return (
    <>
      <Caption1 className={styles.muted}>{strings.documents.textOnly}</Caption1>
      {source && used < 0 && <Note>{strings.documents.passageGone}</Note>}
      <Passages
        key={document.readAt}
        passages={data.passages}
        used={used}
        pageName={
          document.format === 'PowerPoint' ? strings.documents.slide : strings.documents.page
        }
      />
      {document.isTruncated && <Note>{strings.documents.truncated}</Note>}
    </>
  );
}

/** A long document has a thousand passages. Nobody reads them all at once. */
const step = 40;

interface PassagesProps {
  readonly passages: readonly DocumentPassage[];
  /** The one to mark, or -1. */
  readonly used: number;
  readonly pageName: (page: number) => string;
}

function Passages({ passages, used, pageName }: PassagesProps) {
  const styles = useStyles();
  const [first, setFirst] = useState(Math.max(0, used - 4));
  const [end, setEnd] = useState(first + step);
  const marked = useRef<HTMLDivElement>(null);

  useEffect(() => {
    marked.current?.scrollIntoView({ block: 'center' });
  }, []);

  return (
    <>
      {first > 0 && (
        <Button
          className={styles.more}
          onClick={() => {
            setFirst(Math.max(0, first - step));
          }}
        >
          {strings.documents.earlier}
        </Button>
      )}
      {passages.slice(first, end).map(({ id, page, text }, index) => {
        const isUsed = first + index === used;
        const isNewPage =
          page !== null && (index === 0 || passages[first + index - 1]?.page !== page);
        return (
          <div key={id}>
            {isNewPage && <h3 className={styles.page}>{pageName(page)}</h3>}
            <div
              {...(isUsed
                ? { ref: marked, role: 'group', 'aria-label': strings.documents.usedPassage }
                : {})}
              className={mergeClasses(isUsed && styles.used)}
            >
              <Markdown text={text} />
            </div>
          </div>
        );
      })}
      {end < passages.length && (
        <Button
          className={styles.more}
          onClick={() => {
            setEnd(end + step);
          }}
        >
          {strings.documents.later}
        </Button>
      )}
    </>
  );
}
