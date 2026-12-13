// Starts Vitest from the real spelling of this folder's path.
// On Windows a terminal (VS Code does this) can be in 'c:\...' instead of 'C:\...'. Vitest then loads
// itself twice and reports "failed to find the current suite". Elsewhere this changes nothing.
import { realpathSync } from 'node:fs';
import { join } from 'node:path';
import { pathToFileURL } from 'node:url';

const root = realpathSync.native(process.cwd());
process.chdir(root);
await import(pathToFileURL(join(root, 'node_modules', 'vitest', 'vitest.mjs')).href);
