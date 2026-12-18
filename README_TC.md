# HyPack.ConfigLoader

[English](README.md) · [快速上手](#快速上手) · [覆寫規則](#覆寫規則) · [檔案路徑](#檔案路徑) · [安裝](#安裝)

依登記順序合併 Unity Inspector 預設值、TOML、JSON 與 .NET 配置來源。你可以讀取唯讀快照、判斷模組是否載入配置檔，或在執行時直接調整原本的 ScriptableObject。

## 快速上手

在 `Assets/` 下建立 `GameSetting.cs` 與 `ConfigDemo.cs`。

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

從 **Assets → Create → Config → Game Setting** 建立資產。將 `ConfigDemo` 掛到 GameObject，並把資產拖進 Inspector 的 Setting 欄位。在專案根目錄建立與 `Assets/` 同層的 `Configs/`，再加入 `Game.toml`。

```toml
Duration = 120
```

進入 Play Mode，Console 會顯示 `Duration=120, file loaded=True`。Loader 從型別名稱取得 `Game` 區段，所以檔案直接從 `Duration` 開始寫。

| `Build()` 後的查詢 | 取得的結果 |
| --- | --- |
| `GetRoot()` | 唯讀快照。之後在 Inspector 調參，`Game:Duration` 仍為 `"120"`。 |
| `Find<GameConfig>()` | 新建立的物件，`Duration = 120`。該型別登記的檔案皆未載入時回傳 `null`。 |
| `Find<GameSetting>()` | 原本的資產實例，已回填為 `120`。傳入 `overrideFromConfig: false` 可讓它只提供預設值。 |

## 覆寫規則

**後登記的來源優先。** 在 `Game.toml` 後接上 `.With<GameConfig>("Game.local.toml")` 即可套用本機設定。`WithConfigurationBuilder(...)` 可以插在任意位置，使用 `Game:Duration` 這類完整鍵名。

- 物件與字典遞迴合併，陣列與清單整體取代。用 `[]` 或 `{}` 清空指定屬性，允許空值的型別也可用 JSON `null` 設空。
- 用 `#` 註解掉 `Duration` 即可沿用前一層的值。整份 TOML 只剩註解仍算載入成功。若只登記了 `Game.toml`，把檔案改名為 `_Game.toml`，下次建構時 `Find<GameConfig>()` 就會回傳 `null`。
- 每次 `Build()` 都會重讀資產當下的值，包含前一次回填的結果。缺檔會略過，格式錯誤會拋出例外。

屬性需有公開的 getter 和 setter。型別依角色分別以單數 `Config` 或 `Setting` 結尾。Config 類別需有公開的無參數建構子。

## 檔案路徑

| 執行環境 | `Game.toml` 的預設位置 |
| --- | --- |
| Editor | `<專案根目錄>/Configs/Game.toml` |
| Windows / Linux | 執行檔同層的 `Configs/Game.toml` |
| macOS | `.app` 同層的 `Configs/Game.toml` |
| Android / iOS | `<persistentDataPath>/Configs/Game.toml` |

`WithBasePath("Venue")` 會讓後續相對路徑從 `Configs/Venue/` 開始解析。要為單一檔案指定位置，可用 `With<GameConfig>(PathType.PersistentData, "Game.toml")`。要讓單一檔案使用預設根目錄，則用 `WithUniversalCustomConfigRoot<GameConfig>("Game.toml")`。

## 安裝

本專案已將套件內嵌於 `Packages/com.hypack.configloader/`。要在其他專案使用，將整個資料夾複製到該專案的 `Packages/` 目錄。

- Unity Package Manager 會依 [package.json](package.json) 解析 `com.unity.nuget.newtonsoft-json` 3.2.2。
- 透過 NuGetForUnity 還原 `Microsoft.Extensions.Configuration` 11.0.1、`Tomlyn` 2.11.2 與其相依套件。若需要 `Get<T>()` 等擴充方法，再安裝 `Microsoft.Extensions.Configuration.Binder`。
- 若使用端有自己的 asmdef，請加入 `HyPack.ConfigLoader` 組件參考。
