import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import type { MapApi } from '../api/backend';
import { ApiError } from '../api/httpApi';
import { ChatPanel } from '../chat/ChatPanel';
import type { DocumentList, MapDocument, MapRole, Phase, SourceRef } from '../map/types';
import { strings } from '../strings';
import { documentList, mapDocument } from '../test/mapFixture';
import { message, renderInRoom } from '../test/testRoom';
import { DocumentPreview } from './DocumentPreview';
import { useDocumentUpdates } from './documents';
import { DocumentsPanel } from './DocumentsPanel';
import { Source } from './Source';

const texts = strings.documents;

interface Options {
  readonly documents?: readonly MapDocument[];
  readonly list?: Partial<DocumentList>;
  readonly role?: MapRole;
  readonly phase?: Phase;
  readonly api?: Partial<MapApi>;
  readonly source?: SourceRef;
  readonly withChat?: boolean;
}

function Content({ source, withChat }: Options) {
  useDocumentUpdates();
  return (
    <>
      {withChat ? <ChatPanel /> : <DocumentsPanel />}
      {source && <Source source={source} />}
      <DocumentPreview />
    </>
  );
}

async function open({ documents = [], list, role, phase = 'Seed', api, ...content }: Options = {}) {
  // What the server has; a test can change it.
  const server = { documents };
  const opened = await renderInRoom(<Content {...content} />, {
    map: { phase },
    messages: content.withChat
      ? [message('m1', { kind: 'System', content: 'Added.', documentId: 'count' })]
      : [],
    ...(role && { role }),
    api: {
      listDocuments: () => Promise.resolve({ ...documentList(server.documents), ...list }),
      ...api,
    },
  });
  return { ...opened, server };
}

const openMenu = async (title: string) => {
  await userEvent.click(await screen.findByRole('button', { name: texts.more(title) }));
};
const menuItems = () => screen.getAllByRole('menuitem').map((item) => item.textContent);

describe('DocumentsPanel', () => {
  it('shows how far each document is', async () => {
    await open({
      documents: [
        mapDocument('a', { isTruncated: true }),
        mapDocument('b', { status: 'Processing', hasText: false }),
        mapDocument('c', { status: 'Failed', hasText: false, error: 'It has a password.' }),
      ],
    });

    expect(await screen.findByRole('button', { name: 'a.pdf' })).toBeInTheDocument();
    expect(screen.getByText(texts.truncated)).toBeInTheDocument();
    expect(screen.getByText(texts.reading)).toBeInTheDocument();
    expect(screen.getByText('It has a password.')).toBeInTheDocument();
    // There is nothing to read yet.
    expect(screen.queryByRole('button', { name: 'b.pdf' })).not.toBeInTheDocument();
  });

  it('adds files one by one and keeps the ones that were refused', async () => {
    const addFile = vi.fn((_: string, file: File) =>
      file.name === 'macro.docx'
        ? Promise.reject(new ApiError(400, 'This file has macros.'))
        : Promise.resolve(),
    );
    await open({ api: { addFile }, list: { maxFileMegabytes: 1 } });
    const picker = await screen.findByLabelText(texts.addFiles, { selector: 'input' });

    fireEvent.change(picker, {
      target: {
        files: [
          new File(['x'], 'plan.docx'),
          new File(['x'], 'macro.docx'),
          new File([new Uint8Array(1024 * 1024 + 1)], 'large.pdf'),
        ],
      },
    });

    expect(await screen.findByText('This file has macros.')).toBeInTheDocument();
    expect(screen.getByText(texts.tooLarge(1))).toBeInTheDocument();
    expect(screen.queryByText('plan.docx')).not.toBeInTheDocument();
    // The large one is not even sent.
    expect(addFile.mock.calls.map(([, file]) => file.name)).toEqual(['plan.docx', 'macro.docx']);

    await userEvent.click(screen.getByRole('button', { name: texts.dismiss('macro.docx') }));
    expect(screen.queryByText('macro.docx')).not.toBeInTheDocument();
  });

  it('adds files that are dropped on it', async () => {
    const addFile = vi.fn(() => Promise.resolve());
    await open({ api: { addFile } });
    await screen.findByText(texts.empty);
    const box = document.querySelector('[data-drop-files]');
    const file = new File(['x'], 'notes.md');

    if (box) {
      fireEvent.drop(box, { dataTransfer: { files: [file] } });
    }

    await waitFor(() => {
      expect(addFile).toHaveBeenCalledWith('map', file);
    });
  });

  it('adds a link, and explains why one is refused', async () => {
    const addLink = vi
      .fn<MapApi['addLink']>()
      .mockRejectedValueOnce(new ApiError(400, 'This address is not public.'))
      .mockResolvedValue();
    await open({ api: { addLink } });
    const field = await screen.findByLabelText(texts.link);

    await userEvent.type(field, 'example.com/a{Enter}');
    expect(await screen.findByText('This address is not public.')).toBeInTheDocument();
    expect(field).toHaveValue('example.com/a');

    await userEvent.click(screen.getByRole('button', { name: texts.addLink }));
    await waitFor(() => {
      expect(field).toHaveValue('');
    });
    expect(addLink).toHaveBeenLastCalledWith('map', 'https://example.com/a');
  });

  it('follows what happens on the server', async () => {
    const { server, events } = await open();
    await screen.findByText(texts.empty);

    server.documents = [mapDocument('new')];
    act(() => {
      events().onDocument({ mapId: 'map', documentId: 'new', status: 'Ready', error: null });
    });

    expect(await screen.findByText('new.pdf')).toBeInTheDocument();
  });

  it('only lets viewers read and download', async () => {
    await open({ documents: [mapDocument('a')], role: 'Viewer' });

    await openMenu('a.pdf');

    expect(menuItems()).toEqual([texts.download]);
    expect(screen.queryByText(texts.addFiles)).not.toBeInTheDocument();
    expect(screen.queryByLabelText(texts.link)).not.toBeInTheDocument();
  });

  it('reads a link again, and a file only when that went wrong', async () => {
    const readDocumentAgain = vi.fn(() => Promise.resolve());
    await open({
      phase: 'Ground',
      documents: [
        mapDocument('ok'),
        mapDocument('bad', { status: 'Failed', hasText: false }),
        mapDocument('link', { kind: 'Link', format: 'WebPage', url: 'https://example.com' }),
      ],
      api: { readDocumentAgain },
    });

    await openMenu('ok.pdf');
    expect(menuItems()).toEqual([texts.download, texts.delete]);
    await userEvent.keyboard('{Escape}');

    await openMenu('bad.pdf');
    expect(menuItems()).toEqual([texts.download, strings.common.tryAgain, texts.delete]);
    await userEvent.keyboard('{Escape}');

    await openMenu('link.pdf');
    expect(menuItems()).toEqual([texts.openPage, texts.readAgain, texts.delete]);
    await userEvent.click(screen.getByRole('menuitem', { name: texts.readAgain }));
    expect(readDocumentAgain).toHaveBeenCalledWith('map', 'link');
  });

  it('asks before it deletes', async () => {
    const deleteDocument = vi.fn(() => Promise.resolve());
    const { server } = await open({ documents: [mapDocument('a')], api: { deleteDocument } });

    await openMenu('a.pdf');
    await userEvent.click(screen.getByRole('menuitem', { name: texts.delete }));
    const dialog = screen.getByRole('alertdialog', { hidden: true });
    expect(within(dialog).getByText(texts.deleteText('a.pdf'))).toBeInTheDocument();
    expect(deleteDocument).not.toHaveBeenCalled();

    server.documents = [];
    await userEvent.click(within(dialog).getByText(texts.delete));

    expect(deleteDocument).toHaveBeenCalledWith('map', 'a');
    expect(await screen.findByText(texts.empty)).toBeInTheDocument();
  });

  it('says when documents are not set up or the map is full', async () => {
    await open({ list: { isAvailable: false } });
    expect(await screen.findByText(texts.notSetUp)).toBeInTheDocument();
    expect(screen.queryByText(texts.addFiles)).not.toBeInTheDocument();
  });

  it('says when the map is full', async () => {
    await open({ documents: [mapDocument('a')], list: { maxDocuments: 1 } });
    expect(await screen.findByText(texts.full(1))).toBeInTheDocument();
    expect(screen.queryByText(texts.addFiles)).not.toBeInTheDocument();
  });
});

