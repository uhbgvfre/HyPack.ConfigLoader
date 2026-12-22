# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#インストール) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![English](https://img.shields.io/badge/docs-English-007f83)](README.md) [![正體中文](https://img.shields.io/badge/docs-%E6%AD%A3%E9%AB%94%E4%B8%AD%E6%96%87-d94b4b)](README_TC.md) [![한국어](https://img.shields.io/badge/docs-%ED%95%9C%EA%B5%AD%EC%96%B4-2563ad)](README_KO.md)

[使い方](#使い方) · [主な機能](#主な機能) · [上書きルール](#上書きルール) · [UniversalCustomConfigRoot](#universalcustomconfigroot) · [インストール](#インストール) · [オプションの拡張機能](#オプションの拡張機能) · [MIT ライセンス](#mit-ライセンス)

ConfigLoader を使えば、**同じ Unity ビルドをさまざまな用途に使い分けられます**。設定を重ねて実行時の挙動を調整し、必要に応じて上書きを個別に解除して以前の値に戻せます。

ConfigLoader は `Microsoft.Extensions.Configuration` の機能を拡張し、Unity Editor とビルド後のアプリで同じ手順で設定を読み込めるようにします。

アプリの初期化時に、ScriptableObject、TOML／JSON ファイル、.NET プロバイダーを組み合わせます。基準ディレクトリはファイルごとに指定できます。**同じキーは後から登録した値が優先されます。**

### 設定ソース

- **Config**　外部の TOML／JSON ファイルがあれば、型付きモデルに読み込みます。
- **Setting**　既存の ScriptableObject（SO）アセットへの参照を使います。
- **IConfiguration**　.NET プロバイダー経由で、メモリ内のコレクション、既存の設定のサブツリー、XML／INI／JSON、環境変数、コマンドライン引数、User Secrets を組み合わせます。

```mermaid
flowchart TB
    F["Config<br/>TOML / JSON"]:::opt
    P["IConfiguration<br/>.NET Provider"]:::opt
    S["Setting<br/>ScriptableObject"]:::opt
    M["Build()<br/>登録順に合成"]:::merge
    C["Find#lt;GameConfig#gt;()<br/>ファイルのスナップショット"]:::opt
    R["GetRoot()<br/>読み取り専用の IConfiguration スナップショット"]
    A["Find#lt;GameSetting#gt;()<br/>元の SO インスタンス"]:::opt
    F --->|同じ型のファイルのみ| C
    F --> M
    P --> M
    S --> M
    M -->|フラット化| R
    M -.->|任意で書き戻し| A
    S --->|同じインスタンス| A
    classDef opt stroke-dasharray:6 4
    classDef merge fill:#1e5361,color:#fff,stroke:#1e5361
```

破線の枠は省略できるソースや結果を、破線の矢印は無効にできる SO への書き戻しを示します。どの API で取得するかによって値が異なる場合があります。

### 用途に応じた値の取得

- **安定した値の参照**　`GetRoot()` は全ソースを合成した読み取り専用のスナップショットを返します。ソースがなければ空です。
- **モジュールの有効化・無効化**　`Find<GameConfig>()` は同じ型で登録したファイルだけを合成します。ファイルが 1 つもなければ `null` を返します。
- **実行中の調整**　`Find<GameSetting>()` は元の SO インスタンスを返します。未登録なら `null` を返します。

## 使い方

### 命名規則

型名から末尾の `Config` または `Setting` を除いた名前がセクション名になります。`GameConfig` と `GameSetting` は `Game` セクションを共有し、`Game:Duration` のようなキーを使います。

Config と Setting には、getter と setter がともに公開されたプロパティが 1 つ以上必要です。フィールドは無視されます。該当するインスタンスがなければ `Find<T>()` は `null` を返します。

### 1. TOML を読み込む

**外部ファイル用の設定モデル**には、引数なしの公開コンストラクターが必要です。型名の末尾は `Config` にします。

```csharp
public sealed class GameConfig
{
    private const int k_DefaultDuration = 100;
    public int Duration { get; set; } = k_DefaultDuration;
}
```

**読み込み用スクリプト**の先頭に `using HyPack.ConfigLoader;` を追加します。

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 既定では Configs/Game.toml を読み込む
    .Build();

var config = loader.Find<GameConfig>(); // ファイルがなければ null。?? new() でモデルの既定値を使用可能
var moduleEnabled = config != null;     // null ならモジュールの初期化をスキップ
```

**Configs/Game.toml**　手作業で設定を調整するなら、個人的には断然 TOML がおすすめです。

```toml
Duration = 120 # GameConfig からセクション名が決まるので [Game] は不要
# Duration = 60
```

```mermaid
flowchart TB
    F["Game.toml"]:::opt --> B["Build()"]
    B -->|読み込み成功| C["Find#lt;GameConfig#gt;()<br/>Duration = 120"]:::opt
    B -->|ファイルなし| N["Find#lt;GameConfig#gt;() = null"]:::opt
    B -->|構文エラー| E["Build() が例外をスロー"]:::opt
    classDef opt stroke-dasharray:6 4
```

> `Assets/` と同じ階層に `Configs/` を作成します。外部設定ファイルはビルド時にコピーされないため、個別に配布・更新できます。

ファイル名を `_Game.toml` や `.Game.toml` に変更すれば、上書きを一時的に無効にしたり、現場の管理者向けにテンプレートを残したりできます。

### 2. メモリ内の設定だけを使う

プロバイダーの例では、スクリプトの先頭に `using Microsoft.Extensions.Configuration;` と `using System.Collections.Generic;` を追加します。

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "30" // 完全なキーを指定
};

var root = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // ファイルや SO なしで試せる
    .Build()
    .GetRoot();

var duration = root["Game:Duration"];          // "30"。Root の値は文字列
var language = root["UI:Language"] ?? "zh-TW"; // キーがなければ呼び出し側で既定値を指定
```

```mermaid
flowchart LR
    A["メモリ内のコレクション"]:::opt --> B["GetRoot()"]
    B --> C["Game:Duration → 30"]
    B --> D["UI:Language → null"]
    D --> E["呼び出し側で zh-TW を使用"]
    classDef opt stroke-dasharray:6 4
```

### 3. 実行中に ScriptableObject で調整する

**Assets/GameSetting.cs**

```csharp
using UnityEngine;

[CreateAssetMenu(menuName = "Config/GameSetting")]
public sealed class GameSetting : ScriptableObject
{
    [field: SerializeField]                // Unity がバッキングフィールドをシリアライズ
    public int Duration { get; set; } = 60; // 公開 getter／setter でローダーからの書き戻しに対応
}
```

**Assets → Create → Config → GameSetting** でアセットを作成し、`m_Setting` フィールドに割り当てます。

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // 既存の SO へのシリアライズ済みの参照を登録
    .Build();

var setting = loader.Find<GameSetting>();         // Inspector での変更はこの参照に即座に反映される
var duration = loader.GetRoot()["Game:Duration"]; // スナップショットは "60" のまま
```

```mermaid
flowchart LR
    S["GameSetting<br/>60"]:::opt --> B["Build()"]
    B --> R["GetRoot()<br/>Game:Duration = 60"]
    B --> A["Find#lt;GameSetting#gt;()<br/>元のアセット"]:::opt
    A -->|Inspector| T["次回の参照時<br/>Duration = 45"]:::opt
    classDef opt stroke-dasharray:6 4
```

### 4. ファイルで SO の値を上書きし、書き戻しの有無を選ぶ

```csharp
var builder = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting,
        overrideFromMergeValue: true) // 既定ではフラット化後に合成結果を書き戻す。実行中の調整を保つには false を指定
    .With<GameConfig>("Game.toml");

