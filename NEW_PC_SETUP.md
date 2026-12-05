# Setting up another PC for Leash work

Everything needed to continue the build on a second machine — written
2026-12-03, before the GDPR Phase 0 session. Do the steps in order.

## 1. What comes from git, and what does not

**In git** (`git pull` on `main_newDev`): all code, `db/` scripts, the docs
(`AGENTS.md`, `HANDOFF.md`, `STATUS.md`, `ARCHITECTURE.md`,
`deploy/README.md`), the plans (`GDPR_PLAN.md`, `MONITORING_PROMPT.md`), this
file, and the load-test report (`reports/Leash-Monitoring-Load-Test.pdf`).

**Not in git — bring these by hand:**

| What | Where on the old PC | Why |
|---|---|---|
| `.env.local` | repo root | Holds `STAFF_PASSWORD` (staff sign-in for walks) and the reference app's settings. **Secret — never commit it.** Keys: `POSTGRES_PRISMA_URL`, `POSTGRES_URL_NON_POOLING`, `AUTH_SECRET`, `STAFF_PASSWORD`, `LEASH_PAYMENTS`, `EMAIL_DEV_MODE`, `ASSISTANT_ENABLED` |
| Claude Code memory (optional) | `C:\Users\<you>\.claude\projects\d--Developement-Projects-Leash-LeashV1-petcare-app\memory\` | Claude's saved notes on your working rules. Section 6 repeats the rules, so this is optional. The folder name on the new PC follows the repo's path |

## 2. Install

| Tool | Version used | Notes |
|---|---|---|
| Git for Windows | any recent | includes **Git Bash**, which the scripts use |
| .NET SDK | **10.0.401** (any 10.0.x) | `dotnet --version` |
| Node.js | **22.x** (22.23.2 used), npm 10 | `node --version` |
| PostgreSQL | **18.x** with **pgAdmin 4** | service on port 5432. `psql`/`pg_dump` are in `C:\Program Files\PostgreSQL\18\bin`, **not on PATH** — scripts add it |
| Google Chrome | any recent, default install path | headless walks use `C:/Program Files/Google/Chrome/Application/chrome.exe` |
| Claude Code | latest | VS Code extension or CLI |

## 3. Databases

In pgAdmin (connected as `postgres`), Query Tool:

```sql
CREATE ROLE leash LOGIN PASSWORD 'devonly' CREATEDB;
CREATE DATABASE petapp_dev  OWNER leash ENCODING 'UTF8';
CREATE DATABASE petapp_test OWNER leash ENCODING 'UTF8';
CREATE DATABASE petapp_register OWNER leash ENCODING 'UTF8';
```

`devonly` is the local development password the app's
`appsettings.Development.json` expects — **local only, never on a server.**
`CREATEDB` is needed because `db/verify.sh` builds scratch databases, and
the tests create `petapp_test_register` and the restore drill's scratch
database. `petapp_register` is the deleted-accounts register (GDPR Phase 5):
the API fills it itself, so it stays empty here.

Then fill `petapp_dev` (schema + catalogue + demo accounts), in Git Bash at
the repo root:

```bash
export PATH="/c/Program Files/PostgreSQL/18/bin:$PATH"
./deploy/load-db.sh "postgresql://leash:devonly@localhost/petapp_dev"
```

Leave `petapp_test` empty — the test suite rebuilds it on every run.

## 4. Packages

```bash
npm install            # repo root: playwright-core, used by the headless walks
cd web && npm install  # the SPA
```

## 5. Check the machine works

```bash
cd API && dotnet test                              # 1557 passing, ~20 min
cd web && npm run build && npx oxlint src --deny-warnings
./db/verify.sh                                     # ✓ IDENTICAL
```

Run it: `cd API/src/Leash.Api && dotnet run --launch-profile http` (API on
:5001) and `cd web && npm run dev` (site on :5173). Sign in as
`priya.raman@example.com` (admin) with `STAFF_PASSWORD` from `.env.local`,
or `maya.chen@example.com` with `leashdemo123`.

## 6. Working rules (what Claude's memory holds)

- **Commits** as `rehman427`, **no Co-Authored-By line**, one commit per
  finished phase after tests, build, lint and `verify.sh` pass. **The owner
  pushes**, unless they ask Claude to.
- **Dev servers**: the owner may already run the API (:5001) and Vite
  (:5173/5174). Check the ports, use those, never stop them; stop only
  servers Claude started, by process tree.
- **Payments**: Stripe only for the store and Leash Plus (caretakers
  deferred); vets are paid offline and *completed counts as paid*.
- **Reference app** (root `app/`, `lib/`, `components/`, `prisma/`,
  `tests/`): read it, never run or edit it.
- **Secrets**: never print `.env.local` values into a chat or a log.
- **Database changes**: a new `db/changes/NNN_*.sql`, then regenerate
  `db/petapp.sql` from a scratch database and run `./db/verify.sh` in the same
  commit (ARCHITECTURE §2). Apply it to servers by running only the scripts
  their `schema_version` table does not list — **logged in as `leash`**, or
  give the new objects to `leash` afterwards, or the app cannot write to them.

## 7. Where the work stands

- Admin monitoring: **done** (Phases 0–5; STATUS §3-MON).
- GDPR: **plan approved for building, nothing built** (`GDPR_PLAN.md`). Next
  is **Phase 0**; start a new Claude chat with the prompt below.
- Multi-region feature control: after GDPR, not planned in detail yet.

## 8. The prompt to start GDPR Phase 0

```
This repo is Leash, a pet-care app, and this is a second PC. First get the
latest work: `git fetch origin`, switch to `main_newDev`, and
`git pull origin main_newDev` (if the working tree has local changes, stop
and tell me instead of discarding them). Then read NEW_PC_SETUP.md and
check this machine against its sections 2–5: the tools and their versions,
PostgreSQL with the `leash` role and the `petapp_dev` and `petapp_test`
databases, `.env.local` at the repo root (check the keys exist; never print
the values), and `npm install` done at the root and in web/. Tell me what is
missing and wait — don't install anything or create databases without my
OK.

