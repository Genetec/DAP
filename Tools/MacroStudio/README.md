# Macro Studio

Use Macro Studio to compile and test Security Center macros as you write them. Edit your C# file in Visual Studio, then reload it in Macro Studio to set inputs and run the macro locally. You can test each change without rebuilding the tool or creating a macro entity.

To test the macro in Security Center, run it by name. After you edit and reload the file, you can update the same macro and run it again. Use Config Tool to set the default execution context, configure an event-to-action, or schedule a run.

To set breakpoints directly in your macro file, use [MacroDebuggingSample](../../Samples/Macro%20SDK/MacroDebuggingSample/README.md) in Visual Studio.

> [!WARNING]
> Open only trusted files. The compiler can run constructors and field initializers. Local execution runs code with your Windows permissions.

## Prerequisites

Keep the [Samples](../../Samples/) and [Tools](../) folders together when you download the repository. The project uses build settings and shared code from the Samples folder.

To build Macro Studio, install:

- Visual Studio 2022 version 17.8 or later with the **.NET desktop development** workload
- The .NET Framework 4.8.1 targeting pack
- The Security Center SDK

You can compile files and edit inputs before logging on. To run a macro in either mode, connect to the Directory of a Security Center development system that accepts the supplied SDK development certificate. The SDK loads `Certificates\MacroStudio.exe.cert` automatically.

To run macros in Security Center, you also need a Macro SDK license and an administrator account with permission to execute macros.

## Building and starting Macro Studio

1. Set `GSC_SDK` to the .NET Framework folder of your Security Center SDK. Restart Visual Studio if you change this variable.
2. Open [MacroStudio.csproj](MacroStudio.csproj) in Visual Studio. If you open the [repository solution](../../Samples/Genetec.Dap.CodeSamples.sln) instead, set **MacroStudio** under **Tools** as the startup project.
3. Press **F5** to build and start Macro Studio.

After the first Debug build, you can start `bin\Debug\net481\MacroStudio.exe` directly from the tool's folder.

## Compiling and reloading a macro

Each file must contain one public, concrete class derived from `UserMacro` with a public parameterless constructor. Include all parts of a partial class in the same file.

1. Click **Open C# files...** and select one or more files. To try a macro that logs your username, open [MyMacro.cs](../../Samples/Macro%20SDK/MacroDebuggingSample/MyMacro.cs).
2. Select a file to see its compilation status and inputs. If compilation fails, use the file name, line, and column in **Diagnostics and execution log** to locate the errors.
3. Save your changes in your editor and click **Reload and compile**. Macro Studio checks that the file still matches the compiled version before running it.

After a successful reload, Macro Studio restores your entries for inputs with the same name and type, even if the previous compilation failed.

The SDK macro compiler uses its default assembly references. The target server can have different references or compiler settings.

## Connecting to a Directory

1. Enter the Directory hostname, username, and password.
2. Click **Connect**. If prompted to accept an untrusted Directory certificate, verify its thumbprint with the administrator before accepting.
3. Check the connection status and the log before running a macro.

## Running a macro

| Mode | Where the macro runs | Effect on Security Center |
|---|---|---|
| **Local** | On your development computer | SDK operations affect the connected system and use the account you logged on with. Macro Studio doesn't create a macro entity. |
| **Security Center** | On the Security Center server | Macro Studio creates a macro or runs an existing one. You can replace its source before running it. |

1. Select a file that compiled successfully and enter the values under **Execution parameters**.
2. Select **Local** or **Security Center**. For **Security Center**, check **Macro name**. It defaults to the file name without the extension.
3. Click **Run locally** or **Run in Security Center**. Check the target system and the proposed action before you confirm.
4. Check **Diagnostics and execution log** for the outcome. Verify the effects of the macro separately.

### Execution parameters

Macro Studio displays inputs of type `int`, `double`, `bool`, `string`, `Guid`, and `DateTime`. For indexers and unsupported types listed by the compiler, the property name appears in the log instead of the input form.

Use a period for decimal values, such as `1.5`. Enter dates and times in ISO 8601 format, such as `2026-01-31` or `2026-01-31T14:30:00Z`. Use a GUID for entity identifiers.

If **Run locally** or **Run in Security Center** is disabled, correct any errors shown below the input fields. For hosted execution, also check that **Macro name** isn't blank.

Click **Reset** to restore the compiler's defaults. These can differ from your C# property initializers.

## Local execution

Derive your class directly from `Genetec.Sdk.Scripting.UserMacro`. You can use the short name with a `using` directive, the fully qualified name, or a type alias. Macro Studio adapts a copy of the source for local execution and leaves your file unchanged.

Each run creates a new instance. You can access `Sdk` in input property setters and in `Execute()`, but not in the constructor. Access `MacroLogger`, `MacroAbortToken`, `InstanceGuid`, and `UtcStartTimestamp` directly. Casting the instance to `Genetec.Sdk.Scripting.UserMacro` bypasses the local values.

If you reload an unchanged file, Macro Studio reuses the compiled type. Static fields can retain values between runs. Restart Macro Studio to unload previously compiled versions.

The log includes application trace messages. If messages arrive faster than Macro Studio can display them, the log reports how many messages it skipped.

### Stopping a local run

Click **Stop** to request cancellation. Check `MacroAbortToken` during long-running operations. Macro Studio calls `CleanUp()` after `Execute()` returns or throws.

If the macro doesn't stop, you can close the window and confirm that you want to exit. Exiting can prevent `CleanUp()` from running and doesn't undo changes to Security Center.

## Hosted execution

Select **Security Center** for macros that set `KeepRunningAfterExecute` to `true`. Each time you click **Run in Security Center**, Macro Studio looks up the name you entered in the connected Directory.

| Lookup result | Action if you confirm |
|---|---|
| No matching macro | Create the macro from your file, publish it if necessary, and run it. |
| One published macro with the same source | Run the existing macro without changing it. |
| One published macro with different source | Replace the saved source with your file and run the updated macro. The change affects everyone who uses that macro. |

To keep the existing source, cancel the update and enter an unused name. If multiple macros match or the macro is a draft, Macro Studio stops. Review the matching macros in Config Tool before trying again.

The input values you enter apply only to the current run. Macro Studio doesn't save them as defaults.

The log shows the macro GUID and the execution ID. A dispatch message confirms that Security Center accepted the request. Check the matching `Completed` or `Aborted` event for the outcome. If the connection drops or neither event arrives, the outcome is unconfirmed. Check the execution in Security Center before retrying.

Click **Stop** to request a stop for that execution only. If the macro returns normally after the request, the log can show `Completed` instead of `Aborted`. Stopping a run doesn't undo changes to Security Center.

### Managing the macro after a run

The macro and any source changes remain in Security Center even if you stop the run or execution fails. Use the name and GUID in the log to locate the macro in Config Tool.

- To run the macro in response to an event or on a schedule, configure an event-to-action or a scheduled task in Config Tool.
- To test a revision, save your changes and click **Reload and compile**. Keep the same macro name and click **Run in Security Center**.
