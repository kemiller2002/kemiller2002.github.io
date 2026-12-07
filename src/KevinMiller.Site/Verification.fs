namespace KevinMiller.Site

open System
open System.IO
open System.Security.Cryptography
open System.Text.RegularExpressions

type DeterminismResult =
    | Deterministic
    | Different of string list
    | BuildFailed of PublicationFinding list

module Verification =
    let private fileDigest (path: string) =
        use stream = File.OpenRead(path)
        use sha = SHA256.Create()
        sha.ComputeHash(stream)
        |> Convert.ToHexString

    let private snapshot (root: string) =
        Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        |> Seq.map (fun path ->
            let relative = Path.GetRelativePath(root, path).Replace('\\', '/')
            relative, fileDigest path)
        |> Map.ofSeq

    let private differences (left: Map<string, string>) (right: Map<string, string>) =
        let keys map =
            map
            |> Map.toSeq
            |> Seq.map fst
            |> Set.ofSeq

        let paths =
            Set.union (keys left) (keys right)

        paths
        |> Seq.choose (fun path ->
            match Map.tryFind path left, Map.tryFind path right with
            | Some a, Some b when a = b -> None
            | Some a, Some b -> Some $"{path}: {a} != {b}"
            | Some _, None -> Some $"{path}: missing from second build"
            | None, Some _ -> Some $"{path}: missing from first build"
            | None, None -> None)
        |> Seq.toList

    let verifyDeterministicBuild root =
        let tempRoot =
            Path.Combine(Path.GetTempPath(), "kevinmiller-site-determinism-" + Guid.NewGuid().ToString("N"))

        let first = Path.Combine(tempRoot, "first")
        let second = Path.Combine(tempRoot, "second")

        try
            match SiteBuild.build root first with
            | Error analysis -> BuildFailed analysis.Findings
            | Ok _ ->
                match SiteBuild.build root second with
                | Error analysis -> BuildFailed analysis.Findings
                | Ok _ ->
                    let delta = differences (snapshot first) (snapshot second)
                    if List.isEmpty delta then Deterministic else Different delta
        finally
            if Directory.Exists(tempRoot) then
                Directory.Delete(tempRoot, true)


    // ---------------------------------------------------------------------
    // Generated-site verification. Each gate is a pure function from what is
    // on disk to the findings it proves; verifyGeneratedSite concatenates them.
    // ---------------------------------------------------------------------

    let private requiredStaticOutputs =
        [ "index.html"
          "blog/index.html"
          "search/index.html"
          "search/index.json"
          "about/index.html"
          "contact/index.html"
          "echelon-systems/index.html"
          "talks.html"
          "speaker-bio.html"
          "404.html"
          "feed.xml"
          "rss.xml"
          "sitemap.xml"
          "robots.txt"
          "favicon.svg"
          "CNAME"
          "app/search.js"
          "app/wasm/_framework/dotnet.js" ]

    let private coreShellPages =
        set
            [ "index.html"
              "blog/index.html"
              "search/index.html"
              "about/index.html"
              "contact/index.html"
              "echelon-systems/index.html"
              "talks.html"
              "speaker-bio.html"
              "404.html" ]

    /// The one page allowed to boot JavaScript and WebAssembly.
    [<Literal>]
    let InteractivePage = "search/index.html"

    let private rootedReferencePattern =
        Regex("""(?i)(?:href|src)\s*=\s*["'](?<url>/[^"']*)["']""", RegexOptions.Compiled)

    let private h1Pattern = Regex("""(?i)<h1\b""", RegexOptions.Compiled)

    let private bodyStartsWithSkipLinkPattern =
        Regex("""(?is)<body\b[^>]*>\s*<a\b[^>]*class=["'][^"']*\bforma-skip-link\b[^"']*["']""", RegexOptions.Compiled)

    let private currentPagePattern = Regex("""aria-current=["']page["']""", RegexOptions.Compiled)

    let private executableScriptPattern =
        Regex("""(?i)<script\b(?![^>]*type=["']application/ld\+json["'])""", RegexOptions.Compiled)

    let private referencePath (url: string) =
        if url.StartsWith("//", StringComparison.Ordinal) then
            None
        else
            let separator = url.IndexOfAny([| '?'; '#' |])
            let rawPath = if separator >= 0 then url.Substring(0, separator) else url
            if String.IsNullOrWhiteSpace(rawPath) then None else Some rawPath

    let private normalizeRelativePath = ReleaseGates.normalizeRelativePath
    let private error = ReleaseGates.error
    let outputRelativeForPublicPath = ReleaseGates.outputRelativeForPublicPath

    // --- Outputs ------------------------------------------------------------

    let private missingOutputFindings outputRoot expectedPostOutputs legacyHtmlOutputs =
        requiredStaticOutputs @ expectedPostOutputs @ legacyHtmlOutputs
        |> List.distinct
        |> List.filter (fun relative -> not (File.Exists(Path.Combine(outputRoot, relative))))
        |> List.map (fun relative ->
            error
                "SITE-OUTPUT-MISSING"
                relative
                (if List.contains relative legacyHtmlOutputs then
                     "Legacy published HTML route is missing from the F# replacement output."
                 else
                     "Expected generated public artifact is missing."))

    // --- Pages ------------------------------------------------------------

    let private count (pattern: Regex) (html: string) = pattern.Matches(html).Count

    let private pageFindings (postOutputs: Set<string>) (sourcePath: string, html: string) =
        let isPost = postOutputs.Contains sourcePath
        let isCore = coreShellPages.Contains sourcePath
        let isInteractive = sourcePath = InteractivePage
        let h1s = count h1Pattern html

        [ if isPost && h1s <> 1 then
              error "SITE-POST-H1" sourcePath $"Post page requires exactly one h1; found {h1s}."
          if isPost && not (html.Contains("""<link rel="stylesheet" href="/assets/folio/print.css" media="print">""")) then
              error "SITE-FOLIO-PRINT" sourcePath "Article does not load Folio's print stylesheet for print media."
          if isPost && not (html.Contains("ef-article") && html.Contains("ef-article-header") && html.Contains("ef-longform")) then
              error "SITE-FOLIO-RECIPE" sourcePath "Article does not use Folio's article recipe (ef-article, ef-article-header, ef-longform)."
          if isCore && not (bodyStartsWithSkipLinkPattern.IsMatch html) then
              error "SITE-SHELL-SKIP" sourcePath "Forma shell requires the skip link to be the first element in body."
          if isCore && h1s <> 1 then
              error "SITE-SHELL-H1" sourcePath $"Core page requires exactly one h1; found {h1s}."
          if isCore && sourcePath <> "404.html" && count currentPagePattern html <> 1 then
              error "SITE-SHELL-CURRENT" sourcePath "Core page requires exactly one aria-current=page primary destination."
          if not isInteractive && executableScriptPattern.IsMatch html then
              error "SITE-STATIC-SCRIPT" sourcePath "Only the search page may run JavaScript; this page must be static HTML."
          if not isInteractive && (html.Contains("/app/") || html.Contains("forma-all.css")) then
              error "SITE-STATIC-RUNTIME" sourcePath "A static page references the interactive runtime or the application bundle."
          if isInteractive && not (html.Contains("""<script type="module" src="/app/search.js"></script>""")) then
              error "SITE-SEARCH-MODULE" sourcePath "The search page does not boot /app/search.js."
          if isInteractive && not (html.Contains("data-requires-engine") && html.Contains("<noscript>")) then
              error "SITE-SEARCH-FALLBACK" sourcePath "The search page must ship inert controls and a no-script fallback."
          for retired in [ "/custom.css"; "/contact.js"; "/site.css"; "forma-echelon-marketing.css" ] do
              if html.Contains(retired, StringComparison.OrdinalIgnoreCase) then
                  error "SITE-LEGACY-ASSET" sourcePath $"Generated HTML still references retired asset '{retired}'." ]

    let private referenceFindings outputRoot (pages: (string * string) list) =
        pages
        |> List.collect (fun (sourcePath, html) ->
            rootedReferencePattern.Matches(html)
            |> Seq.map (fun matched -> sourcePath, matched.Groups["url"].Value)
            |> List.ofSeq)
        |> List.choose (fun (sourcePath, url) -> referencePath url |> Option.map (fun path -> sourcePath, url, path))
        |> List.distinctBy (fun (_, _, path) -> path)
        |> List.choose (fun (sourcePath, url, publicPath) ->
            try
                let relative = outputRelativeForPublicPath publicPath

                if File.Exists(Path.Combine(outputRoot, relative)) then
                    None
                else
                    Some(error "SITE-LINK-MISSING" sourcePath $"Root-local reference '{url}' resolves to missing generated artifact '{relative}'.")
            with failure ->
                Some(error "SITE-LINK-INVALID" sourcePath $"Could not resolve root-local reference '{url}': {failure.Message}"))

    let verifyGeneratedSite root outputRoot =
        if not (Directory.Exists(outputRoot)) then
            [ error "SITE-OUTPUT" outputRoot "Generated site output directory does not exist." ]
        else
            let analysis = SiteBuild.analyze root

            let expectedPostOutputs =
                analysis.Posts
                |> List.filter (fun post -> ValidatedPost.status post = PublicationStatus.Published)
                |> List.map (ValidatedPost.identity >> SourceIdentity.outputPath >> normalizeRelativePath)

            let legacyHtmlOutputs =
                let manifest = Path.Combine(root, "migration", "legacy-html-routes.txt")

                if File.Exists manifest then
                    File.ReadAllLines manifest
                    |> Array.map (fun line -> line.Trim())
                    |> Array.filter (fun line -> line.Length > 0 && not (line.StartsWith("#", StringComparison.Ordinal)))
                    |> List.ofArray
                else
                    []

            let pages =
                Directory.EnumerateFiles(outputRoot, "*.html", SearchOption.AllDirectories)
                |> Seq.map (fun path -> Path.GetRelativePath(outputRoot, path) |> normalizeRelativePath, File.ReadAllText path)
                |> Seq.sortBy fst
                |> List.ofSeq

            let postOutputs = Set.ofList expectedPostOutputs

            List.concat
                [ missingOutputFindings outputRoot expectedPostOutputs legacyHtmlOutputs
                  ReleaseGates.vendorFindings root outputRoot
                  pages |> List.collect (pageFindings postOutputs)
                  referenceFindings outputRoot pages
                  ReleaseGates.moduleFindings outputRoot
                  ReleaseGates.wasmFindings outputRoot
                  ReleaseGates.searchIndexFindings outputRoot analysis.Posts
                  ReleaseGates.contentPreservationFindings root outputRoot
                  ReleaseGates.forbiddenFrameworkFindings root outputRoot ]
