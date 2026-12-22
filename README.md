# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#installation) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![正體中文](https://img.shields.io/badge/docs-%E6%AD%A3%E9%AB%94%E4%B8%AD%E6%96%87-d94b4b)](README_TC.md) [![日本語](https://img.shields.io/badge/docs-%E6%97%A5%E6%9C%AC%E8%AA%9E-8661c5)](README_JA.md) [![한국어](https://img.shields.io/badge/docs-%ED%95%9C%EA%B5%AD%EC%96%B4-2563ad)](README_KO.md)

[Quick start](#quick-start) · [Features](#features) · [Override rules](#override-rules) · [UniversalCustomConfigRoot](#universalcustomconfigroot) · [Installation](#installation) · [Optional extensions](#optional-extensions) · [MIT license](#mit-license)

ConfigLoader lets you **adapt one Unity build to many scenarios**. Layer configuration sources to change runtime behavior, then remove individual overrides to fall back to earlier values.

ConfigLoader extends `Microsoft.Extensions.Configuration` so the Unity Editor and your built application can load settings the same way.

At the composition root, combine ScriptableObjects, TOML or JSON files, and .NET providers. You can choose a base directory for each file. **For any given key, the last registration wins.**

### Configuration sources

- **Config** maps optional external TOML or JSON files to a strongly typed model.
- **Setting** uses a reference to an existing ScriptableObject (SO) asset.
- **IConfiguration** combines .NET providers for in-memory collections, existing configuration subtrees, XML, INI, JSON, environment variables, command-line arguments, and User Secrets.

```mermaid
flowchart TB
    F["Config<br/>TOML / JSON"]:::opt
    P["IConfiguration<br/>.NET Provider"]:::opt
    S["Setting<br/>ScriptableObject"]:::opt
    M["Build()<br/>Compose in registration order"]:::merge
    C["Find#lt;GameConfig#gt;()<br/>File snapshot"]:::opt
    R["GetRoot()<br/>Read-only IConfiguration snapshot"]
    A["Find#lt;GameSetting#gt;()<br/>Original SO instance"]:::opt
    F --->|Files of this type only| C
    F --> M
    P --> M
    S --> M
    M -->|Flatten| R
    M -.->|Optional write-back| A
    S --->|Same instance| A
    classDef opt stroke-dasharray:6 4
    classDef merge fill:#1e5361,color:#fff,stroke:#1e5361
```

Dashed boxes mark optional sources and results. The dashed arrow marks SO write-back, which you can disable. The three access points can return different values.

### Choosing how to read values

- **Stable reads** · `GetRoot()` returns the authoritative read-only snapshot of all sources. With no sources, the snapshot is empty.
- **Module activation** · `Find<GameConfig>()` combines only files registered for that type. It returns `null` if all of them are missing.
- **Live tuning** · `Find<GameSetting>()` returns the original SO instance, or `null` if none was registered.

## Quick start

### Naming convention

The section name is the type name without the `Config` or `Setting` suffix. Both `GameConfig` and `GameSetting` use the `Game` section, with keys such as `Game:Duration`.

Config and Setting types need at least one property with a public getter and setter. The loader ignores fields. `Find<T>()` returns `null` when no instance is available.

### 1. Read a TOML file

A **file-based configuration model** must have a public parameterless constructor and a type name ending in `Config`.

```csharp
public sealed class GameConfig
{
    private const int k_DefaultDuration = 100;
    public int Duration { get; set; } = k_DefaultDuration;
}
```

To **load the file**, add `using HyPack.ConfigLoader;` at the top of your script.

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // Reads Configs/Game.toml by default
    .Build();

var config = loader.Find<GameConfig>(); // null if missing. Use ?? new() for model defaults.
var moduleEnabled = config != null;     // Skip module initialization if the file is missing
```

**Configs/Game.toml**

For files you edit by hand, TOML is my top pick.

```toml
Duration = 120 # The loader infers the section from GameConfig, so omit [Game]
# Duration = 60
```

```mermaid
flowchart TB
    F["Game.toml"]:::opt --> B["Build()"]
    B -->|Loaded| C["Find#lt;GameConfig#gt;()<br/>Duration = 120"]:::opt
    B -->|Missing| N["Find#lt;GameConfig#gt;() = null"]:::opt
    B -->|Syntax error| E["Build() throws"]:::opt
    classDef opt stroke-dasharray:6 4
```

> Create `Configs/` next to `Assets/`. Unity does not copy these files into the build, so you can deploy and update them independently.

Rename the file to `_Game.toml` or `.Game.toml` to temporarily disable the override or leave a template for on-site administrators.

### 2. Use in-memory settings only

For the provider examples, add `using Microsoft.Extensions.Configuration;` and `using System.Collections.Generic;` at the top of your script.

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "30" // Specify the full key
};

var root = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // Try it without files or an SO
    .Build()
    .GetRoot();

var duration = root["Game:Duration"];          // "30". Root returns strings.
var language = root["UI:Language"] ?? "zh-TW"; // Supply a fallback for a missing key
```

```mermaid
flowchart LR
    A["In-memory collection"]:::opt --> B["GetRoot()"]
    B --> C["Game:Duration → 30"]
    B --> D["UI:Language → null"]
    D --> E["Caller uses zh-TW"]
    classDef opt stroke-dasharray:6 4
```

### 3. Tune a ScriptableObject at runtime

**Assets/GameSetting.cs**

```csharp
using UnityEngine;

[CreateAssetMenu(menuName = "Config/GameSetting")]
public sealed class GameSetting : ScriptableObject
{
    [field: SerializeField]                // Unity serializes the backing field
    public int Duration { get; set; } = 60; // Public accessors allow loader write-back
}
```

Create the asset via **Assets → Create → Config → GameSetting** and assign it to the `m_Setting` field.

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // Register the serialized reference to the existing SO
    .Build();

var setting = loader.Find<GameSetting>();         // Inspector edits are visible immediately through this reference
var duration = loader.GetRoot()["Game:Duration"]; // The snapshot stays at "60"
```

```mermaid
flowchart LR
    S["GameSetting<br/>60"]:::opt --> B["Build()"]
    B --> R["GetRoot()<br/>Game:Duration = 60"]
    B --> A["Find#lt;GameSetting#gt;()<br/>Original asset"]:::opt
    A -->|Inspector| T["Next read<br/>Duration = 45"]:::opt
    classDef opt stroke-dasharray:6 4
```

### 4. Override an SO from a file and choose whether to write back

```csharp
var builder = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting,
        overrideFromMergeValue: true) // Write back merged values after flattening (default). Use false to keep runtime edits.
    .With<GameConfig>("Game.toml");

