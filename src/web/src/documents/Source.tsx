import {
  Caption1,
  Link,
  makeStyles,
  tokens,
  useRestoreFocusTarget,
} from '@fluentui/react-components';
import { Markdown } from '../chat/Markdown';
import type { SourceRef } from '../map/types';
import { useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { importedDocumentId, useDocument, webAddress } from './documents';

const useStyles = makeStyles({
  source: {
    paddingLeft: tokens.spacingHorizontalM,
    borderLeft: `3px solid ${tokens.colorNeutralStroke2}`,
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'flex-start',
    overflowWrap: 'anywhere',
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  quote: {
    maxWidth: '100%',
    margin: `${tokens.spacingVerticalXXS} 0 0`,
    fontStyle: 'italic',
    color: tokens.colorNeutralForeground2,
  },
});

/** Where a node got its information. A click shows the passage in the document. */
export function Source({ source }: { readonly source: SourceRef }) {
  const styles = useStyles();
  const { actions } = useRoom();
  const document = useDocument(source.documentId);
  const focusTarget = useRestoreFocusTarget();
  const url = webAddress(source.url);
  // Found by an agent on the internet, so it was never a document on this map.
  const isFound = source.documentId === '';
  return (
    <div className={styles.source}>
      {document?.hasText ? (
        <Link
          as="button"
          {...focusTarget}
          onClick={() => {
            actions.openDocument(document.id, source);
          }}
        >
          {source.title}
        </Link>
      ) : (
        <span>{source.title}</span>
      )}
      <Caption1 className={styles.muted}>
        {[
          source.location,
          isFound && strings.internet.found,
          !isFound &&
            document === null &&
            (source.documentId === importedDocumentId
              ? strings.documents.sourceImported
              : strings.documents.sourceRemoved),
        ]
          .filter(Boolean)
          .join(' · ')}
      </Caption1>
      {source.snippet && (
        <blockquote className={styles.quote}>
          <Markdown text={source.snippet} />
        </blockquote>
      )}
      {url && (
        <Link href={url} target="_blank" rel="noopener noreferrer">
          {strings.documents.openPage}
        </Link>
      )}
    </div>
  );
}
