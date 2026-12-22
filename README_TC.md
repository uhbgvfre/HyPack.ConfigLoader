# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#安裝) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![English](https://img.shields.io/badge/docs-English-007f83)](README.md) [![日本語](https://img.shields.io/badge/docs-%E6%97%A5%E6%9C%AC%E8%AA%9E-8661c5)](README_JA.md) [![한국어](https://img.shields.io/badge/docs-%ED%95%9C%EA%B5%AD%EC%96%B4-2563ad)](README_KO.md)

[使用方式](#使用方式) · [特性](#特性) · [覆寫規則](#覆寫規則) · [UniversalCustomConfigRoot](#universalcustomconfigroot) · [安裝](#安裝) · [選配擴充](#選配擴充) · [MIT 授權](#mit-授權)

ConfigLoader 讓**同一個建置適配多種使用情境**。提供應用程式藉由超高的彈性設計潛在的配置，以多層次回滾機制達成大幅調配運行時行為的能力。

Editor 與建置後的應用程式共用同一套配置載入流程。算是 `Microsoft.Extensions.Configuration` 的能力擴展。

在組合根搭配 ScriptableObject、TOML／JSON 與 .NET Provider，逐檔指定根目錄。**後登記的鍵值將覆寫先前的註冊**。

### 製作端 · 合成來源

- **Config**　外部可能存在的 TOML／JSON 檔案，對應強型別模型。
- **Setting**　已知的既存 ScriptableObject（SO）資產。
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

- **穩定讀值**　`GetRoot()` 取得全來源合成後的權威唯讀快照，無來源時為空。
- **模組啟閉**　`Find<GameConfig>()` 僅合成同型別的外部檔案，全部缺檔時回傳 `null`。
- **即時調參**　`Find<GameSetting>()` 取得原始 SO 實例，未登記時回傳 `null`。

## 使用方式

### 命名慣例

型別名稱移除 `Config` 或 `Setting` 後綴即為區段鍵名。`GameConfig` 與 `GameSetting` 共用 `Game`，鍵名如 `Game:Duration`。

Config 與 Setting 至少須有一個公開可讀寫屬性，欄位不參與映射。`Find<T>()` 查詢無實例時回傳 `null`。

### 1. 讀取 TOML

**外部檔案型配置模型**　須有公開無參數建構子並以 Config 結尾。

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
var moduleEnabled = config != null;     // 可用空檢查略過特定模組初始化
```

**Configs/Game.toml**　私心推薦人工維護至尊首選格式： TOML～

```toml
Duration = 120 # 區段由 GameConfig.cs 隱式確立，省略手寫 [Game] 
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

蓄意更名為 `_Game.toml` 或 `.Game.toml`，可臨時停用覆寫，或對現場管理者表明配置樣板。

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

從 **Assets → Create → Config → GameSetting** 建立資產並賦值到 `m_Setting` 成員。

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // 加入既存的 SO 序列化參考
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
        overrideFromMergeValue: true) // 預設自動從扁平化後的配置樹回填，改為 false 可保留運行時調整過後的數值狀態 
    .With<GameConfig>("Game.toml");

var loader = builder.Build();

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

### 7. 桃園場限時挑戰 · 雙倍積分、故障降級與現場除錯

**週末雙倍積分賽進行到一半，體感攝影機故障。** 現場人員改用按鍵，玩家照樣拿雙倍積分。工程師可單次開啟輸入診斷，全程無須重新建置。

沿用第 5 節的場地配置。本例在啟動時呼叫 `Build()`，更名後重啟生效。

| 時機 | 現場操作（檔案位於 `Configs/Venue/`） | 啟動後 |
| --- | --- | --- |
| 平日 | 保留 `Camera.toml`（`DeviceIndex = 0`） | 體感操作，75 秒、單倍積分 |
| 活動開始 | 將 `_Game.event.toml` 改為 `Game.event.toml` | 體感操作，45 秒、雙倍積分 |
| 攝影機故障 | 將 `Camera.toml` 改為 `_Camera.toml` | 按鍵操作，45 秒、雙倍積分 |
| 檢查按鍵 | `Game.exe --Debug:ShowInput=true` | 僅本次顯示輸入狀態 |
| 活動結束 | 將活動檔改回 `_Game.event.toml` | 按鍵操作，75 秒、單倍積分 |

**Game.event.toml**　註解 `Duration` 即可沿用桃園場的 75 秒，只加倍積分。

```toml
Duration = 45
ScoreMultiplier = 2
```

