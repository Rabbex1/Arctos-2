# Arctos Options

The [WPF harness](../../Forms/Arctos.Forms.Wpf.TestHarness/) is the runnable host. Open **Options…** in the brush harness. The [sample defaults](../../Forms/Arctos.Forms.Wpf.TestHarness/settings.defaults.json) generate the navigation and every editor. The core project owns loading, validation, snapshots and persistence. Arctos.Shell supplies the WPF dialog and embeddable OptionsView. The service replaces the old typed XML pages. Each host starts from its shipped defaults.

## Host startup

Target .NET 10 and reference Arctos.Shell for the WPF UI. Put `settings.defaults.json` in the executable project and include it in the build and published application.

```xml
<ItemGroup>
  <None Update="settings.defaults.json"
        CopyToOutputDirectory="PreserveNewest"
        CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```

Use the Arctos controls and Forms editor resource dictionaries in application resources, in that order. See the [harness dictionaries](../../Forms/Arctos.Forms.Wpf.TestHarness/App.xaml). If the host already loads a dictionary through its module loader, include it once.

Register the existing CommunityToolkit `IMessenger` singleton and pass a stable application folder name. Resolve Options immediately after building the host container and before constructing view models, a startup dialog, the main window, restored documents or device services.

```csharp
using Arctos.Options;
using Arctos.Shell.Options;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;

services.AddArctosOptions("My application");
// Build once with all the application's registrations.
var provider = services.BuildServiceProvider();
var options = provider.GetRequiredService<IOptionsService>();
foreach (var diagnostic in options.Diagnostics)
    logger.LogWarning("{Diagnostic}", diagnostic);

var startup = options.Current;
var theme = startup.Get<string>("appearance.theme");
var fontSize = startup.Get<int>("editor.fontSize");
```

Present the dialog on the owner dispatcher. Supply an optional preview function that only updates visual properties such as theme, fonts and syntax colours.

```csharp
new OptionsDialog(options, PreviewAppearance) { Owner = mainWindow }.ShowDialog();
```

Preview receives the draft. Closing the dialog reapplies the last committed appearance, including the latest successful Apply. Business logic reads `Current` and receives committed messages. An embedded `OptionsView` exposes `Apply()`, `RestoreDefaults(path)` and `CancelPreview()` for a host that supplies its own buttons.

A component can read its initial state and listen for later changes through its injected messenger. This example uses the same method for both. Unregister when disposing the component.

```csharp
messenger.Register<SettingsChangedMessage>(this, (_, change) =>
{
    if (change.ChangedPaths.Any(path => path.StartsWith("editor.", StringComparison.Ordinal)))
        dispatcher.Invoke(() => ApplyEditor(options.Current));
});
ApplyEditor(options.Current);

// During teardown
messenger.Unregister<SettingsChangedMessage>(this);
```

A commit atomically replaces the overrides, then publishes the snapshot and sends one message containing the complete snapshot and changed paths. Apply from the UI thread for UI recipients. Toolkit delivery is synchronous on the publishing thread. A worker can retain one snapshot across several reads. For programmatic changes, use `var edit = options.BeginEdit();`, call `edit.Set("editor.fontSize", 16);` or `edit.RestoreDefaults("editor");`, then `edit.Apply();`. Open a fresh draft if another editor commits first.

## Authoring settings.defaults.json

```json
{
  "appearance": {
    "items": {
      "theme": {
        "default": "system",
        "choices": { "system": "Follow Windows", "light": "Light", "dark": "Dark" }
      }
    }
  },
  "editor": {
    "items": {
      "fontSize": { "default": 14, "min": 8, "max": 48 },
      "lineNumbers": true,
      "colours": {
        "items": {
          "keyword": { "default": "#2457D6FF", "editor": "color" }
        }
      },
      "gutterWidth": {
        "default": 40,
        "enabledWhen": { "path": "editor.lineNumbers", "equals": true }
      }
    }
  }
}
```

- Root properties are sections. Use `items` recursively for groups. Every section and group needs at least one child. Keys are case sensitive, unique within their parent and cannot contain dots. Join keys with dots for reads and notifications. `items` and display labels never enter paths.
- Place a value directly in `items` or supply an object with `default`. Groups and leaves accept `label`, `description`, integer `order` (default 0), `enabledWhen` and `visibleWhen`. Equal orders preserve file order. Conditions compare one absolute path to a typed `equals` value against pending edits. Hidden and disabled settings retain their values.
- Read booleans as `bool`, 32-bit integers as `int`, floating-point numbers as `double` and text as `string`. Use `editor: "double"` for an integral default that must accept fractions. Bounds `min` and `max` are inclusive.
- A string with `choices` stores the choice ID. An object maps IDs to display labels. An array of strings uses the same text for both. Labels may change independently of IDs.
- String editor hints include `text`, `multiline`, `font`, `folder` (absolute path or empty) and `color` (Forms RGBA, `#RRGGBBAA`). A string array default creates an editable list. Read it as `ImmutableArray<string>`. Lists replace as a unit, with order preserved.
- The shipped definition belongs in `AppContext.BaseDirectory`. A bad definition stops initialization with a file and JSON path diagnostic. The per-user file lives in `%LOCALAPPDATA%\<applicationId>\settings.json`. A user who changes only font size gets `{ "editor": { "fontSize": 16 } }`. Unchanged siblings follow shipped defaults.
- Inspect `Diagnostics` at startup for obsolete or invalid overrides. A malformed document stays in place until an actual change is committed. The service saves a sibling recovery copy before replacing it.

## Integration handoff

The consuming app already supplies the messenger. Register Options in the same service collection. In App.OnStartup resolve the singleton immediately after BuildServiceProvider and before resolving IMainVM. Apply the initial theme and initialise logging policy before displaying the startup window. Use the same application ID across releases. The host supplies its own defaults, appearance preview, mode prompt and runtime log policy. Keep one-run prompt answers in memory. Subscribe in the owning services and use a cached immutable snapshot for worker reads.

## Verification

```powershell
dotnet build "Arctos 2.slnx"
dotnet test Forms/Arctos.Forms.Tests
dotnet run --project Forms/Arctos.Forms.Wpf.TestHarness -- --verify-options
```

The verification switch drives WPF dialogs with an isolated temporary app directory and local data folder. The exit code indicates success or failure and the report is written to `%TEMP%\Arctos.Options.Harness-<pid>.log`. Run without the switch for interactive use.
