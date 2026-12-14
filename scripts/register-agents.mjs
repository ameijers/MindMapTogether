// Shows our agents in the Foundry portal, under Build > Agents, with their traces. They keep running
// in our API: Foundry only stores a name, a description and the id that is in the traces.
//
//   npm run register-agents            the Foundry project of the current azd environment
//   npm run register-agents -- <url>   another project endpoint
//
// Uses the sign-in of the Azure CLI. Safe to run again: it only writes what is new or different.

import { execSync } from 'node:child_process';
import { readFileSync } from 'node:fs';

const settings = new URL('../src/MindMapTogether.Api/appsettings.json', import.meta.url);
const run = (command) => execSync(command, { encoding: 'utf8' }).trim();

const endpoint = (process.argv[2] ?? run('azd env get-value FOUNDRY_PROJECT_ENDPOINT')).replace(/\/$/, '');
// The token of the Azure CLI goes with every request.
if (!/^https:\/\/[a-z0-9-]+\.services\.ai\.azure\.com\/api\/projects\/[\w-]+$/i.test(endpoint)) {
  throw new Error(`"${endpoint}" is not the endpoint of a Foundry project.`);
}
const token = run('az account get-access-token --resource https://ai.azure.com --query accessToken -o tsv');

async function call(method, path, body) {
  const response = await fetch(`${endpoint}/agents/${path}?api-version=v1`, {
    method,
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    body: body && JSON.stringify(body),
  });
  if (method === 'GET' && response.status === 404) {
    return null;
  }
  if (!response.ok) {
    throw new Error(`${method} ${path}: ${response.status} ${await response.text()}`);
  }
  return response.json();
}

const { Agents: agents } = JSON.parse(readFileSync(settings, 'utf8').replace(/^\uFEFF/, ''));
for (const [key, { Role: description }] of Object.entries(agents)) {
  // The same id as in AgentRegistry, which becomes gen_ai.agent.id in the traces.
  const id = key.toLowerCase();
  const latest = (await call('GET', id))?.versions?.latest;
  if (latest && latest.definition.kind !== 'external') {
    throw new Error(`The project already has another kind of agent with the name "${id}".`);
  }
  if (latest?.definition.otel_agent_id === id && latest.description === description) {
    console.log(`${id}: already registered`);
    continue;
  }
  await call('POST', `${id}/versions`, {
    description,
    definition: { kind: 'external', otel_agent_id: id },
  });
  console.log(`${id}: ${latest ? 'updated' : 'registered'}`);
}
