import type { MapInfo, RelationSuggestion } from '../map/types';
import { fileNameFrom } from '../common/download';
import type { MapApi } from './backend';

/** An answer of the API that is not a success. */
export class ApiError extends Error {
  constructor(
    readonly status: number,
    message: string,
  ) {
    super(message);
  }
}

export type GetToken = () => Promise<string>;

export function createHttpApi(getToken: GetToken, baseUrl = ''): MapApi {
  async function request(path: string, method = 'GET', body?: unknown): Promise<Response> {
    const isFile = body instanceof Blob;
    const response = await fetch(`${baseUrl}/api${path}`, {
      method,
      headers: {
        authorization: `Bearer ${await getToken()}`,
        ...(body === undefined
          ? {}
          : { 'content-type': isFile ? 'application/octet-stream' : 'application/json' }),
      },
      ...(body === undefined ? {} : { body: isFile ? body : JSON.stringify(body) }),
    });
    if (!response.ok) {
      throw new ApiError(response.status, await readProblem(response));
    }
    return response;
  }

  // The API and these types are kept in step by hand; see map/types.ts.
  async function get<T>(path: string): Promise<T> {
    return (await (await request(path)).json()) as T;
  }

  const map = (id: string) => `/maps/${encodeURIComponent(id)}`;
  const document = (mapId: string, id: string) =>
    `${map(mapId)}/documents/${encodeURIComponent(id)}`;

  return {
    listAgents: () => get('/agents'),
    listMaps: () => get('/maps'),
    getMap: (id) => get(map(id)),
    createMap: async (newMap) => (await (await request('/maps', 'POST', newMap)).json()) as MapInfo,
    deleteMap: async (id) => {
      await request(map(id), 'DELETE');
    },
    listDeletedMaps: () => get('/maps/deleted'),
    restoreMap: async (id) =>
      (await (await request(`${map(id)}/restore`, 'POST')).json()) as MapInfo,
    suggestRelation: async (id, fromId, toId) => {
      const response = await request(`${map(id)}/relation-suggestion`, 'POST', { fromId, toId });
      return response.status === 204 ? null : ((await response.json()) as RelationSuggestion);
    },
    updateSettings: async (id, change) => {
      await request(map(id), 'PATCH', change);
    },
    startAgents: async (id) => {
      await request(`${map(id)}/agents/start`, 'POST');
    },
    getMapUsage: (id) => get(`${map(id)}/usage`),
    getMyUsage: () => get('/me/usage'),
    listRuns: (id) => get(`${map(id)}/runs`),
    estimateRun: (id, rounds) => get(`${map(id)}/runs/estimate?rounds=${String(rounds)}`),
    getSnapshot: (id) => get(`${map(id)}/snapshot`),
    getOperations: (id, since) => get(`${map(id)}/operations?since=${String(since)}`),
    getMessages: (id, before) =>
      get(`${map(id)}/messages${before ? `?before=${encodeURIComponent(before)}` : ''}`),
    listDocuments: (id) => get(`${map(id)}/documents`),
    addFile: async (id, file) => {
      const path = `${map(id)}/documents?fileName=${encodeURIComponent(file.name)}`;
      await request(path, 'POST', file);
    },
    addLink: async (id, url) => {
      await request(`${map(id)}/documents/links`, 'POST', { url });
    },
    getDocumentText: (mapId, id) => get(`${document(mapId, id)}/text`),
    getDocumentFile: async (mapId, id) => (await request(`${document(mapId, id)}/file`)).blob(),
    readDocumentAgain: async (mapId, id) => {
      await request(`${document(mapId, id)}/read-again`, 'POST');
    },
    draftFromDocument: async (mapId, id) => {
      await request(`${document(mapId, id)}/draft`, 'POST');
    },
    deleteDocument: async (mapId, id) => {
      await request(document(mapId, id), 'DELETE');
    },
    exportMap: async (id, format, image) => {
      const response = image
        ? await request(`${map(id)}/export/word`, 'POST', image)
        : await request(`${map(id)}/export/${format}`);
      return {
        content: await response.blob(),
        fileName: fileNameFrom(response.headers.get('content-disposition')) ?? 'map',
      };
    },
    importMap: async (file) =>
      (await (await request('/maps/import', 'POST', file)).json()) as MapInfo,
  };
}

/** The API explains errors as "problem details"; something in between may answer with anything. */
async function readProblem(response: Response): Promise<string> {
  try {
    const problem = (await response.json()) as { detail?: unknown; title?: unknown };
    const text = problem.detail ?? problem.title;
    if (typeof text === 'string') {
      return text;
    }
  } catch {
    // Not JSON.
  }
  return `${String(response.status)} ${response.statusText}`.trim();
}
