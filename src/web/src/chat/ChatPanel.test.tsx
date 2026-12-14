import { act, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { strings } from '../strings';
import { bob, critic, ghost, node } from '../test/mapFixture';
import { message, renderInRoom } from '../test/testRoom';
import { ChatPanel } from './ChatPanel';

const map = { nodes: [node('root', null), node('Pricing', 'root'), ghost('Rent', 'root')] };
const input = () => screen.getByRole('textbox', { name: strings.chat.placeholder });
const itemOf = (kind: string) => document.querySelector(`[data-kind="${kind}"]`);

describe('messages', () => {
  it('keeps a raised hand closed until somebody wants to read it', async () => {
    const hand = message('1', {
      author: critic,
      kind: 'HandRaise',
      content: 'The price is too low.',
      linkedNodeIds: ['Pricing'],
    });
    await renderInRoom(<ChatPanel />, { map, messages: [hand] });
    const line = screen.getByRole('button', { name: 'Critic raised a hand about “Pricing”' });

    expect(line).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByText('The price is too low.')).not.toBeInTheDocument();

    await userEvent.click(line);
    expect(screen.getByText('The price is too low.')).toBeInTheDocument();
  });

  it('shows every kind in its own way', async () => {
    await renderInRoom(<ChatPanel />, {
      map,
      messages: [
        message('1', { content: 'Hello' }),
        message('2', { kind: 'Summary', content: 'So far' }),
        message('3', { kind: 'Checkpoint', content: 'Have a look' }),
        message('4', { kind: 'System', content: 'Bob joined' }),
      ],
    });

    expect(itemOf('Message')).toHaveTextContent('Bob');
    expect(itemOf('Summary')).toHaveTextContent(strings.chat.summary);
    expect(itemOf('Checkpoint')).toHaveTextContent(strings.chat.checkpoint);
    expect(itemOf('System')).toHaveTextContent('Bob joined');
    expect(itemOf('System')?.querySelector('.fui-Avatar')).toBeNull();
  });

  it('formats markdown, but loads and runs nothing from a message', async () => {
    await renderInRoom(<ChatPanel />, {
      messages: [
        message('1', {
          content: [
            '**Bold** for @Alice and `@Alice`',
            '<img src="https://example.com/a.png" onerror="alert(1)">',
            '![picture](https://example.com/b.png)',
            '[bad](javascript:alert(1)) [good](https://example.com)',
          ].join('\n\n'),
        }),
      ],
    });
    const log = screen.getByRole('log');

    expect(within(log).getByText('Bold').tagName).toBe('STRONG');
    expect(log.querySelectorAll('[data-mention="alice"]')).toHaveLength(1);
    expect(log.querySelector('img')).toBeNull();
    expect(screen.getByText('bad')).not.toHaveAttribute('href', expect.stringContaining('script'));
    expect(screen.getByRole('link', { name: 'good' })).toHaveAttribute(
      'rel',
      expect.stringContaining('noopener'),
    );
  });

  it('highlights linked nodes while the pointer is on a message', async () => {
    const { room } = await renderInRoom(<ChatPanel />, {
      map,
      messages: [message('1', { content: 'About the price', linkedNodeIds: ['Pricing'] })],
    });

    await userEvent.hover(screen.getByText('About the price'));
    expect([...room.ui.getState().highlighted]).toEqual(['Pricing']);
    await userEvent.unhover(screen.getByText('About the price'));
    expect(room.ui.getState().highlighted.size).toBe(0);

    await userEvent.click(screen.getByRole('button', { name: 'Pricing' }));
    expect(room.ui.getState().selectedNodeId).toBe('Pricing');
  });

  it('accepts all suggestions that came with a message', async () => {
    const { submit } = await renderInRoom(<ChatPanel />, {
      map,
      messages: [message('1', { author: critic, runId: 'run' })],
    });

    await userEvent.click(screen.getByRole('button', { name: strings.chat.acceptAll(1) }));

    expect(submit).toHaveBeenCalledWith({ kind: 'AcceptRun', runId: 'run' });
  });

  it('shows who is typing', async () => {
    const { events } = await renderInRoom(<ChatPanel />);

    act(() => {
      events().onPresence({
        mapId: 'map',
        presenceId: 'p',
        userId: bob.id,
        displayName: bob.displayName,
        isOnline: true,
        isTyping: true,
      });
    });

    expect(screen.getByText(strings.chat.typing(['Bob']))).toBeInTheDocument();
  });
});

