# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#installation) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![繁體中文](https://img.shields.io/badge/docs-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87-d94b4b)](README_TC.md) [![日本語](https://img.shields.io/badge/docs-%E6%97%A5%E6%9C%AC%E8%AA%9E-8661c5)](README_JA.md)

[Quick start](#quick-start) · [Features](#features) · [Override rules](#override-rules) · [Paths](#paths) · [Installation](#installation) · [Environment variables and command line](#environment-variables-and-command-line) · [Binder extensions](#binder-extensions) · [MIT license](#mit-license)

ConfigLoader lets you **adapt one Unity build to multiple scenarios**. Layer configuration files and other sources to change runtime behavior, then remove individual overrides to fall back to earlier values.

The Unity Editor and the built application load configuration the same way. ConfigLoader uses the **Builder pattern** and models its override rules on `Microsoft.Extensions.Configuration`.

Combine ScriptableObjects, TOML or JSON files, and .NET providers at the composition root. Choose a base directory for each file. **For any given key, the last registration wins.**

### Configuration sources

- **Config** maps external TOML or JSON files to a strongly typed model.
- **Setting** uses an assigned ScriptableObject (SO) asset.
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

| Use case | API | What you get |
| --- | --- | --- |
| Stable reads | `GetRoot()` | The authoritative read-only snapshot of all sources. Empty if no sources are present. |
| Enable or disable a module | `Find<GameConfig>()` | Values from files registered for this type only. Returns `null` if all are missing. |
| Live tuning | `Find<GameSetting>()` | The original SO instance, or `null` if none was registered. |

## Quick start

### Naming convention

The section name is the type name without the `Config` or `Setting` suffix. Both `GameConfig` and `GameSetting` use the `Game` section, with keys such as `Game:Duration`.

Config and Setting types need at least one property with a public getter and setter. The loader ignores fields. `Find<T>()` throws `ArgumentException` for invalid types or suffixes and returns `null` for a valid type with no instance.

### 1. Read a TOML file

The **configuration model** needs a public parameterless constructor.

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
var moduleEnabled = config != null;     // Skip module initialization when config is null
```

**Configs/Game.toml**

TOML is my first choice for files people edit by hand.

```toml
Duration = 120 # GameConfig defines the section, so omit [Game]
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

Rename the file to `_Game.toml` or `.Game.toml` to temporarily disable the override or leave a template for on-site staff.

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

Create the asset via **Assets → Create → Config → GameSetting** and assign it to `m_Setting`.

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // Use the reference assigned in the Inspector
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
        overrideFromMergeValue: true) // Write-back is on by default. Set to false to keep 60.
    .With<GameConfig>("Game.toml");

var loader = builder.Build(); // Each build rereads the files and current SO values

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

### 7. Run an English-only event at the Taoyuan venue

**One build serves every venue. Staff just rename a file.** Keep the event template at `Configs/Venue/_Game.show.toml`. Remove the leading `_` before the English-only event and put it back afterward. **The change takes effect next round without a rebuild.**

```toml
Languages = ["en-US"] # Replace the entire language list
Duration = 90         # Comment this out to keep Taoyuan’s 75-second rounds
```

```mermaid
flowchart TB
    B["Load settings at the start of each round"] --> F{"Does Game.show.toml exist?"}
    F -->|No| A["Normal · Traditional Chinese, English, Japanese<br/>75 seconds per round"]
    F -->|Yes| T["Game.show.toml"]:::opt
    T -->|Duration = 90| E["English only<br/>90 seconds per round"]
    T -->|Duration commented out| D["English only<br/>75 seconds per round"]
    classDef opt stroke-dasharray:6 4
```

**Setup.** Reuse the shared and venue files from example 5. Register the optional event file in advance.

```csharp
var defaults = new Dictionary<string, string>
{
    ["Game:Languages:0"] = "zh-TW",
    ["Game:Languages:1"] = "en-US",
    ["UI:Captions:Color"] = "white"
};

var venues = new ConfigurationBuilder() // You can reuse an existing IConfiguration
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Game:Languages:2"] = "ja-JP", // Add Japanese in Taoyuan
        ["Venues:Taoyuan:UI:Captions:Size"] = "36",
        ["Venues:Kaohsiung:UI:Captions:Size"] = "40"
    })
    .Build();

var builder = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b
        .AddInMemoryCollection(defaults)
        .AddConfiguration(venues.GetSection("Venues:Taoyuan"))) // Use only the Taoyuan subtree
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false)
    .With<GameConfig>("Game.toml")          // Shared default of 120 seconds
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json")    // 75 seconds in Taoyuan
    .With<GameConfig>("Game.show.toml");    // Optional event file
```

**At runtime**, call `builder.Build()` at the start of each round to reload the settings. The loader does not watch files for changes.

```csharp
var loader = builder.Build(); // Use this snapshot for the whole round
var root = loader.GetRoot();
var seconds = loader.Find<GameConfig>()?.Duration;         // 90 during the event, then 75
var language = root["Game:Languages:0"];                   // en-US during the event
var showLanguagePicker = root["Game:Languages:1"] != null; // Hide the picker if only one language is available
var captionSize = root["UI:Captions:Size"];                // Keep Taoyuan’s caption size of 36
```

