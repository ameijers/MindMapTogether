import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useBackend } from '../api/backend';
import { ApiError } from '../api/httpApi';
import type { DocumentPassage, MapDocument, SourceRef } from '../map/types';
import { useLive, useMapStore, useCanEdit, useRoom } from '../room/RoomContext';
import { strings } from '../strings';

const keyOf = (mapId: string) => ['documents', mapId] as const;

/** The documents and links of this map. */
export function useDocuments() {
  const { api } = useBackend();
  const { info } = useRoom();
  return useQuery({
    queryKey: keyOf(info.id),
    queryFn: () => api.listDocuments(info.id),
    // The live connection tells when something changes.
    staleTime: Infinity,
  });
}

/** Undefined while we do not know yet; null when the document is no longer on the map. */
export function useDocument(documentId: string): MapDocument | null | undefined {
  const { data } = useDocuments();
  return data && (data.documents.find((document) => document.id === documentId) ?? null);
}

/** Keeps the list up to date, for as long as the map is open. */
export function useDocumentUpdates(): void {
  const { info } = useRoom();
  const queryClient = useQueryClient();
  const version = useLive((state) => state.documentsVersion);
  // Also when no panel shows them: the server goes on reading when somebody looks at the list.
  useDocuments();

  useEffect(() => {
    if (version > 0) {
      void queryClient.invalidateQueries({ queryKey: keyOf(info.id) });
    }
  }, [version, info.id, queryClient]);
}

/** The text does not change until the document is read again. */
export function useDocumentText(document: MapDocument) {
  const { api } = useBackend();
  const { info } = useRoom();
  return useQuery({
    queryKey: ['document-text', info.id, document.id, document.readAt],
    queryFn: () => api.getDocumentText(info.id, document.id),
    staleTime: Infinity,
  });
}

/** Drafting the first branches only makes sense at the start, and only editors get an answer. */
export function useCanDraft(document: MapDocument | null | undefined): boolean {
  const canEdit = useCanEdit();
  const isSeed = useMapStore((state) => state.view?.phase === 'Seed');
  return canEdit && isSeed && document?.hasText === true;
}

export function useDocumentActions() {
  const { api } = useBackend();
  const { info, ui, actions } = useRoom();
  const queryClient = useQueryClient();

  const refresh = () => queryClient.invalidateQueries({ queryKey: keyOf(info.id) });

  /** Says so when it did not work. */
  async function attempt(work: () => Promise<unknown>): Promise<void> {
    try {
      await work();
    } catch (error) {
      actions.notify(explain(error));
    }
  }

  function removeUpload(id: string) {
    ui.setState(({ uploads }) => ({ uploads: uploads.filter((upload) => upload.id !== id) }));
  }

  return {
    refresh,
    removeUpload,

    /** One after the other, so that the limits of the map hold and memory use stays low. */
    addFiles: async (files: readonly File[], maxMegabytes: number): Promise<void> => {
      const items = files.map((file) => ({
        file,
        upload: {
          id: crypto.randomUUID(),
          title: file.name,
          error:
            file.size > maxMegabytes * 1024 * 1024
              ? strings.documents.tooLarge(maxMegabytes)
              : null,
        },
      }));
      ui.setState(({ uploads }) => ({
        uploads: [...uploads, ...items.map((item) => item.upload)],
      }));
      for (const { file, upload } of items.filter((item) => item.upload.error === null)) {
        try {
          await api.addFile(info.id, file);
          await refresh();
          removeUpload(upload.id);
        } catch (error) {
          ui.setState(({ uploads }) => ({
            uploads: uploads.map((item) =>
              item.id === upload.id ? { ...item, error: explain(error) } : item,
            ),
          }));
        }
      }
    },

    readAgain: (documentId: string) =>
      attempt(async () => {
        await api.readDocumentAgain(info.id, documentId);
        await refresh();
      }),

    draft: (documentId: string) =>
      attempt(async () => {
        await api.draftFromDocument(info.id, documentId);
        // That is where the Facilitator answers.
        actions.showTab('chat');
      }),

    download: (document: MapDocument) =>
      attempt(async () => {
        save(await api.getDocumentFile(info.id, document.id), document.title);
      }),
  };
}

/** The server explains what is wrong; anything else is a problem on the way. */
export function explain(error: unknown): string {
  return error instanceof ApiError && error.status < 500
    ? error.message
    : strings.documents.notReached;
}

function save(content: Blob, fileName: string): void {
  const url = URL.createObjectURL(content);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName;
  link.click();
  // Not at once: the browser may still have to start.
  setTimeout(() => {
    URL.revokeObjectURL(url);
  }, 60_000);
}

/** Only web addresses: an agent may have found this one in a document. */
export function webAddress(url: string | null): string | null {
  return url && /^https?:\/\//i.test(url) ? url : null;
}

/**
 * The passage that a source is about, or -1. The quote counts: after a document has been read again,
 * the same id can belong to another passage.
 */
export function findPassage(passages: readonly DocumentPassage[], source: SourceRef): number {
  const byId = passages.findIndex((passage) => passage.id === source.passageId);
  if (!source.snippet) {
    return byId;
  }
  const quote = plain(source.snippet.replace(/…$/, ''));
  const hasQuote = (passage: DocumentPassage | undefined) =>
    passage !== undefined && plain(passage.text).includes(quote);
  return hasQuote(passages[byId]) ? byId : passages.findIndex(hasQuote);
}

const plain = (text: string) => text.replace(/\s+/g, ' ').trim();
