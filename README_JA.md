# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#インストール) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![English](https://img.shields.io/badge/docs-English-007f83)](README.md) [![繁體中文](https://img.shields.io/badge/docs-%E7%B9%81%E9%AB%94%E4%B8%AD%E6%96%87-d94b4b)](README_TC.md)

[使い方](#使い方) · [主な機能](#主な機能) · [上書きルール](#上書きルール) · [パス](#パス) · [インストール](#インストール) · [環境変数とコマンドライン](#環境変数とコマンドライン) · [Binder 拡張](#binder-拡張) · [MIT ライセンス](#mit-ライセンス)

ConfigLoader を使えば、**1 つの Unity ビルドをさまざまな用途に対応させられます**。設定を重ねて実行時の挙動を調整でき、上書きを個別に外すと前の値に戻せます。

Unity Editor とビルド後のアプリで設定の読み込み手順は共通です。ConfigLoader は **Builder パターン**を採用し、`Microsoft.Extensions.Configuration` に倣って複数の設定ソースを重ねます。

アプリの起動時に ScriptableObject、TOML／JSON ファイル、.NET プロバイダーを組み合わせ、ファイルごとに基準ディレクトリを指定できます。**同じキーは後から登録した値が優先されます。**

### 設定ソース

- **Config**　外部の TOML／JSON ファイルを型付きモデルに対応付けます。
- **Setting**　割り当て済みの ScriptableObject（SO）アセットを使います。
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

| 用途 | API | 取得できる値 |
| --- | --- | --- |
| 安定した値の参照 | `GetRoot()` | 全ソースを合成した読み取り専用のスナップショット。ソースがなければ空 |
| モジュールの有効化・無効化 | `Find<GameConfig>()` | 同じ型のファイルだけを合成した結果。すべて欠けていれば `null` |
| 実行中の調整 | `Find<GameSetting>()` | 元の SO インスタンス。未登録なら `null` |

## 使い方

### 命名規則

型名から末尾の `Config` または `Setting` を除いた名前がセクション名になります。`GameConfig` と `GameSetting` は `Game` セクションを共有し、`Game:Duration` のようなキーを使います。

Config と Setting には、getter と setter がともに公開されたプロパティが 1 つ以上必要です。フィールドは無視されます。`Find<T>()` は型や命名が規則に合わない場合に `ArgumentException` をスローし、有効な型に対応するインスタンスがない場合は `null` を返します。

### 1. TOML を読み込む

**設定モデル**には、引数なしの公開コンストラクターが必要です。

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

**Configs/Game.toml**　手作業で編集するなら、個人的には TOML がおすすめです。

```toml
Duration = 120 # GameConfig からセクションが決まるため [Game] は不要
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

ファイル名を `_Game.toml` や `.Game.toml` に変更すれば、上書きを一時的に無効にしたり、現場スタッフ向けのテンプレートとして残したりできます。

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

**Assets → Create → Config → GameSetting** でアセットを作成し、`m_Setting` に割り当てます。

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // Inspector で割り当てた参照を使用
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
        overrideFromMergeValue: true) // 既定では書き戻す。false なら 60 のまま
    .With<GameConfig>("Game.toml");

var loader = builder.Build(); // 毎回ファイルとその時点の SO の値を読み直す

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

### 7. 複数会場への展開例 · 桃園会場を一時的に英語専用にする

**全会場で同じビルドを使い、現場ではファイル名を変えるだけです。** 普段はテンプレートを `Configs/Venue/_Game.show.toml` として置いておきます。英語限定イベントの前に先頭の `_` を外し、終了後に戻します。**再ビルドは不要で、次のラウンドから反映されます。**

```toml
Languages = ["en-US"] # 通常の言語リストを丸ごと置き換える
Duration = 90         # コメントアウトすればイベント中も桃園会場の 75 秒を維持
```

```mermaid
flowchart TB
    B["各ラウンドの開始時に設定を読み込む"] --> F{"Game.show.toml がある？"}
    F -->|なし| A["通常 · 繁体字中国語、英語、日本語<br/>1 ラウンド 75 秒"]
    F -->|あり| T["Game.show.toml"]:::opt
    T -->|Duration = 90| E["英語のみ<br/>1 ラウンド 90 秒"]
    T -->|Duration をコメントアウト| D["英語のみ<br/>1 ラウンド 75 秒"]
    classDef opt stroke-dasharray:6 4
```

**登録側**　例 5 の共通ファイルと会場別ファイルに加え、任意のイベント用ファイルもあらかじめ登録します。

```csharp
var defaults = new Dictionary<string, string>
{
    ["Game:Languages:0"] = "zh-TW",
    ["Game:Languages:1"] = "en-US",
    ["UI:Captions:Color"] = "white"
};

var venues = new ConfigurationBuilder() // 既存の IConfiguration も利用可能
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Game:Languages:2"] = "ja-JP", // 桃園会場では日本語も追加
        ["Venues:Taoyuan:UI:Captions:Size"] = "36",
        ["Venues:Kaohsiung:UI:Captions:Size"] = "40"
    })
    .Build();

