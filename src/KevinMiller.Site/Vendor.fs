namespace KevinMiller.Site

open System
open System.Formats.Tar
open System.IO
open System.IO.Compression
open System.Net.Http
open System.Security.Cryptography
open System.Text.Json

/// One published release asset and what the site takes from it.
type VendorArtifact =
    { Component: string
      Url: string
      Sha256: string
      Placement: ArtifactPlacement }

and ArtifactPlacement =
    /// The asset is used as published.
    | WholeFile of target: string
    /// The asset is a .tgz; only the listed entries are extracted.
    | Extract of entries: (string * string) list

type VendorComponent =
    { Name: string
      Version: string
      Repository: string }

type VendorLock =
    { Components: VendorComponent list
      Artifacts: VendorArtifact list }

/// The pinned Echelon component releases (echelon.lock.json). Restoring is a
/// pure plan (which bytes go where) executed at one I/O edge: download, verify
/// the sha256 against the lock, and only then write anything.
module Vendor =
    let lockFileName = "echelon.lock.json"

    let private text (element: JsonElement) (name: string) =
        match element.TryGetProperty(name) with
        | true, value when value.ValueKind = JsonValueKind.String -> value.GetString() |> Option.ofObj
        | _ -> None

    let private required element name context =
        text element name
        |> Option.map Ok
        |> Option.defaultValue (Error $"{context}: '{name}' is required")

    let private parseArtifact componentName (artifact: JsonElement) =
        let context = $"component '{componentName}'"

        match required artifact "url" context, required artifact "sha256" context with
        | Ok url, Ok sha ->
            match text artifact "file", artifact.TryGetProperty("extract") with
            | Some target, _ ->
                Ok { Component = componentName; Url = url; Sha256 = sha; Placement = WholeFile target }
            | None, (true, entries) when entries.ValueKind = JsonValueKind.Object ->
                let pairs =
                    entries.EnumerateObject()
                    |> Seq.map (fun entry -> entry.Name, entry.Value.GetString() |> Option.ofObj |> Option.defaultValue "")
                    |> List.ofSeq

                Ok { Component = componentName; Url = url; Sha256 = sha; Placement = Extract pairs }
            | _ -> Error $"{context}: artifact {url} needs 'file' or 'extract'"
        | Error error, _
        | _, Error error -> Error error

    /// Collects every value, or every error from every failed result.
    let private sequence (results: Result<'a, string list> list) : Result<'a list, string list> =
        List.foldBack
            (fun result state ->
                match result, state with
                | Ok value, Ok values -> Ok(value :: values)
                | Error errors, Ok _ -> Error errors
                | Ok _, Error errors -> Error errors
                | Error errors, Error more -> Error(errors @ more))
            results
            (Ok [])

    /// Parses the lock. Every structural problem is reported, not just the first.
    let parse (json: string) : Result<VendorLock, string list> =
        try
            use document = JsonDocument.Parse(json)
            let components = document.RootElement.GetProperty("components").EnumerateArray() |> List.ofSeq

            let parsed =
                components
                |> List.map (fun element ->
                    let name = text element "name" |> Option.defaultValue "?"

                    let identity =
                        { Name = name
                          Version = text element "version" |> Option.defaultValue ""
                          Repository = text element "repository" |> Option.defaultValue "" }

                    let artifacts =
                        element.GetProperty("artifacts").EnumerateArray()
                        |> Seq.map (parseArtifact name >> Result.mapError List.singleton)
                        |> List.ofSeq
                        |> sequence

                    artifacts |> Result.map (fun values -> identity, values))
                |> sequence

            parsed
            |> Result.map (fun pairs ->
                { Components = pairs |> List.map fst
                  Artifacts = pairs |> List.collect snd })
        with error ->
            Error [ $"{lockFileName} is not valid: {error.Message}" ]

    /// Every repository-relative file the lock places, for verification.
    let placedFiles (lock: VendorLock) =
        lock.Artifacts
        |> List.collect (fun artifact ->
            match artifact.Placement with
            | WholeFile target -> [ target ]
            | Extract entries -> entries |> List.map snd)

    let sha256Hex (bytes: byte array) =
        SHA256.HashData(bytes) |> Convert.ToHexString |> fun hex -> hex.ToLowerInvariant()

    /// Pure: what to write for one verified artifact, or why nothing may be written.
    let plan (artifact: VendorArtifact) (bytes: byte array) : Result<(string * byte array) list, string> =
        let actual = sha256Hex bytes

        if not (String.Equals(actual, artifact.Sha256, StringComparison.OrdinalIgnoreCase)) then
            Error $"{artifact.Component}: sha256 mismatch for {artifact.Url} (expected {artifact.Sha256}, found {actual})"
        else
            match artifact.Placement with
            | WholeFile target -> Ok [ target, bytes ]
            | Extract entries ->
                use compressed = new MemoryStream(bytes)
                use archive = new GZipStream(compressed, CompressionMode.Decompress)
                use reader = new TarReader(archive)

                let contents =
                    Seq.initInfinite (fun _ -> reader.GetNextEntry(copyData = true) |> Option.ofObj)
                    |> Seq.takeWhile Option.isSome
                    |> Seq.choose id
                    |> Seq.choose (fun entry ->
                        match entry.DataStream with
                        | null -> None
                        | stream ->
                            use copy = new MemoryStream()
                            stream.CopyTo(copy)
                            Some(entry.Name, copy.ToArray()))
                    |> Map.ofSeq

                let missing =
                    entries |> List.filter (fun (source, _) -> not (contents.ContainsKey source))

                match missing with
                | [] -> Ok(entries |> List.map (fun (source, target) -> target, contents[source]))
                | absent ->
                    let names = absent |> List.map fst |> String.concat ", "
                    Error $"{artifact.Component}: {artifact.Url} does not contain {names}"

    let private download (client: HttpClient) (url: string) =
        try
            Ok(client.GetByteArrayAsync(url).GetAwaiter().GetResult())
        with error ->
            Error $"could not download {url}: {error.Message}"

    let private write root (relative: string, bytes: byte array) =
        let target = Path.Combine(root, relative)

        match Path.GetDirectoryName(target) with
        | null -> ()
        | directory -> Directory.CreateDirectory(directory) |> ignore

        File.WriteAllBytes(target, bytes)

    /// Downloads, verifies and places every pinned artifact. Nothing from an
    /// artifact is written unless its checksum matches the lock.
    let restore root : Result<string list, string list> =
        let lockPath = Path.Combine(root, lockFileName)

        if not (File.Exists(lockPath)) then
            Error [ $"{lockFileName} not found at {root}" ]
        else
            match parse (File.ReadAllText(lockPath)) with
            | Error errors -> Error errors
            | Ok lock ->
                use client = new HttpClient()
                client.Timeout <- TimeSpan.FromMinutes(2.0)

                lock.Artifacts
                |> List.map (fun artifact ->
                    download client artifact.Url
                    |> Result.bind (plan artifact)
                    |> Result.mapError List.singleton)
                |> sequence
                |> Result.map (fun plans ->
                    let files = List.concat plans
                    files |> List.iter (write root)
                    files |> List.map fst)