var loader = builder.Build();

var duration = loader.GetRoot()["Game:Duration"]; // "120"
var setting = loader.Find<GameSetting>();         // 元の SO に 120 が書き戻される
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["全ソースの合成結果 · 120"]
    F["② Game.toml · 120"]:::opt --> M
    F -->|同じ型のファイルのみ| C["GameConfig · 120"]:::opt
    M -->|フラット化| R["GetRoot()<br/>Game:Duration = 120"]
    M -->|既定の書き戻し| A["GameSetting · 120"]:::opt
    S -->|書き戻しなし| K["GameSetting · 60"]:::opt
    classDef opt stroke-dasharray:6 4
```

ファイルを取り除いて再度 `Build()` を呼んでも、SO には前回書き戻した 120 が残ります。

### 5. 共通設定に会場別の設定を重ねる

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 共通設定は 120
    .WithBasePath("Venue")        // 以降の相対パスにのみ適用
    .With<GameConfig>("Game.local.json", logActualPath: true) // 診断用に実際のパスをログに出力
    .Build();

var duration = loader.GetRoot()["Game:Duration"]; // 会場別ファイルがなければ 120
```

**Configs/Venue/Game.local.json**

```json
{ "Duration": 75 }
```

```mermaid
flowchart LR
    F["Game.toml<br/>120"]:::opt --> L["Venue/Game.local.json"]:::opt
    L -->|読み込み成功| A["Root、GameConfig · 75"]
    L -->|ファイルなし| B["Root、GameConfig · 120"]
    classDef opt stroke-dasharray:6 4
```

