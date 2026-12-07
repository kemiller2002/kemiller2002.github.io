using System.Runtime.InteropServices.JavaScript;

// .NET's JSExport source generator is a Roslyn (C#) boundary. This file holds
// no application rule, state, transition or projection: it forwards one
// serialized Limen message to the F# engine and returns the serialized reply.
return;

public partial class KevinMillerSiteWasm
{
    [JSExport]
    internal static string Dispatch(string messageJson) =>
        KevinMiller.Site.Engine.Dispatch.handle(messageJson);
}
