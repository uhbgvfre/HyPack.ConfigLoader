# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#安裝) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![English](https://img.shields.io/badge/docs-English-007f83)](README.md) [![日本語](https://img.shields.io/badge/docs-%E6%97%A5%E6%9C%AC%E8%AA%9E-8661c5)](README_JA.md)

[使用方式](#使用方式) · [套件特性](#套件特性) · [覆寫規則](#覆寫規則) · [路徑](#路徑) · [安裝](#安裝) · [環境變數與命令列](#環境變數與命令列) · [Binder 擴充](#binder-擴充) · [MIT 授權](#mit-授權)

ConfigLoader 讓**同一份建置適配多種使用情境**。提供應用程式藉由超高的彈性設計潛在的配置，以多層次回滾機制達成大幅調配運行時行為的能力。

Editor 與建置後的應用程式共用同一套配置載入流程。ConfigLoader 採用 **Builder Pattern**，汲取 `Microsoft.Extensions.Configuration` 的形式實現多來源覆寫機制。

在組合根搭配 ScriptableObject、TOML／JSON 與 .NET Provider，逐檔指定根目錄。**後登記的鍵值將覆寫先前的註冊**。

### 製作端 · 合成來源

- **Config**　外部 TOML／JSON 檔案，對應強型別模型。
- **Setting**　已指派的 ScriptableObject（SO）資產。
- **IConfiguration**　透過 .NET Provider 疊加記憶體集合、既有配置子樹、XML／INI／JSON、環境變數、命令列參數或 User Secrets。

```mermaid
flowchart TB
    F["Config<br/>TOML / JSON"]:::opt
    P["IConfiguration<br/>.NET Provider"]:::opt
    S["Setting<br/>ScriptableObject"]:::opt
    M["Build()<br/>依登記順序合成"]:::merge
    C["Find#lt;GameConfig#gt;()<br/>檔案快照"]:::opt
    R["GetRoot()<br/>唯讀 IConfiguration 快照"]
    A["Find#lt;GameSetting#gt;()<br/>原始 SO 實例"]:::opt
    F --->|僅同型別檔案| C
    F --> M
    P --> M
    S --> M
    M -->|扁平化| R
    M -.->|可選回填| A
    S --->|同一實例| A
    classDef opt stroke-dasharray:6 4
    classDef merge fill:#1e5361,color:#fff,stroke:#1e5361
```

虛線框表示可選，虛線箭頭表示可關閉的 SO 回填。三個介接點的值可能不同。

### 使用端 · 按需取值

| 需求 | API | 資料範圍 |
| --- | --- | --- |
| 穩定讀值 | `GetRoot()` | 全來源合成後的權威唯讀快照，無來源時為空 |
| 模組啟閉 | `Find<GameConfig>()` | 僅合成同型別的檔案，全部缺檔時回傳 `null` |
| 即時調參 | `Find<GameSetting>()` | 原始 SO，未登記時回傳 `null` |

## 使用方式

### 命名慣例

型別名稱移除 `Config` 或 `Setting` 後綴即為區段鍵名。`GameConfig` 與 `GameSetting` 共用 `Game`，鍵名如 `Game:Duration`。

Config 與 Setting 至少須有一個公開可讀寫屬性，欄位不參與映射。`Find<T>()` 查詢不符命名或型別規則時拋出 `ArgumentException`，合法型別無實例時回傳 `null`。

### 1. 讀取 TOML

**配置模型**　須有公開無參數建構子。

```csharp
public sealed class GameConfig
{
    private const int k_DefaultDuration = 100;
    public int Duration { get; set; } = k_DefaultDuration;
}
```

**讀取設定**　檔首加入 `using HyPack.ConfigLoader;`。

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 預設讀取 Configs/Game.toml
    .Build();

var config = loader.Find<GameConfig>(); // 缺檔時為 null (可銜接 ?? new() 填充預設模型)
var moduleEnabled = config != null;     // 可以空檢查略過特定模組初始化
```

**Configs/Game.toml**　私心推薦人工維護首選 TOML～

```toml
Duration = 120 # 區段由 GameConfig.cs 決定，省略 [Game]
# Duration = 60
```

```mermaid
flowchart TB
    F["Game.toml"]:::opt --> B["Build()"]
    B -->|載入成功| C["Find#lt;GameConfig#gt;()<br/>Duration = 120"]:::opt
    B -->|缺檔| N["Find#lt;GameConfig#gt;() = null"]:::opt
    B -->|語法錯誤| E["Build() 拋出例外"]:::opt
    classDef opt stroke-dasharray:6 4
```

> 在 `Assets/` 旁建立 `Configs/`。外部設定檔不隨建置複製，可獨立部署演進。

蓄意更名為 `_Game.toml` 或 `.Game.toml`，可臨時停用覆寫，或對現場營運者表明配置樣板。

### 2. 只用記憶體設定

Provider 範例在檔首加入 `using Microsoft.Extensions.Configuration;` 與 `using System.Collections.Generic;`。

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "30" // 直接指定完整鍵名
};

var root = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // 快速試跑，不需檔案或 SO
    .Build()
    .GetRoot();

var duration = root["Game:Duration"];          // "30"，Root 以字串讀值
var language = root["UI:Language"] ?? "zh-TW"; // 缺鍵時由使用端提供預設值
```

```mermaid
flowchart LR
    A["記憶體集合"]:::opt --> B["GetRoot()"]
    B --> C["Game:Duration → 30"]
    B --> D["UI:Language → null"]
    D --> E["使用端採用 zh-TW"]
    classDef opt stroke-dasharray:6 4
```

### 3. 用 ScriptableObject 即時調參

**Assets/GameSetting.cs**

```csharp
using UnityEngine;

[CreateAssetMenu(menuName = "Config/GameSetting")]
public sealed class GameSetting : ScriptableObject
{
    [field: SerializeField]                // 供 Unity 序列化
    public int Duration { get; set; } = 60; // 公開讀寫，供 Loader 回填
}
```

從 **Assets → Create → Config → GameSetting** 建立資產並指派給 `m_Setting`。

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // 讀取 Inspector 的序列化參考
    .Build();

var setting = loader.Find<GameSetting>();         // Inspector 調參後 GameSetting 實例內的值將即時變化影響引用端
var duration = loader.GetRoot()["Game:Duration"]; // 快照仍為 "60"
```

```mermaid
flowchart LR
    S["GameSetting<br/>60"]:::opt --> B["Build()"]
    B --> R["GetRoot()<br/>Game:Duration = 60"]
    B --> A["Find#lt;GameSetting#gt;()<br/>原始資產"]:::opt
    A -->|Inspector| T["下次讀取<br/>Duration = 45"]:::opt
    classDef opt stroke-dasharray:6 4
```

### 4. 用檔案覆寫 SO，按需回填

```csharp
var builder = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting,
        overrideFromMergeValue: true) // 預設回填，改為 false 可保留 60
    .With<GameConfig>("Game.toml");