いずれかのファイルを読み込めば `GameConfig` が作成されます。どのファイルにも指定がないプロパティはモデルの既定値を保ちます。

### 6. プロバイダーの優先順位を変える

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "90"
};

var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting)
    .With<GameConfig>("Game.toml")
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // 最後に登録した 90 が優先される
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "90" は全ソースの合成結果
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120 はファイルだけの値
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["全ソースの合成結果 · 90"]
    F["② Game.toml · 120"]:::opt --> M
    P["③ Provider · 90"]:::opt --> M
    F -->|ファイルのみ| C["GameConfig · 120"]:::opt
    M --> R["Root · 90"]
    M -->|既定の書き戻し| A["GameSetting · 90"]:::opt
    classDef opt stroke-dasharray:6 4
```

**登録順だけを変更します。ファイルの値は 120 のままです。**

| 登録順 | Root | GameConfig | GameSetting |
| --- | ---: | ---: | ---: |
| SO → ファイル → プロバイダー | 90 | 120 | 90 |
| プロバイダー → SO → ファイル | 120 | 120 | 120 |
| ファイル → プロバイダー → SO | 60 | 120 | 60 |
| SO → プロバイダー（ファイルなし） | 90 | `null` | 90 |

### 7. 桃園会場のタイムアタック · 得点 2 倍、操作の切り替え、現場でのデバッグ

**週末の得点 2 倍イベント中に、体の動きを検知するカメラが故障しました。** スタッフがボタン操作に切り替えても、プレイヤーは引き続き 2 倍の得点を獲得できます。エンジニアは起動時に引数を指定して、その回だけ入力状態を表示できます。再ビルドは不要です。

例 5 の会場別設定を使います。この例では起動時に `Build()` を呼ぶため、ファイル名を変更したらアプリを再起動します。

| タイミング | 現場での操作（ファイルは `Configs/Venue/` 内） | 起動後 |
| --- | --- | --- |
| 通常時 | `Camera.toml`（`DeviceIndex = 0`）を置く | 体感操作、75 秒、通常得点 |
| イベント開始 | `_Game.event.toml` を `Game.event.toml` に変更 | 体感操作、45 秒、得点 2 倍 |
| カメラ故障 | `Camera.toml` を `_Camera.toml` に変更 | ボタン操作、45 秒、得点 2 倍 |
| ボタンの動作確認 | `Game.exe --Debug:ShowInput=true` | 今回の起動時だけ入力状態を表示 |
| イベント終了 | イベント用ファイルを `_Game.event.toml` に戻す | ボタン操作、75 秒、通常得点 |

**Game.event.toml**　`Duration` をコメントアウトすれば、桃園会場の 75 秒はそのままで、得点だけが 2 倍になります。

```toml
Duration = 45
ScoreMultiplier = 2
```

**登録側**　例 1 の `GameConfig` を拡張し、`CameraConfig` を追加します。一度だけ入力状態を表示するには[コマンドライン拡張](#オプションの拡張機能)をインストールします。

```csharp
public sealed class GameConfig
{
    public int Duration { get; set; } = 100;
    public int ScoreMultiplier { get; set; } = 1;
}

public sealed class CameraConfig { public int DeviceIndex { get; set; } }
```

```csharp
var venues = new ConfigurationBuilder() // 既存の IConfiguration も利用可能
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Camera:DeviceIndex"] = "1",
        ["Venues:Taoyuan:Debug:ShowInput"] = "false"
    }).Build();