var loader = builder.Build();

var duration = loader.GetRoot()["Game:Duration"]; // "120"
var setting = loader.Find<GameSetting>();         // The original SO now holds 120
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["All sources · 120"]
    F["② Game.toml · 120"]:::opt --> M
    F -->|Files of this type only| C["GameConfig · 120"]:::opt
    M -->|Flatten| R["GetRoot()<br/>Game:Duration = 120"]
    M -->|Default write-back| A["GameSetting · 120"]:::opt
    S -->|Write-back off| K["GameSetting · 60"]:::opt
    classDef opt stroke-dasharray:6 4
```

If you remove the file and call `Build()` again, the SO still holds the value written back earlier, 120.

### 5. Layer venue settings over shared defaults

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // Shared value of 120
    .WithBasePath("Venue")        // Affects only subsequent relative paths
    .With<GameConfig>("Game.local.json", logActualPath: true) // Log the resolved path for diagnostics
    .Build();

var duration = loader.GetRoot()["Game:Duration"]; // Falls back to 120 if the venue file is missing
```

**Configs/Venue/Game.local.json**

```json
{ "Duration": 75 }
```

```mermaid
flowchart LR
    F["Game.toml<br/>120"]:::opt --> L["Venue/Game.local.json"]:::opt
    L -->|Loaded| A["Root and GameConfig · 75"]
    L -->|Missing| B["Root and GameConfig · 120"]
    classDef opt stroke-dasharray:6 4
```

Loading any file for `GameConfig` creates the model. Properties omitted from all files keep their model defaults.

### 6. Change provider precedence

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "90"
};

var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting)
    .With<GameConfig>("Game.toml")
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // Registered last, so 90 wins
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "90" from all sources
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120 from files alone
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["All sources · 90"]
    F["② Game.toml · 120"]:::opt --> M
    P["③ Provider · 90"]:::opt --> M
    F -->|Files only| C["GameConfig · 120"]:::opt
    M --> R["Root · 90"]
    M -->|Default write-back| A["GameSetting · 90"]:::opt
    classDef opt stroke-dasharray:6 4
