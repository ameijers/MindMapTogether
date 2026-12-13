import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError, createHttpApi } from './httpApi';

afterEach(() => {
  vi.unstubAllGlobals();
});

function answerWith(response: Response) {
  const fetch = vi.fn<(url: string, init: RequestInit) => Promise<Response>>(() =>
    Promise.resolve(response),
  );
  vi.stubGlobal('fetch', fetch);
  return { fetch, api: createHttpApi(() => Promise.resolve('token')) };
}

describe('httpApi', () => {
  it('sends the access token along', async () => {
    const { fetch, api } = answerWith(Response.json([]));

    await api.getMessages('a/b', 'm 1');

    const [url, init] = fetch.mock.calls[0] ?? [];
    expect(url).toBe('/api/maps/a%2Fb/messages?before=m%201');
    expect(init?.headers).toMatchObject({ authorization: 'Bearer token' });
  });

  it('passes on the explanation of the server', async () => {
    const { api } = answerWith(
      Response.json({ title: 'Bad Request', detail: 'The title is too long.' }, { status: 400 }),
    );

    const error: unknown = await api
      .createMap({ title: 'x', goal: '', outcomeType: 'Free' })
      .catch((reason: unknown) => reason);

    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 400, message: 'The title is too long.' });
  });

  it('copes with an error page from something in between', async () => {
    const { api } = answerWith(new Response('<html>', { status: 502, statusText: 'Bad Gateway' }));

    await expect(api.listMaps()).rejects.toThrow('502 Bad Gateway');
  });
});
