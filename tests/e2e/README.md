# Gamma ERP in the browser (Playwright)

The specs drive the screens of the Docker stack (`deploy/docker-compose.yml`): the web container with the screens, the API behind it and
PostgreSQL. Each run starts on a database that is empty, as its own compose project (`gamma-erp-e2e`, the screens on
http://127.0.0.1:8091, the database on 5435), so it never touches a development database.

```sh
cd tests/e2e
npm ci
npx playwright install --with-deps chromium   # retry if it stalls; or use an installed browser (below)
npm run e2e                 # builds the images, starts the stack, runs every spec, removes the stack
KEEP_STACK=1 npm run e2e    # leaves the stack running to look around (http://127.0.0.1:8091)
npm test                    # the specs only, against a stack already running (E2E_BASE_URL to aim elsewhere)
npm run lint                # type-check the specs
E2E_BROWSER=msedge npm test # Edge (or chrome) as installed, instead of Playwright's Chromium: handy on Windows
```

There is no public sign-up, so the global setup makes the company the way an installation does:
1. `create-company` in the stack's API container (`e2e.owner`, company `E2E Tregtia`, code `E2E`; test values only);
2. the owner's first sign-in, which asks for their own password (the first one is given by `create-company`);
3. the data every spec may rely on, through the MCP server with the first Claude token `create-company` prints: the cash desk "Arka".

What it made is kept in `.e2e-state.json` (ignored by git), so a kept stack runs again without making it twice. Each test makes its own
rows, named with the run's stamp, so one failing test doesn't stop the ones after it. Failures keep a trace and a screenshot in
`test-results/`; `npx playwright show-report report` opens the last report. Menu items are opened through All menus (`/menus`), which lists
the whole menu whatever module the side menu shows.

| Spec | What it covers |
|---|---|
| 01 first sign-in | the owner's home page with "Finish your company", a single company with no group to add to; a user made through Claude choosing their own password at the first sign-in, refused while the two differ or it is the one given |
| 02 registers | a client added, found and changed with its history; a product; a row refused without its required properties; the cost centres as a tree grid; a point of sale added by its kind |
| 03 documents | a sale saved, posted, its PDF, reversed from the More menu; a new product given its unit, bought and sold, the stock left, the unit in use |
| 04 configuration | a VAT group; a user made, linked to the company, changing the password at the first sign-in; a right given on a register category |
| 05 reports | a client's ledger, the VAT return and the trial balance after a sale, each as Excel and PDF |

The CI runs them only when started by hand (Actions › Checks › Run workflow, "e2e" ticked). Still to come: the point of sale's screens, period
close, a depreciation run, the skins, accessibility checks and screenshot comparisons of `/kit`.

## Related

- [Start here](../../AGENTS.md): the map of this repository
- [Architecture](../../.md/architecture.md)
