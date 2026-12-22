import { FullConfig, chromium } from '@playwright/test';
import { spawnSync } from 'node:child_process';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { FIRST_PASSWORD, OWNER, READY, browserChannel, mcp } from './specs/support';

const here = dirname(fileURLToPath(import.meta.url));
/** What the setup made, for a kept stack (KEEP_STACK=1) to run again without making it twice. Test values only; ignored by git. */
const STATE = join(here, '.e2e-state.json');

interface State {
  base: string;
  token: string;
}

/**
 * The company the specs share, made as a real installation makes it (there is no public sign-up):
 * 1. `create-company` on the server, in the e2e stack's API container, with a first password;
 * 2. the owner's first sign-in, where that password must be changed (to OWNER.password);
 * 3. the data the specs expect, through the MCP server with the first Claude token that create-company prints: the cash desk "Arka".
 * A stack kept from an earlier run already has all of it.
 */
export default async function globalSetup(config: FullConfig): Promise<void> {
  const base = config.projects[0].use.baseURL!;
  const kept = existsSync(STATE) ? (JSON.parse(readFileSync(STATE, 'utf8')) as State) : null;
  if (kept?.base === base && (await signsIn(base))) {
    return;
  }

  const token = createCompany();
  await firstSignIn(base);
  await fixtures(base, token);
  writeFileSync(STATE, JSON.stringify({ base, token } satisfies State));
}

/** Runs create-company in the API container; answers the first Claude token it prints. */
function createCompany(): string {
  const compose = ['compose', '-p', process.env.E2E_PROJECT ?? 'gamma-erp-e2e', '-f', join(here, '..', '..', 'deploy', 'docker-compose.yml'),
    '--env-file', join(here, 'e2e.env')];
  // No shell: Git Bash would otherwise rewrite /app/... into a Windows path.
  const run = spawnSync('docker', [...compose, 'exec', '-T', '-e', `ERP_ADMIN_PASSWORD=${FIRST_PASSWORD}`, 'erp', 'dotnet', '/app/Gamma.Erp.Api.dll',
    'create-company', '--username', OWNER.username, '--country', 'AL', '--company', OWNER.company, '--code', OWNER.code], { encoding: 'utf8' });
  const output = `${run.stdout ?? ''}${run.stderr ?? ''}`;
  const token = /First Claude token:\s*(\S+)/.exec(output)?.[1];
  if (run.status !== 0 || !token) {
    throw new Error(`create-company did not make the e2e company (exit ${run.status}):\n${output}`);
  }
  return token;
}

/** The owner's first sign-in: the password create-company gave must be changed before the screens open. */
async function firstSignIn(base: string): Promise<void> {
  const browser = await chromium.launch({ channel: browserChannel() });
  try {
    const page = await browser.newPage({ baseURL: base });
    await page.goto('/');
    await page.waitForURL('**/account/login**');
    await page.fill('input[name=username]', OWNER.username);
    await page.fill('input[name=password]', FIRST_PASSWORD);
    await page.click('button[type=submit]');
    await page.waitForSelector('input[name=current]');
    await page.fill('input[name=current]', FIRST_PASSWORD);
    await page.fill('input[name=password]', OWNER.password);
    await page.fill('input[name=confirm]', OWNER.password);
    await page.click('button[type=submit]');
    await page.waitForSelector(`${READY}, app-choose-node`);
  } finally {
    await browser.close();
  }
}

/** Whether the owner signs in with the final password (a kept stack). */
async function signsIn(base: string): Promise<boolean> {
  const browser = await chromium.launch({ channel: browserChannel() });
  try {
    const page = await browser.newPage({ baseURL: base });
    await page.goto('/');
    await page.waitForURL('**/account/login**');
    await page.fill('input[name=username]', OWNER.username);
    await page.fill('input[name=password]', OWNER.password);
    await page.click('button[type=submit]');
    return await page.waitForSelector(`${READY}, app-choose-node`, { timeout: 15_000 }).then(() => true, () => false);
  } catch {
    return false;
  } finally {
    await browser.close();
  }
}

/** The data every spec may rely on, made by Claude's tools as an agent would. Each spec makes its own rows besides (named with its stamp). */
async function fixtures(base: string, token: string): Promise<void> {
  const { workplaces: list } = (await mcp(base, token, 'list_workplaces', {})) as { workplaces: { id: string; name?: string; code?: string }[] };
  const company = list.find(p => p.code === OWNER.code || p.name === OWNER.company) ?? list[0];
  if (!company) {
    throw new Error('The e2e owner has no workplace.');
  }
  await mcp(base, token, 'choose_workplace', { id: company.id });
  // The cash desk's required properties have no code in the AL pack: they are given by their English names (the tools take a name when no code fits).
  await mcp(base, token, 'add_cost_center', {
    confirm: true, type: 'CASH_DESK', parent: OWNER.code, name: 'Arka', properties: { Currency: 'ALL', Account: '5311' },
  });
}
