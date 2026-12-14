import {
  Button,
  Caption1,
  Dialog,
  DialogActions,
  DialogBody,
  DialogContent,
  DialogSurface,
  DialogTitle,
  makeStyles,
  Menu,
  MenuItem,
  MenuItemLink,
  MenuList,
  MenuPopover,
  MenuTrigger,
  mergeClasses,
  MessageBar,
  MessageBarBody,
  Spinner,
  tokens,
  Tooltip,
  useRestoreFocusTarget,
} from '@fluentui/react-components';
import {
  ArrowClockwiseRegular,
  ArrowDownloadRegular,
  BranchForkRegular,
  DeleteRegular,
  DocumentPdfRegular,
  DocumentTextRegular,
  GlobeRegular,
  MoreHorizontalRegular,
  OpenRegular,
  SlideTextRegular,
  type FluentIcon,
} from '@fluentui/react-icons';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useBackend } from '../api/backend';
import { clampLines } from '../common/clamp';
import { timeAgo } from '../common/time';
import type { DocumentFormat, MapDocument } from '../map/types';
import { useCanEdit, useRoom } from '../room/RoomContext';
import { strings } from '../strings';
import { explain, useCanDraft, useDocumentActions, webAddress } from './documents';

const icons: Record<DocumentFormat, FluentIcon> = {
  Pdf: DocumentPdfRegular,
  Word: DocumentTextRegular,
  PowerPoint: SlideTextRegular,
  Markdown: DocumentTextRegular,
  Text: DocumentTextRegular,
  WebPage: GlobeRegular,
};

const useStyles = makeStyles({
  item: {
    display: 'flex',
    alignItems: 'flex-start',
    columnGap: tokens.spacingHorizontalS,
  },
  icon: {
    flexShrink: 0,
    marginTop: '2px',
    fontSize: '18px',
    color: tokens.colorNeutralForeground3,
  },
  text: {
    flexGrow: 1,
    minWidth: 0,
    display: 'flex',
    flexDirection: 'column',
  },
  title: {
    ...clampLines(2),
    overflowWrap: 'anywhere',
    padding: 0,
    border: 'none',
    borderRadius: tokens.borderRadiusSmall,
    backgroundColor: 'transparent',
    color: tokens.colorNeutralForeground1,
    fontFamily: 'inherit',
    fontSize: tokens.fontSizeBase300,
    lineHeight: tokens.lineHeightBase300,
    textAlign: 'left',
  },
  readable: {
    cursor: 'pointer',
    ':hover': { textDecorationLine: 'underline' },
    ':focus-visible': {
      outline: `${tokens.strokeWidthThick} solid ${tokens.colorStrokeFocus2}`,
    },
  },
  muted: {
    color: tokens.colorNeutralForeground3,
  },
  error: {
    color: tokens.colorPaletteRedForeground1,
    overflowWrap: 'anywhere',
  },
  reading: {
    display: 'flex',
    alignItems: 'center',
    columnGap: tokens.spacingHorizontalXS,
  },
  dialog: {
    display: 'flex',
    flexDirection: 'column',
    rowGap: tokens.spacingVerticalM,
  },
});

interface DocumentItemProps {
  readonly document: MapDocument;
  readonly isAvailable: boolean;
}

export function DocumentItem({ document, isAvailable }: DocumentItemProps) {
  const styles = useStyles();
  const { actions } = useRoom();
  const { title, hasText, format } = document;
  const Icon = icons[format];
  const focusTarget = useRestoreFocusTarget();
  return (
    <li className={styles.item}>
      <Icon className={styles.icon} aria-hidden />
      <div className={styles.text}>
        {hasText ? (
          <button
            type="button"
            {...focusTarget}
            className={mergeClasses(styles.title, styles.readable)}
            title={title}
            onClick={() => {
              actions.openDocument(document.id);
            }}
          >
            {title}
          </button>
        ) : (
          <span className={styles.title} title={title}>
            {title}
          </span>
        )}
        <State document={document} />
      </div>
      <DocumentMenu document={document} isAvailable={isAvailable} />
    </li>
  );
}

