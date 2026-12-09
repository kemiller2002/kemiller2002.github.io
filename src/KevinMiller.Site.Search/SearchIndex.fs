namespace KevinMiller.Site.Search

open System
open System.Text
open System.Text.Json
open System.Text.Json.Nodes

/// One published article as the search engine sees it.
type SearchEntry =
    { Route: string
      Title: string
      Summary: string
      /// ISO-8601 calendar date (yyyy-MM-dd) of the article's public route.
      Date: string
      Topics: string list
      /// Normalized distinct body terms, space separated.
      Terms: string }

type SearchIndex =
    { Schema: int
      Entries: SearchEntry list }

module SearchEntry =
    let year (entry: SearchEntry) =
        if entry.Date.Length >= 4 then entry.Date.Substring(0, 4) else ""

/// Normalization shared by index generation and querying, so a word is
/// reduced the same way on both sides of the boundary.
module Text =
    let private isWordCharacter (character: char) =
        Char.IsLetterOrDigit(character) || character = '#' || character = '+'

    /// Lower-cases and splits on anything that is not a letter, digit, '#'
    /// or '+' (so "F#", "C#" and "C++" stay searchable).
    let tokens (text: string) =
        let builder = StringBuilder(text.Length)

        text.ToLowerInvariant()
        |> Seq.iter (fun character ->
            builder.Append(if isWordCharacter character then character else ' ') |> ignore)

        builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)
        |> List.ofArray

    let private stopWords =
        set
            [ "a"; "about"; "after"; "all"; "also"; "an"; "and"; "any"; "are"; "as"; "at"; "be"; "because"; "been"
              "but"; "by"; "can"; "could"; "did"; "do"; "does"; "don"; "for"; "from"; "get"; "had"; "has"; "have"
              "he"; "her"; "his"; "how"; "i"; "if"; "in"; "into"; "is"; "it"; "its"; "just"; "like"; "more"; "most"
              "my"; "no"; "not"; "of"; "on"; "one"; "only"; "or"; "other"; "our"; "out"; "she"; "so"; "some"
              "than"; "that"; "the"; "their"; "them"; "then"; "there"; "these"; "they"; "this"; "those"; "to"
              "too"; "up"; "us"; "very"; "was"; "we"; "were"; "what"; "when"; "where"; "which"; "while"; "who"
              "why"; "will"; "with"; "would"; "you"; "your" ]

    let isIndexable (token: string) =
        token.Length >= 2 && not (stopWords.Contains token)

    /// The distinct indexable terms of a body, most frequent first, capped so
    /// the index stays small enough to ship to a browser.
    let distinctTerms limit (text: string) =
        tokens text
        |> List.filter isIndexable
        |> List.countBy id
        |> List.sortBy (fun (term, count) -> -count, term)
        |> List.truncate limit
        |> List.map fst

/// The index wire format. Hand-written over System.Text.Json nodes so the
/// WebAssembly build needs no reflection-based serializer.
module SearchIndexCodec =
    [<Literal>]
    let CurrentSchema = 1

    let private encodeEntry (entry: SearchEntry) : JsonNode =
        let topics = JsonArray()
        entry.Topics |> List.iter (fun topic -> topics.Add(JsonValue.Create(topic)))

        let node = JsonObject()
        node["route"] <- JsonValue.Create(entry.Route)
        node["title"] <- JsonValue.Create(entry.Title)
        node["summary"] <- JsonValue.Create(entry.Summary)
        node["date"] <- JsonValue.Create(entry.Date)
        node["topics"] <- topics
        node["terms"] <- JsonValue.Create(entry.Terms)
        node

    let encode (index: SearchIndex) =
        let entries = JsonArray()
        index.Entries |> List.iter (encodeEntry >> entries.Add)

        let root = JsonObject()
        root["schema"] <- JsonValue.Create(index.Schema)
        root["entries"] <- entries
        root.ToJsonString(JsonSerializerOptions(WriteIndented = false))

    let private property (name: string) (element: JsonElement) =
        match element.TryGetProperty(name) with
        | true, value -> Some value
        | _ -> None

    let private stringProperty name element =
        property name element
        |> Option.filter (fun value -> value.ValueKind = JsonValueKind.String)
        |> Option.bind (fun value -> value.GetString() |> Option.ofObj)

    let private decodeEntry (element: JsonElement) =
        match stringProperty "route" element, stringProperty "title" element, stringProperty "date" element with
        | Some route, Some title, Some date ->
            let topics =
                property "topics" element
                |> Option.filter (fun value -> value.ValueKind = JsonValueKind.Array)
                |> Option.map (fun value ->
                    value.EnumerateArray()
                    |> Seq.choose (fun topic -> if topic.ValueKind = JsonValueKind.String then topic.GetString() |> Option.ofObj else None)
                    |> List.ofSeq)
                |> Option.defaultValue []

            Ok
                { Route = route
                  Title = title
                  Summary = stringProperty "summary" element |> Option.defaultValue ""
                  Date = date
                  Topics = topics
                  Terms = stringProperty "terms" element |> Option.defaultValue "" }
        | _ -> Error "an index entry is missing its route, title or date"

    /// Decodes untrusted index JSON. A schema this engine does not understand
    /// is refused rather than half-read.
    let decode (json: string) : Result<SearchIndex, string> =
        try
            use document = JsonDocument.Parse(json)
            let root = document.RootElement

            match property "schema" root |> Option.filter (fun value -> value.ValueKind = JsonValueKind.Number) with
            | Some schema when schema.GetInt32() = CurrentSchema ->
                match property "entries" root |> Option.filter (fun value -> value.ValueKind = JsonValueKind.Array) with
                | None -> Error "the search index has no entries array"
                | Some entries ->
                    let decoded = entries.EnumerateArray() |> Seq.map decodeEntry |> List.ofSeq

                    match decoded |> List.tryPick (function Error error -> Some error | Ok _ -> None) with
                    | Some error -> Error error
                    | None ->
                        Ok
                            { Schema = CurrentSchema
                              Entries = decoded |> List.choose (function Ok entry -> Some entry | Error _ -> None) }
            | Some schema -> Error $"unsupported search index schema {schema.GetRawText()}"
            | None -> Error "the search index has no schema"
        with :? JsonException as error ->
            Error $"the search index is not valid JSON: {error.Message}"