var loader = builder.Build(); // 每次重讀檔案與 SO 當下值

var duration = loader.GetRoot()["Game:Duration"]; // "120"
var setting = loader.Find<GameSetting>();         // 原始 SO 已回填為 120
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["全來源合成 · 120"]
    F["② Game.toml · 120"]:::opt --> M
    F -->|僅同型別檔案| C["GameConfig · 120"]:::opt
    M -->|扁平化| R["GetRoot()<br/>Game:Duration = 120"]
    M -->|預設回填| A["GameSetting · 120"]:::opt
    S -->|關閉回填| K["GameSetting · 60"]:::opt
    classDef opt stroke-dasharray:6 4
```

移走檔案再 `Build()`，已回填的 SO 仍為 120。

### 5. 疊加場地設定

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 共用配置 120
    .WithBasePath("Venue")        // 只影響後續相對路徑
    .With<GameConfig>("Game.local.json", logActualPath: true) // 印出實際路徑以供診斷
    .Build();

var duration = loader.GetRoot()["Game:Duration"]; // 場地檔缺席時沿用 120
```

**Configs/Venue/Game.local.json**

```json
{ "Duration": 75 }
```

```mermaid
flowchart LR
    F["Game.toml<br/>120"]:::opt --> L["Venue/Game.local.json"]:::opt
    L -->|載入成功| A["Root、GameConfig · 75"]
    L -->|缺檔| B["Root、GameConfig · 120"]
    classDef opt stroke-dasharray:6 4
```

任一檔案載入成功即建立 `GameConfig`，未提供的屬性沿用模型預設值。

### 6. 調整 Provider 優先序

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "90"
};

var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting)
    .With<GameConfig>("Game.toml")
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // 最後覆寫為 90
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "90"，全部來源
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120，僅文字文件配置檔
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["全來源合成 · 90"]
    F["② Game.toml · 120"]:::opt --> M
    P["③ Provider · 90"]:::opt --> M
    F -->|檔案合成| C["GameConfig · 120"]:::opt
    M --> R["Root · 90"]
    M -->|預設回填| A["GameSetting · 90"]:::opt
    classDef opt stroke-dasharray:6 4
