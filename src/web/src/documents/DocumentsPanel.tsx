import {
  Button,
  Caption1,
  Field,
  Input,
  makeStyles,
  mergeClasses,
  Spinner,
  tokens,
  Tooltip,
} from '@fluentui/react-components';
import { ArrowUploadRegular, DismissRegular, LinkAddRegular } from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { useEffect, useRef, useState, type DragEvent } from 'react';
import { useBackend } from '../api/backend';
import type { DocumentList } from '../map/types';
import { useCanEdit, useRoom, useUi } from '../room/RoomContext';
import type { Upload } from '../room/uiStore';
import { strings } from '../strings';
import { DocumentItem } from './DocumentItem';
import { explain, useDocumentActions, useDocuments } from './documents';
import { InternetSwitch } from './InternetSwitch';

/** What the file picker offers. The server looks at the content. */
const fileTypes = '.pdf,.docx,.pptx,.md,.markdown,.txt';

const useStyles = makeStyles({
  panel: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalS,
    paddingBottom: tokens.spacingVerticalS,
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  list: {
    margin: 0,
    padding: 0,
    listStyleType: 'none',
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalXS,
  },
  drop: {
    display: 'flex',
    flexDirection: 'column',
    alignItems: 'center',
    rowGap: tokens.spacingVerticalXS,
    padding: tokens.spacingVerticalM,
    border: `${tokens.strokeWidthThin} dashed ${tokens.colorNeutralStroke1}`,
    borderRadius: tokens.borderRadiusMedium,
    textAlign: 'center',
  },
  dropActive: {
    border: `${tokens.strokeWidthThin} dashed ${tokens.colorBrandStroke1}`,
    backgroundColor: tokens.colorBrandBackground2,
  },
  link: {
    display: 'flex',
    columnGap: tokens.spacingHorizontalXS,
  },
  linkInput: {
    flexGrow: 1,
    minWidth: 0,
  },
  upload: {
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalS,
    overflowWrap: 'anywhere',
  },
  uploadText: {
    flexGrow: 1,
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
  },
});

export function DocumentsPanel() {
  const styles = useStyles();
  const canEdit = useCanEdit();
  const { data, isError, refetch } = useDocuments();
  const uploads = useUi((ui) => ui.uploads);

  if (!data) {
    return (
      <div className={styles.panel}>
        <Caption1 className={styles.muted}>
          {isError ? strings.documents.loadFailed : strings.common.loading}
        </Caption1>
        {isError && (
          <Button
            size="small"
            onClick={() => {
              void refetch();
            }}
          >
            {strings.common.tryAgain}
          </Button>
        )}
      </div>
    );
  }

  const { documents, isAvailable, maxDocuments } = data;
  const isEmpty = documents.length === 0 && uploads.length === 0;
  return (
    <div className={styles.panel}>
      {!isAvailable ? (
        <Caption1 className={styles.muted}>{strings.documents.notSetUp}</Caption1>
      ) : (
        isEmpty && <Caption1 className={styles.muted}>{strings.documents.empty}</Caption1>
      )}
      {!isEmpty && (
        <ul className={styles.list} aria-label={strings.documents.title}>
          {documents.map((document) => (
            <DocumentItem key={document.id} document={document} isAvailable={isAvailable} />
          ))}
          {uploads.map((upload) => (
            <UploadItem key={upload.id} upload={upload} />
          ))}
        </ul>
      )}
      {isAvailable &&
        canEdit &&
        (documents.length < maxDocuments ? (
          <AddDocuments list={data} />
        ) : (
          <Caption1 className={styles.muted}>{strings.documents.full(maxDocuments)}</Caption1>
        ))}
      <InternetSwitch isAvailable={data.isInternetAvailable} />
    </div>
  );
}

