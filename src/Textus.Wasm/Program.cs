using System.Runtime.InteropServices.JavaScript;

// .NET's JSExport source generator is a C# boundary. This file contains no
// application rule, state, transition or projection: it forwards one
// serialized Limen message to the F# engine and returns the serialized reply.
return;

public partial class TextusWasm
{
    [JSExport]
    internal static string Dispatch(string messageJson) =>
        Textus.Engine.Dispatch.handle(messageJson);
}
