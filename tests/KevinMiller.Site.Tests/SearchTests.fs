namespace KevinMiller.Site.Tests

open KevinMiller.Site.Search
open Xunit

module SearchFixtures =
    let entry route title summary date topics terms : SearchEntry =
        { Route = route
          Title = title
          Summary = summary
          Date = date
          Topics = topics
          Terms = terms }

    let index =
        { Schema = SearchIndexCodec.CurrentSchema
          Entries =
            [ entry "/2026/01/02/negotiation.html" "Negotiation Is a Design Problem" "Why trade-offs need evidence." "2026-01-02" [ "Leadership" ] "negotiation evidence tradeoffs"
              entry "/2014/03/04/fsharp.html" "The Book Of F#" "A review." "2014-03-04" [ "F#" ] "functional types review"
              entry "/2019/05/06/body.html" "Release Notes" "Shipping." "2019-05-06" [] "negotiation shipping" ] }

type SearchTests() =
    [<Fact>]
    member _.TokensKeepLanguageNamesAndLowercase() =
        Assert.Equal<string list>([ "f#"; "and"; "c++"; "types" ], Text.tokens "F# and C++ Types")

    [<Fact>]
    member _.DistinctTermsDropStopWordsAndRespectTheLimit() =
        let terms = Text.distinctTerms 2 "the system and the system evidence boundary"
        Assert.Equal(2, terms.Length)
        Assert.DoesNotContain("the", terms)
        Assert.DoesNotContain("and", terms)

    [<Fact>]
    member _.IndexRoundTripsThroughItsJsonCodec() =
        let json = SearchIndexCodec.encode SearchFixtures.index

        match SearchIndexCodec.decode json with
        | Ok decoded -> Assert.Equal(SearchFixtures.index, decoded)
        | Error reason -> failwith reason

    [<Fact>]
    member _.DecodeRejectsAnUnknownSchema() =
        match SearchIndexCodec.decode """{"schema": 99, "entries": []}""" with
        | Ok _ -> failwith "schema 99 must be rejected"
        | Error reason -> Assert.Contains("schema", reason)

    [<Fact>]
    member _.TitleMatchesOutrankBodyMatches() =
        let prepared = Query.prepare SearchFixtures.index
        let result = Query.run 10 { Text = "negotiation"; Year = None } prepared
        Assert.Equal(2, result.Total)
        Assert.Equal("/2026/01/02/negotiation.html", (List.head result.Hits).Entry.Route)

    [<Fact>]
    member _.EveryTermMustMatch() =
        let prepared = Query.prepare SearchFixtures.index
        let result = Query.run 10 { Text = "negotiation shipping"; Year = None } prepared
        Assert.Equal<string list>([ "/2019/05/06/body.html" ], result.Hits |> List.map (fun hit -> hit.Entry.Route))

    [<Fact>]
    member _.YearRestrictsResultsAndYearsAreListedNewestFirst() =
        let prepared = Query.prepare SearchFixtures.index
        let result = Query.run 10 { Text = "negotiation"; Year = Some "2019" } prepared
        Assert.Equal<string list>([ "/2019/05/06/body.html" ], result.Hits |> List.map (fun hit -> hit.Entry.Route))
        Assert.Equal<string list>([ "2026"; "2019"; "2014" ], Query.years prepared)

    [<Fact>]
    member _.LanguageNamesAreSearchable() =
        let prepared = Query.prepare SearchFixtures.index
        let result = Query.run 10 { Text = "f#"; Year = None } prepared
        Assert.Equal<string list>([ "/2014/03/04/fsharp.html" ], result.Hits |> List.map (fun hit -> hit.Entry.Route))

    [<Fact>]
    member _.AnEmptyQueryIsInactive() =
        Assert.False(Query.isActive Query.empty)
        Assert.True(Query.isActive { Text = ""; Year = Some "2014" })

    [<Fact>]
    member _.ResultLimitKeepsTheTotal() =
        let prepared = Query.prepare SearchFixtures.index
        let result = Query.run 1 { Text = "negotiation"; Year = None } prepared
        Assert.Equal(1, result.Hits.Length)
        Assert.Equal(2, result.Total)