```

**只調換登記順序，檔案值不變。**

| 登記順序 | Root | GameConfig | GameSetting |
| --- | ---: | ---: | ---: |
| SO → 檔案 → Provider | 90 | 120 | 90 |
| Provider → SO → 檔案 | 120 | 120 | 120 |
| 檔案 → Provider → SO | 60 | 120 | 60 |
| SO → Provider（缺檔） | 90 | `null` | 90 |

### 7. 多場地部署 · 桃園場臨時切換英文專場

**同一份建置，現場營運者只需改檔名。** 平日將配置樣板留作 `Configs/Venue/_Game.show.toml`。英文專場開始前移除檔名前的 `_`，散場後再加回去。**下一局生效，無須重新建置。**

```toml
Languages = ["en-US"] # 整份取代平日語系清單
Duration = 90         # 註解這行，英文專場也能沿用桃園場的 75 秒
```

```mermaid
flowchart TB
    B["每局開始時讀取配置"] --> F{"Game.show.toml 存在？"}
    F -->|否| A["平日 · 繁中、英文、日文<br/>每局 75 秒"]
    F -->|是| T["Game.show.toml"]:::opt
    T -->|Duration = 90| E["英文專場<br/>每局 90 秒"]
    T -->|註解 Duration| D["英文專場<br/>每局 75 秒"]
    classDef opt stroke-dasharray:6 4
```

**製作端**　沿用第 5 節的共用配置與場地檔，預先登記可選的專場檔。

```csharp
var defaults = new Dictionary<string, string>
{
    ["Game:Languages:0"] = "zh-TW",
    ["Game:Languages:1"] = "en-US",
    ["UI:Captions:Color"] = "white"
};

var venues = new ConfigurationBuilder() // 也可沿用既有的 IConfiguration
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Game:Languages:2"] = "ja-JP", // 桃園場加開日文
        ["Venues:Taoyuan:UI:Captions:Size"] = "36",
        ["Venues:Kaohsiung:UI:Captions:Size"] = "40"
    })
    .Build();

var builder = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b
        .AddInMemoryCollection(defaults)
        .AddConfiguration(venues.GetSection("Venues:Taoyuan"))) // 只取桃園子樹
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false)
    .With<GameConfig>("Game.toml")          // 共用 120 秒
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json")    // 桃園場 75 秒
    .With<GameConfig>("Game.show.toml");    // 專場檔可從缺
```

**使用端**　每局開始時呼叫 `builder.Build()` 重讀配置。套件不會自動監聽檔案變更。

```csharp
var loader = builder.Build(); // 本局沿用這份快照
var root = loader.GetRoot();
var seconds = loader.Find<GameConfig>()?.Duration;         // 專場 90 → 散場後 75
var language = root["Game:Languages:0"];                   // 專場 en-US
var showLanguagePicker = root["Game:Languages:1"] != null; // 僅一種語系時隱藏選單
var captionSize = root["UI:Captions:Size"];                // 字幕沿用桃園場的 36
```

```mermaid
flowchart TB
    A["共用配置<br/>繁中、英文 · 白色字幕"]:::opt --> P["桃園場<br/>繁中、英文、日文 · 白色字幕 36"]
    V["Venues:Taoyuan<br/>加開日文 · 字級 36"]:::opt --> P
    S["GameSetting · 60"]:::opt --> M["依登記順序合成"]
    P --> M
    F["Game.toml · 120"]:::opt --> L["Game.local.json · 75"]:::opt
    L --> T["Game.show.toml<br/>僅英文 · 90"]:::opt
    T -->|取代語系清單| M
    T -->|同型別檔案| C["GameConfig · 90"]:::opt
    S -.->|關閉回填| SO["原始 SO · 60"]:::opt
    M --> R["Root · 每局 90 秒<br/>隱藏語系選單 · 白色字幕 36"]
    classDef opt stroke-dasharray:6 4
```

## 套件特性

### 三類來源與覆寫粒度

三類來源可省略、重複或交錯登記。`Build()` 依序合成，再扁平化為唯讀 Root。

| 來源 | 每次登記 | 覆寫粒度 |
| --- | --- | --- |
| **IConfiguration** | `WithConfigurationBuilder` 登記一組 Provider | 組內按完整鍵覆寫，組間按子樹合成 |
| **Config** | 一份外部 TOML／JSON | Root 按區段合成，`Find<TConfig>()` 只合成同型別檔案 |
| **Setting** | 一份已指派的 SO 資產 | 按公開可讀寫屬性合成，包含預設值 |

同型別 SO 可逐份設定回填。`Find<GameSetting>()` 取得最後登記的實例。

## 覆寫規則

兩種合成皆忽略鍵名大小寫。

| 屬性 | 先登記 | 後登記 | 結果 |
| --- | --- | --- | --- |
| 省略 | `60` | `# Duration = 120` | `60` |
| 物件／字典（遞迴） | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| 陣列／清單 | `[1, 2, 3]` | `[8]` | `[8]` |
| 清空 | 有內容的集合 | `[]` 或 `{}` | 空集合 |
| 可為空的值 | `"abc"` | JSON `null` | `null` |

