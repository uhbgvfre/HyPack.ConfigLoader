# HyPack.ConfigLoader

[English](README.md) · [快速上手](#快速上手) · [覆寫規則](#覆寫規則) · [路徑](#路徑) · [安裝](#安裝)

依登記順序合併 Unity 設定、檔案與 .NET Provider。虛線框表示可選。沒有任何來源時，`Build()` 也會建立空的 Root。

```mermaid
flowchart TB
    S["ScriptableObject<br/>GameSetting"]:::opt -->|Game| B
    F["TOML / JSON<br/>GameConfig"]:::opt -->|Game| B
    P[".NET Provider<br/>WithConfigurationBuilder"]:::opt -->|完整鍵名| B
    B["Build() · 合併為 JToken 樹"] -->|扁平化| R["GetRoot()<br/>唯讀快照"]
    B -->|已載入檔案| C["Find#lt;GameConfig#gt;()<br/>新實例"]:::opt
    B -->|已登記 SO| A["Find#lt;GameSetting#gt;()<br/>原始實例"]:::opt
    classDef opt stroke-dasharray:6 4
```

## 快速上手

`GameConfig` 與 `GameSetting` 都對應 `Game`。後綴用單數，屬性須公開讀寫，Config 須有公開無參數建構子。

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

從 **Assets → Create → Config → Game Setting** 建立資產。將 `ConfigDemo` 掛到 GameObject，再把資產拖到 Setting 欄位。

**Configs/Game.toml** · 在 `Assets/` 同層建立 `Configs/`，檔案直接從 `Duration` 開始寫。

```toml
Duration = 120
```

進入 Play Mode。下圖各情境的 `GameSetting.Duration` 初始值皆為 `60`。

```mermaid
flowchart TB
    G["Game.toml"]:::opt -->|設定為 120| A["Duration = 120"]
    G -->|只有註解| B["Duration = 60"]
    G -->|缺檔或改名| C["Duration = 60"]
    G -->|格式錯誤| D["Build() 拋出例外"]
    A --> Y["取得 GameConfig 實例"]:::opt
    B --> Y
    C --> N["Find#lt;GameConfig#gt;()<br/>null"]
    classDef opt stroke-dasharray:6 4
```

用 `Find<GameConfig>()` 判空決定是否啟用模組。同型別載入任一檔案即可。改名為 `_Game.toml` 可停用原路徑。

## 覆寫規則

**後登記的值優先。** 交換呼叫順序即可改變結果。

```mermaid
flowchart LR
    A["GameSetting<br/>60"] --> B["Game.toml<br/>120"] --> C["Provider<br/>90"] --> X["結果<br/>90"]
    D["Provider<br/>90"] --> E["GameSetting<br/>60"] --> F["Game.toml<br/>120"] --> Y["結果<br/>120"]
    classDef opt stroke-dasharray:6 4
    class A,B,C,D,E,F opt
```

在 `Game.toml` 後登記 `Game.local.toml` 即可套用本機設定。Provider 使用完整鍵名，如 `Game:Duration`。

| 屬性 | 先登記 | 後登記 | 結果 |
| --- | --- | --- | --- |
| 省略 | `60` | `# Duration = 120` | `60` |
| 物件／字典（遞迴） | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| 陣列／清單 | `[1, 2, 3]` | `[8]` | `[8]` |
| 清空 | 有內容的集合 | `[]` 或 `{}` | 空集合 |
| 可為空的值 | `"abc"` | JSON `null` | `null` |

```mermaid
flowchart LR
    B["Build()<br/>Duration = 120"] --> R["Root 快照<br/>120"]
    B --> C["GameConfig<br/>120"]:::opt
    B -->|預設回填| S["GameSetting<br/>120"]:::opt
    B -->|overrideFromConfig: false| K["GameSetting<br/>60"]:::opt
    S -->|Inspector 調參| T["下次讀取 SO<br/>45"]:::opt
    classDef opt stroke-dasharray:6 4
```

每次 `Build()` 都會重讀檔案與 SO 當下的值，包含先前的回填。Inspector 調參只影響原 SO。

## 路徑

```mermaid
flowchart LR
    A["With#lt;T#gt;(path)"]:::opt -->|預設| U["預設根目錄"]
    A -->|自訂基準目錄| B["基準目錄 + 路徑"]:::opt
    E["With#lt;T#gt;(kind, path)"]:::opt --> X["指定的 PathType"]
    F["WithUniversalCustomConfigRoot"]:::opt --> U
    U --> ED["Editor<br/>專案根目錄/Configs"]
    U --> PC["Windows / Linux<br/>執行檔同層的 Configs"]
    U --> MAC["macOS<br/>.app 同層的 Configs"]
    U --> MOB["Android / iOS<br/>persistentDataPath/Configs"]
    classDef opt stroke-dasharray:6 4
```

`WithBasePath("Venue")` 讓後續相對路徑從 `Configs/Venue/` 開始解析。用 `log: true` 印出實際路徑。

## 安裝

**Unity Package Manager → Install package from Git URL**

```text
https://github.com/uhbgvfre/HyPack.ConfigLoader.git
```

- **NuGetForUnity** · 安裝 `Microsoft.Extensions.Configuration`、`Microsoft.Extensions.Configuration.Binder`、`Tomlyn`
- **UPM** · 自動安裝 `Newtonsoft.Json`
