# Checks under Mono

These checks run on Linux with Mono, WinForms on a virtual display (Xvfb) and a fake
`IOrganizationService`. They need the plugin DLL plus the XrmToolBox and SDK assemblies in one folder.

```
mcs -langversion:7.3 -out:CommandChecks.exe -r:System.Windows.Forms -r:System.Drawing \
  -r:System.Runtime.Serialization -r:System.ServiceModel -r:CommandButtons.dll -r:Microsoft.Xrm.Sdk.dll -r:Microsoft.Crm.Sdk.Proxy.dll \
  -r:Microsoft.CrmSdk.XrmTooling.CoreAssembly.dll -r:Newtonsoft.Json.dll -r:XrmToolBox.Extensibility.dll -r:McTools.Xrm.Connection.dll CommandChecks.cs
DISPLAY=:99 MONO_PATH=. mono CommandChecks.exe [folder for screenshots]
```

The folder needs `XrmToolBox.Extensibility.dll` built from the `TC-Program-Integration/XrmToolBox` fork (for the CLI workflow interfaces), plus from the NuGet cache: `McTools.Xrm.Connection` (`mscrmtools.xrm.connection`), `Microsoft.Xrm.Sdk`, `Microsoft.Crm.Sdk.Proxy`, `Microsoft.Crm.Sdk.XrmTooling.CoreAssembly` (`microsoft.crmsdk.coreassemblies` / `microsoft.crmsdk.xrmtooling.coreassembly`), `Newtonsoft.Json`, and for Mono to load `PluginControlBase`: `Microsoft.Toolkit.Uwp.Notifications`, `DockPanelSuite` (`WeifenLuo.*`), `Microsoft.Web.WebView2` and `System.ValueTuple`.

On Windows, the checks build and run as a project (which automatically builds the plugin with `DeployToXrmToolBox=false` and also runs in CI):

```
dotnet run --project tools/mono-checks/CommandChecks.csproj -c Release
```

The checks see the screen's test hooks and CLI workflow through `InternalsVisibleTo("CommandChecks")` in `src/CommandButtons/CommandButtons.csproj`, and run 128 checks (including guided UI, 5-theme switching, and CLI checks).

Screenshots: on Windows the checks copy each window from the screen (the window is raised first), so
run them in a desktop session: `dotnet run --project tools/mono-checks/CommandChecks.csproj -c Release -- --shots <folder>` (or `-- <folder>`).
Elsewhere they use ImageMagick's `import` (and skip screenshots in headless sessions).

The checks enable the visual styles and unhandled exceptions throw (no crash dialogs), as XrmToolBox does.
The screen's settings go to a temporary file (`Settings.FileOverride`), and theme tests set `Theme.KeepInMemory = true`, so neither touches the user's XrmToolBox settings.