```

**Only the registration order changes. The file still specifies 120.**

| Registration order | Root | GameConfig | GameSetting |
| --- | ---: | ---: | ---: |
| SO → File → Provider | 90 | 120 | 90 |
| Provider → SO → File | 120 | 120 | 120 |
| File → Provider → SO | 60 | 120 | 60 |
| SO → Provider (file missing) | 90 | `null` | 90 |

### 7. Taoyuan time trial · Double points, backup controls, and on-site diagnostics

**The motion-tracking camera fails halfway through a double-points weekend.** Staff switch to button controls, and players keep earning double points. An engineer can turn on input diagnostics for a single run. No rebuild is needed.

Reuse the venue settings from example 5. This example calls `Build()` at startup, so restart the app after renaming a file.

| When | Action (files in `Configs/Venue/`) | After launch |
| --- | --- | --- |
| Normal operation | Keep `Camera.toml` with `DeviceIndex = 0` | Motion controls, 75 seconds, regular points |
| Event starts | Rename `_Game.event.toml` to `Game.event.toml` | Motion controls, 45 seconds, double points |
| Camera fails | Rename `Camera.toml` to `_Camera.toml` | Button controls, 45 seconds, double points |
| Test the buttons | `Game.exe --Debug:ShowInput=true` | Show input states for this run only |
| Event ends | Rename the event file back to `_Game.event.toml` | Button controls, 75 seconds, regular points |

**Game.event.toml**

Comment out `Duration` to keep Taoyuan’s 75-second rounds and still award double points.

```toml
Duration = 45
ScoreMultiplier = 2
```

Extend `GameConfig` from example 1 and add `CameraConfig`. To enable diagnostics for a single launch, install the [command-line provider](#optional-extensions).

```csharp
public sealed class GameConfig
{
    public int Duration { get; set; } = 100;
    public int ScoreMultiplier { get; set; } = 1;
}

public sealed class CameraConfig { public int DeviceIndex { get; set; } }
```

```csharp
var venues = new ConfigurationBuilder() // You can reuse an existing IConfiguration
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Camera:DeviceIndex"] = "1",
        ["Venues:Taoyuan:Debug:ShowInput"] = "false"
    }).Build();

var debugArgs = System.Array.FindAll(System.Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Debug:ShowInput=", System.StringComparison.Ordinal));

var loader = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddConfiguration(venues.GetSection("Venues:Taoyuan")))
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false) // Keep the original SO values
    .With<GameConfig>("Game.toml")       // Shared default of 120 seconds
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json") // 75 seconds in Taoyuan
    .With<GameConfig>("Game.event.toml") // 45 seconds and double points during the event
    .With<CameraConfig>("Camera.toml")   // Fall back to buttons if the file is missing
    .WithConfigurationBuilder(b => b.AddCommandLine(debugArgs))
    .Build();
```

**At runtime**, the application handles input, diagnostics, and scoring.

```csharp
var root = loader.GetRoot();
if (loader.Find<CameraConfig>() is { } camera) InitializeCamera(camera);
else InitializeButtons();

if (root["Debug:ShowInput"] == "true") ShowInputOverlay();
var seconds = int.Parse(root["Game:Duration"] ?? "60");
var multiplier = int.Parse(root["Game:ScoreMultiplier"] ?? "1");
StartChallenge(seconds, multiplier);
```

**Button controls and input diagnostics during the event**

```mermaid
flowchart TB
    L["Game.local.json · 75 seconds"]:::opt --> E["Game.event.toml<br/>45 seconds · Double points"]:::opt
    V["Taoyuan subtree<br/>Camera 1 · Diagnostics off"]:::opt --> R["GetRoot()<br/>45 seconds · 2× points<br/>Camera 1 · Diagnostics on"]
    E --> R
    D["--Debug:ShowInput=true"]:::opt --> R
    C["Camera.toml missing"]:::opt --> N["Find#lt;CameraConfig#gt;() = null"]
    N --> B["Switch to buttons"]
    R --> G["45 seconds · Double points"]
    R --> O["Show input states"]
    classDef opt stroke-dasharray:6 4
```

Even without `Camera.toml`, the root still contains the venue’s default camera index, `1`. Use `Find<CameraConfig>()` to decide whether to enable motion controls. Commenting out `DeviceIndex` still creates an instance. **Once the camera is fixed, restore the name `Camera.toml` and restart the app.**

## Features

### How each source applies overrides

You can omit, repeat, or interleave any of the three source types. `Build()` composes them in order and flattens the result into a read-only root.

| Source | One registration | How overrides apply |
| --- | --- | --- |
| **IConfiguration** | A group of providers via `WithConfigurationBuilder` | By full key within a group, by subtree across groups |
| **Config** | One external TOML or JSON file | Root combines files by section. `Find<TConfig>()` combines only files registered for that type. |
| **Setting** | One assigned SO asset | By property with public getters and setters, including default values |

You can control write-back separately for each SO of the same type. `Find<GameSetting>()` returns the last registered instance.

## Override rules

Both the all-source and file-only snapshots use case-insensitive keys.

| Property | Earlier | Later | Result |
| --- | --- | --- | --- |
| Omitted | `60` | `# Duration = 120` | `60` |
| Object or dictionary (recursive) | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| Array or list | `[1, 2, 3]` | `[8]` | `[8]` |
| Clear a collection | Nonempty collection | `[]` or `{}` | Empty collection |
| Nullable value | `"abc"` | JSON `null` | `null` |

