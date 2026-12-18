# HyPack.ConfigLoader

[繁體中文](README_TC.md) · [Quick start](#quick-start) · [Overrides](#overrides) · [File paths](#file-paths) · [Setup](#setup)

Load Unity Inspector defaults, TOML, JSON and .NET configuration providers in the order you register them. Read a snapshot, check whether a module has a config file, or tune the original ScriptableObject during play.

## Quick start

Create `GameSetting.cs` and `ConfigDemo.cs` under `Assets/`.

**GameSetting.cs**

```csharp
using UnityEngine;

[CreateAssetMenu(menuName = "Config/Game Setting")]
public sealed class GameSetting : ScriptableObject
{
    [field: SerializeField]
    public int Duration { get; set; } = 60;
}

public sealed class GameConfig
{
    public int Duration { get; set; }
}
```

**ConfigDemo.cs**

```csharp
using HyPack.ConfigLoader;
using UnityEngine;

public sealed class ConfigDemo : MonoBehaviour
{
    [SerializeField] private GameSetting m_Setting = null!;

    private void Awake()
    {
        var loader = new HyConfigLoaderBuilder()
            .WithScriptableObjectSetting(m_Setting)
            .With<GameConfig>("Game.toml", log: true)
            .Build();

        var duration = loader.GetRoot()["Game:Duration"];
        var config = loader.Find<GameConfig>();
        Debug.Log($"[ConfigDemo][Awake] Duration={duration}, file loaded={config != null}");
    }
}
```

Create the asset with **Assets → Create → Config → Game Setting**. Attach `ConfigDemo` to a GameObject and assign the asset. Create `Configs/Game.toml` beside the project's `Assets/` folder.

```toml
Duration = 120
```

Enter Play Mode. The Console shows `Duration=120, file loaded=True`. The loader takes `Game` from the type names, so the file starts directly with `Duration`.

| Query after `Build()` | What you get |
| --- | --- |
| `GetRoot()` | A read-only snapshot. Later Inspector edits leave `Game:Duration` at `"120"`. |
| `Find<GameConfig>()` | A new object with `Duration = 120`. Returns `null` when no file registered for that type was loaded. |
| `Find<GameSetting>()` | The original asset instance, updated to `120`. Pass `overrideFromConfig: false` to contribute defaults only. |

## Overrides

**Later registrations win.** Add `.With<GameConfig>("Game.local.toml")` after `Game.toml` for local overrides. Insert `WithConfigurationBuilder(...)` anywhere in the chain using full keys such as `Game:Duration`.

- Objects and dictionaries merge recursively. Arrays and lists are replaced as a whole. Use `[]` or `{}` to clear a property, or JSON `null` for a nullable value.
- Comment out `Duration` with `#` to inherit the previous value. A comments-only TOML file still counts as loaded. Rename the only registered file to `_Game.toml` to make `Find<GameConfig>()` return `null` on the next build.
- Each `Build()` reads the current asset values, including earlier write-backs. Missing files are skipped. Parsing errors throw.

Use public read/write properties. Types must end in `Config` or `Setting` according to their role. Config classes need a public parameterless constructor.

## File paths

| Target | Default location of `Game.toml` |
| --- | --- |
| Editor | `<project>/Configs/Game.toml` |
| Windows / Linux | `Configs/Game.toml` beside the executable |
| macOS | `Configs/Game.toml` beside the `.app` bundle |
| Android / iOS | `<persistentDataPath>/Configs/Game.toml` |

`WithBasePath("Venue")` redirects subsequent relative paths to `Configs/Venue/`. Use `With<GameConfig>(PathType.PersistentData, "Game.toml")` for an explicit location or `WithUniversalCustomConfigRoot<GameConfig>("Game.toml")` to use the default root for one file.

## Setup

This project embeds the package at `Packages/com.hypack.configloader/`. To reuse it, copy that folder into another project's `Packages/` directory.

- Unity Package Manager resolves `com.unity.nuget.newtonsoft-json` 3.2.2 from [package.json](package.json).
- Restore `Microsoft.Extensions.Configuration` 11.0.1 and `Tomlyn` 2.11.2 with their dependencies via NuGetForUnity. Install `Microsoft.Extensions.Configuration.Binder` for extensions such as `Get<T>()`.
- If your scripts use an assembly definition, add a reference to `HyPack.ConfigLoader`.