describe('drafting branches', () => {
  it('asks the Facilitator from the chat', async () => {
    const draftFromDocument = vi.fn(() => Promise.resolve());
    await open({ documents: [mapDocument('count')], withChat: true, api: { draftFromDocument } });

    await userEvent.click(await screen.findByRole('button', { name: texts.draftFromThis }));

    expect(draftFromDocument).toHaveBeenCalledWith('map', 'count');
  });

  it.each<[string, Options]>([
    ['after the first phase', { phase: 'Diverge' }],
    ['for viewers', { role: 'Viewer' }],
    ['after the document was deleted', { documents: [] }],
  ])('is not offered %s', async (_, options) => {
    const listDocuments = vi.fn(() =>
      Promise.resolve(documentList(options.documents ?? [mapDocument('count')])),
    );
    await open({ ...options, withChat: true, api: { listDocuments } });
    await waitFor(() => {
      expect(listDocuments).toHaveBeenCalled();
    });
    await screen.findByText(/Added\./);

    expect(screen.queryByRole('button', { name: texts.draftFromThis })).not.toBeInTheDocument();
  });
});

describe('a source', () => {
  const source: SourceRef = {
    kind: 'Document',
    documentId: 'count',
    title: 'count.pdf',
    location: 'Page 2',
    snippet: 'On working days 2,400 cyclists cross it.',
    url: null,
    passageId: 'p2',
  };
  const count = mapDocument('count');
  const getDocumentText = () =>
    Promise.resolve({
      document: count,
      passages: [
        { id: 'p1', text: 'An introduction.', page: 1, section: null },
        { id: 'p2', text: source.snippet ?? '', page: 2, section: null },
      ],
    });

  it('shows the passage in the document', async () => {
    await open({ documents: [count], source, withChat: true, api: { getDocumentText } });

    await userEvent.click(await screen.findByRole('button', { name: 'count.pdf' }));

    const used = await screen.findByRole('group', { name: texts.usedPassage, hidden: true });
    expect(used).toHaveTextContent('2,400 cyclists');
    expect(screen.getByText('An introduction.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: texts.page(2), hidden: true })).toBeInTheDocument();
  });

  it('says so when the quote is no longer there', async () => {
    const gone = { ...source, snippet: 'Something else.' };
    await open({ documents: [count], source: gone, withChat: true, api: { getDocumentText } });

    await userEvent.click(await screen.findByRole('button', { name: 'count.pdf' }));

    expect(await screen.findByText(texts.passageGone)).toBeInTheDocument();
  });

  it('stays readable after the document was removed', async () => {
    await open({ source, withChat: true });

    expect(await screen.findByText(`Page 2 · ${texts.sourceRemoved}`)).toBeInTheDocument();
    expect(screen.getByText(source.snippet ?? '')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'count.pdf' })).not.toBeInTheDocument();
  });
});