var debugArgs = System.Array.FindAll(System.Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Debug:ShowInput=", System.StringComparison.Ordinal));

var loader = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddConfiguration(venues.GetSection("Venues:Taoyuan")))
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false) // SO の元の値を保持
    .With<GameConfig>("Game.toml")       // 共通設定は 120 秒
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json") // 桃園会場は 75 秒
    .With<GameConfig>("Game.event.toml") // イベント中は 45 秒、得点 2 倍
    .With<CameraConfig>("Camera.toml")   // ファイルがなければボタン操作に切り替える
    .WithConfigurationBuilder(b => b.AddCommandLine(debugArgs))
    .Build();
```

**利用側**　入力処理、診断表示、得点計算はアプリ側で実装します。

```csharp
var root = loader.GetRoot();
if (loader.Find<CameraConfig>() is { } camera) InitializeCamera(camera);
else InitializeButtons();

if (root["Debug:ShowInput"] == "true") ShowInputOverlay();
var seconds = int.Parse(root["Game:Duration"] ?? "60");
var multiplier = int.Parse(root["Game:ScoreMultiplier"] ?? "1");
StartChallenge(seconds, multiplier);
```

**イベント中にボタン操作に切り替え、入力状態を表示した場合**

```mermaid
flowchart TB
    L["Game.local.json · 75 秒"]:::opt --> E["Game.event.toml<br/>45 秒 · 得点 2 倍"]:::opt
    V["桃園会場のサブツリー<br/>カメラ番号 1 · 診断オフ"]:::opt --> R["GetRoot()<br/>45 秒 · 得点 2 倍<br/>カメラ番号 1 · 診断オン"]
    E --> R
    D["--Debug:ShowInput=true"]:::opt --> R
    C["Camera.toml なし"]:::opt --> N["Find#lt;CameraConfig#gt;() = null"]
    N --> B["ボタン操作に切り替え"]
    R --> G["45 秒 · 得点 2 倍"]
    R --> O["入力状態を表示"]
    classDef opt stroke-dasharray:6 4
```

`Camera.toml` がなくても、Root には会場の既定のカメラ番号 `1` が残ります。体感操作を有効にするかどうかは `Find<CameraConfig>()` で判定します。`DeviceIndex` だけをコメントアウトしても、インスタンスは作成されます。**カメラの修理後は、ファイル名を `Camera.toml` に戻してアプリを再起動します。**

## 主な機能

### ソースごとの上書き単位

3 種類のソースはどれも省略でき、繰り返し登録したり、種類を混ぜて登録したりできます。`Build()` は登録順に合成し、結果をフラット化して読み取り専用の Root を作ります。

| ソース | 1 回の登録内容 | 上書き単位 |
| --- | --- | --- |
| **IConfiguration** | `WithConfigurationBuilder` でプロバイダー群を登録 | グループ内では完全なキーごとに上書きし、グループ間ではサブツリーごとに合成 |
| **Config** | 外部の TOML／JSON ファイル 1 個 | Root はセクションごとに合成。`Find<TConfig>()` は同じ型のファイルだけを合成 |
| **Setting** | 割り当て済みの SO アセット 1 個 | 公開 getter／setter を持つプロパティごとに既定値も含めて合成 |

同じ型の SO でも、書き戻しの有無は個別に設定できます。`Find<GameSetting>()` は最後に登録したインスタンスを返します。

## 上書きルール

全ソースの合成でもファイルだけの合成でも、キーの大文字と小文字は区別しません。

| プロパティ | 先に登録 | 後から登録 | 結果 |
| --- | --- | --- | --- |
| 省略 | `60` | `# Duration = 120` | `60` |
| オブジェクト／辞書（再帰的に合成） | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| 配列／リスト | `[1, 2, 3]` | `[8]` | `[8]` |
| コレクションを空にする | 要素のあるコレクション | `[]` または `{}` | 空のコレクション |
| null 許容値 | `"abc"` | JSON `null` | `null` |

既存の TOML テーブルを維持するには、上書きする側の見出しも含めてコメントアウトします。空の `[Spawn]` テーブルを残すと、そのサブツリーがクリアされます。

