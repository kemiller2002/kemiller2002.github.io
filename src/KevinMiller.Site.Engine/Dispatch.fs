namespace KevinMiller.Site.Engine

open Limen.Contract.Core
open Limen.Guest

/// The engine's only impure edge. Limen calls `handle` with one serialized
/// browser message and receives one serialized engine message; between calls
/// the current state lives in a single cell. Everything it delegates to is pure.
module Dispatch =
    /// Maps the HTML's event vocabulary onto the closed command union. An
    /// unknown name is a wiring defect, so it fails loudly (the kernel reports
    /// it as a BridgeError and keeps the page alive).
    let commandOf (event: SemanticEvent) =
        let value = event.Value |> Option.defaultValue ""

        match event.Name with
        | "queryChanged" -> ChangeQuery value
        | "yearChanged" -> ChangeYear value
        | "clearQuery" -> ClearQuery
        | "submitSearch" -> Submit
        | "retryIndex" -> RetryIndex
        | other -> failwith $"Unrecognized search event '{other}'."

    let private respond state effects handshake =
        { View = Projection.project state
          Effects = effects
          Cancellations = []
          Handshake = handshake }

    /// Pure message step, exposed for tests: state and message in, next state
    /// and response out.
    let step (state: SearchState) (message: BrowserToEngineMessage) : SearchState * EngineToBrowserMessage =
        match message with
        | BrowserToEngineMessage.Initialize(capabilities, location, offer) ->
            match Handshake.answer offer Handshake.coreOnly with
            | EngineHandshake.Accepted _ as accepted ->
                let next, effects = SearchEngine.transition state (Start(capabilities, location))
                next, respond next effects (Some accepted)
            | EngineHandshake.Rejected _ as rejected ->
                // An incompatible kernel applies nothing from this response.
                state, respond state [] (Some rejected)
        | BrowserToEngineMessage.Event event ->
            let next, effects = SearchEngine.transition state (commandOf event)
            next, respond next effects None
        | BrowserToEngineMessage.EffectResult(EffectResult.HttpResult(CorrelationId id, outcome)) ->
            let next, effects = SearchEngine.transition state (IndexArrived(id, outcome))
            next, respond next effects None
        | BrowserToEngineMessage.LocationChanged location ->
            let next, effects = SearchEngine.transition state (LocationRestored location)
            next, respond next effects None
        // Replace-navigation results confirm what the engine already projected;
        // nothing else is ever requested, so other results change nothing.
        | BrowserToEngineMessage.EffectResult(EffectResult.NavigationResult _)
        | BrowserToEngineMessage.EffectResult(EffectResult.StorageResult _)
        | BrowserToEngineMessage.EffectResult(EffectResult.ClipboardResult _)
        | BrowserToEngineMessage.EffectResult(EffectResult.CapabilityResult _)
        | BrowserToEngineMessage.CapabilityFact _ -> state, respond state [] None

    let mutable private current = SearchEngine.initial

    /// Limen's JSON-in, JSON-out entry point. A message outside the generated
    /// contract is a compatibility failure, not an application event.
    let handle (messageJson: string) =
        match Codec.parseBrowserToEngineMessage messageJson with
        | Error error ->
            failwith $"Browser message outside the Limen contract at {error.Path}: expected {error.Expected}, found {error.Found}"
        | Ok message ->
            let next, response = step current message
            current <- next
            Codec.serializeEngineToBrowserMessage response

    let resetForTests () = current <- SearchEngine.initial
