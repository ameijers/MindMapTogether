import { act, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/httpApi';
import { strings } from '../strings';
import { documentList } from '../test/mapFixture';
import { renderInRoom, settings } from '../test/testRoom';
import { DocumentsPanel } from './DocumentsPanel';
import { Source } from './Source';

describe('Use the internet', () => {
  it('is off until the owner switches it on, and says what that means', async () => {
    const updateSettings = vi.fn(() => Promise.resolve());
    await renderInRoom(<DocumentsPanel />, { api: { updateSettings } });
    const control = await screen.findByRole('switch', { name: strings.internet.label });
    expect(control).not.toBeChecked();
    expect(control).toHaveAccessibleDescription(strings.internet.hint);

    await userEvent.click(control);

    expect(updateSettings).toHaveBeenCalledWith('map', { webResearchEnabled: true });
    expect(control).toBeChecked();
  });

  it('can be seen, but not changed, by the others', async () => {
    const { events } = await renderInRoom(<DocumentsPanel />, { role: 'Editor' });
    expect(await screen.findByText(strings.internet.isOff)).toBeInTheDocument();
    expect(screen.queryByRole('switch')).not.toBeInTheDocument();

    act(() => {
      events().onSettings({ ...settings, webResearchEnabled: true });
    });

    expect(screen.getByText(strings.internet.isOn)).toBeInTheDocument();
    expect(screen.getByText(strings.internet.hintForOthers)).toBeInTheDocument();
  });

  it('stays as it was when the server refuses', async () => {
    await renderInRoom(<DocumentsPanel />, {
      api: {
        updateSettings: () => Promise.reject(new ApiError(403, 'Only the owner can do this.')),
      },
    });
    const control = await screen.findByRole('switch');

    await userEvent.click(control);

    expect(await screen.findByRole('alert')).toHaveTextContent('Only the owner can do this.');
    expect(control).not.toBeChecked();
  });

  it('works without services for documents, but not without models', async () => {
    const listDocuments = () =>
      Promise.resolve({ ...documentList(), isAvailable: false, isInternetAvailable: false });
    await renderInRoom(<DocumentsPanel />, { api: { listDocuments } });

    expect(await screen.findByText(strings.internet.notAvailable)).toBeInTheDocument();
    expect(screen.queryByRole('switch')).not.toBeInTheDocument();
  });

  it('gives sources that were never a document on the map', async () => {
    await renderInRoom(
      <Source
        source={{
          kind: 'Web',
          documentId: '',
          title: 'Lunch survey',
          location: 'example.org',
          snippet: 'Half of them serve soup.',
          url: 'https://example.org/lunch',
        }}
      />,
    );

    expect(screen.getByText(`example.org · ${strings.internet.found}`)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: strings.documents.openPage })).toHaveAttribute(
      'href',
      'https://example.org/lunch',
    );
    expect(screen.queryByText(new RegExp(strings.documents.sourceRemoved))).not.toBeInTheDocument();
  });
});
