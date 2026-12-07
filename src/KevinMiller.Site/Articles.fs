namespace KevinMiller.Site

open System
open KevinMiller.Site.Search

/// Facts derived from a validated post. Pure functions of the source, so every
/// surface (cards, article header, feeds, search index) agrees.
module Articles =
    let date post =
        post |> ValidatedPost.identity |> SourceIdentity.legacyDate

    /// Published posts, newest first (ties by route, so order is total).
    let published (posts: ValidatedPost list) =
        posts
        |> List.filter (fun post -> ValidatedPost.status post = PublicationStatus.Published)
        |> List.sortWith (fun left right ->
            match compare (date right) (date left) with
            | 0 -> String.CompareOrdinal(ValidatedPost.route left, ValidatedPost.route right)
            | byDate -> byDate)

    let plainText post = MarkdownRenderer.plainText (ValidatedPost.body post)

    let private truncateAtWord limit (text: string) =
        if text.Length <= limit then
            text
        else
            let cut = text.Substring(0, limit)

            match cut.LastIndexOf(' ') with
            | space when space > limit / 2 -> cut.Substring(0, space).TrimEnd(',', ';', ':', '.', '-') + "…"
            | _ -> cut + "…"

    /// Many bodies open by repeating the title as a heading; an excerpt
    /// starts after it, so a card never shows the title twice.
    let private withoutLeadingTitle (title: string) (text: string) =
        let title = title.Trim()

        if title.Length > 0 && text.StartsWith(title, StringComparison.OrdinalIgnoreCase) then
            text.Substring(title.Length).TrimStart(' ', ':', '-', '—', '–')
        else
            text

    /// The author's description when there is one; otherwise the opening of
    /// the article itself, never a generic placeholder.
    let excerpt limit post =
        match ValidatedPost.description post with
        | Some description when not (String.IsNullOrWhiteSpace description) -> description
        | _ ->
            match plainText post |> withoutLeadingTitle (ValidatedPost.title post) with
            | "" -> "An essay by Kevin M. Miller."
            | text -> truncateAtWord limit text

    let wordCount post =
        (plainText post).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length

    let readingMinutes post =
        max 1 (int (Math.Ceiling(float (wordCount post) / 225.0)))

    /// Categories then tags, de-duplicated without regard to case.
    let topics post =
        ValidatedPost.categories post @ ValidatedPost.tags post
        |> List.filter (String.IsNullOrWhiteSpace >> not)
        |> List.distinctBy (fun topic -> topic.Trim().ToLowerInvariant())
        |> List.truncate 6

    [<Literal>]
    let IndexedTermsPerArticle = 160

    let searchEntry post : SearchEntry =
        { Route = ValidatedPost.route post
          Title = ValidatedPost.title post
          Summary = excerpt 220 post
          Date = (date post).ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
          Topics = topics post
          Terms = plainText post |> Text.distinctTerms IndexedTermsPerArticle |> String.concat " " }

    /// How far a route is from a clean lower-case slug; used only to choose
    /// which of two historical copies of one essay search should return.
    let private routeNoise (route: string) =
        route |> Seq.filter (fun c -> not (Char.IsAsciiLetterLower c || Char.IsAsciiDigit c || c = '-' || c = '/' || c = '.')) |> Seq.length

    /// The search index for every published article, newest first. Five
    /// legacy essays are published at two historical URLs each (both are kept
    /// for compatibility); search lists each essay once, at its clean slug.
    let searchIndex (posts: ValidatedPost list) : SearchIndex =
        let entries =
            published posts
            |> List.groupBy (fun post -> date post, (ValidatedPost.title post).Trim())
            |> List.map (fun (_, copies) ->
                copies |> List.sortBy (fun post -> routeNoise (ValidatedPost.route post), ValidatedPost.route post) |> List.head)
            |> fun chosen -> published chosen
            |> List.map searchEntry

        { Schema = SearchIndexCodec.CurrentSchema
          Entries = entries }
