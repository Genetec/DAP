# MacroDebuggingSample

MacroDebuggingSample is a console application that shows how to debug a Security Center macro in Visual Studio. The sample connects to Security Center and runs a macro that displays a message and the name of the logged-on user in the *Output* window.

## Before you begin

Before running MacroDebuggingSample, complete the following tasks:

- Install Visual Studio 2022 version 17.8 or later with the **.NET desktop development** workload and the .NET Framework 4.8.1 targeting pack.
- Install the Security Center SDK and verify that `GSC_SDK` points to its .NET Framework folder.
- Use a Security Center development system that accepts the supplied SDK certificate.

In [SampleBase.cs](../../Shared/SampleBase.cs), check the `server`, `username`, and `password` values. Changes to these settings affect other samples that use `SampleBase`.

> [!WARNING]
> Changes your macro makes during debugging affect the Security Center system you log on to.

## Debugging a macro

To debug the supplied macro in Visual Studio:

1. Open [MacroDebuggingSample.csproj](MacroDebuggingSample.csproj) in Visual Studio. If you open the [samples solution](../../Genetec.Dap.CodeSamples.sln) instead, set **MacroDebuggingSample** under **Macro SDK** as the startup project.
2. Select **Debug**.
3. In `MyMacro.cs`, set a breakpoint on the line that assigns `Sdk.LoggedUser.Name` to `userName`.
4. Press **F5**. After logon, Visual Studio pauses at the breakpoint.
5. Press **F10** to step over the assignment to `userName`. Inspect `Message` and `userName` in the *Locals* window.
6. Press **F5** to continue. Check the *Output* window for the message and username.
7. When the console prompts you, press any key to close the connection.

To debug your own macro, replace the contents of [MyMacro.cs](MyMacro.cs). In [Program.cs](Program.cs), update the class name and replace the `Message` assignment with your macro's parameter values. Keep the call to `SetSynergisSdk()` before `Execute()` to supply the connected SDK engine.

## Logging in Visual Studio

Use `using Genetec.Sdk.Scripting;` and derive your class from `UserMacro`. In the local project, the `UserMacro` alias in `Program.cs` selects `LocalUserMacro`, which supplies an SDK logger. [MacroDebuggingSample.exe.gconfig](MacroDebuggingSample.exe.gconfig) directs messages from `MacroLogger.TraceInformation(text)` to the Visual Studio *Output* window.

Using the fully qualified base class name `Genetec.Sdk.Scripting.UserMacro` bypasses the local logger.

## Testing in Security Center

Import only `MyMacro.cs` into Config Tool. Security Center compiles the file against the SDK's `UserMacro` class, and the Macro Agent supplies `MacroLogger`. A Visual Studio build can succeed even if the file uses syntax or references unavailable on the server.

MacroDebuggingSample calls `Execute()` directly. Local execution ends when the method returns. Use the Macro Agent to test triggering events, cancellation through the abort token, `CleanUp()`, and persistent execution, and to verify server-side permissions.
