namespace KevinMiller.Site

open System

module RenderingEditorial =
    open RenderingCore

    let private postIndexItem marker eyebrow (post: ValidatedPost) =
        indexItem marker eyebrow (ValidatedPost.title post) (Articles.excerpt 180 post) (ValidatedPost.route post)

    let private postCard eyebrow (post: ValidatedPost) =
        $"""    <li>
      <article class="forma-card">
        <p class="forma-eyebrow">{encode eyebrow}</p>
        <h3 class="forma-card__title"><a class="forma-card__link" href="{encode (ValidatedPost.route post)}">{encode (ValidatedPost.title post)}</a></h3>
        <p>{encode (Articles.excerpt 160 post)}</p>
        <p class="forma-card__footer"><time datetime="{isoDate (Articles.date post)}">{dateText (Articles.date post)}</time> · {Articles.readingMinutes post} min read</p>
      </article>
    </li>"""

    let private workCard (eyebrow: string, name: string, summary: string, href: string) =
        $"""    <li>
      <article class="forma-card">
        <p class="forma-eyebrow">{encode eyebrow}</p>
        <h3 class="forma-card__title"><a class="forma-card__link" href="{encode href}">{encode name}</a></h3>
        <p>{encode summary}</p>
      </article>
    </li>"""

    let home (posts: ValidatedPost list) =
        let published = Articles.published posts
        let since =
            published
            |> List.tryLast
            |> Option.map (fun oldest -> $"Published here since {(Articles.date oldest).Year}")
            |> Option.defaultValue "Published here"

        let latest =
            match published with
            | newest :: _ ->
                $"""  <aside class="forma-hero__aside" aria-labelledby="latest-title">
    <article class="forma-card">
      <p class="forma-eyebrow">Latest essay · <time datetime="{isoDate (Articles.date newest)}">{dateText (Articles.date newest)}</time></p>
      <h2 class="forma-card__title" id="latest-title"><a class="forma-card__link" href="{encode (ValidatedPost.route newest)}">{encode (ValidatedPost.title newest)}</a></h2>
      <p>{encode (Articles.excerpt 200 newest)}</p>
      <p class="forma-card__footer">{Articles.readingMinutes newest} min read</p>
    </article>
  </aside>"""
            | [] -> ""

        let recent =
            published
            |> List.skip (min 1 published.Length)
            |> List.truncate 6
            |> List.mapi (fun index post ->
                postIndexItem (sprintf "%02d" (index + 1)) (dateText (Articles.date post)) post)
            |> String.concat "\n"

        // Earlier technical writing stays discoverable: the most recent essays
        // published before 2020, chosen deterministically from the archive.
        let fromArchive =
            published
            |> List.filter (fun post -> (Articles.date post).Year < 2020)
            |> List.truncate 3
            |> List.map (fun post -> postCard (string (Articles.date post).Year) post)
            |> String.concat "\n"

        let work =
            [ "Engineering practice", "Echelon Foundry", "Advisory, research, and engineering systems for consequential software decisions.", "https://echelonfoundry.com"
              "State and legality", "Ordo", "State-Directed Engineering: explicit state, legal transitions, capabilities, obligations, and evidence.", "https://github.com/kemiller2002/ordo"
              "Work and evidence", "Praxis", "Repository work, provenance, execution evidence, validation, and durable handoff.", "https://github.com/kemiller2002/praxis"
              "Presentation and boundaries", "Forma, Folio + Limen", "Semantic presentation through Forma, print through Folio, and Limen for explicit browser/application boundaries — the systems this site is built with.", "https://github.com/kemiller2002/forma" ]
            |> List.map workCard
            |> String.concat "\n"

        let experience =
            [ indexItemWithAction "2020–25" "Director of Engineering" "Ren" "Led nine engineering teams; release flow moved from six weeks to two days while operating cost and hotfix pressure fell." "/about/" "About"
              indexItemWithAction "2018–20" "Senior Developer" "T2 Systems" "Stabilized large deployment footprints, built CLR diagnostics, and improved delivery practices across production environments." "/about/" "About"
              indexItemWithAction "2015–18" "Development Manager" "TCC Software Solutions" "Led public-sector and enterprise engineering work with an emphasis on architecture, delivery discipline, and operational clarity." "/about/" "About" ]
            |> String.concat "\n"

        let content =
            $"""<section class="forma-hero" aria-labelledby="home-title">
  <div class="forma-hero__content">
    <p class="forma-eyebrow">{siteTagline}</p>
    <h1 class="forma-hero__title" id="home-title">Kevin M. Miller</h1>
    <p class="forma-statement">I work on software systems where the difficult problem is understanding what is actually true.</p>
    <p class="forma-lead">I work across engineering leadership, system diagnostics, modernization, AI, security, and decision-making under constraint.</p>
    <div class="forma-actions">
      <a class="forma-button" data-forma-variant="primary" href="/blog/">Read the writing</a>
      <a class="forma-button" href="/search/">Search the archive</a>
    </div>
  </div>
{latest}
</section>

<section class="forma-section" aria-label="At a glance">
  <dl class="forma-facts">
    <div class="forma-facts__item"><dt>{published.Length} essays</dt><dd>{since}</dd></div>
    <div class="forma-facts__item"><dt>25+ years</dt><dd>Building, leading and diagnosing software systems</dd></div>
    <div class="forma-facts__item"><dt>Echelon Foundry</dt><dd>Founder; engineering systems that make claims inspectable</dd></div>
  </dl>
</section>

<section class="forma-section" aria-labelledby="recent-writing-title">
{sectionHeading "Recent writing" "recent-writing-title" "Notes on engineering, systems, and judgment" (Some "Long-form work about what happens when the easy explanation is incomplete.") (Some "<a class=\"forma-button\" href=\"/blog/\">View all writing</a>")}
  <ol class="forma-index" aria-label="Recent writing">
{recent}
  </ol>
</section>

<section class="forma-section" aria-labelledby="archive-title" data-forma-tone="surface">
{sectionHeading "From the archive" "archive-title" "Earlier technical writing" (Some "C#, F#, SQL and JavaScript notes from the years before the essays turned to leadership and judgment.") (Some "<a class=\"forma-button\" href=\"/search/\">Search every essay</a>")}
  <ul class="forma-card-grid" data-forma-columns="3" aria-label="From the archive">
{fromArchive}
  </ul>
</section>

<section class="forma-section" aria-labelledby="current-work-title">
{sectionHeading "Current work" "current-work-title" "Engineering systems that make important claims inspectable" None (Some "<a class=\"forma-button\" href=\"/echelon-systems/\">All current work</a>")}
  <ul class="forma-card-grid" data-forma-columns="2" aria-label="Current work">
{work}
  </ul>
</section>

<section class="forma-section" aria-labelledby="experience-title">
{sectionHeading "Selected experience" "experience-title" "Leadership and delivery work" None None}
  <ol class="forma-index" aria-label="Selected experience">
{experience}
  </ol>
</section>

<section class="forma-section" aria-labelledby="more-title">
  <div class="forma-cta">
    <div class="forma-cta__text">
      <p class="forma-eyebrow">Speaking, background, and contact</p>
      <h2 id="more-title">Bring the difficult version of the problem.</h2>
      <p>Talks for engineering and leadership audiences, consulting through Echelon Foundry, and direct contact.</p>
    </div>
    <div class="forma-actions">
      <a class="forma-button" data-forma-variant="primary" href="/contact/">Contact</a>
      <a class="forma-button" href="/talks.html">Speaking</a>
      <a class="forma-button" href="/about/">About</a>
    </div>
  </div>
</section>"""

        shell "home" "website" siteName "Engineering leadership, systems diagnostics, modernization, AI, security, and decision-making under constraint." siteUrl content

    let archive (posts: ValidatedPost list) =
        let published = Articles.published posts

        let byYear =
            published
            |> List.groupBy (fun post -> (Articles.date post).Year)
            |> List.sortByDescending fst

        let yearNavigation =
            byYear
            |> List.map (fun (year, yearPosts) ->
                let count = if yearPosts.Length = 1 then "1 essay" else $"{yearPosts.Length} essays"
                $"""      <li><a class="forma-button" href="#writing-{year}" aria-label="{year}: {count}">{year}</a></li>""")
            |> String.concat "\n"

        let yearSections =
            byYear
            |> List.map (fun (year, yearPosts) ->
                let entries =
                    yearPosts
                    |> List.map (fun post ->
                        let date = Articles.date post
                        let marker = date.ToString("MMM d", Globalization.CultureInfo.InvariantCulture)

                        let eyebrow =
                            match Articles.topics post with
                            | first :: _ -> $"{first} · {Articles.readingMinutes post} min read"
                            | [] -> $"{Articles.readingMinutes post} min read"

                        postIndexItem marker eyebrow post)
                    |> String.concat "\n"

                let count = if yearPosts.Length = 1 then "1 essay" else $"{yearPosts.Length} essays"

                $"""<section class="forma-section" aria-labelledby="writing-{year}">
{sectionHeading count $"writing-{year}" (string year) None (Some $"<a class=\"forma-button\" href=\"#archive-years\" aria-label=\"Back to years from {year}\">Back to years</a>")}
  <ol class="forma-index" aria-label="Writing from {year}">
{entries}
  </ol>
</section>""")
            |> String.concat "\n"

        let content =
            $"""<section class="forma-hero" aria-labelledby="writing-title">
  <div class="forma-hero__content">
    <p class="forma-eyebrow">Essays and technical notes</p>
    <h1 class="forma-hero__title" id="writing-title">Writing</h1>
    <p class="forma-statement">Engineering, systems, leadership, and the evidence behind difficult decisions.</p>
    <p class="forma-lead">{published.Length} essays and technical notes, newest first. Search finds an essay by title, topic or the words it uses.</p>
    <div class="forma-actions">
      <a class="forma-button" data-forma-variant="primary" href="/search/">Search the writing</a>
      <a class="forma-button" href="/feed.xml">Subscribe (Atom)</a>
      <a class="forma-button" href="/rss.xml">Subscribe (RSS)</a>
    </div>
  </div>
</section>

<nav class="forma-section" id="archive-years" aria-labelledby="archive-years-title">
{sectionHeading "Browse by year" "archive-years-title" "Jump to a year" None None}
  <ul class="forma-actions" aria-label="Years">
{yearNavigation}
  </ul>
</nav>
{yearSections}"""

        shell "writing" "website" "Writing" "Essays and technical notes by Kevin M. Miller." (routeUrl "/blog/") content

    /// Article composition follows Folio's journal/article recipe contract
    /// (`.ef-article`, `.ef-article-header`, `.ef-meta-list`, `.ef-longform`),
    /// which Folio's print stylesheet lays out for paper and PDF. On screen the
    /// same semantic HTML is presented by Forma's marketing patterns.
    let article post bodyHtml (previousPost: ValidatedPost option) (nextPost: ValidatedPost option) relatedPosts =
        let publishedDate = Articles.date post
        let fallbackDescription = sprintf "An article by Kevin M. Miller, published %s." (dateText publishedDate)
        let description = ValidatedPost.description post |> Option.defaultValue fallbackDescription
        let title = ValidatedPost.title post
        let canonical = routeUrl (ValidatedPost.route post)
        let topics = Articles.topics post
        let minutes = Articles.readingMinutes post

        let subtitle =
            match ValidatedPost.description post with
            | Some text when not (String.IsNullOrWhiteSpace text) ->
                "\n" + $"""      <p class="forma-lead" data-subtitle role="doc-subtitle">{encode text}</p>"""
            | _ -> ""

        let topicsMeta =
            match topics with
            | [] -> ""
            | values ->
                let joined = values |> List.map encode |> String.concat ", "
                "\n" + $"""        <div class="forma-facts__item"><dt>Topics</dt><dd>{joined}</dd></div>"""

        /// Section headings Markdig gave ids to, as an "On this page" outline.
        /// Short essays without sections get no outline at all.
        let outline =
            let headings =
                Text.RegularExpressions.Regex.Matches(bodyHtml, "<h2 id=\"([^\"]+)\">(.*?)</h2>")
                |> Seq.map (fun found ->
                    found.Groups[1].Value, Text.RegularExpressions.Regex.Replace(found.Groups[2].Value, "<[^>]+>", ""))
                |> Seq.toList

            match headings with
            | []
            | [ _ ] -> ""
            | values ->
                let links =
                    values
                    |> List.map (fun (id, label) -> $"""      <li><a href="#{id}">{label}</a></li>""")
                    |> String.concat "\n"

                "\n" + $"""  <nav class="forma-doc__aside" aria-label="On this page">
    <p class="forma-eyebrow forma-doc__heading">On this page</p>
    <ul>
{links}
    </ul>
  </nav>"""

        let adjacent label (candidate: ValidatedPost option) =
            match candidate with
            | None -> ""
            | Some other ->
                $"""    <li>
      <article class="forma-card">
        <p class="forma-eyebrow">{encode label} · <time datetime="{isoDate (Articles.date other)}">{dateText (Articles.date other)}</time></p>
        <h3 class="forma-card__title"><a class="forma-card__link" href="{encode (ValidatedPost.route other)}" rel="{(if label = "Newer" then "next" else "prev")}">{encode (ValidatedPost.title other)}</a></h3>
      </article>
    </li>"""

        let relatedSection =
            match relatedPosts with
            | [] -> ""
            | related ->
                let entries =
                    related
                    |> List.mapi (fun index other ->
                        let eyebrow =
                            match Articles.topics other with
                            | first :: _ -> first
                            | [] -> dateText (Articles.date other)

                        postIndexItem (sprintf "%02d" (index + 1)) eyebrow other)
                    |> String.concat "\n"

                $"""
<section class="forma-section" aria-labelledby="related-writing-title">
{sectionHeading "Related writing" "related-writing-title" "On the same explicit topics" (Some "Related by shared tags and categories from article metadata.") None}
  <ol class="forma-index" aria-label="Related writing">
{entries}
  </ol>
</section>"""

        let structuredData =
            let json (value: string) = Text.Json.JsonSerializer.Serialize(value)

            let keywords =
                match topics with
                | [] -> ""
                | values -> $""", "keywords": {json (String.Join(", ", values))}"""

            $"""  <script type="application/ld+json">{{"@context": "https://schema.org", "@type": "BlogPosting", "headline": {json title}, "description": {json description}, "datePublished": "{isoDate publishedDate}", "url": {json canonical}, "mainEntityOfPage": {json canonical}, "wordCount": {Articles.wordCount post}, "author": {{"@type": "Person", "name": "Kevin M. Miller", "url": "{siteUrl}/about/"}}{keywords}}}</script>"""

        let content =
            $"""<div class="forma-section">
<div class="forma-doc">
  <nav class="forma-doc__nav" aria-label="Writing">
    <p class="forma-eyebrow forma-doc__heading">Writing</p>
    <ul>
      <li><a href="/blog/">All essays</a></li>
      <li><a href="/blog/#writing-{publishedDate.Year}">Essays from {publishedDate.Year}</a></li>
      <li><a href="/search/">Search the writing</a></li>
    </ul>
  </nav>
  <article class="forma-doc__content ef-article" id="article" aria-labelledby="article-title">
    <header class="ef-article-header">
      <p class="forma-eyebrow" data-kicker>Essay · <time datetime="{isoDate publishedDate}">{dateText publishedDate}</time></p>
      <h1 id="article-title">{encode title}</h1>{subtitle}
      <dl class="forma-facts ef-meta-list" data-layout="inline" aria-label="Article information">
        <div class="forma-facts__item"><dt>Published</dt><dd><time datetime="{isoDate publishedDate}">{dateText publishedDate}</time></dd></div>
        <div class="forma-facts__item"><dt>Reading time</dt><dd>{minutes} min</dd></div>{topicsMeta}
      </dl>
    </header>
    <div class="forma-section">
      <div class="forma-prose ef-longform">
{bodyHtml}
      </div>
    </div>
  </article>{outline}
</div>
</div>
{relatedSection}
<nav class="forma-section" aria-labelledby="continue-reading-title">
{sectionHeading "Continue reading" "continue-reading-title" "More writing" None (Some "<a class=\"forma-button\" href=\"/blog/\">Writing archive</a>")}
  <ul class="forma-card-grid" data-forma-columns="2" aria-label="Adjacent articles">
{adjacent "Newer" nextPost}
{adjacent "Older" previousPost}
  </ul>
</nav>"""

        render
            { page "writing" "article" title description canonical content with
                Head =
                    [ $"""  <meta property="article:published_time" content="{isoDate publishedDate}">"""
                      """  <meta property="article:author" content="Kevin M. Miller">"""
                      structuredData ] }

    /// The one interactive page. Its static HTML is complete and accessible
    /// before anything loads; Limen binds it to the F# WebAssembly engine,
    /// which decides everything the page shows.
    let search (posts: ValidatedPost list) =
        let total = (Articles.published posts).Length

        let content =
            $"""<section class="forma-hero" aria-labelledby="search-title">
  <div class="forma-hero__content">
    <p class="forma-eyebrow">Writing</p>
    <h1 class="forma-hero__title" id="search-title">Search</h1>
    <p class="forma-statement">Find an essay by title, topic, or the words it uses.</p>
    <p class="forma-lead">Search runs entirely in your browser across all {total} published essays; nothing you type leaves this page.</p>
  </div>
</section>

<section class="forma-section" aria-label="Search the writing">
  <div data-requires-engine inert aria-busy="true">
    <form class="forma-search" role="search" action="/search/" method="get" data-event="submitSearch">
      <label class="forma-search__label" for="search-query">Search the writing</label>
      <div class="forma-search__control">
        <input id="search-query" name="q" type="search" autocomplete="off" spellcheck="false" aria-describedby="search-status" data-event="queryChanged" data-on="input" data-bind-value="query" data-bind-disabled="controlsDisabled">
        <button type="button" class="forma-search__clear" data-event="clearQuery" data-bind-disabled="clearDisabled">Clear</button>
      </div>
      <label class="forma-select-field">
        <span class="forma-field__label">Year</span>
        <span class="forma-select">
          <select class="forma-select__input" name="year" data-event="yearChanged" data-bind-disabled="controlsDisabled">
            <option value="">All years</option>
            <template data-each="years" data-key="value"><option data-bind-value="value" data-bind-selected="selected" data-text="label"></option></template>
          </select>
          <span class="forma-select__indicator" aria-hidden="true"></span>
        </span>
      </label>
      <p class="forma-search__status" id="search-status" role="status" data-text="status" data-bind-data-state="state">Loading search…</p>
    </form>

    <!-- Bound visibility sits on unstyled wrappers: a Forma component's own
         display rule would otherwise override the hidden attribute. -->
    <div data-bind-hidden="unavailableHidden" hidden>
    <div class="forma-inline-message" data-forma-status="danger" role="alert">
      <p><span class="forma-inline-message__label">Search is unavailable.</span> The search index could not be loaded. Every essay is still listed in the <a href="/blog/">writing archive</a>.</p>
      <button type="button" class="forma-button" data-event="retryIndex">Try again</button>
    </div>
    </div>

    <div data-bind-hidden="resultsHidden" hidden>
    <ol class="forma-index" aria-label="Search results" data-search-results>
      <template data-each="results" data-key="route">
        <li class="forma-index__item">
          <p class="forma-index__marker" data-text="date"></p>
          <div class="forma-index__heading">
            <h2 class="forma-index__title"><a data-bind-href="route" data-text="title"></a></h2>
          </div>
          <p class="forma-index__summary" data-text="summary"></p>
        </li>
      </template>
    </ol>
    </div>

    <div data-bind-hidden="noResultsHidden" hidden>
    <section class="forma-empty-state" aria-labelledby="no-results-title">
      <div class="forma-empty-state__symbol" aria-hidden="true">∅</div>
      <h2 id="no-results-title">No essays match</h2>
      <p>Try fewer or shorter words, choose “All years”, or browse the <a href="/blog/">writing archive</a>.</p>
      <button type="button" class="forma-button" data-event="clearQuery">Clear the search</button>
    </section>
    </div>
  </div>

  <div data-engine-runtime hidden>
    <p class="forma-inline-message" data-forma-status="warning" data-engine-runtime-message></p>
  </div>
  <noscript>
    <p class="forma-inline-message" data-forma-status="info"><span class="forma-inline-message__label">Search needs JavaScript.</span> It runs in your browser with WebAssembly. Every essay is listed in the <a href="/blog/">writing archive</a>.</p>
  </noscript>
</section>"""

        render
            { page "search" "website" "Search" "Search every essay by Kevin M. Miller by title, topic or the words it uses." (routeUrl "/search/") content with
                Presentation = Interactive
                Modules = [ "/app/search.js" ] }
