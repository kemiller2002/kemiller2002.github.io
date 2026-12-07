namespace KevinMiller.Site.Engine

open System
open Limen.Contract.Core
open KevinMiller.Site.Search

/// State in, view out. The page never re-derives anything shown here: which
/// panel is visible, what the status line says and whether Clear is usable
/// are decisions, so the engine makes them.
module Projection =
    let private months =
        [| "January"; "February"; "March"; "April"; "May"; "June"
           "July"; "August"; "September"; "October"; "November"; "December" |]

    /// "2026-02-18" -> "February 18, 2026"; culture-independent, so it needs no
    /// globalization data in the WebAssembly runtime.
    let displayDate (iso: string) =
        match iso.Split('-') with
        | [| year; month; day |] ->
            match Int32.TryParse(month), Int32.TryParse(day) with
            | (true, m), (true, d) when m >= 1 && m <= 12 -> $"{months[m - 1]} {d}, {year}"
            | _ -> iso
        | _ -> iso

    let private text (value: string) = ViewValue.Text value
    let private flag (value: bool) = ViewValue.Flag value

    let private resultItem (hit: SearchHit) : ViewItem =
        Map.ofList
            [ "route", ViewPrimitive.Text hit.Entry.Route
              "title", ViewPrimitive.Text hit.Entry.Title
              "summary", ViewPrimitive.Text hit.Entry.Summary
              "date", ViewPrimitive.Text(displayDate hit.Entry.Date)
              "dateIso", ViewPrimitive.Text hit.Entry.Date ]

    let private yearItem (selected: string option) (year: string) : ViewItem =
        Map.ofList
            [ "value", ViewPrimitive.Text year
              "label", ViewPrimitive.Text year
              "selected", ViewPrimitive.Flag(selected = Some year) ]

    let private quoted (query: SearchQuery) =
        let words = query.Text.Trim()

        match String.IsNullOrEmpty words, query.Year with
        | false, Some year -> $"“{words}” in {year}"
        | false, None -> $"“{words}”"
        | true, Some year -> $"from {year}"
        | true, None -> ""

    let private articles count =
        if count = 1 then "1 article" else $"{count} articles"

    type private Panel =
        | LoadingPanel
        | UnavailablePanel of string
        | PromptPanel of total: int
        | ResultsPanel of SearchResult
        | NoResultsPanel

    let private panelOf (state: SearchState) =
        match state.Index with
        | NotRequested
        | Loading _ -> LoadingPanel, []
        | Unavailable reason -> UnavailablePanel reason, []
        | Ready entries ->
            let years = Query.years entries

            if not (Query.isActive state.Query) then
                PromptPanel entries.Length, years
            else
                match Query.run SearchEngine.ResultLimit state.Query entries with
                | result when result.Total = 0 -> NoResultsPanel, years
                | result -> ResultsPanel result, years

    let project (state: SearchState) : ViewState =
        let panel, years = panelOf state

        let status =
            match panel with
            | LoadingPanel -> "Loading the search index…"
            | UnavailablePanel reason -> $"Search is unavailable: {reason}."
            | PromptPanel total -> $"Search {articles total} by title, topic or the words they use."
            | NoResultsPanel -> $"No articles match {quoted state.Query}."
            | ResultsPanel result when result.Total > result.Hits.Length ->
                $"{articles result.Total} match {quoted state.Query}. Showing the first {result.Hits.Length}; refine the search to narrow them."
            | ResultsPanel result ->
                $"{articles result.Total} match {quoted state.Query}."

        let hits =
            match panel with
            | ResultsPanel result -> result.Hits |> List.map resultItem
            | LoadingPanel
            | UnavailablePanel _
            | PromptPanel _
            | NoResultsPanel -> []

        let state' =
            match panel with
            | LoadingPanel -> "loading"
            | UnavailablePanel _ -> "error"
            | PromptPanel _
            | NoResultsPanel
            | ResultsPanel _ -> "ready"

        Map.ofList
            [ "state", text state'
              "status", text status
              "query", text state.Query.Text
              "year", text (state.Query.Year |> Option.defaultValue "")
              "years", ViewValue.Items(years |> List.map (yearItem state.Query.Year))
              "results", ViewValue.Items hits
              "resultsHidden", flag (List.isEmpty hits)
              "noResultsHidden", flag (panel <> NoResultsPanel)
              "unavailableHidden", flag (match panel with UnavailablePanel _ -> false | _ -> true)
              "controlsDisabled", flag (match panel with LoadingPanel | UnavailablePanel _ -> true | _ -> false)
              "clearDisabled", flag (not (Query.isActive state.Query))
              "busy", text (if panel = LoadingPanel then "true" else "false") ]
