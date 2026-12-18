# HyPack.ConfigLoader

[繁體中文](README_TC.md) · [Quick start](#quick-start) · [Overrides](#overrides) · [Paths](#paths) · [Setup](#setup)

Merge Unity settings, files and .NET providers in **registration order**. Dashed boxes are optional. Even with zero sources, `Build()` returns a loader with an empty root.

```mermaid
flowchart TB
    S["ScriptableObject<br/>GameSetting"]:::opt -->|Game| B
    F["TOML / JSON<br/>GameConfig"]:::opt -->|Game| B
    P[".NET providers<br/>WithConfigurationBuilder"]:::opt -->|Full keys| B
    B["Build() · Merge into a JToken tree"] -->|Flatten| R["GetRoot()<br/>Read-only snapshot"]
    B -->|File loaded| C["Find#lt;GameConfig#gt;()<br/>New instance"]:::opt
    B -->|Setting registered| A["Find#lt;GameSetting#gt;()<br/>Original instance"]:::opt
    classDef opt stroke-dasharray:6 4
```

## Quick start

`GameConfig` and `GameSetting` map to `Game`. Use singular suffixes, public getters and setters, and a public parameterless Config constructor.

**Assets/GameSetting.cs**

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

**Assets/ConfigDemo.cs**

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

Choose **Assets → Create → Config → Game Setting**. Attach `ConfigDemo` to a GameObject and assign the asset.

**Configs/Game.toml** · Create `Configs/` alongside `Assets/`. Start the file directly with `Duration`.

```toml
Duration = 120
```

Enter Play Mode. Each case starts at `GameSetting.Duration = 60`.

```mermaid
flowchart TB
    G["Game.toml"]:::opt -->|Set to 120| A["Duration = 120"]
    G -->|Comments only| B["Duration = 60"]
    G -->|Missing or renamed| C["Duration = 60"]
    G -->|Invalid syntax| D["Build() throws"]
    A --> Y["GameConfig loaded"]:::opt
    B --> Y
    C --> N["Find#lt;GameConfig#gt;()<br/>null"]
    classDef opt stroke-dasharray:6 4
```

Enable a module when `Find<GameConfig>()` returns an instance. Any loaded file of that type counts. Rename `Game.toml` to `_Game.toml` to skip it.

## Overrides

**Later values win.** Same sources, different order.

```mermaid
flowchart LR
    A["GameSetting<br/>60"] --> B["Game.toml<br/>120"] --> C["Provider<br/>90"] --> X["Result<br/>90"]
    D["Provider<br/>90"] --> E["GameSetting<br/>60"] --> F["Game.toml<br/>120"] --> Y["Result<br/>120"]
    classDef opt stroke-dasharray:6 4
    class A,B,C,D,E,F opt
```

Register `Game.local.toml` after `Game.toml` for local overrides. Providers use full keys like `Game:Duration`.

| Property | Earlier | Later | Result |
| --- | --- | --- | --- |
| Omitted | `60` | `# Duration = 120` | `60` |
| Object / dictionary (recursive) | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| Array / list | `[1, 2, 3]` | `[8]` | `[8]` |
| Clear | Populated collection | `[]` or `{}` | Empty collection |
| Nullable value | `"abc"` | JSON `null` | `null` |

```mermaid
flowchart LR
    B["Build()<br/>Duration = 120"] --> R["Root snapshot<br/>120"]
    B --> C["GameConfig<br/>120"]:::opt
    B -->|Write back| S["GameSetting<br/>120"]:::opt
    B -->|overrideFromConfig: false| K["GameSetting<br/>60"]:::opt
    S -->|Inspector edit| T["Next SO input<br/>45"]:::opt
    classDef opt stroke-dasharray:6 4
```

Each `Build()` reads the current files and ScriptableObject, including prior write-backs. Inspector edits affect only the original instance.

## Paths

```mermaid
flowchart LR
    A["With#lt;T#gt;(path)"]:::opt -->|Default| U["Default root"]
    A -->|Custom base| B["Base + path"]:::opt
    E["With#lt;T#gt;(kind, path)"]:::opt --> X["Use given PathType"]
    F["WithUniversalCustomConfigRoot"]:::opt --> U
    U --> ED["Editor<br/>Project/Configs"]
    U --> PC["Windows / Linux<br/>Next to executable<br/>Configs/"]
    U --> MAC["macOS<br/>Next to .app<br/>Configs/"]
    U --> MOB["Android / iOS<br/>persistentDataPath/Configs"]
    classDef opt stroke-dasharray:6 4
```

`WithBasePath("Venue")` resolves later relative paths under `Configs/Venue/`. `log: true` prints the path.

## Setup

**Unity Package Manager → Install package from Git URL**

```text
https://github.com/uhbgvfre/HyPack.ConfigLoader.git
```

- **NuGetForUnity** · `Microsoft.Extensions.Configuration`, `Microsoft.Extensions.Configuration.Binder`, `Tomlyn`
- **UPM** · `Newtonsoft.Json` (automatic)