function UploadItem({ upload }: { readonly upload: Upload }) {
  const styles = useStyles();
  const { removeUpload } = useDocumentActions();
  return (
    <li className={styles.upload}>
      {upload.error === null && <Spinner size="extra-tiny" aria-hidden />}
      <div className={styles.uploadText}>
        <span>{upload.title}</span>
        {upload.error === null ? (
          <Caption1 className={styles.muted}>{strings.documents.uploading}</Caption1>
        ) : (
          <Caption1 className={styles.error} role="alert">
            {upload.error}
          </Caption1>
        )}
      </div>
      {upload.error !== null && (
        <Tooltip content={strings.documents.dismiss(upload.title)} relationship="label">
          <Button
            appearance="subtle"
            size="small"
            icon={<DismissRegular />}
            onClick={() => {
              removeUpload(upload.id);
            }}
          />
        </Tooltip>
      )}
    </li>
  );
}

function AddDocuments({ list }: { readonly list: DocumentList }) {
  const styles = useStyles();
  const { addFiles } = useDocumentActions();
  const picker = useRef<HTMLInputElement>(null);
  const [isOver, setIsOver] = useState(false);

  function add(files: FileList | null) {
    void addFiles([...(files ?? [])], list.maxFileMegabytes);
  }

  // A file that lands just beside the box should not replace the whole app.
  useEffect(() => {
    const ignore = (event: Event) => {
      event.preventDefault();
    };
    window.addEventListener('dragover', ignore);
    window.addEventListener('drop', ignore);
    return () => {
      window.removeEventListener('dragover', ignore);
      window.removeEventListener('drop', ignore);
    };
  }, []);

  return (
    <>
      <div
        data-drop-files
        className={mergeClasses(styles.drop, isOver && styles.dropActive)}
        onDragOver={(event: DragEvent) => {
          event.preventDefault();
          setIsOver(true);
        }}
        onDragLeave={() => {
          setIsOver(false);
        }}
        onDrop={(event: DragEvent) => {
          event.preventDefault();
          setIsOver(false);
          add(event.dataTransfer.files);
        }}
      >
        <Button
          icon={<ArrowUploadRegular />}
          onClick={() => {
            picker.current?.click();
          }}
        >
          {strings.documents.addFiles}
        </Button>
        <Caption1 className={styles.muted}>
          {strings.documents.fileHint(list.maxFileMegabytes)}
        </Caption1>
        <input
          ref={picker}
          type="file"
          multiple
          hidden
          accept={fileTypes}
          aria-label={strings.documents.addFiles}
          onChange={(event) => {
            add(event.target.files);
            // So that the same file can be chosen again.
            event.target.value = '';
          }}
        />
      </div>
      <AddLink />
    </>
  );
}

function AddLink() {
  const styles = useStyles();
  const { api } = useBackend();
  const { info } = useRoom();
  const { refresh } = useDocumentActions();
  const [url, setUrl] = useState('');
  const { mutate, isPending, error, reset } = useMutation({
    mutationFn: async () => {
      const address = url.trim();
      // People often leave this out.
      await api.addLink(
        info.id,
        /^[a-z][a-z\d+.-]*:/i.test(address) ? address : `https://${address}`,
      );
      await refresh();
    },
    onSuccess: () => {
      setUrl('');
    },
  });

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        if (url.trim() && !isPending) {
          mutate();
        }
      }}
    >
      <Field
        label={strings.documents.link}
        validationMessage={error ? explain(error) : undefined}
        hint={strings.documents.linkHint}
      >
        {(field) => (
          <div className={styles.link}>
            <Input
              {...field}
              className={styles.linkInput}
              type="text"
              inputMode="url"
              placeholder="https://"
              maxLength={2_000}
              value={url}
              onChange={(_, { value }) => {
                setUrl(value);
                reset();
              }}
            />
            <Tooltip content={strings.documents.addLink} relationship="label">
              <Button type="submit" icon={<LinkAddRegular />} disabled={!url.trim() || isPending} />
            </Tooltip>
          </div>
        )}
      </Field>
    </form>
  );
}