function State({ document }: { readonly document: MapDocument }) {
  const styles = useStyles();
  const { status, error, pageCount, isTruncated, format, addedBy, addedAt } = document;
  switch (status) {
    case 'Processing':
      return (
        <Caption1 className={mergeClasses(styles.muted, styles.reading)}>
          <Spinner size="extra-tiny" aria-hidden />
          {strings.documents.reading}
        </Caption1>
      );
    case 'Failed':
      return <Caption1 className={styles.error}>{error ?? strings.common.failed}</Caption1>;
    case 'Ready':
      return (
        <>
          <Caption1 className={styles.muted} title={strings.documents.addedBy(addedBy.displayName)}>
            {pageCount !== null &&
              `${(format === 'PowerPoint' ? strings.documents.slides : strings.documents.pages)(pageCount)} · `}
            {timeAgo(addedAt)}
          </Caption1>
          {isTruncated && (
            <Caption1 className={styles.muted}>{strings.documents.truncated}</Caption1>
          )}
        </>
      );
  }
}

function DocumentMenu({ document, isAvailable }: DocumentItemProps) {
  const canEdit = useCanEdit();
  const canDraft = useCanDraft(document);
  const { draft, readAgain, download } = useDocumentActions();
  const [isDeleting, setIsDeleting] = useState(false);
  const focusTarget = useRestoreFocusTarget();
  const { id, kind, status, title } = document;
  const url = webAddress(document.url);
  // The text of a file stays the same, so reading that again only helps when it went wrong.
  const canRead =
    canEdit && isAvailable && (status === 'Failed' || (kind === 'Link' && status === 'Ready'));

  return (
    <>
      <Menu>
        <MenuTrigger disableButtonEnhancement>
          <Tooltip content={strings.documents.more(title)} relationship="label">
            <Button
              {...focusTarget}
              appearance="subtle"
              size="small"
              icon={<MoreHorizontalRegular />}
            />
          </Tooltip>
        </MenuTrigger>
        <MenuPopover>
          <MenuList>
            {canDraft && (
              <MenuItem
                icon={<BranchForkRegular />}
                onClick={() => {
                  void draft(id);
                }}
              >
                {strings.documents.draft}
              </MenuItem>
            )}
            {url && (
              <MenuItemLink
                icon={<OpenRegular />}
                href={url}
                target="_blank"
                rel="noopener noreferrer"
              >
                {strings.documents.openPage}
              </MenuItemLink>
            )}
            {kind === 'File' && (
              <MenuItem
                icon={<ArrowDownloadRegular />}
                onClick={() => {
                  void download(document);
                }}
              >
                {strings.documents.download}
              </MenuItem>
            )}
            {canRead && (
              <MenuItem
                icon={<ArrowClockwiseRegular />}
                onClick={() => {
                  void readAgain(id);
                }}
              >
                {status === 'Failed' ? strings.common.tryAgain : strings.documents.readAgain}
              </MenuItem>
            )}
            {canEdit && (
              <MenuItem
                icon={<DeleteRegular />}
                onClick={() => {
                  setIsDeleting(true);
                }}
              >
                {strings.documents.delete}
              </MenuItem>
            )}
          </MenuList>
        </MenuPopover>
      </Menu>
      <DeleteDialog
        document={document}
        isOpen={isDeleting}
        onClose={() => {
          setIsDeleting(false);
        }}
      />
    </>
  );
}

interface DeleteDialogProps {
  readonly document: MapDocument;
  readonly isOpen: boolean;
  readonly onClose: () => void;
}

function DeleteDialog({ document, isOpen, onClose }: DeleteDialogProps) {
  const styles = useStyles();
  const { api } = useBackend();
  const { info } = useRoom();
  const { refresh } = useDocumentActions();
  const { mutate, isPending, error } = useMutation({
    mutationFn: () => api.deleteDocument(info.id, document.id),
    onSuccess: () => {
      // The dialog first lets go of the rest of the page, which it hides from screen readers.
      onClose();
      setTimeout(() => {
        void refresh();
      });
    },
  });

  return (
    <Dialog
      open={isOpen}
      modalType="alert"
      onOpenChange={(_, { open }) => {
        if (!open) {
          onClose();
        }
      }}
    >
      <DialogSurface>
        <DialogBody>
          <DialogTitle>{strings.documents.deleteTitle}</DialogTitle>
          <DialogContent className={styles.dialog}>
            {strings.documents.deleteText(document.title)}
            {error && (
              <MessageBar intent="error">
                <MessageBarBody>{explain(error)}</MessageBarBody>
              </MessageBar>
            )}
          </DialogContent>
          <DialogActions>
            <Button onClick={onClose}>{strings.common.cancel}</Button>
            <Button
              appearance="primary"
              disabled={isPending}
              onClick={() => {
                mutate();
              }}
            >
              {strings.documents.delete}
            </Button>
          </DialogActions>
        </DialogBody>
      </DialogSurface>
    </Dialog>
  );
}
