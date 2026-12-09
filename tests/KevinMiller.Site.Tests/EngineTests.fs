namespace KevinMiller.Site.Tests

open System.Text.Json
open Limen.Contract
open Limen.Contract.Core
open KevinMiller.Site.Engine
open KevinMiller.Site.Search
open Xunit

/// The F# search engine tested without a browser: pure transitions, the
/// projection, and the JSON boundary Limen drives, replayed with the exact
/// messages Limen 0.9.1's BrowserKernel sends (captured from Chromium).
module EngineFixtures =
    let location query : BrowserLocation =
        { Origin = "https://kevinmmiller.us"
          Path = "/search/"
          Query = query
          Hash = "" }

    let allCapabilities = [ Capability.Http; Capability.Storage; Capability.Clipboard; Capability.Navigation ]

    let initializeJson (query: string) (fingerprint: string) =
        """{"kind":"Initialize","protocolVersion":1,"capabilities":["Http","Storage","Clipboard","Navigation"],"location":{"origin":"https://kevinmmiller.us","path":"/search/","query":"QUERY","hash":""},"handshake":{"protocol":{"major":1,"minor":4},"contract":{"unit":"limen.core","version":1,"fingerprint":"FINGERPRINT"},"capabilities":[]}}""".Replace("QUERY", query).Replace("FINGERPRINT", fingerprint)

    [<Literal>]
    let CoreFingerprint = "sha256:2d5e16b7111fc78a319706b9927e4523cfcc519b7a2c9352ca8283ba32d6b71c"

    let indexJson = SearchIndexCodec.encode SearchFixtures.index

    let indexResultJson correlationId =
        """{"kind":"EffectResult","result":{"kind":"HttpResult","correlationId":"CORRELATION","outcome":{"kind":"Success","status":200,"body":INDEX,"headers":{}}}}""".Replace("CORRELATION", correlationId).Replace("INDEX", indexJson)

    let eventJson name value =
        """{"kind":"Event","event":{"kind":"Event","name":"NAME","value":"VALUE"}}""".Replace("NAME", name).Replace("VALUE", value)

    let started query =
        SearchEngine.transition SearchEngine.initial (Start(allCapabilities, location query))

    let loaded query =
        match started query with
        | { Index = Loading id } as state, _ ->
            let success = EffectOutcome.Success(200L, RawJson indexJson, None)
            fst (SearchEngine.transition state (IndexArrived(id, success)))
        | _ -> failwith "Start must request the index"

    let view key state = Map.find key (Projection.project state)

    let text key state =
        match view key state with
        | ViewValue.Text value -> value
        | other -> failwithf "%s is not text: %A" key other

    let flag key state =
        match view key state with
        | ViewValue.Flag value -> value
        | other -> failwithf "%s is not a flag: %A" key other

    let items key state =
        match view key state with
        | ViewValue.Items values -> values
        | other -> failwithf "%s is not a list: %A" key other

