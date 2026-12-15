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
5. Press **F10** to step over the assignment to `userName`. Inspect `Message` and `userName` in the *Locals* window. To inspect the local execution context, expand `this` and check `InstanceGuid`, `UtcStartTimestamp`, and `MacroAbortToken`.
6. Press **F5** to continue. Check the *Output* window for the message and username.
7. When the console prompts you, press any key to close the connection.

## Debugging your own macro

Keep the macro and the local startup code in separate files:

1. Replace the contents of [MyMacro.cs](MyMacro.cs) with your macro. Include `using Genetec.Sdk.Scripting;` and derive your class from `UserMacro`.
2. In [Program.cs](Program.cs), update the class name and replace the `Message` assignment with your macro's parameter values.
3. Keep the call to `ExecuteLocally(engine, token)` in `Program.cs`. It supplies the connected SDK engine, initializes the local execution context, and calls `Execute()`.

The project uses a `UserMacro` alias for `LocalUserMacro`. Read the execution properties directly in your macro. Deriving from or casting to `Genetec.Sdk.Scripting.UserMacro` bypasses the local properties and can cause a `NullReferenceException` when you read `InstanceGuid` or `MacroAbortToken`.

To request cancellation, press **Ctrl+C** in the console. For long-running operations, check `MacroAbortToken.IsCancellationRequested` or call `MacroAbortToken.ThrowIfCancellationRequested()`. The macro must observe the request for execution to stop.

## Differences between local and hosted execution

MacroDebuggingSample runs your code on the development computer. In Security Center, the Macro Agent runs the macro on a server.

| Execution detail | MacroDebuggingSample | Security Center |
|---|---|---|
| `Sdk.LoggedUser` | The account configured in `SampleBase.cs` | The service account used by the Macro Agent, which can differ from the user who started the macro |
| Input parameters | Property values assigned in `Program.cs` | Default execution context or values supplied for the run |
| `MacroGuid` | `Guid.Empty` | Macro entity GUID |
| `InstanceGuid` | A new local GUID for each run. It doesn't identify an instance in Security Center. | GUID of the hosted execution |
| `InstigatorGuid` | `Guid.Empty`, even after logon | GUID of the user or application that initiated the run |
| `UtcStartTimestamp` | UTC time immediately before the local call to `Execute()` | UTC start time of the hosted execution |
| `TriggeringEvent` | `null` | The triggering event, when available |
| `MacroAbortToken` | Cancellation token from `SampleBase` | Cancellation token supplied by the Macro Agent |
| `MacroLogger` | [MacroDebuggingSample.exe.gconfig](MacroDebuggingSample.exe.gconfig) directs log messages to the Visual Studio *Output* window. | The Macro Agent supplies the logger for the execution. |
| `CleanUp()` | The sample calls it once after `Execute()` returns or throws, before disposing of the macro. | The Macro Agent calls it when the hosted execution ends. |
| File access | Local files and the Windows account running Visual Studio | Server files and the permissions of the process running the macro |

`InExecutionEnvironment` is `true` during both local and hosted execution. You can't use it to distinguish the two modes.

The sample runs as a 64-bit process regardless of `Run64Bit`. It doesn't enforce `SingleInstance` or keep a macro active after `Execute()` returns. Use the Macro Agent to test concurrent starts, `KeepRunningAfterExecute`, `Exit()`, and lifecycle events.

## Testing in Security Center

Import only `MyMacro.cs` into Config Tool. Security Center compiles the file against the SDK's `UserMacro` class using the assembly references configured on the server. A Visual Studio build can succeed even if the server doesn't support the same C# syntax or reference the same assemblies.
