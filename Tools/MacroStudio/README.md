# Macro Studio

Use Macro Studio to compile, test, and run Security Center macros. You can edit your C# file in Visual Studio, set execution parameters in Macro Studio, and run the macro locally without creating a macro entity.

To test the macro on the Security Center server, you can create a macro entity or update an existing one by name.

> [!WARNING]
> Open only trusted files. The compiler can run constructors and field initializers. Local execution runs code with your Windows permissions.

## Prerequisites

To run Macro Studio, you need 64-bit Windows, .NET Framework 4.8.1, and the Security Center SDK.

You can compile files and edit inputs before logging on. Both execution modes require a Directory connection. Use only a Security Center development system that accepts the supplied SDK development certificate. The SDK loads `Certificates\MacroStudio.exe.cert` automatically.

For hosted execution, you also need a Macro SDK license and an administrator account with permission to execute macros.

## Building and starting Macro Studio

If you already have a build of Macro Studio, start `MacroStudio.exe` from its application folder.

To build Macro Studio from the repository, install Visual Studio 2022 version 17.8 or later with the **.NET desktop development** workload and the .NET Framework 4.8.1 targeting pack. Keep the [Samples](../../Samples/) and [Tools](../) folders together. The project uses build settings and shared code from the Samples folder.

1. Set `GSC_SDK` to the .NET Framework folder of your Security Center SDK. Restart Visual Studio if you change this variable.
2. Open [MacroStudio.csproj](MacroStudio.csproj) in Visual Studio. If you open the [repository solution](../../Samples/Genetec.Dap.CodeSamples.sln) instead, set **MacroStudio** under **Tools** as the startup project.
3. Press **F5** to build and start Macro Studio.

After a Debug build, you can start `bin\Debug\net481\MacroStudio.exe` directly from the tool's folder.

## Opening and compiling macros

Each file must contain one public, concrete class derived from `UserMacro`. The class must have a public parameterless constructor. Include all parts of a partial class in the same file.

1. Click **Open C# files...** and select one or more macro files. Macro Studio compiles each file.
2. Select a file to see its compilation status and inputs.
3. If compilation fails, use the file name, line, and column in **Diagnostics and execution log** to locate the errors. Correct them in your editor, save the file, and click **Reload and compile**.

The SDK macro compiler uses its default assembly references. The target server can have different references or compiler settings.

## Connecting to Security Center

1. Enter the Directory hostname in **Directory** and your account name in **Username**. Both fields are required to enable **Connect**.
2. Enter your password and click **Connect**.
3. If prompted to accept an untrusted Directory certificate, verify its thumbprint with the administrator before accepting.
4. Check the connection status and the log before running a macro.

## Running a macro

| Mode | Where the macro runs | Effect on Security Center |
|---|---|---|
| **Local** | On your development computer | SDK operations affect the connected system and use the account you logged on with. Macro Studio doesn't create a macro entity. |
| **Security Center** | On the Security Center server | You can create a macro or run an existing one. If the source differs, you can replace it before running the macro. |

1. Select a file that compiled successfully and enter the values under **Execution parameters**.
2. Select **Local** or **Security Center**. For **Security Center**, check **Macro name**. It defaults to the file name without the extension.
3. Click **Run locally** or **Run in Security Center**. Check the target system and the proposed action before you confirm.
4. Check **Diagnostics and execution log** for the outcome. Verify the effects of the macro separately.

If the run button is disabled, wait for any current operation to finish. Check that you're connected to the Directory and that the selected file compiled successfully. Correct any errors shown below the input fields. For hosted execution, also check that **Macro name** isn't blank.

### Execution parameters

Macro Studio displays inputs of type `int`, `double`, `bool`, `string`, `Guid`, and `DateTime`. If the compiler lists an indexer or an unsupported property type, Macro Studio logs the property name instead of displaying an input field.

Use a period for decimal values, such as `1.5`. Enter dates and times in ISO 8601 format, such as `2026-01-31` or `2026-01-31T14:30:00Z`. Use a GUID for entity identifiers.

Click **Reset** to restore the compiler's defaults. These can differ from your C# property initializers.

### Testing changes to a macro

1. Edit and save the C# file in your editor.
2. Select the file in Macro Studio and click **Reload and compile**. After a successful reload, Macro Studio restores your entries for inputs with the same name and type, even if the previous compilation failed.
3. Review the inputs and run the macro again. To update the same macro in Security Center, keep the same **Macro name** and confirm the source replacement.

Macro Studio checks that the file still matches the compiled version before running it. If you save more changes after compiling, reload the file again.

## Local execution

Select **Local** to test your macro on your development computer. Macro Studio leaves your C# file unchanged. The log includes application trace messages and reports how many messages it skips if it can't display them fast enough.

### Limitations of local execution

- Derive your class directly from `Genetec.Sdk.Scripting.UserMacro`. You can use the short name with a `using` directive, the fully qualified name, or a type alias.
- Access `Sdk` in input property setters or in `Execute()`. It isn't available in the constructor.
- Access `MacroLogger`, `MacroAbortToken`, `InstanceGuid`, and `UtcStartTimestamp` directly. Casting the instance to `Genetec.Sdk.Scripting.UserMacro` bypasses the local values.
- Each run creates a new instance, but static fields can retain values between runs. Restart Macro Studio to unload previously compiled versions.
- If your macro sets `KeepRunningAfterExecute` to `true`, select **Security Center** instead.

### Stopping a local run

Click **Stop** to request cancellation. Check `MacroAbortToken` during long-running operations. Macro Studio calls `CleanUp()` after `Execute()` returns or throws.

If the macro doesn't stop, you can close the window and confirm that you want to exit. Exiting can prevent `CleanUp()` from running and doesn't undo changes to Security Center.

## Hosted execution

Select **Security Center** to run your macro on the Security Center server. The input values you enter apply only to the current run. Macro Studio doesn't save them as defaults.

### Creating and updating macros

Each time you click **Run in Security Center**, Macro Studio looks up the specified macro name in the connected Directory.

| Lookup result | Action if you confirm |
|---|---|
| No matching macro | Create the macro from your file, publish it if necessary, and run it. |
| One published macro with the same source | Run the existing macro without changing it. |
| One published macro with different source | Replace the saved source with your file and run the updated macro. The change affects everyone who uses that macro. |

To keep the existing source, cancel the update and enter an unused name. If multiple macros match or the matching macro is a draft, Macro Studio doesn't run the macro. Review the matching entities in Config Tool before trying again.

The macro and any saved source changes remain in Security Center even if you stop the run or execution fails. Use the name and GUID in the log to locate the macro in Config Tool. There you can set the default execution context, configure an event-to-action or a scheduled task, or remove the macro.

### Monitoring and stopping execution

The log shows the macro GUID and the execution ID. A dispatch message confirms that Security Center accepted the request. Check the matching `Completed` or `Aborted` event for the outcome. If the connection drops or neither event arrives, the outcome is unconfirmed. Check the execution in Security Center before retrying.

Click **Stop** to request a stop for that execution only. If the macro returns normally after the request, the log can show `Completed` instead of `Aborted`. Stopping a run doesn't undo changes to Security Center.
