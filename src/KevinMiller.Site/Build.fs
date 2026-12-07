namespace KevinMiller.Site

open System
open System.IO

type SiteAnalysis =
    { SourceCount: int
      Posts: ValidatedPost list
      Findings: PublicationFinding list }

module SiteBuild =
    let private normalizeRelativePath root path =
        Path.GetRelativePath(root, path).Replace('\\', '/')

    let private copyDirectory source destination exclusions =
        if Directory.Exists(source) then
            Directory.CreateDirectory(destination) |> ignore

            for file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories) do
                let relative = Path.GetRelativePath(source, file).Replace('\\', '/')

                if not (Set.contains relative exclusions) then
                    let target = Path.Combine(destination, relative)
                    match Path.GetDirectoryName(target) with
                    | null -> ()
                    | targetDirectory -> Directory.CreateDirectory(targetDirectory) |> ignore

                    File.Copy(file, target, true)

    let analyze root =
        let postsDirectory = Path.Combine(root, "site-src", "posts")

        if not (Directory.Exists(postsDirectory)) then
            { SourceCount = 0
              Posts = []
              Findings =
                [ { Code = "SITE-SOURCE"
                    Severity = FindingSeverity.Error
                    SourcePath = postsDirectory
                    Message = "Post source directory does not exist." } ] }
        else
            let findings = ResizeArray<PublicationFinding>()
            let posts = ResizeArray<ValidatedPost>()

            let files =
                Directory.EnumerateFiles(postsDirectory, "*.md", SearchOption.TopDirectoryOnly)
                |> Seq.sort
                |> Seq.toList

            for file in files do
                let sourcePath = normalizeRelativePath root file

                match SourceIdentity.tryCreate sourcePath with
                | Error finding -> findings.Add(finding)
                | Ok identity ->
                    let raw = File.ReadAllText(file)

                    match FrontMatterParser.parse sourcePath raw with
                    | Error parseFindings -> parseFindings |> List.iter findings.Add
                    | Ok document ->
                        match Publication.validate identity document with
                        | Error validationFindings -> validationFindings |> List.iter findings.Add
                        | Ok(post, validationFindings) ->
                            validationFindings |> List.iter findings.Add

                            try
                                MarkdownRenderer.render (ValidatedPost.body post) |> ignore
                                posts.Add(post)
                            with error ->
                                findings.Add
                                    { Code = "MARKDOWN-RENDER"
                                      Severity = FindingSeverity.Error
                                      SourcePath = sourcePath
                                      Message = error.Message }

            Publication.uniqueRouteFindings posts
            |> List.iter findings.Add

            { SourceCount = files.Length
              Posts = List.ofSeq posts
              Findings = List.ofSeq findings }

    let private writeText (outputRoot: string) (relativePath: string) (content: string) =
        let target = Path.Combine(outputRoot, relativePath)

        match Path.GetDirectoryName(target) with
        | null -> ()
        | directory -> Directory.CreateDirectory(directory) |> ignore

        File.WriteAllText(target, content)

    let private renderPublishedPosts outputRoot posts =
        let published =
            posts
            |> List.filter (fun post -> ValidatedPost.status post = PublicationStatus.Published)
            |> List.sortByDescending (ValidatedPost.identity >> SourceIdentity.legacyDate)

        published
        |> List.iteri (fun index post ->
            let newer =
                if index = 0 then None else Some published[index - 1]

            let older =
                if index + 1 >= published.Length then None else Some published[index + 1]

            let bodyHtml = MarkdownRenderer.render (ValidatedPost.body post)

            let related =
                Publication.relatedPosts 3 post published

            let rendered =
                Rendering.article post bodyHtml older newer related
                |> RenderedDocument.create post

            match PublishableArtifact.tryCreate rendered with
            | Error finding ->
                invalidOp $"Validated published post failed publish transition: {finding.Code} {finding.Message}"
            | Ok artifact ->
                writeText
                    outputRoot
                    (PublishableArtifact.outputPath artifact)
                    (PublishableArtifact.content artifact))

    let private legacyPublishedRoutes root =
        let manifest = Path.Combine(root, "migration", "legacy-html-routes.txt")

        if File.Exists(manifest) then
            File.ReadAllLines(manifest)
            |> Array.map (fun line -> line.Trim())
            |> Array.filter (fun line ->
                not (String.IsNullOrWhiteSpace(line))
                && not (line.StartsWith("#", StringComparison.Ordinal)))
            |> Set.ofArray
        else
            Set.empty

    let private renderHistoricallyPublishedDraftPlaceholders root outputRoot posts =
        let legacyRoutes = legacyPublishedRoutes root

        posts
        |> List.filter (fun post -> ValidatedPost.status post = PublicationStatus.Draft)
        |> List.iter (fun post ->
            let outputPath =
                post
                |> ValidatedPost.identity
                |> SourceIdentity.outputPath
                |> fun path -> path.Replace('\\', '/')

            if Set.contains outputPath legacyRoutes then
                writeText outputRoot outputPath (Rendering.unpublishedLegacy post))

    /// Where `dotnet publish src/KevinMiller.Site.Wasm -c Release` places the
    /// .NET WebAssembly runtime and the F# search engine.
    let frameworkDirectory root =
        Path.Combine(root, "src", "KevinMiller.Site.Wasm", "bin", "Release", "net10.0", "publish", "wwwroot", "_framework")

    /// Inputs that are restored or published rather than committed. A build
    /// without them would silently ship a site without its presentation or
    /// its search engine, so their absence is an error.
    let missingInputs root =
        let vendored =
            match File.Exists(Path.Combine(root, Vendor.lockFileName)) with
            | false -> [ Vendor.lockFileName ]
            | true ->
                match Vendor.parse (File.ReadAllText(Path.Combine(root, Vendor.lockFileName))) with
                | Error errors -> errors
                | Ok lock ->
                    Vendor.placedFiles lock
                    |> List.filter (fun file -> file.StartsWith("vendor/site/", StringComparison.Ordinal))
                    |> List.filter (fun file -> not (File.Exists(Path.Combine(root, file))))
                    |> List.map (fun file -> $"{file} (run `restore`)")

        let framework =
            if File.Exists(Path.Combine(frameworkDirectory root, "dotnet.js")) then
                []
            else
                [ "the published WebAssembly engine (run `dotnet publish src/KevinMiller.Site.Wasm -c Release`)" ]

        vendored @ framework

    let build root outputRoot =
        let analysis = analyze root

        let inputFindings =
            missingInputs root
            |> List.map (fun missing ->
                { Code = "BUILD-INPUT"
                  Severity = FindingSeverity.Error
                  SourcePath = root
                  Message = $"Required build input is missing: {missing}." })

        let analysis = { analysis with Findings = analysis.Findings @ inputFindings }

        let hasErrors =
            analysis.Findings
            |> List.exists (fun finding -> finding.Severity = FindingSeverity.Error)

        if hasErrors then
            Error analysis
        else
            if Directory.Exists(outputRoot) then
                Directory.Delete(outputRoot, true)

            Directory.CreateDirectory(outputRoot) |> ignore

            let published =
                analysis.Posts
                |> List.filter (fun post -> ValidatedPost.status post = PublicationStatus.Published)

            writeText outputRoot "index.html" (Rendering.home published)
            writeText outputRoot (Path.Combine("blog", "index.html")) (Rendering.archive published)
            writeText outputRoot (Path.Combine("search", "index.html")) (Rendering.search published)
            writeText outputRoot (Path.Combine("search", "index.json")) (KevinMiller.Site.Search.SearchIndexCodec.encode (Articles.searchIndex published))
            writeText outputRoot (Path.Combine("about", "index.html")) (Rendering.about ())
            writeText outputRoot (Path.Combine("contact", "index.html")) (Rendering.contact ())
            writeText outputRoot "talks.html" (Rendering.speaking ())
            writeText outputRoot "speaker-bio.html" (Rendering.speakerBio ())
            writeText outputRoot "404.html" (Rendering.notFound ())
            writeText outputRoot (Path.Combine("echelon-systems", "index.html")) (Rendering.work ())
            renderPublishedPosts outputRoot analysis.Posts
            renderHistoricallyPublishedDraftPlaceholders root outputRoot analysis.Posts
            writeText outputRoot "feed.xml" (Syndication.atomFeed published)
            writeText outputRoot "rss.xml" (Syndication.rssFeed published)
            writeText outputRoot "sitemap.xml" (Syndication.sitemap published)
            writeText outputRoot "robots.txt" "User-agent: *\nAllow: /\n\nSitemap: https://kevinmmiller.us/sitemap.xml\n"
            writeText outputRoot "CNAME" "kevinmmiller.us\n"

            // Site-owned static files, then the site's boot module, then the
            // verified Echelon release assets, then the published engine.
            copyDirectory (Path.Combine(root, "site-src", "assets")) outputRoot Set.empty
            copyDirectory (Path.Combine(root, "site-src", "app")) (Path.Combine(outputRoot, "app")) Set.empty
            copyDirectory (Path.Combine(root, "vendor", "site")) outputRoot Set.empty
            copyDirectory (frameworkDirectory root) (Path.Combine(outputRoot, "app", "wasm", "_framework")) Set.empty

            Ok analysis
