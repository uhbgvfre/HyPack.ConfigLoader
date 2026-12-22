# HyPack.ConfigLoader

![](Documentation~/images/config-loader.svg)

[![UPM](https://img.shields.io/github/package-json/v/uhbgvfre/HyPack.ConfigLoader?label=UPM&logo=unity&color=007ec6)](#설치) [![MIT](https://img.shields.io/github/license/uhbgvfre/HyPack.ConfigLoader?color=2ea44f)](LICENSE.md) [![English](https://img.shields.io/badge/docs-English-007f83)](README.md) [![正體中文](https://img.shields.io/badge/docs-%E6%AD%A3%E9%AB%94%E4%B8%AD%E6%96%87-d94b4b)](README_TC.md) [![日本語](https://img.shields.io/badge/docs-%E6%97%A5%E6%9C%AC%E8%AA%9E-8661c5)](README_JA.md)

[사용법](#사용법) · [특징](#특징) · [덮어쓰기 규칙](#덮어쓰기-규칙) · [UniversalCustomConfigRoot](#universalcustomconfigroot) · [설치](#설치) · [선택 확장 기능](#선택-확장-기능) · [MIT 라이선스](#mit-라이선스)

ConfigLoader를 사용하면 **한 번 빌드한 앱을 다양한 환경에서 운영**할 수 있습니다. 여러 단계로 설정을 쌓아 두고 필요한 값만 덮어쓰세요. 해당 설정을 빼면 이전 단계의 값으로 돌아가므로 다시 빌드하지 않고도 앱의 동작을 바꿀 수 있습니다.

`Microsoft.Extensions.Configuration`을 확장해 Unity 에디터와 빌드된 앱에서 같은 방식으로 설정을 불러옵니다.

컴포지션 루트에서 ScriptableObject, TOML/JSON 파일, .NET 공급자를 조합하고 파일마다 기준 디렉터리를 지정할 수 있습니다. **같은 키는 나중에 등록한 값이 우선합니다.**

### 설정 구성 · 세 가지 소스

- **Config** — 외부 TOML/JSON 파일을 C# 모델에 매핑합니다. 파일은 없어도 됩니다.
- **Setting** — 미리 만들어 둔 ScriptableObject(SO) 에셋을 참조합니다.
- **IConfiguration** — .NET 공급자로 메모리 컬렉션, 기존 설정의 하위 트리, XML/INI/JSON, 환경 변수, 명령줄 인수, User Secrets 등을 조합합니다.

```mermaid
flowchart TB
    F["Config<br/>TOML / JSON"]:::opt
    P["IConfiguration<br/>.NET Provider"]:::opt
    S["Setting<br/>ScriptableObject"]:::opt
    M["Build()<br/>등록 순서대로 병합"]:::merge
    C["Find#lt;GameConfig#gt;()<br/>파일 스냅샷"]:::opt
    R["GetRoot()<br/>읽기 전용 IConfiguration 스냅샷"]
    A["Find#lt;GameSetting#gt;()<br/>원본 SO 인스턴스"]:::opt
    F --->|같은 타입의 파일만| C
    F --> M
    P --> M
    S --> M
    M -->|평탄화| R
    M -.->|선택적 반영| A
    S --->|같은 인스턴스| A
    classDef opt stroke-dasharray:6 4
    classDef merge fill:#1e5361,color:#fff,stroke:#1e5361
```

점선 테두리는 선택 사항을, 점선 화살표는 켜고 끌 수 있는 SO 값 반영을 나타냅니다. 세 가지 조회 방식에 따라 값이 다를 수 있습니다.

### 설정 사용 · 목적에 맞는 조회 방식

- **일관된 설정값 읽기** — `GetRoot()`는 모든 소스를 병합한 최종 읽기 전용 스냅샷을 반환합니다. 소스가 없으면 비어 있습니다.
- **모듈 켜기와 끄기** — `Find<GameConfig>()`는 같은 타입으로 등록한 외부 파일만 병합합니다. 파일이 하나도 없으면 `null`을 반환합니다.
- **실시간 조정** — `Find<GameSetting>()`는 원본 SO 인스턴스를 반환합니다. 등록하지 않았으면 `null`을 반환합니다.

## 사용법

### 명명 규칙

타입 이름에서 `Config` 또는 `Setting` 접미사를 뺀 부분이 섹션 이름입니다. `GameConfig`와 `GameSetting`은 `Game` 섹션을 공유하며, 키는 `Game:Duration`과 같은 형태입니다.

Config와 Setting에는 읽기와 쓰기가 모두 가능한 공개 프로퍼티가 하나 이상 있어야 합니다. 필드는 매핑되지 않습니다. `Find<T>()`는 해당 인스턴스가 없으면 `null`을 반환합니다.

### 1. TOML 읽기

**외부 파일용 설정 모델** — 이름은 `Config`로 끝나야 하며 매개변수가 없는 공개 생성자가 필요합니다.

```csharp
public sealed class GameConfig
{
    private const int k_DefaultDuration = 100;
    public int Duration { get; set; } = k_DefaultDuration;
}
```

**설정 읽기** — 파일 상단에 `using HyPack.ConfigLoader;`를 추가합니다.

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 기본 경로는 Configs/Game.toml
    .Build();

var config = loader.Find<GameConfig>(); // 파일이 없으면 null. 기본 모델이 필요하면 ?? new()를 사용합니다.
var moduleEnabled = config != null;     // null이면 해당 모듈의 초기화를 건너뜁니다.
```

**Configs/Game.toml** — 사람이 직접 편집하는 설정에는 TOML을 가장 추천합니다.

```toml
Duration = 120 # GameConfig에서 섹션 이름을 정하므로 [Game]은 생략합니다.
# Duration = 60
```

```mermaid
flowchart TB
    F["Game.toml"]:::opt --> B["Build()"]
    B -->|성공| C["Find#lt;GameConfig#gt;()<br/>Duration = 120"]:::opt
    B -->|파일 없음| N["Find#lt;GameConfig#gt;() = null"]:::opt
    B -->|구문 오류| E["Build()에서 예외 발생"]:::opt
    classDef opt stroke-dasharray:6 4
```

> `Assets/`와 같은 위치에 `Configs/` 폴더를 만듭니다. 외부 설정 파일은 빌드 시 복사되지 않으므로 앱과 별도로 배포하고 갱신할 수 있습니다.

덮어쓰기를 잠시 끄거나 현장 담당자에게 템플릿임을 알리려면 파일 이름을 `_Game.toml` 또는 `.Game.toml`로 바꿉니다.

### 2. 메모리 설정만 사용하기

공급자 예제에서는 파일 상단에 `using Microsoft.Extensions.Configuration;`과 `using System.Collections.Generic;`을 추가합니다.

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "30" // 전체 키를 직접 지정합니다.
};

var root = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // 파일이나 SO 없이 바로 테스트합니다.
    .Build()
    .GetRoot();

var duration = root["Game:Duration"];          // "30". Root는 문자열을 반환합니다.
var language = root["UI:Language"] ?? "zh-TW"; // 키가 없으면 호출 코드에서 기본값을 지정합니다.
```

```mermaid
flowchart LR
    A["메모리 컬렉션"]:::opt --> B["GetRoot()"]
    B --> C["Game:Duration → 30"]
    B --> D["UI:Language → null"]
    D --> E["호출 코드에서 zh-TW 사용"]
    classDef opt stroke-dasharray:6 4
```

### 3. ScriptableObject로 실시간 조정하기

**Assets/GameSetting.cs**

```csharp
using UnityEngine;

[CreateAssetMenu(menuName = "Config/GameSetting")]
public sealed class GameSetting : ScriptableObject
{
    [field: SerializeField]                // Unity 직렬화용
    public int Duration { get; set; } = 60; // 로더가 값을 읽고 쓸 수 있도록 두 접근자를 공개합니다.
}
```

**Assets → Create → Config → GameSetting** 에서 에셋을 만들고 `m_Setting`에 할당합니다.

```csharp
var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting) // 기존 SO에 대한 직렬화된 참조를 등록합니다.
    .Build();

var setting = loader.Find<GameSetting>();         // 인스펙터에서 바꾼 값이 이 인스턴스에 바로 반영됩니다.
var duration = loader.GetRoot()["Game:Duration"]; // 스냅샷은 여전히 "60"입니다.
```

```mermaid
flowchart LR
    S["GameSetting<br/>60"]:::opt --> B["Build()"]
    B --> R["GetRoot()<br/>Game:Duration = 60"]
    B --> A["Find#lt;GameSetting#gt;()<br/>원본 에셋"]:::opt
    A -->|Inspector| T["다음 조회<br/>Duration = 45"]:::opt
    classDef opt stroke-dasharray:6 4
```

### 4. 파일로 SO 값을 덮어쓰고 원본 반영 여부 정하기

```csharp
var builder = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting,
        overrideFromMergeValue: true) // 기본값은 true입니다. 런타임에 조정한 SO 값을 유지하려면 false로 설정합니다.
    .With<GameConfig>("Game.toml");

var loader = builder.Build();

var duration = loader.GetRoot()["Game:Duration"]; // "120"
var setting = loader.Find<GameSetting>();         // 원본 SO에도 120이 반영됩니다.
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["전체 소스 병합 · 120"]
    F["② Game.toml · 120"]:::opt --> M
    F -->|같은 타입의 파일만| C["GameConfig · 120"]:::opt
    M -->|평탄화| R["GetRoot()<br/>Game:Duration = 120"]
    M -->|원본에 반영 · 기본값| A["GameSetting · 120"]:::opt
    S -->|반영 안 함| K["GameSetting · 60"]:::opt
    classDef opt stroke-dasharray:6 4
```

파일을 치우고 다시 `Build()`를 호출해도 원본 SO에 이미 반영된 값은 120으로 유지됩니다.

### 5. 장소별 설정 추가하기

```csharp
var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 공통값 120
    .WithBasePath("Venue")        // 이후에 등록하는 상대 경로에만 적용됩니다.
    .With<GameConfig>("Game.local.json", logActualPath: true) // 실제 경로를 로그에 출력합니다.
    .Build();

var duration = loader.GetRoot()["Game:Duration"]; // 장소별 파일이 없으면 120을 사용합니다.
```

**Configs/Venue/Game.local.json**

```json
{ "Duration": 75 }
```

```mermaid
flowchart LR
    F["Game.toml<br/>120"]:::opt --> L["Venue/Game.local.json"]:::opt
    L -->|성공| A["Root, GameConfig · 75"]
    L -->|파일 없음| B["Root, GameConfig · 120"]
    classDef opt stroke-dasharray:6 4
```

파일을 하나라도 불러오면 `GameConfig`가 생성됩니다. 어느 파일에도 지정하지 않은 프로퍼티는 모델의 기본값을 유지합니다.

### 6. 공급자 우선순위 바꾸기

```csharp
var values = new Dictionary<string, string>
{
    ["Game:Duration"] = "90"
};

var loader = new HyConfigLoaderBuilder()
    .WithScriptableObjectSetting(m_Setting)
    .With<GameConfig>("Game.toml")
    .WithConfigurationBuilder(b => b.AddInMemoryCollection(values)) // 마지막으로 90을 적용합니다.
    .Build();

var duration = loader.GetRoot()["Game:Duration"];      // "90". 모든 소스를 반영합니다.
var fileDuration = loader.Find<GameConfig>()?.Duration; // 120. 외부 파일만 반영합니다.
```

```mermaid
flowchart TB
    S["① GameSetting · 60"]:::opt --> M["전체 소스 병합 · 90"]
    F["② Game.toml · 120"]:::opt --> M
    P["③ Provider · 90"]:::opt --> M
    F -->|파일만 병합| C["GameConfig · 120"]:::opt
    M --> R["Root · 90"]
    M -->|원본에 반영 · 기본값| A["GameSetting · 90"]:::opt
    classDef opt stroke-dasharray:6 4
```

**파일 내용은 그대로 두고 등록 순서만 바꾼 결과입니다.**

| 등록 순서 | Root | GameConfig | GameSetting |
| --- | ---: | ---: | ---: |
| SO → 파일 → 공급자 | 90 | 120 | 90 |
| 공급자 → SO → 파일 | 120 | 120 | 120 |
| 파일 → 공급자 → SO | 60 | 120 | 60 |
| SO → 공급자(파일 없음) | 90 | `null` | 90 |

### 7. 타오위안 행사장의 타임 어택 · 점수 두 배, 장비 고장 대응, 현장 디버깅

**주말 점수 두 배 이벤트 도중 모션 인식 카메라가 고장 났습니다.** 현장 직원은 버튼 조작으로 전환하고, 플레이어는 계속 두 배의 점수를 받습니다. 엔지니어는 한 번만 입력 상태를 화면에 띄워 점검할 수 있습니다. 앱을 다시 빌드할 필요가 없습니다.

5번 예제의 장소별 설정을 사용합니다. 이 앱은 시작할 때 `Build()`를 호출하므로 파일 이름을 바꾼 뒤 앱을 재시작하면 적용됩니다.

| 시점 | 현장 조치(`Configs/Venue/` 폴더) | 실행 결과 |
| --- | --- | --- |
| 평상시 | `Camera.toml` 유지(`DeviceIndex = 0`) | 모션 조작, 75초, 기본 점수 |
| 이벤트 시작 | `_Game.event.toml`을 `Game.event.toml`로 변경 | 모션 조작, 45초, 점수 두 배 |
| 카메라 고장 | `Camera.toml`을 `_Camera.toml`로 변경 | 버튼 조작, 45초, 점수 두 배 |
| 버튼 점검 | `Game.exe --Debug:ShowInput=true` | 이번 실행에만 입력 상태 표시 |
| 이벤트 종료 | 이벤트 파일 이름을 `_Game.event.toml`로 복원 | 버튼 조작, 75초, 기본 점수 |

**Game.event.toml** — `Duration`을 주석 처리하면 타오위안 행사장의 기본 시간인 75초를 유지하면서 점수만 두 배로 올릴 수 있습니다.

```toml
Duration = 45
ScoreMultiplier = 2
```

**설정 구성** — 1번 예제의 `GameConfig`를 확장하고 `CameraConfig`를 추가합니다. 한 번만 디버깅하려면 [명령줄 확장 기능](#선택-확장-기능)을 설치하세요.

```csharp
public sealed class GameConfig
{
    public int Duration { get; set; } = 100;
    public int ScoreMultiplier { get; set; } = 1;
}

public sealed class CameraConfig { public int DeviceIndex { get; set; } }
```

```csharp
var venues = new ConfigurationBuilder() // 기존 IConfiguration을 재사용해도 됩니다.
    .AddInMemoryCollection(new Dictionary<string, string>
    {
        ["Venues:Taoyuan:Camera:DeviceIndex"] = "1",
        ["Venues:Taoyuan:Debug:ShowInput"] = "false"
    }).Build();

var debugArgs = System.Array.FindAll(System.Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Debug:ShowInput=", System.StringComparison.Ordinal));

var loader = new HyConfigLoaderBuilder()
    .WithConfigurationBuilder(b => b.AddConfiguration(venues.GetSection("Venues:Taoyuan")))
    .WithScriptableObjectSetting(m_Setting, overrideFromMergeValue: false) // 원본 SO 값 유지
    .With<GameConfig>("Game.toml")       // 공통 120초
    .WithBasePath("Venue")
    .With<GameConfig>("Game.local.json") // 타오위안 행사장 75초
    .With<GameConfig>("Game.event.toml") // 이벤트 45초, 점수 두 배
    .With<CameraConfig>("Camera.toml")   // 파일이 없으면 버튼으로 전환
    .WithConfigurationBuilder(b => b.AddCommandLine(debugArgs))
    .Build();
```

**설정 사용** — 입력 처리, 진단 표시, 점수 계산은 앱에서 구현합니다.

```csharp
var root = loader.GetRoot();
if (loader.Find<CameraConfig>() is { } camera) InitializeCamera(camera);
else InitializeButtons();

if (root["Debug:ShowInput"] == "true") ShowInputOverlay();
var seconds = int.Parse(root["Game:Duration"] ?? "60");
var multiplier = int.Parse(root["Game:ScoreMultiplier"] ?? "1");
StartChallenge(seconds, multiplier);
```

**이벤트 중 버튼 조작으로 전환하고 입력 상태를 표시한 경우**

```mermaid
flowchart TB
    L["Game.local.json · 75초"]:::opt --> E["Game.event.toml<br/>45초, 점수 두 배"]:::opt
    V["타오위안 설정 하위 트리<br/>카메라 번호 1 · 진단 끔"]:::opt --> R["GetRoot()<br/>45초 · 2배 · 번호 1 · 진단 켬"]
    E --> R
    D["--Debug:ShowInput=true"]:::opt --> R
    C["Camera.toml 없음"]:::opt --> N["Find#lt;CameraConfig#gt;() = null"]
    N --> B["버튼 조작으로 전환"]
    R --> G["45초, 점수 두 배"]
    R --> O["입력 상태 표시"]
    classDef opt stroke-dasharray:6 4
```

파일이 없어도 Root에는 행사장의 기본 카메라 번호 `1`이 남습니다. 따라서 모션 조작을 켤지는 `Find<CameraConfig>()`로 판단합니다. `DeviceIndex`만 주석 처리하면 인스턴스가 여전히 생성됩니다. **카메라를 수리한 뒤에는 파일 이름을 `Camera.toml`로 되돌리고 앱을 재시작하면 됩니다.**

## 특징

### 세 가지 설정 소스와 덮어쓰기 단위

소스는 생략하거나 여러 번 등록할 수 있고, 서로 다른 종류를 번갈아 등록해도 됩니다. `Build()`는 등록 순서대로 설정을 병합한 뒤 평탄화하여 읽기 전용 Root를 만듭니다.

| 소스 | 한 번에 등록하는 항목 | 덮어쓰기 단위 |
| --- | --- | --- |
| **IConfiguration** | `WithConfigurationBuilder`로 등록한 공급자 그룹 | 그룹 안에서는 전체 키 단위로 덮어쓰고 그룹 간에는 하위 트리 단위로 병합 |
| **Config** | 외부 TOML/JSON 파일 하나 | Root는 섹션별로 병합하고 `Find<TConfig>()`는 같은 타입의 파일만 병합 |
| **Setting** | 할당된 SO 에셋 하나 | 기본값을 포함하여 읽고 쓸 수 있는 공개 프로퍼티 단위로 병합 |

같은 타입의 SO도 인스턴스별로 병합 결과를 반영할지 정할 수 있습니다. `Find<GameSetting>()`는 마지막으로 등록한 인스턴스를 반환합니다.

## 덮어쓰기 규칙

전체 소스를 병합할 때와 파일만 병합할 때 모두 키의 대소문자를 구분하지 않습니다.

| 항목 | 먼저 등록한 값 | 나중에 등록한 값 | 결과 |
| --- | --- | --- | --- |
| 생략 | `60` | `# Duration = 120` | `60` |
| 객체/딕셔너리(재귀 병합) | `{A: 1, B: 2}` | `{B: 9}` | `{A: 1, B: 9}` |
| 배열/리스트 | `[1, 2, 3]` | `[8]` | `[8]` |
| 비우기 | 값이 있는 컬렉션 | `[]` 또는 `{}` | 빈 컬렉션 |
| null 허용 값 | `"abc"` | JSON `null` | `null` |

기존 TOML 테이블을 유지하려면 테이블 헤더까지 주석 처리하세요. `[Spawn]` 헤더만 남기면 해당 하위 트리가 비워집니다.

## UniversalCustomConfigRoot

`With<T>(path)`는 기본적으로 플랫폼별 `Configs/` 폴더를 기준으로 경로를 해석합니다.

| 플랫폼 | 기본 디렉터리 |
| --- | --- |
| Unity Editor | `Assets/`와 같은 위치의 `Configs/` |
| Windows / Linux | 실행 파일과 같은 위치의 `Configs/` |
| macOS | `.app`과 같은 위치의 `Configs/` |
| Android / iOS | `Application.persistentDataPath/Configs/` |

`WithBasePath("Venue")`는 이후에 등록하는 상대 경로의 기준을 `Configs/Venue/`로 바꿉니다. 특정 파일만 다시 `Configs/` 기준으로 읽으려면 `WithUniversalCustomConfigRoot<T>(path)`를 사용하세요.

## 설치

### 필수 패키지

- `Microsoft.Extensions.Configuration` · 공급자와 스냅샷
- `Tomlyn` · TOML 파싱
- `Newtonsoft.Json` · JSON 파싱, 설정 병합, 원본 SO에 값 반영

두 가지 방법 중 하나를 선택하세요. 두 방법 모두 UPM이 Git에서 [HyPack.ConfigLoader v1.0.0](https://github.com/uhbgvfre/HyPack.ConfigLoader/tree/v1.0.0)을, Unity 공식 레지스트리에서 `Newtonsoft.Json`을 가져옵니다. 같은 DLL을 두 곳에서 설치하지 마세요.

### Git URL + NuGetForUnity

1. **Unity Package Manager → Install package from Git URL** 메뉴에서 [NuGetForUnity](https://github.com/GlitchEnzo/NuGetForUnity)를 설치합니다.

   ```text
   https://github.com/GlitchEnzo/NuGetForUnity.git?path=/src/NuGetForUnity
   ```

2. NuGetForUnity로 `Microsoft.Extensions.Configuration`과 `Tomlyn`을 설치합니다.

3. 다시 **Install package from Git URL** 메뉴에서 HyPack.ConfigLoader를 설치합니다.

   ```text
   https://github.com/uhbgvfre/HyPack.ConfigLoader.git#v1.0.0
   ```

### UPM manifest + UnityNuGet

프로젝트의 `Packages/manifest.json`에 기존 설정을 유지한 채 아래 항목을 추가합니다. `org.nuget` 패키지는 [OpenUPM](https://openupm.com/nuget/)에서 가져옵니다. 이미 프로젝트에 패키지를 포함한 경우(Embedded) `com.hypack.configloader` 항목을 생략합니다.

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

사용하는 쪽에 `.asmdef`가 있다면 `HyPack.ConfigLoader` 참조를 추가합니다.

## 선택 확장 기능

- **Binder(추천)** — `Microsoft.Extensions.Configuration.Binder`로 Root에서 원하는 타입의 값을 읽거나 객체를 생성할 수 있습니다. `Bind()`로 기존 인스턴스에 값을 채울 수도 있습니다.
- **명령줄** — `Microsoft.Extensions.Configuration.CommandLine`으로 `Game.exe --Game:Duration=45`처럼 이번 실행에만 설정을 덮어씁니다.
- **환경 변수** — `Microsoft.Extensions.Configuration.EnvironmentVariables`로 `HYPACK_Game__Duration=90`과 같은 환경 변수를 읽습니다.

`GetRoot()`, `Find<T>()`, 원본 SO에 값을 반영하는 기능은 Binder 없이도 사용할 수 있습니다.

UnityNuGet을 사용할 때는 아래 항목 중 필요한 것만 `dependencies`에 추가합니다.

```json
{
  "org.nuget.microsoft.extensions.configuration.binder": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.commandline": "11.0.1",
  "org.nuget.microsoft.extensions.configuration.environmentvariables": "11.0.1"
}
```

**통합 예제** — 1번 예제의 `Game.toml`을 사용하고 `using System;`과 `using Microsoft.Extensions.Configuration;`을 추가합니다.

```csharp
var gameArgs = Array.FindAll(Environment.GetCommandLineArgs(),
    arg => arg.StartsWith("--Game:", StringComparison.Ordinal)
        && arg.Contains("=")); // Unity 시작 인수는 제외합니다.

var loader = new HyConfigLoaderBuilder()
    .With<GameConfig>("Game.toml") // 120
    .WithConfigurationBuilder(b => b
        .AddEnvironmentVariables("HYPACK_") // 90
        .AddCommandLine(gameArgs))          // 45
    .Build();

var root = loader.GetRoot();
var duration = root.GetValue<int>("Game:Duration");           // 45. 명령줄 인수를 생략하면 90입니다.
var mergedConfig = root.GetSection("Game").Get<GameConfig>(); // 병합 결과는 45입니다.
var fileConfig = loader.Find<GameConfig>();                   // 파일 값은 120입니다. 파일이 없으면 null입니다.
```

<details>
<summary>NuGetForUnity 전용 · 구버전 Unity 에디터에서 Binder 설치 후 컴파일 오류가 발생하는 경우</summary>

Binder 소스 생성기에서 오류가 발생하고 해당 기능이 필요 없다면 `RoslynAnalyzer` 라벨이 붙은 Binder DLL을 선택합니다. **Inspector → Asset Labels** 에서 `NuGetForUnity`는 그대로 두고 `RoslynAnalyzer`만 선택 해제한 뒤 다시 컴파일합니다.

![Binder의 에셋 라벨](Documentation~/images/binder-roslyn-analyzer.png)

</details>

## MIT 라이선스

이 패키지는 [MIT 라이선스](LICENSE.md)를 따릅니다.
