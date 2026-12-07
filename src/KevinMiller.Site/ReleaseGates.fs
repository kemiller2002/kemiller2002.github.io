namespace KevinMiller.Site

open System
open System.IO
open System.Text.RegularExpressions

/// Release gates over the generated site that are independent of the page
/// shell: the forbidden-framework gate, pinned-artifact integrity, browser
/// module and WebAssembly wiring, the search index, and content preservation.
/// Each is a pure function from what is on disk to the findings it proves.
module ReleaseGates =
    let normalizeRelativePath (path: string) = path.Replace('\\', '/')

    let error code sourcePath message : PublicationFinding =
        { Code = code
          Severity = FindingSeverity.Error
          SourcePath = sourcePath
          Message = message }

    let outputRelativeForPublicPath (publicPath: string) =
        let trimmed = Uri.UnescapeDataString(publicPath).TrimStart('/')

        if publicPath = "/" then "index.html"
        elif publicPath.EndsWith("/", StringComparison.Ordinal) then Path.Combine(trimmed, "index.html") |> normalizeRelativePath
        else trimmed |> normalizeRelativePath


    // --- Forbidden frameworks -------------------------------------------

    /// What would bring the removed framework back: loading it (a script,
    /// CDN URL, package dependency or import), calling its runtime API, or
    /// binding markup with its attribute. A prose mention is not a use. The
    /// name is assembled so this gate's own source never matches it, and
    /// Limen's `data-bind-<property>` attributes are not the removed syntax.
    let private forbiddenPatterns =
        let name = String.Concat("knock", "out")
        let options = RegexOptions.IgnoreCase ||| RegexOptions.Compiled

        [ "a Knockout script or CDN reference", Regex(name + @"(?:js)?(?:[-.][\w.]*)?\.js\b|/npm/" + name + "@|" + name + @"@\d", options)
          "a Knockout package dependency", Regex("[\"']" + name + "(?:js)?[\"']\\s*:", options)
          "a Knockout module import", Regex(@"(?:\bfrom|\brequire\s*\(|\bimport\s*\(?)\s*[""']" + name, options)
          "the Knockout runtime API",
          Regex(@"\bko\s*\.\s*(?:applyBindings|observable|observableArray|computed|pureComputed|components|bindingHandlers)\b", RegexOptions.Compiled)
          "a Knockout binding attribute", Regex(@"\bdata-bind\s*=\s*[""']", RegexOptions.Compiled) ]

    /// Which forbidden framework uses a text contains (empty when clean).
    let forbiddenFrameworkUses (text: string) =
        forbiddenPatterns |> List.filter (fun (_, pattern) -> pattern.IsMatch(text)) |> List.map fst

    let private textExtensions =
        set [ ".html"; ".htm"; ".js"; ".mjs"; ".cjs"; ".json"; ".xml"; ".css"; ".txt"; ".fs"; ".fsx"; ".fsproj"; ".cs"; ".csproj"; ".config"; ".slnx"; ".yml"; ".yaml"; ".md" ]

    let private ignoredDirectories = set [ "bin"; "obj"; "node_modules"; "TestResults"; "test-results"; "playwright-report" ]

    let private textFilesUnder (directory: string) =
        if not (Directory.Exists directory) then
            Seq.empty
        else
            Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            |> Seq.filter (fun path ->
                textExtensions.Contains((Path.GetExtension(path) |> Option.ofObj |> Option.defaultValue "").ToLowerInvariant())
                && not (
                    Path.GetRelativePath(directory, path).Split([| '/'; '\\' |])
                    |> Array.exists ignoredDirectories.Contains
                ))

    /// Every file a build or a visitor could load: application source, tests,
    /// dependency manifests and locks, CI, vendored artifacts and the output.
    let private dependencySurface root outputRoot =
        let rootManifests =
            [ "echelon.lock.json"; "nuget.config"; "global.json"; "KevinMiller.Site.slnx"; "package.json"; "package-lock.json" ]
            |> List.map (fun name -> Path.Combine(root, name))
            |> List.filter File.Exists

        Seq.concat
            [ Seq.ofList rootManifests
              textFilesUnder (Path.Combine(root, "src"))
              textFilesUnder (Path.Combine(root, "site-src"))
              textFilesUnder (Path.Combine(root, "tests"))
              textFilesUnder (Path.Combine(root, ".github", "workflows"))
              textFilesUnder (Path.Combine(root, "vendor"))
              textFilesUnder outputRoot ]
        |> Seq.distinct

    let forbiddenFrameworkFindings root outputRoot =
        dependencySurface root outputRoot
        |> Seq.collect (fun path ->
            File.ReadAllText(path)
            |> forbiddenFrameworkUses
            |> List.map (fun use' ->
                error
                    "SITE-FORBIDDEN-FRAMEWORK"
                    (Path.GetRelativePath(root, path) |> normalizeRelativePath)
                    $"Contains {use'}. Knockout was removed; Limen owns browser bindings."))
        |> List.ofSeq

    // --- Pinned Echelon artifacts ----------------------------------------

    let private sameBytes (left: string) (right: string) =
        File.Exists left && File.Exists right && File.ReadAllBytes(left).AsSpan().SequenceEqual(File.ReadAllBytes(right))

    let vendorFindings root outputRoot =
        let lockPath = Path.Combine(root, Vendor.lockFileName)

        if not (File.Exists lockPath) then
            [ error "SITE-ECHELON-LOCK" Vendor.lockFileName "The Echelon component lock is missing." ]
        else
            match Vendor.parse (File.ReadAllText lockPath) with
            | Error errors -> errors |> List.map (error "SITE-ECHELON-LOCK" Vendor.lockFileName)
            | Ok lock ->
                // A whole-file asset is checked against the lock directly.
                let wholeFile =
                    lock.Artifacts
                    |> List.choose (fun artifact ->
                        match artifact.Placement with
                        | WholeFile target ->
                            let path = Path.Combine(root, target)

                            if not (File.Exists path) then
                                Some(error "SITE-ECHELON-MISSING" target "Pinned artifact was not restored; run the restore command.")
                            elif Vendor.sha256Hex (File.ReadAllBytes path) <> artifact.Sha256.ToLowerInvariant() then
                                Some(error "SITE-ECHELON-CHECKSUM" target $"Restored file does not match the sha256 pinned for {artifact.Url}.")
                            else
                                None
                        | Extract _ -> None)

                // Every placed browser file is published exactly as restored.
                let published =
                    Vendor.placedFiles lock
                    |> List.filter (fun target -> target.StartsWith("vendor/site/", StringComparison.Ordinal))
                    |> List.choose (fun target ->
                        let restored = Path.Combine(root, target)
                        let output = Path.Combine(outputRoot, target.Substring("vendor/site/".Length))

                        if not (File.Exists restored) then
                            Some(error "SITE-ECHELON-MISSING" target "Pinned artifact entry was not restored; run the restore command.")
                        elif not (sameBytes restored output) then
                            Some(error "SITE-ECHELON-DRIFT" target "Published copy differs from the verified, restored artifact.")
                        else
                            None)

                wholeFile @ published

    // --- Browser modules --------------------------------------------------

    let private relativeImportPattern =
        Regex(
            """(?:\bfrom\s*|\bimport\s*\(\s*|\bimport\s+|new\s+URL\(\s*)["'](?<path>\.{1,2}/[^"']+)["']""",
            RegexOptions.Compiled
        )

    /// Every relative import in the site's own and Limen's modules resolves to
    /// a published file, so the browser never meets a missing module. .NET's
    /// generated _framework loader resolves its files from its own boot config.
    let moduleFindings outputRoot =
        let appRoot = Path.Combine(outputRoot, "app")

        if not (Directory.Exists appRoot) then
            []
        else
            Directory.EnumerateFiles(appRoot, "*.js", SearchOption.AllDirectories)
            |> Seq.filter (fun path -> not (normalizeRelativePath(path).Contains("/_framework/")))
            |> Seq.collect (fun path ->
                let directory = Path.GetDirectoryName(path) |> Option.ofObj |> Option.defaultValue appRoot

                relativeImportPattern.Matches(File.ReadAllText path)
                |> Seq.map (fun matched -> matched.Groups["path"].Value)
                |> Seq.filter (fun specifier -> not (File.Exists(Path.GetFullPath(Path.Combine(directory, specifier)))))
                |> Seq.map (fun specifier ->
                    error
                        "SITE-MODULE-MISSING"
                        (Path.GetRelativePath(outputRoot, path) |> normalizeRelativePath)
                        $"Import '{specifier}' does not resolve to a published file."))
            |> List.ofSeq

    let wasmFindings outputRoot =
        let framework = Path.Combine(outputRoot, "app", "wasm", "_framework")

        let has (prefix: string) =
            Directory.Exists framework
            && Directory.EnumerateFiles(framework, prefix + "*.wasm") |> Seq.isEmpty |> not

        [ "dotnet.native"; "KevinMiller.Site.Wasm"; "KevinMiller.Site.Engine"; "KevinMiller.Site.Search"; "Limen.Contract"; "Limen.Guest" ]
        |> List.filter (has >> not)
        |> List.map (fun assembly ->
            error "SITE-WASM-MISSING" "app/wasm/_framework" $"The published WebAssembly runtime lacks {assembly}.")

    // --- Search index -----------------------------------------------------

    let searchIndexFindings outputRoot (posts: ValidatedPost list) =
        let path = Path.Combine(outputRoot, "search", "index.json")

        if not (File.Exists path) then
            []
        else
            match KevinMiller.Site.Search.SearchIndexCodec.decode (File.ReadAllText path) with
            | Error reason -> [ error "SITE-SEARCH-INDEX" "search/index.json" $"The search index does not decode: {reason}" ]
            | Ok index ->
                let expected = (Articles.searchIndex posts).Entries |> List.map (fun entry -> entry.Route)
                let actual = index.Entries |> List.map (fun entry -> entry.Route)

                [ if actual <> expected then
                      error "SITE-SEARCH-INDEX" "search/index.json" "The published search index does not list exactly the published articles."
                  for route in actual do
                      if not (File.Exists(Path.Combine(outputRoot, outputRelativeForPublicPath route))) then
                          error "SITE-SEARCH-ROUTE" "search/index.json" $"Indexed route '{route}' is not published." ]

    // --- Content preservation ---------------------------------------------

    let private titlePattern = Regex("""(?s)<title>(?<title>.*?)</title>""", RegexOptions.Compiled)

    let private robotsPattern =
        Regex("""<meta name="robots" content="(?<robots>[^"]+)">""", RegexOptions.Compiled)

    let private imagePattern = Regex("""(?i)<img\b""", RegexOptions.Compiled)

    let private count (pattern: Regex) (html: string) = pattern.Matches(html).Count

    type private BaselinePage =
        { Route: string
          Robots: string
          Images: int
          Title: string }

    let private baselinePages root =
        let path = Path.Combine(root, "migration", "content-baseline.tsv")

        if not (File.Exists path) then
            []
        else
            File.ReadAllLines path
            |> Array.filter (fun line -> line.Length > 0 && not (line.StartsWith("#", StringComparison.Ordinal)))
            |> Array.choose (fun line ->
                match line.Split('\t') with
                | [| route; robots; images; title |] ->
                    Some
                        { Route = route
                          Robots = robots
                          Images = int images
                          Title = title }
                | _ -> None)
            |> List.ofArray

    /// Every page the pre-migration site published still exists at the same
    /// URL with the same title, the same number of images and the same
    /// indexing directive.
    let contentPreservationFindings root outputRoot =
        let baseline = baselinePages root

        let baselineMissing =
            if List.isEmpty baseline then
                [ error "SITE-CONTENT-BASELINE" "migration/content-baseline.tsv" "The pre-migration content baseline is missing." ]
            else
                []

        baselineMissing
        @ (baseline
           |> List.collect (fun page ->
               let relative = outputRelativeForPublicPath page.Route
               let path = Path.Combine(outputRoot, relative)

               if not (File.Exists path) then
                   [ error "SITE-CONTENT-ROUTE" page.Route "A route published before the migration is missing." ]
               else
                   let html = File.ReadAllText path
                   let title =
                       Net.WebUtility.HtmlDecode(titlePattern.Match(html).Groups["title"].Value)
                       |> Option.ofObj
                       |> Option.defaultValue ""
                   let robots = robotsPattern.Match(html) |> fun found -> if found.Success then found.Groups["robots"].Value else "index"
                   let images = count imagePattern html

                   [ if title <> page.Title && not (title.StartsWith(page.Title + " | ", StringComparison.Ordinal)) then
                         error "SITE-CONTENT-TITLE" page.Route $"Title changed from '{page.Title}' to '{title}'."
                     if images <> page.Images then
                         error "SITE-CONTENT-IMAGES" page.Route $"Image count changed from {page.Images} to {images}."
                     if robots.Contains("noindex") <> page.Robots.Contains("noindex") then
                         error "SITE-CONTENT-ROBOTS" page.Route $"Indexing directive changed from '{page.Robots}' to '{robots}'." ]))

