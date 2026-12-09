# kevinmmiller.us

This repository builds Kevin M. Miller's site with a typed F# publishing
pipeline and the Echelon component systems. Every page is build-time static
HTML except `/search/`, which runs an F# search engine compiled to .NET
WebAssembly behind Limen's browser kernel.

## Architecture

| Responsibility | Owner |
| --- | --- |
| Content discovery, front matter, validation, Markdown (Markdig), routes, feeds, sitemap, search index, static HTML | F# — `src/KevinMiller.Site/` |
| Search domain: index format, normalization, ranking (no browser, no I/O) | F# — `src/KevinMiller.Site.Search/` |
| Search application authority: state, legal transitions, effect requests, view projection behind Limen's JSON contract | F# — `src/KevinMiller.Site.Engine/` |
| WebAssembly host: one `[JSExport]` that hands a Limen message to the engine | `src/KevinMiller.Site.Wasm/` (C# shim, .NET WebAssembly SDK) |
| Browser kernel: DOM binding, events, HTTP and navigation effects, handshake | Limen 0.9.1 (`@echelon-foundry/limen`), vendored unmodified |
| Screen presentation: semantic HTML patterns, tokens, CSS | Forma 1.3.1 (`forma-marketing.css`; `forma-all.css` on `/search/` only) |
| Brand: Balanced Charcoal and Bronze, self-hosted fonts | Echelon theme 1.1.3 |
| Article and print composition (`.ef-article`, `.ef-longform`, print layout) | Folio 0.4.3 `print.css`, loaded for `media="print"` |
| Legal publishing states, engineering constraints | Ordo |
| Work, provenance, validation, evidence, handoff | Praxis |

Markdown conversion is deliberately not Folio's: Folio's own ownership table
assigns "JATS, Markdown, or domain-model conversion" to the consumer, so the
site converts Markdown in F# and hands Folio semantic HTML.

The site contains no Knockout and no other client-side framework. `verify-site`
fails if Knockout returns in source, manifests, vendored files or output.

The only site-authored JavaScript is `site-src/app/search.js` (about 80 lines),
which loads the .NET runtime and moves one serialized Limen message across the
boundary. It holds no application state.

Component releases are pinned in `echelon.lock.json` (URL and sha256 per
release asset). They are restored into `vendor/` (not committed) and published
byte-for-byte.

`migration/legacy-html-routes.txt` and `migration/content-baseline.tsv` are the
durable compatibility baselines for URLs, titles, images and indexing directives
published before the migration. See `docs/echelon-migration.md` for the
migration inventory and decisions.

## Build

Requirements: .NET 10 SDK with the `wasm-tools` workload, and Node 22 for
browser tests only.

```bash
dotnet run --project src/KevinMiller.Site/KevinMiller.Site.fsproj --configuration Release -- restore --root .
```

```bash
dotnet workload install wasm-tools
```

```bash
dotnet publish src/KevinMiller.Site.Wasm/KevinMiller.Site.Wasm.csproj --configuration Release
```

```bash
dotnet build KevinMiller.Site.slnx --configuration Release
```

```bash
dotnet test KevinMiller.Site.slnx --configuration Release --no-build
```

```bash
dotnet run --project src/KevinMiller.Site/KevinMiller.Site.fsproj --configuration Release --no-build -- validate --root .
```

```bash
dotnet run --project src/KevinMiller.Site/KevinMiller.Site.fsproj --configuration Release --no-build -- verify-build --root .
```

```bash
dotnet run --project src/KevinMiller.Site/KevinMiller.Site.fsproj --configuration Release --no-build -- build --root . --out dist-v2
```

```bash
dotnet run --project src/KevinMiller.Site/KevinMiller.Site.fsproj --configuration Release --no-build -- verify-site --root . --out dist-v2
```

Browser tests (from `tests/browser`, with the site served on port 4001):

```bash
python3 -m http.server 4001 --bind 127.0.0.1 --directory dist-v2
```

```bash
npx playwright test site.spec.mjs echelon.spec.mjs --workers=2
```

```bash
npm run ui:conformance
```

## Publishing rules

Published article routes remain in their historical dated form. Drafts never
enter the archive, feeds, sitemap or search index. If an explicit draft was
accidentally published by the legacy generator, the F# build preserves that
historical URL with a noindex compatibility page without republishing the draft
body.

The build fails on invalid content, duplicate routes, missing historical routes,
a changed title, image count or indexing directive on any pre-migration page,
missing local links, assets or module imports, a missing or drifted Echelon
artifact, an incomplete WebAssembly runtime, a search index that disagrees with
the published articles, any return of Knockout, script on a page other than
`/search/`, or nondeterministic output.