**製作端**　擴充第 1 節的 `GameConfig`，另加 `CameraConfig`。單次除錯需安裝[命令列擴充](#選配擴充)。

```csharp
public sealed class GameConfig
{
    public int Duration { get; set; } = 100;
    public int ScoreMultiplier { get; set; } = 1;
}

public sealed class CameraConfig { public int DeviceIndex { get; set; } }
```

```csharp
var venues = new ConfigurationBuilder() // 也可沿用既有的 IConfiguration
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Camera:DeviceIndex"] = "1",
        ["Venues:Taoyuan:Debug:ShowInput"] = "false"
    }).Build();

var debugArgs = System.Array.FindAll(System.Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Debug:ShowInput=", System.StringComparison.Ordinal));

var loader = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddConfiguration(venues.GetSection("Venues:Taoyuan")))
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false) // 保留 SO 原值
    .With<GameConfig>("Game.toml")       // 共用 120 秒
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json") // 桃園場 75 秒
    .With<GameConfig>("Game.event.toml") // 活動 45 秒、雙倍積分
    .With<CameraConfig>("Camera.toml")   // 缺檔改用按鍵
    .WithConfigurationBuilder(b => b.AddCommandLine(debugArgs))
    .Build();
```

**使用端**　由應用程式實作輸入、診斷與計分。

```csharp
var root = loader.GetRoot();
if (loader.Find<CameraConfig>() is { } camera) InitializeCamera(camera);
else InitializeButtons();

if (root["Debug:ShowInput"] == "true") ShowInputOverlay();
var seconds = int.Parse(root["Game:Duration"] ?? "60");
var multiplier = int.Parse(root["Game:ScoreMultiplier"] ?? "1");
StartChallenge(seconds, multiplier);
```

**活動期間改用按鍵，並開啟診斷**

```mermaid
flowchart TB
    L["Game.local.json · 75 秒"]:::opt --> E["Game.event.toml<br/>45 秒、雙倍積分"]:::opt
    V["桃園場子樹<br/>攝影機編號 1 · 診斷關閉"]:::opt --> R["GetRoot()<br/>45 秒 · 2 倍 · 編號 1 · 診斷開啟"]
    E --> R
    D["--Debug:ShowInput=true"]:::opt --> R
    C["Camera.toml 缺席"]:::opt --> N["Find#lt;CameraConfig#gt;() = null"]
    N --> B["改用按鍵"]
    R --> G["45 秒、雙倍積分"]
    R --> O["顯示輸入狀態"]
    classDef opt stroke-dasharray:6 4
```

缺檔時 Root 仍有場地預設編號 `1`，因此用 `Find<CameraConfig>()` 判斷是否啟用體感。只註解 `DeviceIndex` 仍會建立實例。**攝影機修復後，改回 `Camera.toml` 並重啟即可。**

## 特性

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

## UniversalCustomConfigRoot

`With<T>(path)` 預設以各平台的 `Configs/` 為基準。

| 平台 | 預設目錄 |
| --- | --- |
| Unity Editor | `Assets/` 同層的 `Configs/` |
| Windows / Linux | 執行檔同層的 `Configs/` |
| macOS | `.app` 同層的 `Configs/` |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`WithBasePath("Venue")` 將後續相對路徑的基準改為 `Configs/Venue/`。用 `WithUniversalCustomConfigRoot<T>(path)` 可逐檔回到 `Configs/`。

## 安裝

### 必要依賴

- `Microsoft.Extensions.Configuration` · Provider 與快照
- `Tomlyn` · TOML 解析
- `Newtonsoft.Json` · JSON 解析、合成與回填

以下兩種方式擇一。UPM 都會從 Git 安裝 [HyPack.ConfigLoader v1.0.0](https://github.com/uhbgvfre/HyPack.ConfigLoader/tree/v1.0.0)，並從 Unity 官方 Registry 自動取得 `Newtonsoft.Json`。同一個 DLL 請只採用一種來源。

### Git URL + NuGetForUnity

1. 在 **Unity Package Manager → Install package from Git URL** 安裝 [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity)。

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. 透過 NuGetForUnity 安裝 `Microsoft.Extensions.Configuration` 與 `Tomlyn`。

3. 回到 **Install package from Git URL**，安裝 HyPack.ConfigLoader。

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git#v1.0.0
   ```

### UPM manifest + UnityNuGet

將以下項目合入專案的 `Packages/manifest.json`，保留既有設定。[OpenUPM](https://openupm.com/nuget/) 提供 `org.nuget` 依賴。若已內嵌本套件，省略 `com.hypack.configloader`。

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

使用端若有 `.asmdef`，加入 `HyPack.ConfigLoader` 參考。

## 選配擴充

- **Binder（推薦）**　`Microsoft.Extensions.Configuration.Binder` 可從 Root 讀取強型別值、建立物件或用 `Bind()` 填入既有實例。
- **命令列**　`Microsoft.Extensions.Configuration.CommandLine` 只覆寫本次啟動的配置，例如 `Game.exe --Game:Duration=45`。
- **環境變數**　`Microsoft.Extensions.Configuration.EnvironmentVariables` 可讀取 `HYPACK_Game__Duration=90` 等環境變數。

`GetRoot()`、`Find<T>()` 與 SO 回填均無需 Binder。

使用 UnityNuGet 時，按需將以下項目加入 `dependencies`。

```json
{
  "org.nuget.microsoft.extensions.configuration.binder": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.commandline": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.environmentvariables": "11.0.1"
}
```

**整合範例**　沿用第 1 節的 `Game.toml`，加入 `using System;` 與 `using Microsoft.Extensions.Configuration;`。

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // 略過 Unity 啟動參數

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // 90
        .AddCommandLine(gameArgs))          // 45
    .Build();

var root = loader.GetRoot();
var duration = root.GetValue<int>("Game:Duration");           // 45，省略命令列則為 90
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 合成值 45
var fileConfig = loader.Find<GameConfig>();                   // 檔案值 120，缺檔為 null
```

<details>
<summary>僅適用於 NuGetForUnity · 舊版 Unity Editor 安裝 Binder 後編譯失敗</summary>

若錯誤來自 Binder 的原始碼產生器且無需此功能，選取標有 `RoslynAnalyzer` 的 Binder DLL。在 **Inspector → Asset Labels** 取消勾選 `RoslynAnalyzer`，保留 `NuGetForUnity`，再重新編譯。

![Binder 的 Asset Labels](Documentation~/images/binder-roslyn-analyzer.png)

</details>

## MIT 授權

本套件採用 [MIT License](LICENSE.md)。
