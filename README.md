# Command Buttons

An XrmToolBox plugin that creates or updates the modern command bar button that runs a feature's
command, from the `dist/deploy.json` written by the build of the starter project, instead of adding
it by hand in the command designer. Version 1.5.3.

**Documentation**: [Command Buttons documentation](https://tc-program-integration.github.io/docs/tools/plugins/command-buttons/)

Clone with the shared kit: `git clone --recurse-submodules https://github.com/TC-Program-Integration/CommandButtons.git`
(or run `git submodule update --init` after a plain clone). The kit lives in `external/XrmTools.UI`.

## What's new

### 1.5.3
- **NuGet.org & Tool Library packaging**: embedded 80×80 plugin icon (`assets/icon.png`), added Tool Library `.nuspec` metadata (`owners`, `iconUrl`, `summary`, `releaseNotes`, `copyright`), and enabled automated NuGet.org Trusted Publishing.

### 1.5.2
- **Plugin metadata**: set plugin author to Mohammed Elhasnaoui.
- **CLI workflow (`xtb run command-buttons`)**: validate `dist/deploy.json` offline (`validate`), compare against a model-driven app (`plan`), or interactively/selectively publish to dev/test (`publish`), with interactive session support and `--json` output (requires the `TC-Program-Integration/XrmToolBox` fork CLI host).

### 1.5.1
- **Rounded buttons**: all guided UI and shared kit dialog buttons render with antialiased rounded corners and focus rings (`FlatButton` and `XrmTools.UI` v1.4.1).

### 1.5.0
- **Theme toggle and 5 themes**: switch between **Light**, **Dark**, **Midnight**, **Forest**, **Sand**, or **Follow Windows** from the header theme button or **More > Theme**, with dark-mode dialog, list, and menu styling.

### 1.4.0
- **Guided 4-step UI**: step-by-step workspace (**Get buttons → Target & check → Review → Publish**) with clickable `StatTile` summary cards, inline environment confirmation, and post-publish results.

### 1.3.0
- **Unified header and compact banners**: shared workspace context strip and slimmer notices (later evolved into the 1.4.0 guided UI).

### 1.2.0
- **View strip above the list**: a filter (`Ctrl+F`, `Esc` clears) over the button label, unique name, table, location, function, state and feature; **Group by** None, Table, Feature (the default) or State, with headings such as `account (3)`; and **Show up-to-date**, which is on by default and hides the commands that already match `deploy.json` when it is off. The count label says how many rows are shown. Grouping and the up-to-date setting are remembered; the filter text is not.
- **Sort by a column**: click a heading to sort, click it again to reverse; the arrow shows the order. The State column sorts problems first, then missing, different and up to date. Sorting works within the groups and survives Reload, regrouping and filtering.
- **Ticks stay put**: the ticks are kept per command, so a ticked command hidden by the filter is still published. Review shows `({n} ticked)` in the headline and `Next ({n})` in the footer, warns when ticked rows are hidden by the filter, and Step 4 (**Publish**) runs *Publish selected (n)* after the preview dialog.
- **Side-by-side details**: the bottom pane shows *In the app now* beside *In deploy.json*, one field per line, with the changed lines highlighted in the theme colours. A missing command shows "(not in the app yet)", a problem is shown as plain text, and an up-to-date command has a "No differences" note. Double-click a row, click **Compare window...** in the bottom bar, or choose *Open comparison in a window* from the right-click menu, to see the two sides in the kit's comparison window.
- The help window has a *The list* topic with the filter, grouping, sorting and comparison shortcuts (`Ctrl+F`, click a heading, double-click a row).

## Guided 4-step UI
- Header stepper (**Get buttons → Target & check → Review → Publish**), **Theme** toggle button (5 themes + Follow Windows), environment safety chip, **Help** (`F1`), and **More** (`Reload from repo and org (F5)`, `Copied parameter formats...`, `Forget environment answers...`, `Theme`), with **Back** / primary action in the footer and non-modal notices.
- On **Get buttons**, browse for the repo folder or type/paste a path directly (remembered per environment).
- On **Target & check**, pick the model-driven app and unmanaged solution, and confirm whether an unclassified environment is **Development or test** or **Production (block writes)** inline.
- On **Review**, clickable `StatTile` summary cards (*To create*, *To update*, *Blocked / issues*, *All buttons*) work alongside the **View strip** (`Filter`, `Group by`, `Show up-to-date`), side-by-side detail comparison pane, and bottom action bar (**Copy parameter format...**, **Compare window...**, **Reload**).
- On **Publish**, a pre-publish summary shows creates and updates before opening the preview dialog and writing to Dataverse; afterward, a results card offers **View log...**, **Back to review**, and **Reload and check again**.

## CLI workflow
Run `xtb run command-buttons` using the `TC-Program-Integration/XrmToolBox` fork CLI host (omit the subcommand to run `validate` by default, or launch interactively via the CLI menu):
- `validate` (`--repo`/`-r`, default `.`): offline check of `dist/deploy.json`.
- `plan` (alias `scan`, `--repo`/`-r`, `--app`/`-a`): compare `dist/deploy.json` against a model-driven app (requires a connection).
- `publish` (aliases `push`, `apply`, `--repo`/`-r`, `--app`/`-a`, `--solution`/`-s`, `--env-type dev|prod`): confirm and publish selected buttons to a dev/test environment and publish the app.

Supports `--json` output and `--non-interactive` mode (fails closed with exit code `5` if the environment is production or unclassified without `--env-type`). Exit codes: `0` success, `1` validation/publish error, `2` invalid command or option, `4` not connected, `5` blocked/production/unclassified environment, `130` cancelled.

## What it does
- **Reads `dist/deploy.json`** of your repo (the folder is remembered). Each entry of `commands` is
  one button: `uniqueName`, `label`, `table`, `location` (`form`, `grid`, `maingrid`, or `main grid`), `library` (the
  JavaScript web resource), `function` and `parameters`. Optional: `feature` (used for default grouping), `icon`, `tooltip`, `sequence` (plus optional top-level `prefix` and `webResources` validation checks).
- **Pick the model-driven app** the buttons go to and the **unmanaged solution** new buttons are
  added to. Both are remembered per environment.
- **Shows the state of each command**: *Missing* (will be created), *Up to date*, *Different*
  (field by field, old -> new), *Web resource missing*, *Table missing*, *Problem in deploy.json*,
  or *Blocked* (managed, or the unique name is used by another app's command).
- **Publish selected** shows what will change, then creates or updates the `appaction` records
  (upsert by `uniquename` + app: only the fields that differ are updated), and publishes the app
  with `PublishXmlRequest` and `<appmodules><appmodule>{id}</appmodule></appmodules>`.
- New commands are created with `CreateRequest` and the `SolutionUniqueName` parameter. An updated
  command not yet in the solution is added with `AddSolutionComponentRequest`; the component type
  of `appaction` is read from `solutioncomponentdefinition`.
- The environment is read again just before writing: a command that changed since the preview is
  skipped. A failure on one command doesn't stop the others.
- **Development and test only**: asked once per environment address whether it is dev or test;
  production is refused, and so are environments labelled PROD in XrmToolBox (same approach as
  Flows as Code). **Never deletes a command.**
- Help window with topics (F1), Reload from repo and org (F5).

## How a command is written
| deploy.json | appaction column |
| --- | --- |
| `uniqueName` | `uniquename` (create only) and `name` |
| `label` | `buttonlabeltext` |
| `table` | `context` = 1 (Entity), `contextvalue` = logical name, `contextentity` = lookup to the `entity` table row of that table |
| `location` | `location`: `form` = 0 (Form), `grid` = 1 (Main grid) |
| `library` | `onclickeventjavascriptwebresourceid` (looked up by web resource name) |
| `function` | `onclickeventjavascriptfunctionname` |
| `parameters` | `onclickeventjavascriptparameters` |
| (fixed) | `type` = 0 Standard button, `onclickeventtype` = 2 JavaScript, `hidden` = false, `appmoduleid` = the app; on create `origin` = 0 and `sequence` = 100 unless `sequence` is given |
| `icon`, `tooltip` | `fonticon`, `buttontooltiptitle` + `buttontooltipdescription` |

Column names and choice values come from the
[appaction table reference](https://learn.microsoft.com/power-apps/developer/data-platform/reference/entities/appaction);
`context` 1 with `contextentity` + `contextvalue` matches the table-scope XML shown in
[Command scopes](https://learn.microsoft.com/power-apps/maker/model-driven-apps/commanding-scopes).

### Parameters: not documented by Microsoft
`onclickeventjavascriptparameters` is a JSON list with one `{"type":N}` item per parameter.
Microsoft only shows `[]` and doesn't document the numbers. The plugin uses
**PrimaryControl = 5** and **SelectedControl = 12**, the values the command designer writes
according to several community tools that read exported commands (they agree on these two, and
disagree on others). This is **not confirmed against a real environment yet**. Fallback: click **Copy parameter format...** in the Review bottom bar (or **right-click the list > Copy parameter format from a command...**) to list the JavaScript commands of the environment with their stored parameters; pick one made in the command designer that passes the
parameters you need, say which deploy.json parameter list it stands for (for example
`PrimaryControl`), and that exact value is used from then on. A raw item like `{"type":5}` in
deploy.json is also stored as is. Any other parameter name is refused until a format is copied.

### Other decisions
- The `uniquename` is the deploy.json `uniqueName` as is. If a command of **another** app already
  uses it, the command is *Blocked* (Dataverse unique names can't be shared); use another name.
- The order set in the command designer is kept when deploy.json has no `sequence`.
- Web resources are not uploaded here: deploy them first (with the Web Resources Manager, for example).

## Install

- **XrmToolBox Tool Library / NuGet**: install `TCProgramIntegration.CommandButtons` once published to NuGet / the XrmToolBox Tool Library.
- **GitHub Releases**: download `CommandButtons-v*.zip` from [Releases](https://github.com/TC-Program-Integration/CommandButtons/releases), extract `CommandButtons.dll` into `%AppData%\MscrmTools\XrmToolBox\Plugins`, run `Unblock-File` on it if downloaded via browser, and restart XrmToolBox.
- **Compatibility**: the plugin GUI runs on **standard upstream XrmToolBox** as well as the `TC-Program-Integration/XrmToolBox` fork. Headless and interactive CLI commands (`xtb run command-buttons`) require the `TC-Program-Integration/XrmToolBox` fork CLI host (`XrmToolBox.Cli.exe`).

## Build
Open `CommandButtons.sln` in Visual Studio 2022 (or run `dotnet build -c Release`) with the
.NET Framework 4.8 developer pack (or .NET SDK using the bundled reference assemblies). Building requires `XrmToolBox.Extensibility.dll` from the `TC-Program-Integration/XrmToolBox` fork (resolved from `external\XrmToolBox\...`, a sibling `XrmToolBox` repo next to `XrmTools` (`..\..\..\..\XrmToolBox\...` from `src\CommandButtons`), or `-p:XrmToolBoxExtensibilityDll=<path>`).
The shared kit is found in `external/XrmTools.UI` (a submodule), or in the sibling `XrmTools.UI` folder; set `XrmToolsUIDir` on the command line to use another copy. Debug builds automatically deploy `CommandButtons.dll` to `%AppData%\MscrmTools\XrmToolBox\Plugins` (override with `-p:DeployToXrmToolBox=false`); for Release, copy `src/CommandButtons/bin/Release/net48/CommandButtons.dll` there and restart XrmToolBox. The plugin has no dependency besides what XrmToolBox ships, so the one DLL is enough (CLI usage requires the fork CLI host).

## Code
| Part | File |
| --- | --- |
| Plugin entry point & CLI metadata | `src/CommandButtons/CommandButtonsPlugin.cs` |
| Guided screen, 4-step workflow, list, publish flow | `src/CommandButtons/CommandButtonsControl*.cs`, `src/CommandButtons/UI/Guided/` |
| Shared UI kit (`Theme`, view-strip `ToolbarBuilder`, `ListViewHelpers`, `CompareForm`/`LineDiff`, `HelpForm`, `EnvironmentPrompt`, `ConfirmListDialog`) | `external/XrmTools.UI` (submodule) or sibling `XrmTools.UI`, compiled in through `CommandButtons.csproj` |
| Reading `deploy.json` | `src/CommandButtons/AppCode/DeployManifest.cs` |
| Parameters format | `src/CommandButtons/AppCode/CommandParameters.cs` |
| Field mapping and state / diff (no Dataverse calls) | `src/CommandButtons/AppCode/CommandPlanner.cs` |
| List view: filter, groups, state order, side-by-side lines (no UI) | `src/CommandButtons/AppCode/PlanView.cs` |
| Reading apps, solutions, web resources, tables, commands; create / update / add to solution / publish | `src/CommandButtons/AppCode/CommandService.cs` |
| Re-check, write, publish once | `src/CommandButtons/AppCode/CommandPublisher.cs` |
| CLI workflow (`validate`, `plan`, `publish`, interactive session) | `src/CommandButtons/AppCode/CommandButtonsCliWorkflow.cs` |
| Help topic content | `src/CommandButtons/AppCode/HelpContent.cs` |
| Settings, dev/test guard | `src/CommandButtons/AppCode/Settings.cs` |
| Preview, pickers, parameter format, details log dialogs | `src/CommandButtons/Forms/` |

## Tests
`tools/mono-checks/CommandChecks.cs` runs 128 checks against a fake Dataverse service: reading
`deploy.json` (and its problems), the field mapping to `appaction`, parameters, states and the field-by-field
diff, create in the solution / update / add to solution / publish, changes since the preview,
partial failures, refusing production, CLI workflow checks (`validate`, `plan`, `publish`), and the guided 4-step screen (tooltips, Step 0, no header/stepper/footer or view-strip overflow at 1000 px, 5-theme switching, the filter, grouping, hide up-to-date, sorting, ticks across filter and regroup, and the side-by-side pane, with screenshots). Run on Windows with `dotnet run --project tools/mono-checks/CommandChecks.csproj -c Release` (requires the fork `XrmToolBox.Extensibility.dll`).
See `tools/mono-checks/README.md`.

Not tested yet against a real environment.

## License

Licensed under the [MIT License](LICENSE).