var builder = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b
        .AddInMemoryCollection(defaults)
        .AddConfiguration(venues.GetSection("Venues:Taoyuan"))) // 桃園のサブツリーのみ使用
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false)
    .With<GameConfig>("Game.toml")          // 共通設定は 120 秒
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json")    // 桃園会場は 75 秒
    .With<GameConfig>("Game.show.toml");    // イベント用ファイルは省略可
```

**利用側**　各ラウンドの開始時に `builder.Build()` を呼んで設定を読み直します。ファイルの変更は自動監視されません。

```csharp
var loader = builder.Build(); // このラウンド中は同じスナップショットを使用
var root = loader.GetRoot();
var seconds = loader.Find<GameConfig>()?.Duration;         // イベント中は 90、終了後は 75
var language = root["Game:Languages:0"];                   // イベント中は en-US
var showLanguagePicker = root["Game:Languages:1"] != null; // 言語が 1 つだけなら選択メニューを隠す
var captionSize = root["UI:Captions:Size"];                // 字幕サイズは桃園会場の 36 を維持
```

```mermaid
flowchart TB
    A["共通設定<br/>繁体字中国語、英語 · 白い字幕"]:::opt --> P["桃園会場<br/>繁体字中国語、英語、日本語 · 白い字幕、サイズ 36"]
    V["Venues:Taoyuan<br/>日本語を追加 · 文字サイズ 36"]:::opt --> P
    S["GameSetting · 60"]:::opt --> M["登録順に合成"]
    P --> M
    F["Game.toml · 120"]:::opt --> L["Game.local.json · 75"]:::opt
    L --> T["Game.show.toml<br/>英語のみ · 90"]:::opt
    T -->|言語リストを置換| M
    T -->|同じ型のファイル| C["GameConfig · 90"]:::opt
    S -.->|書き戻しなし| SO["元の SO · 60"]:::opt
    M --> R["Root · 1 ラウンド 90 秒<br/>言語選択なし · 白い字幕、サイズ 36"]
    classDef opt stroke-dasharray:6 4