## UniversalCustomConfigRoot

`With<T>(path)` は既定で各プラットフォームの `Configs/` を基準に相対パスを解決します。

| プラットフォーム | 既定のディレクトリ |
| --- | --- |
| Unity Editor | `Assets/` と同じ階層の `Configs/` |
| Windows / Linux | 実行ファイルと同じ階層の `Configs/` |
| macOS | `.app` と同じ階層の `Configs/` |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`WithBasePath("Venue")` 以降の相対パスは `Configs/Venue/` が基準になります。個別に `Configs/` から直接読み込むには `WithUniversalCustomConfigRoot<T>(path)` を使います。

## インストール

### 必須の依存パッケージ

- `Microsoft.Extensions.Configuration` · プロバイダーとスナップショット
- `Tomlyn` · TOML の解析
- `Newtonsoft.Json` · JSON の解析、設定の合成、書き戻し

以下のどちらかを選びます。どちらも UPM が Git から [HyPack.ConfigLoader v1.0.0](https://github.com/uhbgvfre/HyPack.ConfigLoader/tree/v1.0.0) を、Unity 公式レジストリから `Newtonsoft.Json` を取得します。同じ DLL を複数の経路から導入しないでください。

### Git URL + NuGetForUnity

1. **Unity Package Manager → Install package from Git URL** から [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity) をインストールします。

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. NuGetForUnity で `Microsoft.Extensions.Configuration` と `Tomlyn` をインストールします。

3. もう一度 **Install package from Git URL** を選び、HyPack.ConfigLoader をインストールします。

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git#v1.0.0
   ```

### UPM manifest + UnityNuGet

プロジェクトの `Packages/manifest.json` に、既存の設定を残したまま以下の項目を追加します。`org.nuget` の依存パッケージは [OpenUPM](https://openupm.com/nuget/) から取得します。本パッケージを埋め込み済みの場合は `com.hypack.configloader` を省略します。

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

利用側に `.asmdef` がある場合は、`HyPack.ConfigLoader` への参照を追加します。

## オプションの拡張機能

- **Binder（推奨）**　`Microsoft.Extensions.Configuration.Binder` を使うと、Root から型を指定して値を取得したり、オブジェクトを作成したり、`Bind()` で既存のインスタンスに値を設定したりできます。
- **コマンドライン**　`Microsoft.Extensions.Configuration.CommandLine` を使えば、`Game.exe --Game:Duration=45` のように今回の起動だけ設定を上書きできます。
- **環境変数**　`Microsoft.Extensions.Configuration.EnvironmentVariables` で `HYPACK_Game__Duration=90` などの環境変数を読み取れます。

`GetRoot()`、`Find<T>()`、SO への書き戻しには Binder は不要です。

UnityNuGet を使う場合は、以下から必要な項目だけを `dependencies` に追加します。

```json
{
  "org.nuget.microsoft.extensions.configuration.binder": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.commandline": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.environmentvariables": "11.0.1"
}
```

**併用例**　例 1 の `Game.toml` を使い、スクリプトの先頭に `using System;` と `using Microsoft.Extensions.Configuration;` を追加します。

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // Unity の起動引数を除外

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // HYPACK_Game__Duration=90
        .AddCommandLine(gameArgs))          // 45
    .Build();

var root = loader.GetRoot();
var duration = root.GetValue<int>("Game:Duration");           // 45。コマンドライン指定がなければ 90
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 合成結果は 45
var fileConfig = loader.Find<GameConfig>();                   // ファイルの値は 120。ファイルがなければ null
```

<details>
<summary>NuGetForUnity のみ · 古い Unity Editor で Binder の導入後にコンパイルが失敗する場合</summary>

Binder のソースジェネレーターが原因で、その機能を使わない場合は、`RoslynAnalyzer` ラベルの付いた Binder の DLL を選択します。**Inspector → Asset Labels** で `NuGetForUnity` はチェックしたまま `RoslynAnalyzer` のチェックを外し、再コンパイルします。

![Binder DLL の Asset Labels](Documentation~/images/binder-roslyn-analyzer.png)

</details>

## MIT ライセンス

本パッケージは [MIT ライセンス](LICENSE.md) で提供されています。
