# Kevin Miller Site architecture

## Purpose

kevinmmiller.us is a static personal publishing site for Kevin M. Miller. The
repository owns source content, publication rules, static generation, validation,
and GitHub Pages delivery.

## System boundary

Every page is build-time static HTML except `/search/`. Search is the one
feature with browser-side application state (a query, a year filter, an index
that loads or fails, results), so it is the one place Limen and WebAssembly are
used. No other page downloads JavaScript or WebAssembly; `verify-site` enforces
that.

```
Markdown + front matter
        |
        v
F# source discovery and parsing
        |
        v
ValidatedPost
        |
        v
Markdown rendering + editorial projection
        |
        v
RenderedDocument
        |
        v
PublishableArtifact
        |
        v
verified static files
        |
        v
GitHub Pages
```

## Responsibility map

### F# publishing system

`src/KevinMiller.Site/` owns:

- source discovery;
- legacy filename identity;
- front-matter parsing;
- metadata and publication validation;
- route generation and collision detection;
- Markdown rendering through the application-owned Markdig boundary;
- related-writing projection from explicit tags/categories;
- Home, archive, article, and static-page projection;
- Atom and RSS feeds and sitemap generation;
- the search index (`search/index.json`), one entry per essay;
- historical-route compatibility;
- deterministic-output verification;
- generated-route/link/asset/module verification;
- the forbidden-framework (Knockout) and content-preservation gates;
- sha256-verified restore of pinned Echelon component releases (`restore`).

`src/KevinMiller.Site.Search/` owns the search domain (index wire format,
normalization, ranking). It is pure and shared by the build (which writes the
index) and the engine (which reads it).

`src/KevinMiller.Site.Engine/` owns search application state, the legal
transition function, effect requests (HTTP for the index, Replace navigation for
shareable URLs) and the view projection, behind Limen's generated F# contract.
`Dispatch.handle` is its only impure edge: one cell of state and JSON in/out.

`src/KevinMiller.Site.Wasm/` publishes the engine to .NET WebAssembly. Its one
C# `[JSExport]` forwards a Limen message to `Dispatch.handle`.

### Forma

Forma 1.3.1 owns shared presentation semantics, layout, responsive behavior,
accessibility behavior, and the marketing/content shell. Editorial pages load
`forma-marketing.css`; `/search/`, which uses application patterns (search
field, select, inline message, empty state), loads `forma-all.css`, as Forma's
bundle contract requires. The Echelon theme 1.1.3 (Balanced Charcoal and Bronze)
loads after Forma with `data-forma-brand="echelon"`. The site has no CSS of its
own.

### Folio

Folio 0.4.3 owns article and print composition. Articles use Folio's
journal/article recipe (`.ef-article`, `.ef-article-header`, `.ef-meta-list`,
`.ef-longform`, `data-kicker`, `data-subtitle`), and Folio's `print.css` is
loaded for `media="print"`, so screen presentation has one owner (Forma) and
paper/PDF another (Folio). Markdown conversion stays in F#: Folio assigns
Markdown conversion to the consumer.

### Ordo

Ordo 1.2.0 supplies repository engineering constraints and structural
verification. Strict verification is expected to pass. Structural failures are
fixed by changing architecture, not by permanently weakening the gate.

### Praxis

Praxis 3.1.4 owns work tracking, provenance, validation, telemetry, and durable
handoff. KMM-SITE-001 is the umbrella migration work item.

### Limen

Limen 0.9.1 is the browser kernel for `/search/` only. Its `BrowserKernel` owns
DOM binding (`data-event`, `data-bind-*`, `data-text`, `data-each`), browser
effects and the protocol handshake; the F# engine owns every decision. The
transport (`site-src/app/search.js`) loads the .NET runtime and moves serialized
messages; responses are decoded by Limen's generated codec before they are
trusted. The page ships complete, inert HTML first, and states its failure
plainly (with a path to the archive) if WebAssembly cannot start.

Pinned component releases are listed in `echelon.lock.json` and restored, after
sha256 verification, into `vendor/` (not committed).

## Publication states

The legal article pipeline is:

`ParsedDocument -> ValidatedPost -> RenderedDocument -> PublishableArtifact`

`ValidatedPost` is private to the domain constructor. Invalid metadata cannot
construct one. Drafts may become rendered compatibility pages but cannot
transition to `PublishableArtifact`.

## Effects boundary

Domain validation and projections are pure. File discovery, reading, writing,
asset copying, and output-directory replacement live in `SiteBuild`.

## Public compatibility

Historical article routes are derived from dated source filenames. The durable
pre-cutover HTML route baseline is `migration/legacy-html-routes.txt`.

Legacy slugs containing reserved URL characters keep their physical output
identity while public URLs encode the path segment correctly.

Three historical drafts were accidentally emitted by the legacy Node generator.
Their old routes are preserved with noindex compatibility pages, but draft body
content is not republished and drafts never enter the archive, feed, sitemap, or
related-writing projection.

## Verification boundary

A releasable artifact must pass:

- sha256-verified restore of every pinned Echelon artifact, and byte-identical
  publication of each;
- the forbidden-framework gate (no Knockout in source, manifests, vendored
  files or output);
- static-page script policy (only `/search/` runs script);
- Folio print wiring on every article;
- WebAssembly runtime completeness and module-import resolution;
- search-index agreement with the published articles;
- content preservation against `migration/content-baseline.tsv` (route,
  title, image count, indexing directive for all pre-migration pages);
- F# build and unit tests (publishing, search domain, engine transitions and
  the Limen JSON boundary);
- content and route validation;
- deterministic-output verification;
- historical-route parity;
- generated local-link and asset verification;
- shell-structure checks;
- Praxis validation;
- strict Ordo verification;
- browser checks at 1280, 768, 390, and 320 px;
- axe WCAG 2.2 A/AA;
- keyboard, skip-link, touch-target, 200% text, text-spacing, reduced-motion,
  forced-colors, print, and JavaScript-disabled checks;
- functional end-to-end checks (`tests/browser/echelon.spec.mjs`): navigation,
  archive, article, internal links, feeds and sitemap, print/PDF, and search on
  the real WebAssembly runtime, including its loading, empty, failed-index and
  failed-runtime states;
- UI-LAYOUT-INTERACTION conformance with schema-valid evidence.

GitHub Pages receives only the artifact that passes these gates.