```mermaid
flowchart TB
    A["Shared defaults<br/>zh-TW, en-US · White captions"]:::opt --> P["Taoyuan<br/>zh-TW, en-US, ja-JP · White captions, size 36"]
    V["Venues:Taoyuan<br/>Add Japanese · Font size 36"]:::opt --> P
    S["GameSetting · 60"]:::opt --> M["Compose in registration order"]
    P --> M
    F["Game.toml · 120"]:::opt --> L["Game.local.json · 75"]:::opt
    L --> T["Game.show.toml<br/>English only · 90"]:::opt
    T -->|Replace language list| M
    T -->|Files of this type| C["GameConfig · 90"]:::opt
    S -.->|Write-back off| SO["Original SO · 60"]:::opt
    M --> R["Root · 90 seconds per round<br/>Language picker hidden · White captions, size 36"]
    classDef opt stroke-dasharray:6 4
```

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

## Paths

| `PathType` | Base path |
| --- | --- |
| `UniversalCustomConfigRoot` | **Recommended default.** Resolves `Configs/` for the current platform. |
| `Absolute` | Uses the absolute path as supplied |
| `StreamingAssets` | `Application.streamingAssetsPath` where direct file access is available |
| `PersistentData` | `Application.persistentDataPath` |
| `DataPath` | `Application.dataPath` (unsupported on Android, iOS, and WebGL) |

### Default root directory

| Platform | Default directory |
| --- | --- |
| Unity Editor | `Configs/` next to `Assets/` |
| Windows / Linux | `Configs/` next to the executable |
| macOS | `Configs/` next to the `.app` bundle |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`With<T>(path)` always takes a relative path. `PathType.Absolute` requires a fully qualified path. All other path types require relative paths. File and base paths cannot be empty or whitespace.

`WithBasePath(PathType.StreamingAssets, "Venue")` sets the base directory to `StreamingAssets/Venue/`. Bypass it for individual files with `With<T>(kind, path)` or `WithUniversalCustomConfigRoot<T>(path)`.

## Installation

### Required dependencies

- `Microsoft.Extensions.Configuration` · Providers and snapshots
- `Tomlyn` · TOML parsing
- `Newtonsoft.Json` · JSON parsing, configuration composition, and write-back

### Installation steps

1. In **Unity Package Manager → Install package from Git URL**, install [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity).

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. Use **NuGetForUnity** to install `Microsoft.Extensions.Configuration` and `Tomlyn`. Optional packages support [environment variables and the command line](#environment-variables-and-command-line) and [Binder extensions](#binder-extensions).

3. Install **HyPack.ConfigLoader** from the Git URL below. UPM installs `Newtonsoft.Json` automatically.

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git
   ```

If your scripts use an `.asmdef`, add a reference to `HyPack.ConfigLoader`.

## Environment variables and command line

For **optional startup overrides**, install either or both providers via NuGetForUnity. Neither requires Binder.

| Use case | Package | Example |
| --- | --- | --- |
| Device defaults | `Microsoft.Extensions.Configuration.EnvironmentVariables` | `HYPACK_Game__Duration=90` |
| One launch | `Microsoft.Extensions.Configuration.CommandLine` | `Game.exe --Game:Duration=45` |

Reuse `Game.toml` from example 1. Add `using System;` and `using Microsoft.Extensions.Configuration;` at the top of your script.

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // Keep only --Game:key=value and skip Unity arguments

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // Shared value of 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // Strip the prefix and convert __ to :
        .AddCommandLine(gameArgs))           // Command-line arguments take precedence when registered last
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "45", or "90" without the command-line override
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120, the original file value
```

If you only need one provider, omit the other registration and its supporting code.

## Binder extensions

**Optional but recommended.** Install `Microsoft.Extensions.Configuration.Binder` via NuGetForUnity to read strongly typed values from the root, create objects, or populate an existing instance with `Bind()`. `GetRoot()`, `Find<T>()`, and SO write-back work without Binder.

Use `loader` from example 6 to compare the file value with the provider override.

```csharp
var root = loader.GetRoot();
var fileConfig = loader.Find<GameConfig>();                   // File value of 120
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 90 from all sources
var mergedDuration = root.GetValue<int>("Game:Duration");     // Read 90 directly as an integer
```

An SO or provider can supply values even when the file is missing. **Use `Find<GameConfig>()` to decide whether to enable the module.**

### Troubleshooting

**Compilation fails in an older Unity Editor after installing Binder**

If Binder’s source generator causes the error and you do not need it, you can disable it.

1. In **Project**, search for `Microsoft.Extensions.Configuration.Binder` and select the DLL labeled `RoslynAnalyzer`.
2. In **Inspector → Asset Labels**, uncheck `RoslynAnalyzer` and leave `NuGetForUnity` checked.
3. Recompile and check the **Console**.
4. Optionally, commit the `.meta` change to share it with your team.

![Unity Inspector showing RoslynAnalyzer still checked under Asset Labels](Documentation~/images/binder-roslyn-analyzer.png)

## MIT license

This package is licensed under the [MIT License](LICENSE.md).
