namespace KevinMiller.Site.Engine

open System
open Limen.Contract
open Limen.Contract.Core
open KevinMiller.Site.Search

/// Where the engine's copy of the search index stands.
type IndexState =
    | NotRequested
    | Loading of correlationId: string
    | Ready of entries: PreparedEntry list
    /// The index could not be loaded; the reason is shown to the reader.
    | Unavailable of reason: string

type SearchState =
    { Index: IndexState
      Query: SearchQuery
      /// Effects this browser can perform, from Limen's Initialize.
      CanFetch: bool
      CanNavigate: bool
      /// Monotonic source of correlation ids.
      Sequence: int }

/// What the reader (or the kernel, on their behalf) asked for. The open
/// vocabulary of DOM event names is closed here, so every case is handled.
type Command =
    | Start of capabilities: Capability list * location: BrowserLocation
    | ChangeQuery of text: string
    | ChangeYear of year: string
    | ClearQuery
    | Submit
    | RetryIndex
    | IndexArrived of correlationId: string * outcome: EffectOutcome
    | LocationRestored of location: BrowserLocation

module SearchEngine =
    [<Literal>]
    let IndexUrl = "/search/index.json"

    [<Literal>]
    let SearchPath = "/search/"

    [<Literal>]
    let ResultLimit = 50

    let initial =
        { Index = NotRequested
          Query = Query.empty
          CanFetch = false
          CanNavigate = false
          Sequence = 0 }

    /// Reads q= and year= from a location's query string ("?q=f%23&year=2014").
    let queryOf (location: BrowserLocation) : SearchQuery =
        let parameters =
            location.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            |> Array.choose (fun pair ->
                match pair.Split('=', 2) with
                | [| key; value |] ->
                    let decode (text: string) =
                        try Uri.UnescapeDataString(text.Replace('+', ' ')) with _ -> text

                    Some(decode key, decode value)
                | _ -> None)
            |> Map.ofArray

        let year =
            parameters
            |> Map.tryFind "year"
            |> Option.filter (fun value -> value.Length = 4 && value |> Seq.forall Char.IsDigit)

        { Text = parameters |> Map.tryFind "q" |> Option.defaultValue ""
          Year = year }

    /// The canonical, shareable URL of a query.
    let urlOf (query: SearchQuery) =
        let parameters =
            [ if not (String.IsNullOrWhiteSpace query.Text) then
                  yield "q=" + Uri.EscapeDataString(query.Text.Trim())
              match query.Year with
              | Some year -> yield "year=" + year
              | None -> () ]

        match parameters with
        | [] -> SearchPath
        | values -> SearchPath + "?" + String.Join("&", values)

    let private correlation prefix state =
        let next = state.Sequence + 1
        $"{prefix}-{next}", { state with Sequence = next }

    let private requestIndex state =
        if not state.CanFetch then
            { state with Index = Unavailable "this browser did not offer the HTTP capability search needs" }, []
        else
            let id, advanced = correlation "index" state

            let request =
                EffectRequest.Http
                    { CorrelationId = CorrelationId id
                      Method = HttpMethod.Get
                      Url = IndexUrl
                      Headers = None
                      Body = None
                      TimeoutMs = 15000L
                      Response = Some HttpResponseKind.Json
                      ResponseHeaders = None
                      Credentials = Some HttpCredentials.SameOrigin
                      Xsrf = None }

            { advanced with Index = Loading id }, [ request ]

    /// Keeps the address bar equal to the query, so a search can be shared,
    /// bookmarked and restored, without adding a history entry per keystroke.
    let private syncLocation (before: SearchState) (after: SearchState) =
        if not after.CanNavigate || urlOf before.Query = urlOf after.Query then
            after, []
        else
            let id, advanced = correlation "location" after
            advanced, [ EffectRequest.Navigation(NavigationEffectRequest.Replace(CorrelationId id, urlOf after.Query)) ]

    let private withQuery (state: SearchState) query =
        let changed = { state with Query = query }
        syncLocation state changed

    /// The single legal-transition function: pure, total, and testable with
    /// no browser at all.
    let transition (state: SearchState) (command: Command) : SearchState * EffectRequest list =
        match command with
        | Start(capabilities, location) ->
            let started =
                { state with
                    Query = queryOf location
                    CanFetch = capabilities |> List.contains Capability.Http
                    CanNavigate = capabilities |> List.contains Capability.Navigation }

            match state.Index with
            | Ready _
            | Loading _ -> started, []
            | NotRequested
            | Unavailable _ -> requestIndex started

        | ChangeQuery text -> withQuery state { state.Query with Text = text }

        | ChangeYear year ->
            let chosen =
                if year.Length = 4 && year |> Seq.forall Char.IsDigit then Some year else None

            withQuery state { state.Query with Year = chosen }

        | ClearQuery -> withQuery state Query.empty

        | Submit -> state, []

        | RetryIndex ->
            match state.Index with
            | Unavailable _ -> requestIndex state
            | NotRequested
            | Loading _
            | Ready _ -> state, []

        | LocationRestored location -> { state with Query = queryOf location }, []

        | IndexArrived(correlationId, outcome) ->
            match state.Index with
            // A result for a request that is no longer current is stale: it
            // must not replace the index the reader is already using.
            | Loading current when current = correlationId ->
                match outcome with
                | EffectOutcome.Success(status, RawJson body, _) when status >= 200L && status < 300L ->
                    match SearchIndexCodec.decode body with
                    | Ok index -> { state with Index = Ready(Query.prepare index) }, []
                    | Error reason -> { state with Index = Unavailable reason }, []
                | EffectOutcome.Success(status, _, _) ->
                    { state with Index = Unavailable $"the search index request returned HTTP {status}" }, []
                | EffectOutcome.Failure(_, Some status) ->
                    { state with Index = Unavailable $"the search index request failed with HTTP {status}" }, []
                | EffectOutcome.Failure(HttpFailureReason.Network, None) ->
                    { state with Index = Unavailable "the search index could not be reached (network error)" }, []
                | EffectOutcome.Failure(_, None) ->
                    { state with Index = Unavailable "the search index response could not be read" }, []
                | EffectOutcome.Cancelled ->
                    { state with Index = Unavailable "loading the search index was cancelled" }, []
                | EffectOutcome.OutcomeUnknown _ ->
                    { state with Index = Unavailable "loading the search index timed out" }, []
            | NotRequested
            | Loading _
            | Ready _
            | Unavailable _ -> state, []
