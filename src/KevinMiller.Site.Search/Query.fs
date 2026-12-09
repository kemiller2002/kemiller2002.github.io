namespace KevinMiller.Site.Search

open System

type SearchQuery =
    { Text: string
      /// Restricts results to one publication year ("2026"), or none.
      Year: string option }

type SearchHit = { Entry: SearchEntry; Score: int }

type SearchResult =
    { Hits: SearchHit list
      /// Matches before the display limit was applied.
      Total: int }

/// An entry with its fields tokenized once, when the index is loaded, so a
/// keystroke only compares words.
type PreparedEntry =
    private
        { Source: SearchEntry
          TitleWords: string array
          TopicWords: string array
          SummaryWords: string array
          BodyWords: string array }

module Query =
    let empty = { Text = ""; Year = None }

    let prepare (index: SearchIndex) : PreparedEntry list =
        index.Entries
        |> List.map (fun entry ->
            { Source = entry
              TitleWords = Text.tokens entry.Title |> Array.ofList
              TopicWords = entry.Topics |> List.collect Text.tokens |> Array.ofList
              SummaryWords = Text.tokens entry.Summary |> Array.ofList
              BodyWords = entry.Terms.Split(' ', StringSplitOptions.RemoveEmptyEntries) })

    let entry (prepared: PreparedEntry) = prepared.Source

    /// The years present in the index, newest first.
    let years (prepared: PreparedEntry list) =
        prepared
        |> List.map (fun item -> SearchEntry.year item.Source)
        |> List.filter (String.IsNullOrEmpty >> not)
        |> List.distinct
        |> List.sortDescending

    let private exact (term: string) (words: string array) = words |> Array.exists ((=) term)

    let private prefix (term: string) (words: string array) =
        words |> Array.exists (fun word -> word.StartsWith(term, StringComparison.Ordinal))

    /// How strongly one query term matches an entry; 0 means it does not.
    /// Every term must match somewhere for the entry to be a result.
    let private termScore (item: PreparedEntry) (term: string) =
        [ (if exact term item.TitleWords then 8 else 0)
          (if prefix term item.TitleWords then 5 else 0)
          (if prefix term item.TopicWords then 4 else 0)
          (if prefix term item.SummaryWords then 2 else 0)
          (if prefix term item.BodyWords then 1 else 0) ]
        |> List.max

    let private matchesYear (year: string option) (item: PreparedEntry) =
        match year with
        | None -> true
        | Some value -> SearchEntry.year item.Source = value

    /// Whether a query asks for anything. An empty query lists nothing unless a
    /// year is chosen, in which case it lists that year.
    let isActive (query: SearchQuery) =
        not (List.isEmpty (Text.tokens query.Text)) || query.Year.IsSome

    let run limit (query: SearchQuery) (prepared: PreparedEntry list) : SearchResult =
        let terms = Text.tokens query.Text |> List.distinct

        if not (isActive query) then
            { Hits = []; Total = 0 }
        else
            let hits =
                prepared
                |> List.filter (matchesYear query.Year)
                |> List.choose (fun item ->
                    let scores = terms |> List.map (termScore item)

                    if scores |> List.exists ((=) 0) then
                        None
                    else
                        Some { Entry = item.Source; Score = List.sum scores })

            // Strongest match first; ties newest first, then by route so the
            // order is total and deterministic.
            let ordered =
                hits
                |> List.sortWith (fun left right ->
                    match compare right.Score left.Score with
                    | 0 ->
                        match String.CompareOrdinal(right.Entry.Date, left.Entry.Date) with
                        | 0 -> String.CompareOrdinal(left.Entry.Route, right.Entry.Route)
                        | byDate -> byDate
                    | byScore -> byScore)

            { Hits = List.truncate limit ordered
              Total = ordered.Length }