type EngineTests() =
    [<Fact>]
    member _.StartRequestsTheIndexOnceWithHttp() =
        match EngineFixtures.started "" with
        | { Index = Loading id }, [ EffectRequest.Http request ] ->
            Assert.Equal(CorrelationId id, request.CorrelationId)
            Assert.Equal(SearchEngine.IndexUrl, request.Url)
            Assert.Equal(HttpMethod.Get, request.Method)
        | other -> failwithf "unexpected start: %A" other

    [<Fact>]
    member _.WithoutHttpSearchIsUnavailableNotBroken() =
        match SearchEngine.transition SearchEngine.initial (Start([ Capability.Navigation ], EngineFixtures.location "")) with
        | { Index = Unavailable reason }, [] -> Assert.Contains("HTTP", reason)
        | other -> failwithf "unexpected: %A" other

    [<Fact>]
    member _.QueryAndYearAreRestoredFromTheAddress() =
        let state, _ = EngineFixtures.started "?q=f%23&year=2014"
        Assert.Equal({ Text = "f#"; Year = Some "2014" }, state.Query)

    [<Fact>]
    member _.UrlOfIsTheInverseOfQueryOf() =
        let query = { Text = "f# types"; Year = Some "2014" }
        let url = SearchEngine.urlOf query
        Assert.Equal("/search/?q=f%23%20types&year=2014", url)
        Assert.Equal(query, SearchEngine.queryOf (EngineFixtures.location (url.Substring(url.IndexOf '?'))))
        Assert.Equal("/search/", SearchEngine.urlOf Query.empty)

    [<Fact>]
    member _.ARejectedYearIsIgnored() =
        Assert.Equal(None, (SearchEngine.queryOf (EngineFixtures.location "?year=20x4")).Year)

    [<Fact>]
    member _.TypingReplacesTheAddressWithoutAddingHistory() =
        let state = EngineFixtures.loaded ""

        match SearchEngine.transition state (ChangeQuery "negotiation") with
        | next, [ EffectRequest.Navigation(NavigationEffectRequest.Replace(_, url)) ] ->
            Assert.Equal("/search/?q=negotiation", url)
            Assert.Equal("negotiation", next.Query.Text)
        | other -> failwithf "unexpected: %A" other

    [<Fact>]
    member _.AnUnchangedAddressRequestsNoNavigation() =
        let state = EngineFixtures.loaded "?q=negotiation"
        let _, effects = SearchEngine.transition state (ChangeQuery "negotiation")
        Assert.Empty(effects)

    [<Fact>]
    member _.AStaleIndexResponseIsIgnored() =
        let state, _ = EngineFixtures.started ""
        let failure = EffectOutcome.Failure(HttpFailureReason.Network, None)
        let next, effects = SearchEngine.transition state (IndexArrived("index-999", failure))
        Assert.Equal(state, next)
        Assert.Empty(effects)

    [<Fact>]
    member _.AnHttpErrorMakesSearchUnavailableWithAReasonAndRetryRequestsAgain() =
        match EngineFixtures.started "" with
        | ({ Index = Loading id } as state), _ ->
            let missing = EffectOutcome.Success(404L, RawJson "null", None)
            let failed, _ = SearchEngine.transition state (IndexArrived(id, missing))
            Assert.Equal("error", EngineFixtures.text "state" failed)
            Assert.Contains("HTTP 404", EngineFixtures.text "status" failed)
            Assert.False(EngineFixtures.flag "unavailableHidden" failed)
            Assert.True(EngineFixtures.flag "controlsDisabled" failed)

            match SearchEngine.transition failed RetryIndex with
            | { Index = Loading retry }, [ EffectRequest.Http _ ] -> Assert.NotEqual<string>(id, retry)
            | other -> failwithf "retry did not request: %A" other
        | other -> failwithf "unexpected: %A" other

    [<Fact>]
    member _.AMalformedIndexIsReportedNotTrusted() =
        match EngineFixtures.started "" with
        | ({ Index = Loading id } as state), _ ->
            let malformed = EffectOutcome.Success(200L, RawJson """{"schema": 1}""", None)
            let next, _ = SearchEngine.transition state (IndexArrived(id, malformed))
            Assert.Equal("error", EngineFixtures.text "state" next)
        | other -> failwithf "unexpected: %A" other

    [<Fact>]
    member _.LoadingStateIsBusyAndDisabled() =
        let state, _ = EngineFixtures.started ""
        Assert.Equal("loading", EngineFixtures.text "state" state)
        Assert.Equal("true", EngineFixtures.text "busy" state)
        Assert.True(EngineFixtures.flag "controlsDisabled" state)

    [<Fact>]
    member _.ProjectionListsResultsAndYears() =
        let state = EngineFixtures.loaded "?q=negotiation"
        Assert.Equal("ready", EngineFixtures.text "state" state)
        Assert.Equal(2, (EngineFixtures.items "results" state).Length)
        Assert.False(EngineFixtures.flag "resultsHidden" state)
        Assert.True(EngineFixtures.flag "noResultsHidden" state)
        Assert.Equal(3, (EngineFixtures.items "years" state).Length) // "All years" is static HTML
        Assert.Contains("2 articles match", EngineFixtures.text "status" state)

    [<Fact>]
    member _.NoMatchesShowsTheEmptyState() =
        let state = EngineFixtures.loaded "?q=zzzz"
        Assert.False(EngineFixtures.flag "noResultsHidden" state)
        Assert.True(EngineFixtures.flag "resultsHidden" state)

    [<Fact>]
    member _.DispatchAnswersTheRealKernelHandshakeAndRunsASearch() =
        Dispatch.resetForTests ()

        use init = JsonDocument.Parse(Dispatch.handle (EngineFixtures.initializeJson "?q=f%23" EngineFixtures.CoreFingerprint))
        let root = init.RootElement
        Assert.Equal("Accepted", root.GetProperty("handshake").GetProperty("kind").GetString())
        let effect = root.GetProperty("effects")[0]
        Assert.Equal("Http", effect.GetProperty("kind").GetString())
        let correlation = effect.GetProperty("correlationId").GetString() |> string

        use ready = JsonDocument.Parse(Dispatch.handle (EngineFixtures.indexResultJson correlation))
        let view = ready.RootElement.GetProperty("view")
        Assert.Contains("1 article match", view.GetProperty("status").GetString())

        use typed = JsonDocument.Parse(Dispatch.handle (EngineFixtures.eventJson "queryChanged" "negotiation"))
        let navigation = typed.RootElement.GetProperty("effects")[0]
        Assert.Equal("Navigation", navigation.GetProperty("kind").GetString())

    [<Fact>]
    member _.DispatchRejectsAnIncompatibleContractAndRequestsNothing() =
        Dispatch.resetForTests ()
        use answer = JsonDocument.Parse(Dispatch.handle (EngineFixtures.initializeJson "" "sha256:0000"))
        Assert.Equal("Rejected", answer.RootElement.GetProperty("handshake").GetProperty("kind").GetString())
        Assert.Equal(0, answer.RootElement.GetProperty("effects").GetArrayLength())

    [<Fact>]
    member _.DispatchFailsLoudlyOnAnUnknownEvent() =
        Dispatch.resetForTests ()
        Dispatch.handle (EngineFixtures.initializeJson "" EngineFixtures.CoreFingerprint) |> ignore
        Assert.ThrowsAny<exn>(fun () -> Dispatch.handle (EngineFixtures.eventJson "deleteEverything" "") |> ignore)
        |> ignore
