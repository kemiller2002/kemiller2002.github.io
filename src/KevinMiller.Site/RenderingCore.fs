namespace KevinMiller.Site

open System
open System.Globalization
open System.Net

/// Which pinned Forma bundle a page needs. Forma's own bundle contract: a
/// marketing page loads forma-marketing.css; a page that also presents Forma
/// application patterns (search field, select, empty state) loads
/// forma-all.css, which contains the marketing layers as well.
type Presentation =
    | Editorial
    | Interactive

/// Everything the shell needs to know about a page. Pages are values; the
/// shell is a pure function of them.
type Page =
    { Section: string
      OpenGraphType: string
      Title: string
      Description: string
      Canonical: string
      Robots: string option
      Presentation: Presentation
      /// Extra <head> lines (article metadata, structured data).
      Head: string list
      /// ES modules the page boots. Only interactive pages have any.
      Modules: string list
      Content: string }

module RenderingCore =
    let siteUrl = "https://kevinmmiller.us"
    let siteName = "Kevin M. Miller"
    let siteTagline = "Engineering · Systems · Judgment"

    let encode (value: string) : string =
        WebUtility.HtmlEncode(value) |> Option.ofObj |> Option.defaultValue ""

    let routeUrl route =
        if route = "/" then siteUrl else siteUrl + route

    let dateText (date: DateOnly) =
        date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)

    let isoDate (date: DateOnly) =
        date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

    /// Stylesheets in Forma's documented load order: Forma, then the Echelon
    /// brand, the Echelon marketing theme and its self-hosted fonts. Folio's
    /// print stylesheet applies to print media only, so screen presentation
    /// has one owner (Forma) and print has another (Folio).
    let stylesheets presentation =
        let forma =
            match presentation with
            | Editorial -> "/assets/forma/forma-marketing.css"
            | Interactive -> "/assets/forma/forma-all.css"

        [ $"""  <link rel="stylesheet" href="{forma}">"""
          """  <link rel="stylesheet" href="/assets/echelon/echelon.css">"""
          """  <link rel="stylesheet" href="/assets/echelon/echelon-marketing.css">"""
          """  <link rel="stylesheet" href="/assets/echelon/echelon-fonts.css">"""
          """  <link rel="stylesheet" href="/assets/folio/print.css" media="print">""" ]

    let private navigation =
        [ "writing", "/blog/", "Writing"
          "search", "/search/", "Search"
          "work", "/echelon-systems/", "Work"
          "speaking", "/talks.html", "Speaking"
          "about", "/about/", "About"
          "contact", "/contact/", "Contact" ]

    let private navLink current (key, href, label) =
        let currentAttribute = if current = key then " aria-current=\"page\"" else ""
        let variant = if key = "contact" then " data-forma-variant=\"action\"" else ""
        $"""          <li><a class="forma-site-nav__link" href="{href}"{variant}{currentAttribute}>{encode label}</a></li>"""

    let private header current =
        // The brand is the home destination; on the home page it is current.
        let homeCurrent = if current = "home" then " aria-current=\"page\"" else ""
        let links = navigation |> List.map (navLink current) |> String.concat "\n"

        $"""  <header class="forma-site-header">
    <div class="forma-site-header__inner">
      <div class="forma-site-header__identity">
        <a class="forma-site-header__brand" href="/"{homeCurrent}>
          <span class="forma-site-header__mark" aria-hidden="true">KM</span>
          <span class="forma-site-header__name">{siteName}</span>
        </a>
        <p class="forma-site-header__tagline">{siteTagline}</p>
      </div>
      <nav class="forma-site-nav" aria-label="Primary">
        <ul class="forma-site-nav__list">
{links}
        </ul>
      </nav>
    </div>
  </header>"""

    let private footer =
        """  <footer class="forma-site-footer" data-forma-tone="inverse">
    <div class="forma-site-footer__inner">
      <div class="forma-site-footer__main">
        <div>
          <p class="forma-eyebrow">Kevin M. Miller</p>
          <p>Engineering leadership, systems diagnostics, and writing about judgment under constraint.</p>
        </div>
        <nav class="forma-site-footer__nav" aria-label="Footer">
          <ul>
            <li><a href="/blog/">Writing</a></li>
            <li><a href="/search/">Search</a></li>
            <li><a href="/talks.html">Speaking</a></li>
            <li><a href="/about/">About</a></li>
            <li><a href="/contact/">Contact</a></li>
            <li><a href="/feed.xml">Atom feed</a></li>
            <li><a href="/rss.xml">RSS feed</a></li>
          </ul>
        </nav>
      </div>
      <p class="forma-site-footer__note">
        <span>&copy; 2026 Kevin M. Miller</span>
        <span>Published as static HTML with F#, Forma, Folio and Limen</span>
      </p>
    </div>
  </footer>"""

    let render (page: Page) =
        let pageTitle =
            if page.Title = siteName then siteName else $"{encode page.Title} | {siteName}"

        let robots =
            page.Robots
            |> Option.map (fun value -> [ $"""  <meta name="robots" content="{encode value}">""" ])
            |> Option.defaultValue []

        let modules =
            page.Modules
            |> List.map (fun source -> $"""  <script type="module" src="{encode source}"></script>""")

        let head =
            [ """  <meta charset="utf-8">"""
              """  <meta name="viewport" content="width=device-width, initial-scale=1">"""
              $"""  <title>{pageTitle}</title>"""
              $"""  <meta name="description" content="{encode page.Description}">""" ]
            @ robots
            @ [ """  <meta name="color-scheme" content="light dark">"""
                """  <meta name="author" content="Kevin M. Miller">"""
                $"""  <meta property="og:site_name" content="{siteName}">"""
                $"""  <meta property="og:type" content="{encode page.OpenGraphType}">"""
                $"""  <meta property="og:title" content="{encode page.Title}">"""
                $"""  <meta property="og:description" content="{encode page.Description}">"""
                $"""  <meta property="og:url" content="{encode page.Canonical}">"""
                """  <meta name="twitter:card" content="summary">"""
                $"""  <link rel="canonical" href="{encode page.Canonical}">"""
                """  <link rel="alternate" type="application/atom+xml" title="Kevin M. Miller — Writing (Atom)" href="/feed.xml">"""
                """  <link rel="alternate" type="application/rss+xml" title="Kevin M. Miller — Writing (RSS)" href="/rss.xml">"""
                """  <link rel="icon" type="image/svg+xml" href="/favicon.svg">""" ]
            @ page.Head
            @ stylesheets page.Presentation
            @ modules
            |> String.concat "\n"

        $"""<!doctype html>
<html lang="en" data-forma-brand="echelon">
<head>
{head}
</head>
<body class="forma-site" data-forma-layout="marketing">
  <a class="forma-skip-link" href="#main-content">Skip to main content</a>
{header page.Section}
  <main class="forma-site__main" id="main-content" tabindex="-1">
{page.Content}
  </main>
{footer}
</body>
</html>
"""

    /// The common case: an editorial page with no extra head content.
    let page section openGraphType title description canonical content =
        { Section = section
          OpenGraphType = openGraphType
          Title = title
          Description = description
          Canonical = canonical
          Robots = None
          Presentation = Editorial
          Head = []
          Modules = []
          Content = content }

    let shellWithRobots current openGraphType title description canonical robots content =
        render { page current openGraphType title description canonical content with Robots = robots }

    let shell current openGraphType title description canonical content =
        render (page current openGraphType title description canonical content)

    /// The visible action ("Read", "Explore", ...) repeats across items, so the
    /// accessible name adds the item title; it starts with the visible text
    /// (label in name) and is unique per destination (ULI-A06).
    let indexItemWithAction marker eyebrow title summary href action =
        $"""<li class="forma-index__item">
  <p class="forma-index__marker">{encode marker}</p>
  <div class="forma-index__heading">
    <p class="forma-eyebrow">{encode eyebrow}</p>
    <h3 class="forma-index__title">{encode title}</h3>
  </div>
  <p class="forma-index__summary">{encode summary}</p>
  <a class="forma-index__link" href="{encode href}" aria-label="{encode action}: {encode title}">{encode action}</a>
</li>"""

    let indexItem marker eyebrow title summary href =
        indexItemWithAction marker eyebrow title summary href "Read"

    let sectionHeading eyebrow headingId title (intro: string option) (aside: string option) =
        let introHtml = intro |> Option.map (fun text -> $"\n      <p>{encode text}</p>") |> Option.defaultValue ""

        let asideHtml =
            aside
            |> Option.map (fun html -> $"\n    <div class=\"forma-section-heading__aside\">{html}</div>")
            |> Option.defaultValue ""

        $"""  <header class="forma-section-heading">
    <div class="forma-section-heading__text">
      <p class="forma-eyebrow">{encode eyebrow}</p>
      <h2 id="{headingId}">{encode title}</h2>{introHtml}
    </div>{asideHtml}
  </header>"""