To keep an earlier TOML table, comment out the entire override, including its header. An empty `[Spawn]` table clears that subtree.

## UniversalCustomConfigRoot

By default, `With<T>(path)` resolves relative paths from the platform’s `Configs/` directory.

| Platform | Default directory |
| --- | --- |
| Unity Editor | `Configs/` next to `Assets/` |
| Windows / Linux | `Configs/` next to the executable |
| macOS | `Configs/` next to the `.app` bundle |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`WithBasePath("Venue")` resolves subsequent relative paths from `Configs/Venue/`. Use `WithUniversalCustomConfigRoot<T>(path)` to read a single file directly from `Configs/`.

## Installation

### Required dependencies

- `Microsoft.Extensions.Configuration` · Providers and snapshots
- `Tomlyn` · TOML parsing
- `Newtonsoft.Json` · JSON parsing, configuration composition, and write-back

Choose one method. Both use UPM to install [HyPack.ConfigLoader v1.0.0](https://github.com/uhbgvfre/HyPack.ConfigLoader/tree/v1.0.0) from Git and `Newtonsoft.Json` from the Unity registry. Use only one source per DLL.

### Git URL + NuGetForUnity

1. In **Unity Package Manager → Install package from Git URL**, install [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity).

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. Use NuGetForUnity to install `Microsoft.Extensions.Configuration` and `Tomlyn`.

3. Use **Install package from Git URL** again to install HyPack.ConfigLoader.

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git#v1.0.0
   ```

### UPM manifest + UnityNuGet

Merge these entries into your project’s `Packages/manifest.json`, keeping existing entries. [OpenUPM](https://openupm.com/nuget/) supplies the `org.nuget` dependencies. Omit `com.hypack.configloader` if the package is already embedded.

```json
{
  "scopedRegistries": [
    {
      "name": "OpenUPM",
      "url": "https://package.openupm.com",
      "scopes": ["org.nuget"]
    }
  ],
  "dependencies": {
    "com.hypack.configloader": "https://github.com/uhbgvfre/HyPack.ConfigLoader.git#v1.0.0",
    "org.nuget.microsoft.extensions.configuration": "11.0.1",
    "org.nuget.tomlyn": "2.11.2"
  }
}
```

If your scripts use an `.asmdef`, add a reference to `HyPack.ConfigLoader`.

## Optional extensions

- **Binder (recommended)** · `Microsoft.Extensions.Configuration.Binder` lets you read typed values from the root, create objects, or populate an existing instance with `Bind()`.
- **Command line** · `Microsoft.Extensions.Configuration.CommandLine` applies overrides for a single launch, as in `Game.exe --Game:Duration=45`.
- **Environment variables** · `Microsoft.Extensions.Configuration.EnvironmentVariables` reads values such as `HYPACK_Game__Duration=90`.

`GetRoot()`, `Find<T>()`, and SO write-back work without Binder.

With UnityNuGet, add only the entries you need to `dependencies`.

```json
{
  "org.nuget.microsoft.extensions.configuration.binder": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.commandline": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.environmentvariables": "11.0.1"
}
```

**Combined example.** Reuse `Game.toml` from example 1. Add `using System;` and `using Microsoft.Extensions.Configuration;` at the top of your script.

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // Skip Unity launch arguments

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // HYPACK_Game__Duration=90
        .AddCommandLine(gameArgs))          // 45
    .Build();

var root = loader.GetRoot();
var duration = root.GetValue<int>("Game:Duration");           // 45, or 90 without the command-line override
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // Merged value of 45
var fileConfig = loader.Find<GameConfig>();                   // 120 from the file, or null if missing
```

<details>
<summary>NuGetForUnity only · Binder compilation errors in older Unity Editors</summary>

If Binder’s source generator causes the error and you don’t need it, select the Binder DLL labeled `RoslynAnalyzer`. Under **Inspector → Asset Labels**, uncheck `RoslynAnalyzer`, leave `NuGetForUnity` checked, and recompile.

![Asset Labels for the Binder DLL](Documentation~/images/binder-roslyn-analyzer.png)

</details>

## MIT license

This package is licensed under the [MIT License](LICENSE.md).