describe('agents', () => {
  const questions = [
    { text: 'Who is it for?', options: ['Commuters', 'Tourists'] },
    { text: 'When does it open?', options: [] },
  ];

  it('shows that an agent is thinking, and then what it writes', async () => {
    const { events } = await renderInRoom(<ChatPanel />);
    const tell = (offset: number, delta: string) => {
      act(() => {
        events().onMessageDelta({
          mapId: 'map',
          messageId: '9',
          author: critic,
          offset,
          delta,
          isCancelled: false,
        });
      });
    };

    tell(0, '');
    expect(screen.getByText(strings.chat.thinking('Critic'))).toBeInTheDocument();

    tell(0, 'The price is');
    expect(screen.queryByText(strings.chat.thinking('Critic'))).not.toBeInTheDocument();
    expect(screen.getByText('The price is').closest('li')).toHaveAttribute('aria-busy', 'true');

    act(() => {
      events().onMessage(message('9', { author: critic, content: 'The price is too low.' }));
    });
    expect(screen.queryByText('The price is')).not.toBeInTheDocument();
    expect(screen.getByText('The price is too low.')).toBeInTheDocument();
  });

  it('sends the answers to all questions at once', async () => {
    const { sendMessage } = await renderInRoom(<ChatPanel />, {
      messages: [message('1', { author: critic, questions })],
    });
    const send = screen.getByRole('button', { name: strings.chat.sendAnswers(2) });

    await userEvent.click(send);
    expect(sendMessage).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole('button', { name: 'Commuters' }));
    expect(screen.getByRole('textbox', { name: 'Who is it for?' })).toHaveValue('Commuters');
    await userEvent.type(screen.getByRole('textbox', { name: 'When does it open?' }), 'In May');
    await userEvent.click(send);

    expect(sendMessage).toHaveBeenCalledExactlyOnceWith(
      expect.objectContaining({
        content: '- Who is it for? **Commuters**\n- When does it open? **In May**',
        mentions: [],
      }),
    );
    // Answered, so only the questions stay.
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'Commuters' })).not.toBeInTheDocument();
    });
    expect(screen.getByRole('list', { name: strings.chat.questions })).toBeInTheDocument();
  });

  it('lets an agent with a raised hand speak', async () => {
    const { sendMessage } = await renderInRoom(<ChatPanel />, {
      map,
      messages: [message('1', { author: critic, kind: 'HandRaise', linkedNodeIds: ['Pricing'] })],
    });

    await userEvent.click(screen.getByRole('button', { name: strings.chat.letSpeak }));

    expect(sendMessage).toHaveBeenCalledWith(
      expect.objectContaining({ mentions: ['critic'], linkedNodeIds: ['Pricing'] }),
    );
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: strings.chat.letSpeak })).not.toBeInTheDocument();
    });
  });

  it('asks nothing of somebody who may only read', async () => {
    await renderInRoom(<ChatPanel />, {
      role: 'Viewer',
      messages: [
        message('1', { author: critic, kind: 'HandRaise' }),
        message('2', { author: critic, questions, runId: 'run' }),
      ],
    });

    expect(screen.getByText('Who is it for?')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Commuters' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: strings.chat.letSpeak })).not.toBeInTheDocument();

    await userEvent.type(input(), '@Critic why?');
    expect(screen.getByText(strings.chat.agentsNeedEditor)).toBeInTheDocument();
  });
});

describe('writing a message', () => {
  it('suggests people and agents after an @', async () => {
    const { sendMessage } = await renderInRoom(<ChatPanel />, { map });
    const user = userEvent.setup();

    await user.type(input(), 'Hi @');
    const all = within(screen.getByRole('listbox')).getAllByRole('option');
    expect(all.map((option) => option.textContent)).toContainEqual(
      expect.stringMatching(/^.*Bob$/),
    );
    expect(all).toHaveLength(4);

    await user.type(input(), 'cr');
    expect(screen.getAllByRole('option')).toHaveLength(1);
    await user.keyboard('{Enter}');
    expect(input()).toHaveValue('Hi @Critic ');
    expect(screen.queryByRole('listbox')).not.toBeInTheDocument();

    await user.type(input(), 'and @bo{ArrowDown}{Tab}what do you think?{Enter}');
    expect(sendMessage).toHaveBeenCalledWith(
      expect.objectContaining({
        content: 'Hi @Critic and @Bob what do you think?',
        mentions: ['critic', 'bob'],
      }),
    );
    expect(input()).toHaveValue('');
  });

  it('closes the list with Escape, and Enter then sends', async () => {
    const { sendMessage } = await renderInRoom(<ChatPanel />);

    await userEvent.type(input(), 'Mail me @b{Escape}{Enter}');

    expect(sendMessage).toHaveBeenCalledWith(
      expect.objectContaining({ content: 'Mail me @b', mentions: [] }),
    );
  });

  it('links the selected node when asked to', async () => {
    const { room, sendMessage } = await renderInRoom(<ChatPanel />, { map });
    act(() => {
      room.actions.select('Pricing');
    });

    await userEvent.click(
      screen.getByRole('button', { name: strings.chat.linkSelected('Pricing') }),
    );
    await userEvent.type(input(), 'Too low{Enter}');

    expect(sendMessage).toHaveBeenCalledWith(
      expect.objectContaining({ content: 'Too low', linkedNodeIds: ['Pricing'] }),
    );
  });

  it('keeps a message that could not be sent', async () => {
    const { sendMessage } = await renderInRoom(<ChatPanel />);
    sendMessage.mockRejectedValueOnce(new Error('No connection'));

    await userEvent.type(input(), 'Important{Enter}');
    expect(await screen.findByText(strings.chat.notSent)).toBeInTheDocument();
    expect(screen.getByText('Important')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: strings.common.tryAgain }));
    await waitFor(() => {
      expect(screen.queryByText(strings.chat.notSent)).not.toBeInTheDocument();
    });
    const [first, second] = sendMessage.mock.calls;
    // The server uses this to store it once, also when the first attempt did arrive.
    expect(second?.[0].clientMessageId).toBe(first?.[0].clientMessageId);
  });

  it('tells the others once that somebody is typing', async () => {
    const { sendTyping } = await renderInRoom(<ChatPanel />);

    await userEvent.type(input(), 'Hello');
    expect(sendTyping.mock.calls).toEqual([[true]]);
    await userEvent.type(input(), '{Enter}');
    expect(sendTyping.mock.calls).toEqual([[true], [false]]);
  });

  it('puts the question about a node in the box', async () => {
    const { room } = await renderInRoom(<ChatPanel />, { map });

    act(() => {
      room.actions.askAbout('Pricing', 'Critic', 'is this right?');
    });

    expect(input()).toHaveValue('@Critic is this right?');
    expect(input()).toHaveFocus();
    expect(
      screen.getByRole('button', { name: strings.chat.removeLink('Pricing') }),
    ).toBeInTheDocument();
  });
});