```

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

## パス

| `PathType` | 基準パス |
| --- | --- |
| `UniversalCustomConfigRoot` | **推奨・既定値**。プラットフォームに応じて `Configs/` を選択 |
| `Absolute` | 指定した絶対パスをそのまま使用 |
| `StreamingAssets` | `Application.streamingAssetsPath`。ファイルを直接読み込める環境で使用 |
| `PersistentData` | `Application.persistentDataPath` |
| `DataPath` | `Application.dataPath`。Android、iOS、WebGL は非対応 |

### 既定のルートディレクトリ

| プラットフォーム | 既定のディレクトリ |
| --- | --- |
| Unity Editor | `Assets/` と同じ階層の `Configs/` |
| Windows / Linux | 実行ファイルと同じ階層の `Configs/` |
| macOS | `.app` と同じ階層の `Configs/` |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`With<T>(path)` は常に相対パスを受け取ります。`PathType.Absolute` には完全修飾パスを、それ以外には相対パスを指定します。ファイルと基準ディレクトリのパスには空文字列や空白だけの文字列は使えません。

`WithBasePath(PathType.StreamingAssets, "Venue")` で基準ディレクトリを `StreamingAssets/Venue/` に設定します。`With<T>(kind, path)` または `WithUniversalCustomConfigRoot<T>(path)` を使えば、ファイル単位でこの設定を無視できます。

## インストール

### 必須の依存パッケージ

- `Microsoft.Extensions.Configuration` · プロバイダーとスナップショット
- `Tomlyn` · TOML の解析
- `Newtonsoft.Json` · JSON の解析、設定の合成、書き戻し

### インストール手順

1. **Unity Package Manager → Install package from Git URL** から [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity) をインストールします。

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. **NuGetForUnity** で `Microsoft.Extensions.Configuration` と `Tomlyn` をインストールします。[環境変数とコマンドライン](#環境変数とコマンドライン)、[Binder 拡張](#binder-拡張) は必要に応じて追加します。

3. Unity Package Manager で次の Git URL から **HyPack.ConfigLoader** をインストールします。`Newtonsoft.Json` は UPM が自動でインストールします。

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git
   ```

利用側に `.asmdef` がある場合は、`HyPack.ConfigLoader` への参照を追加します。

## 環境変数とコマンドライン

**起動時の上書き（任意）**　使いたいプロバイダーを NuGetForUnity でインストールします。どちらも Binder は不要です。

| 用途 | パッケージ | 起動例 |
| --- | --- | --- |
| 端末ごとの既定値 | `Microsoft.Extensions.Configuration.EnvironmentVariables` | `HYPACK_Game__Duration=90` |
| 今回の起動だけ上書き | `Microsoft.Extensions.Configuration.CommandLine` | `Game.exe --Game:Duration=45` |

例 1 の `Game.toml` を使います。スクリプトの先頭に `using System;` と `using Microsoft.Extensions.Configuration;` を追加します。

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // --Game:キー=値 だけを抽出し、Unity の起動引数は除外

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 共通設定は 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // プレフィックスを外し、__ を : に変換
        .AddCommandLine(gameArgs))           // 後から登録したコマンドライン引数が同じキーを上書き
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "45"。コマンドライン指定がなければ "90"
var fileDuration = loader.Find<GameConfig>()?.Duration; // ファイルの値は 120 のまま
```

片方だけ使う場合は、もう一方の登録と関連コードを省略します。

## Binder 拡張

**推奨オプション**　NuGetForUnity で `Microsoft.Extensions.Configuration.Binder` をインストールすると、Root から型を指定して値を取得したり、オブジェクトを作成したり、`Bind()` で既存のインスタンスに値を設定したりできます。`GetRoot()`、`Find<T>()`、SO への書き戻しには Binder は不要です。

例 6 の `loader` で、ファイルの値とプロバイダーによる上書き後の値を比較します。

```csharp
var root = loader.GetRoot();
var fileConfig = loader.Find<GameConfig>();                   // ファイルの値は 120
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 全ソースの合成結果は 90
var mergedDuration = root.GetValue<int>("Game:Duration");     // 整数の 90 を直接取得
```

ファイルがなくても SO やプロバイダーから値を取得できます。**モジュールを有効にするかどうかは `Find<GameConfig>()` で判定してください。**

### トラブルシューティング

**古い Unity Editor で Binder のインストール後にコンパイルが失敗する場合**

Binder のソースジェネレーターが原因で、その機能を使わない場合は無効にできます。

1. **Project** で `Microsoft.Extensions.Configuration.Binder` を検索し、`RoslynAnalyzer` ラベルの付いた DLL を選択します。
2. **Inspector → Asset Labels** で `RoslynAnalyzer` のチェックを外し、`NuGetForUnity` はチェックしたままにします。
3. 再コンパイル後に **Console** を確認します。
4. チームで共有する場合は `.meta` の変更もコミットします。

![Unity Inspector の Asset Labels で RoslynAnalyzer がまだ選択されている状態](Documentation~/images/binder-roslyn-analyzer.png)

## MIT ライセンス

本パッケージは [MIT ライセンス](LICENSE.md) で提供されています。