要沿用既有 TOML 表格，請連表頭一起註解。空的 `[Spawn]` 會清空該子樹。

## 路徑

| `PathType` | 路徑基準 |
| --- | --- |
| `UniversalCustomConfigRoot` | **預設首選**，依平台選取 `Configs/` |
| `Absolute` | 直接使用絕對路徑 |
| `StreamingAssets` | `Application.streamingAssetsPath`，須能直接讀檔 |
| `PersistentData` | `Application.persistentDataPath` |
| `DataPath` | `Application.dataPath`，不支援 Android、iOS、WebGL |

### 預設根目錄

| 平台 | 預設目錄 |
| --- | --- |
| Unity Editor | `Assets/` 同層的 `Configs/` |
| Windows / Linux | 執行檔同層的 `Configs/` |
| macOS | `.app` 同層的 `Configs/` |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`With<T>(path)` 一律使用相對路徑。指定 `PathType.Absolute` 時須傳完整絕對路徑，其餘策略只接受相對路徑。檔案與基準路徑皆不可為空或全空白。

`WithBasePath(PathType.StreamingAssets, "Venue")` 以 `StreamingAssets/Venue/` 為基準。用 `With<T>(kind, path)` 或 `WithUniversalCustomConfigRoot<T>(path)` 可逐檔略過此設定。

## 安裝

### 必要依賴

- `Microsoft.Extensions.Configuration` · Provider 與快照
- `Tomlyn` · TOML 解析
- `Newtonsoft.Json` · JSON 解析、合成與回填

### 安裝步驟

1. 在 **Unity Package Manager → Install package from Git URL** 安裝 [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity)。

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. 用 **NuGetForUnity** 安裝 `Microsoft.Extensions.Configuration`、`Tomlyn`。選配 [環境變數與命令列](#環境變數與命令列)、[Binder](#binder-擴充)。

3. 同樣用 Git URL 安裝 **HyPack.ConfigLoader**。UPM 自動安裝 `Newtonsoft.Json`。

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git
   ```

使用端若有 `.asmdef`，加入 `HyPack.ConfigLoader` 參考。

## 環境變數與命令列

**啟動時覆寫配置（選配）**　透過 NuGetForUnity 按需安裝，兩者皆無需 Binder。

| 使用情境 | 套件 | 啟動範例 |
| --- | --- | --- |
| 設備常用配置 | `Microsoft.Extensions.Configuration.EnvironmentVariables` | `HYPACK_Game__Duration=90` |
| 單次啟動覆寫 | `Microsoft.Extensions.Configuration.CommandLine` | `Game.exe --Game:Duration=45` |

沿用第 1 節的 `Game.toml`。檔首加入 `using System;` 與 `using Microsoft.Extensions.Configuration;`。

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // 只取 --Game:鍵=值，略過 Unity 啟動參數

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 共用配置 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // 去掉前綴，雙底線 __ 轉為 :
        .AddCommandLine(gameArgs))           // 同鍵由後登記的命令列覆寫
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "45"，省略命令列則為 "90"
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120，保留檔案值
```

只使用其中一項時，省略另一個 Provider 的登記與對應程式碼。

## Binder 擴充

**推薦選配**　用 NuGetForUnity 安裝 `Microsoft.Extensions.Configuration.Binder`，即可從 Root 讀取強型別值、建立物件或用 `Bind()` 填入既有實例。`GetRoot()`、`Find<T>()` 與 SO 回填均無需 Binder。

沿用第 6 節的 `loader`，對照檔案值與 Provider 覆寫後的值。

```csharp
var root = loader.GetRoot();
var fileConfig = loader.Find<GameConfig>();                   // 檔案值 120
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 全來源值 90
var mergedDuration = root.GetValue<int>("Game:Duration");     // 直接取得整數 90
```

缺檔時 SO 或 Provider 仍可提供值，**模組啟閉請用 `Find<GameConfig>()` 判斷**。

### Troubleshoot

**舊版 Unity Editor 安裝 Binder 後編譯失敗**

若錯誤來自 Binder 的原始碼產生器（Source Generator），且無需此功能，可停用。

1. 在 **Project** 搜尋 `Microsoft.Extensions.Configuration.Binder`，選取帶有 `RoslynAnalyzer` 標籤的 DLL。
2. 在 **Inspector → Asset Labels** 取消勾選 `RoslynAnalyzer`，保留 `NuGetForUnity`。
3. 重新編譯後檢查 **Console**。
4. （選用）將 `.meta` 變更納入版本控制，供團隊共用。

![Unity Inspector 的 Asset Labels 選單中，RoslynAnalyzer 仍為勾選狀態](Documentation~/images/binder-roslyn-analyzer.png)

## MIT 授權

本套件採用 [MIT License](LICENSE.md)。
