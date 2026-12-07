namespace KevinMiller.Site.Tests

open KevinMiller.Site
open Xunit

type RenderingTests() =
    let assertFormaShell (html: string) =
        Assert.Contains("class=\"forma-site\"", html)
        Assert.Contains("class=\"forma-site-header\"", html)
        Assert.Contains("class=\"forma-site-footer\"", html)
        Assert.Contains("data-forma-brand=\"echelon\"", html)
        Assert.Contains("<link rel=\"stylesheet\" href=\"/assets/forma/forma-marketing.css\">", html)
        Assert.Contains("<link rel=\"stylesheet\" href=\"/assets/echelon/echelon.css\">", html)
        Assert.Contains("<link rel=\"stylesheet\" href=\"/assets/echelon/echelon-marketing.css\">", html)
        Assert.Contains("<link rel=\"stylesheet\" href=\"/assets/folio/print.css\" media=\"print\">", html)
        Assert.DoesNotContain("site.css", html)
        Assert.DoesNotContain("forma-all.css", html)
        // Editorial pages are static HTML: no script, no WebAssembly.
        Assert.DoesNotContain("<script type=\"module\"", html)

    [<Fact>]
    member _.AboutUsesEditorialFormaSurface() =
        let html = Rendering.about ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/about/\">", html)
        Assert.Contains("class=\"forma-prose\"", html)
        Assert.DoesNotContain("grid-two", html)
        Assert.DoesNotContain("card-title", html)

    [<Fact>]
    member _.ContactIsStaticAndRequiresNoJavaScript() =
        let html = Rendering.contact ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/contact/\">", html)
        Assert.DoesNotContain("<form", html)
        Assert.DoesNotContain("<script", html)
        Assert.DoesNotContain("contact.js", html)
        Assert.Contains("https://echelonfoundry.com", html)
        Assert.Contains("https://www.linkedin.com/in/kemiller2002", html)
        Assert.Contains("https://github.com/kemiller2002/", html)

    [<Fact>]
    member _.SpeakingUsesRepresentativeEditorialIndex() =
        let html = Rendering.speaking ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/talks.html\">", html)
        Assert.Contains("Representative talks", html)
        Assert.Contains("The Diagnostic Mindset", html)
        Assert.Contains("AI Adoption That Preserves Judgment", html)
        Assert.DoesNotContain("talk-card", html)
        Assert.DoesNotContain("speaking-layout", html)

    [<Fact>]
    member _.WorkUsesFormaIndexesInsteadOfLegacyCardGrid() =
        let html = Rendering.work ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/echelon-systems/\">", html)
        Assert.Contains("Praxis", html)
        Assert.Contains("Ordo", html)
        Assert.Contains("Forma", html)
        Assert.Contains("Limen", html)
        Assert.DoesNotContain("grid-two", html)
        Assert.DoesNotContain("card-title", html)

    [<Fact>]
    member _.SpeakerBioPreservesLegacyPublicPage() =
        let html = Rendering.speakerBio ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/speaker-bio.html\">", html)
        Assert.Contains("aria-current=\"page\"", html)
        Assert.Contains("View talks", html)

    [<Fact>]
    member _.NotFoundPageUsesTheStaticFormaShell() =
        let html = Rendering.notFound ()
        assertFormaShell html
        Assert.Contains("<link rel=\"canonical\" href=\"https://kevinmmiller.us/404.html\">", html)
        Assert.Contains("That page is not here.", html)

    [<Fact>]
    member _.HistoricallyPublishedDraftCompatibilityPageIsNoIndex() =
        let source =
            """---
title: "Private Draft"
date: 2025-03-31
published: false
---
Draft content that must not be republished.
"""

        let identity =
            match SourceIdentity.tryCreate "site-src/posts/2025-03-31-private-draft.md" with
            | Ok value -> value
            | Error finding -> failwith finding.Message

        let document =
            match FrontMatterParser.parse identity.SourcePath source with
            | Ok value -> value
            | Error findings -> failwithf "Expected draft metadata to parse, got %A" findings

        let post =
            match Publication.validate identity document with
            | Ok(value, _) -> value
            | Error findings -> failwithf "Expected draft to validate, got %A" findings

        let html = Rendering.unpublishedLegacy post

        Assert.Contains("<meta name=\"robots\" content=\"noindex, nofollow\">", html)
        Assert.Contains("This article is not currently published.", html)
        Assert.DoesNotContain("Draft content that must not be republished.", html)

    [<Fact>]
    member _.HomeMarksExactlyOnePrimaryNavigationDestinationCurrent() =
        let html = Rendering.home []
        let marker = "aria-current=\"page\""
        let mutable count = 0
        let mutable index = html.IndexOf(marker, System.StringComparison.Ordinal)

        while index >= 0 do
            count <- count + 1
            index <- html.IndexOf(marker, index + marker.Length, System.StringComparison.Ordinal)

        Assert.Equal(1, count)
        Assert.Contains("class=\"forma-site-header__brand\" href=\"/\" aria-current=\"page\">", html)
        Assert.Contains("Published here", html)

    [<Fact>]
    member _.ArticleExplainsRelatedContentRule() =
        let makePost path title date (categories: string list) (tags: string list) =
            let source =
                "---\n"
                + "title: \"" + title + "\"\n"
                + "date: " + date + "\n"
                + "categories: [" + System.String.Join(", ", categories) + "]\n"
                + "tags: [" + System.String.Join(", ", tags) + "]\n"
                + "---\nBody.\n"

            let identity =
                match SourceIdentity.tryCreate path with
                | Ok value -> value
                | Error finding -> failwith finding.Message

            let document =
                match FrontMatterParser.parse path source with
                | Ok value -> value
                | Error findings -> failwithf "Expected post to parse, got %A" findings

            match Publication.validate identity document with
            | Ok(value, _) -> value
            | Error findings -> failwithf "Expected post to validate, got %A" findings

        let current =
            makePost "site-src/posts/2026-01-10-current.md" "Current" "2026-01-10" [ "Engineering" ] [ "AI" ]

        let related =
            makePost "site-src/posts/2026-01-09-related.md" "Related" "2026-01-09" [ "Engineering" ] [ "AI" ]

        let html = Rendering.article current "<p>Body.</p>" None None [ related ]

        Assert.Contains("Related writing", html)
        Assert.Contains("shared tags and categories", html)
        Assert.Contains("Related", html)

    [<Fact>]
    member _.ArticleFollowsFolioRecipesInsideFormaDocumentationLayout() =
        let post =
            let path = "site-src/posts/2026-01-10-current.md"
            let source = "---\ntitle: \"Current\"\ndate: 2026-01-10\ndescription: \"A subtitle.\"\n---\nBody.\n"

            let identity =
                match SourceIdentity.tryCreate path with
                | Ok value -> value
                | Error finding -> failwith finding.Message

            match FrontMatterParser.parse path source |> Result.bind (fun document -> Publication.validate identity document |> Result.map fst) with
            | Ok value -> value
            | Error findings -> failwithf "Expected post to validate, got %A" findings

        let body = "<h2 id=\"one\">One</h2><p>a</p><h2 id=\"two\">Two <em>more</em></h2><p>b</p>"
        let html = Rendering.article post body None None []
        assertFormaShell html
        Assert.Contains("<article class=\"forma-doc__content ef-article\"", html)
        Assert.Contains("<header class=\"ef-article-header\">", html)
        Assert.Contains("data-kicker", html)
        Assert.Contains("data-subtitle role=\"doc-subtitle\">A subtitle.</p>", html)
        Assert.Contains("class=\"forma-facts ef-meta-list\"", html)
        Assert.Contains("class=\"forma-prose ef-longform\"", html)
        Assert.Contains("<h1 id=\"article-title\">Current</h1>", html)
        Assert.Contains("<a href=\"#two\">Two more</a>", html)
        Assert.Contains("\"@type\": \"BlogPosting\"", html)
        Assert.Contains("<meta property=\"article:published_time\" content=\"2026-01-10\">", html)
        Assert.DoesNotContain("forma-breadcrumbs", html)

    [<Fact>]
    member _.SearchIsTheOnlyInteractivePageAndShipsCompleteHtml() =
        let html = Rendering.search []
        Assert.Contains("<link rel=\"stylesheet\" href=\"/assets/forma/forma-all.css\">", html)
        Assert.DoesNotContain("forma-marketing.css", html)
        Assert.Contains("<script type=\"module\" src=\"/app/search.js\"></script>", html)
        Assert.Contains("data-requires-engine", html)
        Assert.Contains("inert", html)
        Assert.Contains("<noscript>", html)
        Assert.Contains("data-event=\"queryChanged\"", html)
        Assert.Contains("data-each=\"results\"", html)

    [<Fact>]
    member _.NoRenderedPageCarriesKnockout() =
        let pages =
            [ Rendering.home []
              Rendering.about ()
              Rendering.contact ()
              Rendering.speaking ()
              Rendering.work ()
              Rendering.speakerBio ()
              Rendering.notFound ()
              Rendering.search [] ]

        pages |> List.iter (fun html -> Assert.Empty(ReleaseGates.forbiddenFrameworkUses html))

    [<Fact>]
    member _.TheForbiddenFrameworkGateRecognizesKnockout() =
        // Assembled so no file in the repository contains the forbidden text.
        let library = System.String.Concat("knock", "out")
        let page = $"<script src=\"https://cdn.jsdelivr.net/npm/{library}@3.5.1/build/output/{library}-latest.js\"></script>"
        Assert.NotEmpty(ReleaseGates.forbiddenFrameworkUses page)
        Assert.NotEmpty(ReleaseGates.forbiddenFrameworkUses ("<p data-bind" + "=\"text: title\"></p>"))
        Assert.NotEmpty(ReleaseGates.forbiddenFrameworkUses ("ko" + ".applyBindings(model);"))
        Assert.NotEmpty(ReleaseGates.forbiddenFrameworkUses $"{{ \"dependencies\": {{ \"{library}\": \"^3.5.1\" }} }}")
        Assert.NotEmpty(ReleaseGates.forbiddenFrameworkUses $"import ko from \"{library}\";")
        // Naming the removed library in prose is not a use of it.
        Assert.Empty(ReleaseGates.forbiddenFrameworkUses $"{library} was removed; Limen owns bindings.")
        // Limen's own binding attributes are not the removed framework.
        Assert.Empty(ReleaseGates.forbiddenFrameworkUses "<input data-bind-value=\"query\" data-bind-disabled=\"busy\">")


    [<Fact>]
    member _.ExcerptsNeverRepeatTheTitleTheBodyOpensWith() =
        let path = "site-src/posts/2026-01-11-negotiation.md"
        let source = "---\ntitle: \"Negotiation Is Design\"\ndate: 2026-01-11\n---\n# Negotiation Is Design\n\nEvery trade-off needs evidence.\n"

        let identity =
            match SourceIdentity.tryCreate path with
            | Ok value -> value
            | Error finding -> failwith finding.Message

        let post =
            match FrontMatterParser.parse path source |> Result.bind (fun document -> Publication.validate identity document |> Result.map fst) with
            | Ok value -> value
            | Error findings -> failwithf "Expected post to validate, got %A" findings

        Assert.Equal("Every trade-off needs evidence.", Articles.excerpt 200 post)
        Assert.Equal("Negotiation Is Design", (Articles.searchEntry post).Title)
