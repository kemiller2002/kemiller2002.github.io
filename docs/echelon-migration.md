# Echelon-native migration of kevinmmiller.us

Work item: KMM-SITE-020. Branch: `claude/confident-gauss-6utxzp`. Baseline:
`main` at `37e4a74`.

## What was there before

| Area | Baseline (`main` at 37e4a74) |
| --- | --- |
| Generator | F# (`src/KevinMiller.Site`, Markdig), already static |
| Presentation | Forma 0.3.0 `forma-echelon-marketing.css` (pinned in `forma.lock`) plus a site-owned `site-src/assets/site.css` |
| Browser JavaScript | None |
| Limen / Folio | Not used |
| Pages | 173 HTML pages: 162 published essays, 3 noindex draft-compatibility pages, 8 site pages |
| Feeds | Atom (`feed.xml`), sitemap |
| Tests | 27 F# unit tests; Playwright responsive/axe suite; UI-LAYOUT-INTERACTION conformance |

### Where Knockout actually was

Knockout was never part of this repository: not in its tree, its history or the
live site. It is used only by the separate, undeployed repository
`kemiller2002/personal-website`, whose `index.html` loads Knockout 3.5.1 from a
CDN and calls `ko.applyBindings`. This migration therefore makes Knockout's
absence here a permanent, enforced property rather than removing code from this
repository. `verify-site` fails if any of these appear in source, tests,
manifests, lock files, CI workflows, vendored files or generated output:

- a Knockout script, CDN URL or package version reference
- a Knockout package dependency
- a Knockout module import
- the `ko.*` runtime API
- a Knockout `data-bind="…"` attribute (Limen's attributes are `data-bind-<property>`)

The gate was exercised against injected regressions: a CDN `<script>` in a page,
a `data-bind="visible: ready"` attribute and a `"knockout": "3.5.1"`
dependency in `tests/browser/package.json`. Each failed verification with exit
code 1. Unit tests cover the same patterns.

## What is there now

| Responsibility | Owner | Version |
| --- | --- | --- |
| Application and content processing | F# (`KevinMiller.Site`, `.Search`, `.Engine`) | .NET 10 |
| Interactive runtime (search only) | F# engine on .NET WebAssembly, Limen browser kernel | Limen 0.9.1 |
| Screen presentation | Forma | 1.3.1 |
| Brand (Balanced Charcoal and Bronze) | Echelon theme | 1.1.3 |
| Article and print composition | Folio | 0.4.3 |
| Publishing states, engineering constraints | Ordo | 1.2.0 (unchanged) |
| Work, provenance, evidence | Praxis | 3.1.4 (unchanged) |

Pins live in `echelon.lock.json` (release-asset URL plus sha256). The F#
`restore` command downloads each asset and writes nothing unless the checksum
matches. For tarballs it extracts only the listed entries into `vendor/`.
Limen's F# packages (`EchelonFoundry.Limen.Contract`, `.Guest`) are
release-asset NuGet packages, so `nuget.config` maps `EchelonFoundry.*` to the
verified local folder only.

### Inventory of changes

| Item | Change |
| --- | --- |
| `site-src/assets/site.css` | Deleted; the site has no CSS of its own |
| `forma.lock`, Forma 0.3 install and `check-site-css` CI steps | Replaced by `echelon.lock.json` and `restore` |
| Page shell (`RenderingCore.fs`) | Forma 1.x shell, Echelon brand, Folio print stylesheet, RSS/Atom alternates, favicon. Navigation: Writing, Search, Work, Speaking, About, Contact; the brand link is the home destination |
| Home, archive, site pages | Redesigned with Forma marketing patterns. Long sentences moved from `h1` to `forma-statement` so the display scale stays readable |
| Articles | Forma documentation layout (navigation rail, prose content, "On this page" outline) composed with Folio's article recipe. Adds reading time, topics, JSON-LD `BlogPosting`, rel next/prev |
| Code blocks | `pre.forma-code` labelled scroll regions |
| `/search/` (new) | The one interactive page (details below) |
| `rss.xml`, `robots.txt` (new) | RSS 2.0 alongside Atom; sitemap includes `/search/` |
| `Articles.fs` (new) | Shared derived facts (excerpt, reading time, topics, search entries). Excerpts skip a leading heading that repeats the title |
| `Vendor.fs` (new) | Pure restore plan (verify, extract) plus one I/O edge |
| `Verification.fs` | Rewritten as pure gate functions; new gates listed in README |
| `migration/content-baseline.tsv` (new) | Route, robots, image count and title for all 173 baseline pages |
| Tests | 31 new F# unit tests (58 total); `tests/browser/echelon.spec.mjs` (18 functional end-to-end tests); responsive/axe suite extended to `/search/` and the article layout; conformance contract updated |
| CI | Restore, `wasm-tools`, WebAssembly publish, new tests in both workflows |

### The interactive boundary: `/search/`

Search is the only feature with browser-side application state, so it is the
only page that loads JavaScript or WebAssembly. `verify-site` rejects script on
any other page.

- **F# owns every decision.** `SearchEngine.transition` is a pure, total
  function. On start it requests the index (HTTP effect). Typing and the year
  filter replace the address (Navigation `Replace`, no history entry per
  keystroke). Stale index responses are ignored by correlation id. Each failure
  becomes a stated reason. `Projection.project` produces Limen's view state.
- **Limen owns the browser.** Limen's `BrowserKernel` binds the page's
  `data-event`, `data-bind-*`, `data-text` and `data-each` attributes. It
  performs effects and verifies the handshake. The engine answers with
  `Handshake.answer offer Handshake.coreOnly`, and an incompatible contract is
  rejected with no effects.
- **The transport is about 80 lines of site JavaScript** (`site-src/app/search.js`).
  It loads `dotnet.js`, calls the single `[JSExport]`, and decodes every answer
  with Limen's generated codec before trusting it. It keeps no application
  state. This is the only site-authored JavaScript.
- **Progressive enhancement.** The page ships complete HTML with inert
  controls, a `<noscript>` explanation and links to the archive. If WebAssembly
  cannot start, the page says so and points to the archive.

The engine is the shared search domain (`KevinMiller.Site.Search`) used both
at build time (to write `search/index.json`) and in the browser (to read and
rank it). The ranking scores are exact title match 8, title prefix 5, topic 4,
summary 2 and body 1; every term must match.

## Decisions

1. **Folio does not process Markdown here.** Folio's ownership table assigns
   "JATS, Markdown, or domain-model conversion" to the consumer. Markdig in F#
   converts Markdown. Folio owns article composition (recipe classes) and print
   (`print.css`, `media="print"`). It is not claimed to do more.
2. **Ordo stays governance-only.** It is a methodology and structural
   verification tool, not a build orchestrator, so it has no build role.
3. **Forma bundles follow Forma's contract.** Editorial pages load
   `forma-marketing.css` (111 KB, 19 KB gzip). `/search/` uses application
   patterns that are only in `forma-all.css` (423 KB, 69 KB gzip), so only that
   page loads it.
4. **Legacy duplicate essays.** Five essays are published at two historical URLs
   each. Both URLs are kept. Search lists each essay once, at the cleaner slug.
5. **No site CSS.** Every visual need was met with Forma, Echelon or Folio
   classes and attributes. Where the bound `hidden` state conflicted with a
   Forma component's `display`, the binding moved to an unstyled wrapper rather
   than adding CSS (see findings).

## Findings for the Echelon component repositories

No component was modified. These were found while integrating them:

- **Forma: component `display` rules defeat the `hidden` attribute.** Only
  `.forma-startup[hidden]` has a guard, so `.forma-index[hidden]`,
  `.forma-inline-message[hidden]` and `.forma-empty-state[hidden]` stay
  visible. Any data-bound show/hide (Limen's `data-bind-hidden`) hits this.
  Candidate fix: a foundation rule `[hidden] { display: none !important }` or
  per-component guards.
- **Forma: no long-title heading scale in the marketing bundle.** The Echelon
  `h1` display size (up to 7.25rem) suits short heroes only. Essay titles of up
  to 119 characters needed the documentation layout, whose content area steps
  `h1` down to the `h2` scale.
- **Forma: `forma-breadcrumbs` is in `forma-all.css` only.** In a marketing
  page it renders as a plain list.
- **Limen: `BrowserKernel.start()` settles only after the first response's
  effects complete.** The engine's first view is applied at once, but a host
  that waits for `start()` before enabling controls waits for the initial HTTP
  request (up to its timeout). Documenting this in Limen's host guide would
  help.

## Evidence

All results below were produced in this session against the generated
`dist-v2/`.

| Check | Result |
| --- | --- |
| `dotnet test` (publishing, search, engine, Limen JSON boundary) | 58 passed, 0 failed |
| `validate` | 165 sources: 162 publishable, 3 drafts, 0 errors, 8 pre-existing warnings |
| `verify-build` (two builds, byte-compare) | Deterministic |
| `verify-site` (all gates, including Knockout and content baseline) | Passed, 0 warnings |
| Content baseline (173 pre-migration routes: title, image count, robots) | 173/173 identical; 174 HTML pages now (adds `/search/`) |
| `echelon.spec.mjs` (functional e2e, real WebAssembly) | 18 passed |
| `site.spec.mjs` (4 widths, axe WCAG 2.2 A/AA incl. `/search/`, keyboard, 200% text, reduced motion, forced colors, print, no-JS) | 53 passed |
| UI-LAYOUT-INTERACTION conformance | 600 passed; evidence schema-valid, 11 surfaces, 0 failing |

### Performance

Measured in headless Chromium against a local static server. "Slow 4G" means
150 ms latency, 1.6 Mbps down and a 4× CPU slowdown, at a 390 px viewport.
Compressed sizes are computed with brotli or gzip on the transferred bodies.

| Page | Requests | Raw | Brotli | JS | WebAssembly | FCP (slow 4G) | Ready (slow 4G) |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Article (baseline) | 8 | 213 KB | 127 KB | 0 | 0 | 896 ms | — |
| Article (now) | 10 | 283 KB | 139 KB | 0 | 0 | 1264 ms | — |
| Home (now) | 10 | 286 KB | 138 KB | 0 | 0 | 1284 ms | — |
| Archive (now) | 10 | 378 KB | 153 KB | 0 | 0 | 1796 ms | — |
| Search (now) | 40 | 4443 KB | 1500 KB | 561 KB | 3064 KB | 3416 ms | 24.7 s to interactive search |

On desktop with no throttling, search is interactive in about 0.6 s.

The largest search assets (gzip) are the .NET runtime `dotnet.native.wasm`
(481 KB), `System.Private.CoreLib` (400 KB), `Limen.Contract` (229 KB) and the
index (76 KB). Articles download no script and no WebAssembly.

## Unfinished work and limitations

These are open; none is hidden by a passing check.

- **Article first paint is about 370 ms slower on slow 4G than baseline.** The
  cause is five render-blocking stylesheets (Forma, two Echelon theme files,
  Echelon fonts) and self-hosted fonts. The total compressed weight is close to
  baseline. Not yet addressed.
- **Search on a slow mobile connection takes about 25 s to become
  interactive.** The .NET runtime is about 1.5 MB compressed. The static page
  is usable meanwhile: it states that search is loading and links the archive.
  Reducing this (for example by trimming `Limen.Contract`, or a non-.NET
  engine) is a Limen or .NET packaging question, not attempted here.
- **Fourteen essays open with a heading that repeats their title.** It is shown
  under the article `h1`. Author content was preserved unchanged. Excerpts and
  search summaries skip the repeated title.
- **`<noscript>` rendering is verified from served HTML, not visually.**
  Playwright's script-disabled mode does not change Chromium's parser scripting
  flag.
- **No upstream issues or pull requests were filed** for the findings above.
  This session's GitHub access is limited to this repository.
- **CI needed a pinned SDK.** GitHub's ubuntu runner image preinstalls .NET
  SDK 11, which `dotnet` selected over the 10.0.x that `setup-dotnet` installs
  when `global.json` had no `sdk` entry. The WebAssembly publish then failed for
  want of the `wasm-tools-net10` workload. `global.json` now pins the 10 band
  (`rollForward: latestFeature`). With that, the pull request's CI passed:
  58 unit tests, deterministic build, `verify-site`, 71 browser tests
  (`site.spec.mjs` and `echelon.spec.mjs`) and 600 conformance checks.