Context: the admin monitoring dashboard is finished (STATUS §3-MON). We are
now starting the GDPR work. Read AGENTS.md, HANDOFF.md §0, STATUS.md §3-MON
and §4, ARCHITECTURE.md, and GDPR_PLAN.md in full. The plan is the brief;
Phase 0 is this session's work. The app is API/ (.NET 10), web/ (React +
Vite) and db/ (PostgreSQL 18); the root folders (app/, lib/, components/,
prisma/, tests/) are the old reference app — never edit or run them.

Then do **Phase 0 — inventory and guardrails** as GDPR_PLAN.md Part D
describes. Show me a short plan first (the shape of PersonalDataMap and
where it lives, how every column and external location gets a rule, the
coverage tests, what you will ask me for U4/U8/U9, and anything in the plan
you would change), wait for my OK, then carry it out:

- Build PersonalDataMap in Leash.Core/Privacy/ following Part C4 (the model
  there is illustrative — refine it, keep its intent): one rule for every
  column of every table in db/petapp.sql, and one for every external
  location in Part C2 (backups, emails, links, logs, Stripe, Google,
  browser storage, exports). Classify per Part C3, marking free-text
  columns and keeping Art. 9, Art. 10, credentials and confidential
  business data distinct. Rules reference purposes (B2) and decisions (B3)
  by id; where a decision is open, record it as provisional, don't block.
- PersonalDataCoverageTests: every column in information_schema of the test
  database has a rule; no rule names a missing column; free-text columns
  are flagged; no credential is exportable; every configured integration
  (Email:*, Payments:*, Auth:Google:*, any HttpClient base address) has an
  external-location rule. Prove each test fails when it should.
- Generate docs/personal-data.md (records-of-processing draft) from the
  map, readable by the client's lawyer, plus docs/dpia-screening.md as
  Phase 0 describes, marked provisional. Ask me whether to commit these two.
- Investigate U4 (caretaker background checks), U8 (infrastructure logs)
  and U9 (staff exports outside the app): check the code for what you can,
  ask me for what only I know, record the answers in GDPR_PLAN.md Part A4.
- Phase 0 changes NO behaviour: no schema change, no migration, no new
  endpoint, no runtime effect. If you find a real defect, write it into
  GDPR_PLAN.md Part A2 rather than fixing it here.
- Update the docs: GDPR_PLAN.md (mark Phase 0 done, what landed, revised
  assumptions), STATUS.md (a new §3-GDPR section and the §4 open-items
  line), HANDOFF.md §0, ARCHITECTURE.md (the privacy-by-design rule: every
  new column, integration or feature adds its map rule in the same commit).

Rules: commit GDPR_PLAN.md with the phase like the other docs. Do not
commit web/dist.zip. Never print secrets from .env.local.

`dotnet test` (1342 at the end of monitoring, ~20 min — run it in the
background), `npm run build`, `npx oxlint src --deny-warnings` and
`./db/verify.sh` must all pass. Commit once, as rehman427 with **no
Co-Authored-By line**; don't push. I may already have the API (:5001) and
Vite (:5173/5174) running — check the ports and use mine; never stop my
servers, and stop any you start by process tree.
```
