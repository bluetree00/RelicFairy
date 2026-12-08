
<h1 align="center">RelicFairy</h1>

<h3 align="center">Dark Fantasy Roguelike Action RPG</h3>

<p align="center">
  전투 · 탐험 · 룬 조합 · 무기 진화 · 반복 성장
</p>

<p align="center">
  <a href="https://store.steampowered.com/app/4488270/">
    <img src="https://img.shields.io/badge/Steam-Released-171A21?style=for-the-badge&logo=steam"/>
  </a>
  <img src="https://img.shields.io/badge/Unity-6000.3.10f1-000000?style=for-the-badge&logo=unity"/>
  <img src="https://img.shields.io/badge/C%23-239120?style=for-the-badge"/>
  <img src="https://img.shields.io/badge/Platform-Windows-0078D4?style=for-the-badge"/>
</p>

<p align="center">
  <a href="https://store.steampowered.com/app/4488270/">Steam Store</a>
  ·
  <a href="#game-design">Game Design</a>
  ·
  <a href="#architecture">Architecture</a>
  ·
  <a href="#technical-challenges">Technical Challenges</a>
</p>

---

## Project Overview

**RelicFairy**는 다크 판타지 세계관을 기반으로 한
싱글 플레이 로그라이크 액션 RPG입니다.

플레이어는 전투와 탐험을 통해 룬과 성장 자원을 획득하고,
룬 보드에 능력을 조합하며 자신만의 전투 빌드를 구성합니다.

무기의 강화와 진화, 서약을 통한 성장, 다양한 방과 보스 패턴을
중심으로 매 플레이마다 새로운 전투 경험을 제공하는 것을 목표로 합니다.

기획부터 게임 시스템 개발, 콘텐츠 제작, 밸런싱,
테스트 및 Steam 정식 출시까지 진행한 프로젝트입니다.

| 항목 | 내용 |
| :--- | :--- |
| Title | RelicFairy |
| Genre | Dark Fantasy / Roguelike / Action RPG |
| Platform | PC · Windows |
| Engine | Unity 6 (6000.3.10f1) |
| Language | C# |
| Game Mode | Single Player |
| Development | 2025.06 ~ |
| Status | Steam Released |
| Developer | Bluetree Games |
| Publisher | Bluetree Games |
| Localization | Korean / English |

[Steam 상점 바로가기](https://store.steampowered.com/app/4488270/)

---

## Table of Contents

- [Game Design](#game-design)
- [Gameplay Loop](#gameplay-loop)
- [Tech Stack](#tech-stack)
- [Architecture](#architecture)
- [Combat System](#combat-system)
- [Monster & Boss AI](#monster--boss-ai)
- [Procedural Stage Generation](#procedural-stage-generation)
- [Progression System](#progression-system)
- [Save & Load](#save--load)
- [UI Architecture](#ui-architecture)
- [Resource Management](#resource-management)
- [Technical Challenges](#technical-challenges)
- [Development & QA](#development--qa)
- [AI-Assisted Development](#ai-assisted-development)
- [Project Structure](#project-structure)
- [Release](#release)

---

## Game Design

### Design Pillars

RelicFairy의 핵심 기획은 전투의 조작감,
선택에 따른 성장, 반복 플레이의 다양성입니다.

| 핵심 기획 | 설계 방향 |
| :--- | :--- |
| Action Combat | 공격, 회피, 스킬을 중심으로 한 실시간 전투 |
| Build Diversity | 룬 배치와 능력 조합을 통한 빌드 구성 |
| Weapon Progression | 무기 강화 및 분기형 진화 |
| Risk & Reward | 방 선택에 따른 위험과 보상 |
| Boss Encounter | 패턴 학습과 공격 기회 판단 |
| Replayability | 절차적 스테이지 및 성장 선택 |
| Meta Progression | 반복 플레이를 통한 장기 성장 |

### Combat Design

- 실시간 공격 및 회피
- 무기별 공격 모션과 스킬
- 무기 교체를 활용한 전투
- 보스의 공격 예고 및 패턴 대응
- 공격 가능 구간과 회피 타이밍 판단

### Build Design

성장은 단순한 공격력 증가에 국한되지 않습니다.

룬의 형태, 배치 공간, 능력 효과, 무기 진화 방향을
고려하여 플레이어가 직접 성장 방향을 결정합니다.

- 룬 획득 및 선택
- 그리드 기반 룬 배치
- 배치된 룬의 효과 활성화
- 무기 강화 및 진화
- 서약과 장기 성장 시스템

### Stage Design

4개의 챕터를 중심으로 전투와 성장,
보스 공략이 연결되는 구조를 구성합니다.

| Room Type | 역할 |
| :--- | :--- |
| Normal | 일반 전투 |
| Elite | 고난도 전투 및 보상 |
| Shop | 아이템 및 성장 자원 구매 |
| Event | 선택 기반 이벤트 |
| Crucible | 무기 강화 및 진화 |
| Refinery | 룬 획득 및 정비 |
| Rest | 휴식 및 성장 |
| MidBoss | 중간 보스 전투 |
| PreBoss | 보스 전투 준비 |
| Boss | 챕터 보스 전투 |

---

## Gameplay Loop

```mermaid
flowchart TD
    A["Lobby"] --> B["Base Camp"]
    B --> C["캐릭터 및 무기 준비"]
    C --> D["Run Start"]
    D --> E["방 진입"]
    E --> F{"방 유형"}
    F --> G["전투"]
    F --> H["상점 / 이벤트"]
    F --> I["재련소 / 정제소 / 쉼터"]
    G --> J["보상 획득"]
    H --> K["성장 및 빌드 구성"]
    I --> K
    J --> K
    K --> L{"다음 진행"}
    L -->|다음 방| E
    L -->|보스| M["Boss Battle"]
    M --> N{"전투 결과"}
    N -->|다음 챕터| E
    N -->|최종 클리어| O["Run Result"]
    N -->|사망| O
    G -->|사망| O
    O --> P["장기 성장"]
    P --> B
```

게임 진행은 Run 단위로 관리하며,
전투 중 획득한 성장 요소와 장기 성장 요소를 구분합니다.

---

## Tech Stack

| Category | Technology |
| :--- | :--- |
| Engine | Unity 6 |
| Language | C# |
| Rendering | Universal Render Pipeline |
| Input | Unity Input System 1.18.0 |
| Resource | Addressables 2.9.0 |
| Async | UniTask |
| Camera | Cinemachine 2.10.5 |
| Navigation | Unity AI Navigation |
| Animation | Animator / Animation Event |
| Data | ScriptableObject / CSV / JSON |
| UI | uGUI / TextMeshPro |
| Platform SDK | Steamworks.NET |
| Version Control | Git / GitHub |
| Development Tools | Claude Code / Unity MCP |

### Project Configuration

- [Unity Version](ProjectSettings/ProjectVersion.txt)
- [Package Manifest](Packages/manifest.json)

---

## Architecture

### System Overview

프로젝트는 애플리케이션 공통 서비스와
Run 단위 게임플레이 상태를 구분하여 관리합니다.

```mermaid
flowchart TD
    A["AppBootstrapper"] --> B["Managers"]
    A --> C["SteamManager"]
    A --> D["UIRootBootstrapper"]

    B --> E["Input / Sound / UI"]
    B --> F["Addressables / Object Pool"]
    B --> G["Data Managers"]

    H["GameRunBootstrapper"] --> I["GameRunSession"]
    H --> J["RunFlowController"]

    J --> K["RunSequencer"]
    J --> L["Room Build / Transition"]

    I --> M["PlayerRunState"]
    I --> N["RunItemInventory"]

    M --> O["Combat / Weapon"]
    N --> P["Rune / Item Effects"]

    G -.-> O
    G -.-> P
    F -.-> L
    F -.-> O
```

> 구조도는 주요 시스템의 책임과 협력 관계를
> 요약한 것으로 전체 클래스 의존성 그래프는 아닙니다.

### Application Lifecycle

애플리케이션 시작에 필요한 초기화 작업과
게임 Run 진입에 필요한 초기화 작업을 분리합니다.

| Component | Responsibility |
| :--- | :--- |
| AppBootstrapper | 애플리케이션 초기화 |
| GameRunBootstrapper | 게임 Run 초기화 |
| UIRootBootstrapper | UI 루트 초기화 |
| HudBootstrapper | HUD 초기화 |
| SteamManager | Steam API 생명주기 |
| GameRunSession | Run 단위 상태 관리 |

[Bootstrapper Source](Assets/RelicFairy/Systems/Bootstrapper/Scripts/)

### Managers & Service Locator

`Managers`를 공통 서비스 접근 지점으로 사용합니다.

각 매니저는 입력, 리소스, 사운드, UI, 데이터 등
개별 시스템의 책임을 담당합니다.

```text
Managers
├── Core Services
│   ├── InputManager
│   ├── SoundManager
│   └── UIManager
│
├── Resource Services
│   ├── AddressableManager
│   ├── ObjectPoolerManager
│   └── AnimationResourceManager
│
├── Character Services
│   ├── PlayerManager
│   ├── CharacterDataManager
│   └── MonsterDataManager
│
└── Data Services
    ├── MapDataManager
    ├── ItemDataManager
    ├── RuneDataManager
    ├── ChapterDataManager
    ├── RunStructureDataManager
    ├── ShopDataManager
    └── QuestManager
```

- 공통 서비스 접근 방식 통일
- 시스템별 책임 분리
- 앱 단위 서비스와 Run 상태 구분
- 서비스 초기화 및 리소스 관리

**Source:** [Managers.cs](Assets/RelicFairy/Systems/Managers/Scripts/Managers.cs)

### Data-Driven Architecture

설정 데이터와 실행 중 변경되는 상태를 구분합니다.

```mermaid
flowchart LR
    A["ScriptableObject / CSV"] --> B["Data Manager"]
    B --> C["Runtime Data"]
    C --> D["Gameplay System"]
    D --> E["Runtime State"]
    E --> F["UI / Save"]
```

ScriptableObject는 무기, 패턴, 콘텐츠 등의
설정 데이터를 정의하는 데 사용합니다.

전투 중 변경되는 수치와 상태는
런타임 객체에서 관리하여 공유 데이터의 변경을 방지합니다.

---

## Combat System

### Layered Finite State Machine

플레이어의 이동 상태와 행동 상태를
독립적인 상태 계층으로 분리합니다.

```mermaid
flowchart TD
    A["PlayerController"] --> B["Locomotion FSM"]
    A --> C["Action FSM"]

    B --> D["Idle"]
    B --> E["Move"]
    B --> F["Air"]
    B --> G["Dodge"]

    C --> H["Attack"]
    C --> I["Skill"]
    C --> J["Action State"]
```

이동과 공격 상태를 하나의 FSM에 모두 포함할 경우
상태 조합에 따라 관리해야 할 상태가 증가합니다.

이를 완화하기 위해 이동과 행동의 책임을 분리하고,
상태별 진입, 실행, 종료 로직을 관리합니다.

- 제네릭 상태 머신
- 이동 및 행동 계층 분리
- 상태별 전환 조건 관리
- 애니메이션 및 전투 로직 연계

**Source**

- [PlayerController.cs](Assets/RelicFairy/Characters/Player/Scripts/PlayerController.cs)
- [Layer FSM](Assets/RelicFairy/Shared/Characters/PlayerState/LayerFSM/)
- [LayerStateMachine](Assets/RelicFairy/Shared/Characters/PlayerState/LayerFSM/ILayerStateChanger.cs)

### Input Buffer

공격 및 스킬 실행 중 입력을 즉시 처리할 수 없는 경우,
일정 시간 동안 입력을 보관하고 소비할 수 있도록 구성합니다.

```mermaid
flowchart LR
    A["Player Input"] --> B["InputBuffer.Push"]
    B --> C["만료 입력 제거"]
    C --> D["중복 입력 검사"]
    D --> E["용량 및 우선순위 검사"]
    E --> F["Command Buffer"]
    F --> G["상태별 입력 소비"]
```

| Parameter | Default |
| :--- | :--- |
| Capacity | 16 |
| Buffer Window | 0.18 sec |
| Dedupe Window | 0.04 sec |
| Clock | UnscaledClock |

입력 버퍼는 배열 기반 링 버퍼를 사용합니다.

- 입력 유효시간 관리
- 연속 중복 입력 억제
- 회피 및 스킬 우선순위 설정
- 버퍼 포화 시 낮은 우선순위 입력 제거
- 입력 삽입 및 소비 이벤트 제공
- 디버깅을 위한 내부 상태 조회

**Source:** [InputBuffer.cs](Assets/RelicFairy/Shared/Characters/Input/InputBuffer.cs)

### Weapon System

무기별 데이터와 전투 실행 로직을 분리합니다.

```mermaid
flowchart TD
    A["WeaponSO"] --> B["WeaponData"]
    A --> C["Animation Set"]
    A --> D["Ability Set"]
    A --> E["Weapon Evolution"]

    B --> F["PlayerWeaponManager"]
    F --> G["Weapon Slot 0"]
    F --> H["Weapon Slot 1"]

    C --> I["Combat Execution"]
    D --> I
    F --> I
```

- 듀얼 슬롯 무기 관리
- 무기별 애니메이션 및 공격 데이터
- 무기별 스킬 및 효과 구성
- IWeaponProvider 인터페이스
- 무기 강화 및 진화 데이터 연계

**Source**

- [PlayerWeaponManager.cs](Assets/RelicFairy/Shared/Characters/Weapon/PlayerWeaponManager.cs)
- [WeaponSO.cs](Assets/RelicFairy/Weapon/Scripts/WeaponSO.cs)
- [WeaponData.cs](Assets/RelicFairy/Weapon/Scripts/WeaponData.cs)

---

## Monster & Boss AI

### Data-Driven Boss Pattern

보스별로 패턴 평가 및 실행 로직을 반복 구현하는 대신,
공통 패턴 실행기인 `BossPatternRunner`를 사용합니다.

```mermaid
flowchart TD
    A["BossConfigSO"] --> B["BossPatternRunner"]
    C["BossPatternContext"] --> B
    D["Runtime Conditions"] --> B

    B --> E["Pattern Evaluation"]
    E --> F["Pattern Selection"]
    F --> G["State Transition"]
    G --> H["Pattern Execution"]
    H --> I["Cooldown / Follow-up"]
    I --> E
```

### Pattern Management

- 보스별 패턴 데이터 정의
- 실행 가능 조건 평가
- 거리 및 생존 상태 확인
- 패턴 가중치 관리
- 패턴 반복 및 연계 제어
- 패턴 사이 휴식 시간 관리
- 풀 재사용 시 런타임 상태 초기화

### Dependency Injection

보스 패턴 실행기는 생성자를 통해
생존 여부, 거리 조건, 상태 전환 등의 동작을 전달받습니다.

```csharp
public BossPatternRunner(
    BossConfigSO config,
    BossPatternContext ctx,
    Func<bool> isAlive,
    Func<bool> isInRange,
    Action<IMonsterState> changeState,
    Action<BossPatternSO> onExecuted = null)
```

이를 통해 보스별 상태 판단 및 전환 방식과
공통 패턴 관리 로직의 책임을 분리합니다.

**Source:** [BossPatternRunner.cs](Assets/RelicFairy/Characters/Monster/Monster/Boss/Core/BossPatternRunner.cs)

---

## Procedural Stage Generation

### Run Sequencing

스테이지 진행은 `RunSequencer`와
`RunFlowController`를 중심으로 구성합니다.

| Component | Responsibility |
| :--- | :--- |
| RunSequencer | 출구 및 방 유형 결정 |
| RunPlan | 깊이별 진행 일정 관리 |
| RunFlowController | 방 생성 및 진행 제어 |
| MapBuilder | 맵 구성 |
| GameRunBootstrapper | 방 빌드 및 Run 초기화 |
| RoomWaveController | 전투 웨이브 관리 |
| RoomClearGate | 클리어 및 보상 흐름 |
| ProcRoomGate | 다음 방 진입 |

### Room Lifecycle

```mermaid
flowchart LR
    A["Room Plan"] --> B["Build Room"]
    B --> C["Enter Room"]
    C --> D["Combat / Event"]
    D --> E["Clear & Reward"]
    E --> F["Reveal Exit"]
    F --> G["Next Room"]
    G --> H["Previous Room Despawn"]
```

방을 하나의 고정된 월드에 모두 연결하는 대신,
격리된 방 단위로 생성하고 전환하는 방식을 사용합니다.

- 방 유형 및 템플릿 선택
- 챕터별 진행 구조
- 시드 기반 진행 일정
- 방 진입 및 전환 연출
- 전투 클리어 및 보상 처리
- 이전 방 제거

### Seed-Based Generation

런 시작 시 시드와 구조 설정을 기반으로
진행 일정을 구성합니다.

마스터 시드와 챕터별 시드를 구분하여
이어하기 과정에서 진행 순서가 달라지는 문제에 대응합니다.

구체적인 방 템플릿 선택은 진행 경로의 영향을 받을 수 있으므로
진행 일정과 실제 방 선택을 구분합니다.

**Source**

- [RunSequencer.cs](Assets/RelicFairy/Systems/Stage/MapGen/RunSequencer.cs)
- [RunFlowController.cs](Assets/RelicFairy/Systems/Stage/MapGen/RunFlowController.cs)
- [Map Generation](Assets/RelicFairy/Systems/Stage/MapGen/)

---

## Progression System

### Rune Board

룬의 획득과 실제 능력 적용을 구분합니다.

획득한 룬은 보관함에 저장할 수 있으며,
그리드에 배치된 룬만 능력 효과를 적용합니다.

```mermaid
flowchart TD
    A["Room Reward"] --> B["Rune Selection"]
    B --> C["Staging Inventory"]
    C --> D["Rune Board Placement"]
    D --> E{"배치 여부"}
    E -->|Placed| F["Effect Active"]
    E -->|Staging| G["Effect Inactive"]
    F --> H["Player Build"]
```

### Inventory Architecture

`RunItemInventory`는 배치된 아이템과
임시 보관 중인 아이템을 별도로 관리합니다.

| Collection | Description |
| :--- | :--- |
| PlacedItems | 룬 보드에 배치된 아이템 |
| StagingItems | 미배치 및 재배치 중인 아이템 |
| OnPlacedChanged | 배치 변경 이벤트 |
| OnStagingChanged | 보관함 변경 이벤트 |

배치 변경과 보관함 변경을 별도의 이벤트로 제공하여
능력 효과 갱신과 UI 갱신의 책임을 구분합니다.

**Source:** [RunItemInventory.cs](Assets/RelicFairy/Systems/Stage/RunGame/RunItemInventory.cs)

### Rune Selection

전투 보상으로 제시되는 룬 후보 중
플레이어가 필요한 룬을 선택하도록 구성합니다.

- 3개 후보 기반 선택
- 룬 형태 및 효과 표시
- 현재 룬 보드 미리보기
- 등급별 시각적 피드백
- 선택 중 게임플레이 차단
- Unscaled Time 기반 UI 연출

**Source:** [UI_RuneSelectPopup.cs](Assets/RelicFairy/UI/Popup/UI_RuneSelectPopup.cs)

### Weapon Evolution

무기 진화는 개별 필드를 변경하는 방식이 아니라
진화 대상 `WeaponSO`를 참조하는 구조로 정의합니다.

```mermaid
flowchart TD
    A["Base Weapon"] --> B["Katana"]
    A --> C["Greatsword"]
    A --> D["Bow"]
    A --> E["Crossbow"]

    B --> F["Advanced Weapon"]
    C --> G["Advanced Weapon"]
    D --> H["Advanced Weapon"]
    E --> I["Advanced Weapon"]
```

> 무기 진화 데이터의 분기 구조를 설명하기 위한 개념도입니다.

각 진화 분기는 다음 데이터를 관리합니다.

- 분기 식별자
- 진화 대상 WeaponSO
- 최소 강화 레벨
- 진화 비용

진화 대상 데이터가 외형, 무브셋, 스킬, 스탯 등을
소유하도록 구성하여 개별 필드의 중복 변경을 줄입니다.

**Source:** [WeaponEvolutionSO.cs](Assets/RelicFairy/Weapon/Scripts/WeaponEvolutionSO.cs)

### Vow & Meta Progression

한 번의 Run에서 이루어지는 성장과
반복 플레이에 걸쳐 유지되는 성장을 구분합니다.

- 서약을 통한 성장 선택
- 기억의 제단을 통한 장기 성장
- 룬 보관함 확장
- Run 결과와 다음 플레이의 연결

---

## Save & Load

### Run State Persistence

이어하기 기능은 단순히 플레이어 위치를 복원하는 것이 아니라
게임 진행에 필요한 상태를 관리하는 구조입니다.

주요 관리 대상은 다음과 같습니다.

- 현재 챕터 및 방 진행 상태
- 마스터 시드 및 챕터 시드
- 방 클리어 여부
- 보상 수령 여부
- 플레이어 성장 상태
- 전투 중 저장 제한 상태

### Save Store Abstraction

저장소 접근은 `IRunSaveStore` 인터페이스로 정의합니다.

```csharp
public interface IRunSaveStore
{
    bool HasSave(int slot);
    RunSaveData Load(int slot);
    void Save(int slot, RunSaveData data);
    void Delete(int slot);
}
```

저장 데이터와 저장소 접근 책임을 구분하여
게임 진행 로직에서 저장소 구현에 대한 의존성을 줄입니다.

**Source**

- [IRunSaveStore.cs](Assets/RelicFairy/Systems/Stage/RunGame/Save/IRunSaveStore.cs)
- [RunSaveData.cs](Assets/RelicFairy/Systems/Network/Account/Backend/RunSaveData.cs)
- [RunProgressManager.cs](Assets/RelicFairy/Systems/Network/Account/Backend/RunProgressManager.cs)

---

## UI Architecture

### Provider · Presenter · View

UI는 게임플레이 상태와 화면 표현의 책임을
구분하는 방향으로 구성합니다.

```mermaid
flowchart LR
    A["Gameplay State"] --> B["Data Provider"]
    B --> C["Presenter"]
    C --> D["View"]
    E["User Interaction"] --> D
    D --> C
```

### UI Features

- 플레이어 HUD
- 체력 및 전투 정보
- 무기 및 스킬 정보
- 룬 선택 및 배치
- 상점 및 성장 UI
- Run 결과 화면
- 한국어 및 영어 현지화

UI 갱신에는 C# 이벤트 기반 데이터 전달을 활용하며,
팝업과 게임플레이 입력의 상호작용을 관리합니다.

**Source:** [UI Directory](Assets/RelicFairy/UI/)

---

## Resource Management

### Addressables

리소스 로딩 및 해제는 `AddressableManager`를 중심으로 관리합니다.

- 비동기 에셋 로딩
- 프리팹 인스턴스 생성
- 로딩 핸들 관리
- 에셋과 인스턴스의 해제 방식 구분

```mermaid
flowchart LR
    A["Resource Request"] --> B["AddressableManager"]
    B --> C["Async Load"]
    C --> D["Asset / Instance"]
    D --> E["Gameplay"]
    E --> F["Release / ReleaseInstance"]
```

**Source:** [AddressableManager.cs](Assets/RelicFairy/Systems/Managers/Scripts/AddressableManager.cs)

### Object Pooling

반복적으로 생성되는 게임 오브젝트를
재사용할 수 있도록 풀링 시스템을 구성합니다.

- 반복 생성 및 제거 비용 완화
- 오브젝트 재사용
- 풀 반환 시 상태 초기화
- Addressables 인스턴스 해제 경로 구분

**Source:** [ObjectPoolerManager.cs](Assets/RelicFairy/Systems/Managers/Scripts/ObjectPoolerManager.cs)

### Async Lifecycle

UniTask 기반 비동기 처리와 CancellationToken을 활용하여
리소스 로딩 및 게임 진행 과정의 생명주기를 관리합니다.

- 비동기 리소스 로딩
- 방 생성 및 전환
- UI 연출
- 작업 취소 처리

---

## Technical Challenges

### 01. 입력 손실 및 입력 충돌

**Problem**

공격 애니메이션 실행 중 입력을 즉시 처리하지 못하거나,
여러 입력이 연속으로 발생할 수 있습니다.

**Solution**

- 배열 기반 링 버퍼
- 입력 유효시간 및 중복 억제
- 회피와 스킬의 우선순위 관리
- 버퍼 포화 시 낮은 우선순위 입력 제거

**Result**

상태에 따라 입력을 보관하고 소비할 수 있는
명시적인 입력 처리 구조를 구성했습니다.

[Source Code](Assets/RelicFairy/Shared/Characters/Input/InputBuffer.cs)

### 02. 공유 ScriptableObject 데이터 변경

**Problem**

여러 보스 인스턴스가 공유하는 패턴 SO의 가중치를
실행 중 직접 변경하면 변경된 값이 다른 실행에 영향을 줄 수 있습니다.

**Solution**

공유 데이터는 유지하고,
런타임 가중치 배율을 실행기 내부 Dictionary에서 관리합니다.

```csharp
readonly Dictionary<BossPatternSO, float>
    _weightScales = new();

public float WeightOf(BossPatternSO pattern)
{
    if (pattern == null) return 0f;

    float w = pattern.weight;

    if (_weightScales.TryGetValue(pattern, out float scale))
        w *= scale;

    return Mathf.Max(0f, w);
}
```

**Result**

패턴 설정 데이터와 보스 인스턴스의
런타임 상태를 분리했습니다.

[Source Code](Assets/RelicFairy/Characters/Monster/Monster/Boss/Core/BossPatternRunner.cs)

### 03. 보상 복구 및 중복 지급

**Problem**

방 클리어 후 보상을 획득하지 않은 상태에서 종료하면,
이어하기 과정에서 보상이 사라질 수 있습니다.

반대로 보상을 항상 다시 생성하면
이미 획득한 보상이 중복 지급될 수 있습니다.

**Solution**

- 방 클리어 여부와 보상 수령 여부 분리
- 미수령 보상 상태 저장
- 이어하기 시 저장 상태에 따른 복구

**Result**

방 클리어와 보상 획득을 독립적인 상태로 관리하여
저장 및 복구 과정의 일관성을 고려했습니다.

[Source Code](Assets/RelicFairy/Systems/Stage/MapGen/RunFlowController.cs)

### 04. 이어하기 시 진행 순서 불일치

**Problem**

챕터별로 파생된 시드를 사용하는 상황에서
마스터 시드만으로 진행을 복원하면
이후 방 진행 순서가 달라질 수 있습니다.

**Solution**

마스터 시드와 챕터별 시드를 별도로 관리합니다.

**Result**

이어하기 시 진행 일정의 결정성을 유지할 수 있도록
시드 관리 구조를 구성했습니다.

[Source Code](Assets/RelicFairy/Systems/Stage/MapGen/RunFlowController.cs)

### 05. 반복적인 패턴 후보 할당

**Problem**

보스 패턴 평가 과정에서 후보 리스트를 반복 생성하면
불필요한 관리 힙 할당이 발생할 수 있습니다.

**Solution**

패턴 실행기 내부의 후보 리스트를 재사용합니다.

```csharp
readonly List<BossPatternSO>
    _randomCandidates = new();
```

**Result**

패턴 평가 과정에서 반복적인 리스트 생성을
줄이는 구조를 적용했습니다.

[Source Code](Assets/RelicFairy/Characters/Monster/Monster/Boss/Core/BossPatternRunner.cs)

---

## Development & QA

### Development Workflow

```mermaid
flowchart LR
    A["기획 및 요구사항"] --> B["시스템 설계"]
    B --> C["구현"]
    C --> D["컴파일 검증"]
    D --> E["플레이 테스트"]
    E --> F["문제 분석"]
    F --> G["수정 및 검증"]
    G --> E
    E --> H["Build / Release"]
```

### Editor Debugging Tools

반복적인 플레이 검증과 특정 상황 재현을 위해
Unity Editor 기반 디버깅 도구를 활용합니다.

| Tool | Purpose |
| :--- | :--- |
| BossFightSimEditor | 보스 패턴 시뮬레이션 |
| PlayerLungeProbeEditor | 플레이어 공격 이동 검증 |
| PlayerSkillSweepEditor | 플레이어 스킬 검증 |
| MidBossSeedProbeEditor | 중간 보스 시드 검증 |
| DoorAppearProbeEditor | 방 전환 및 문 연출 검증 |
| Steam1106ProbeEditor | Steam 계정 및 저장 경로 검증 |

**Source**

- [Editor Debug Tools](Assets/RelicFairy/Editor/Debug/)
- [Player Editor Tools](Assets/RelicFairy/Characters/Player/Scripts/Editor/)

### Development Principles

- 시스템별 책임 분리
- 데이터와 런타임 상태 분리
- 이벤트 기반 상태 전달
- 비동기 작업의 취소 처리
- 리소스 생명주기 관리
- 컴파일 및 플레이 테스트 기반 반복 개선

---

## AI-Assisted Development

개발 과정에서 AI 도구를 활용하여
기획 정리, 코드 작성, 리팩터링, 디버깅,
콘텐츠 제작 및 테스트 작업을 보조했습니다.

### Development Environment

- Claude Code
- Unity MCP
- 역할별 AI 에이전트
- 프로젝트 단위 개발 지침
- 컴파일 및 콘솔 검증 규칙

### Workflow

```mermaid
flowchart TD
    A["개발 목표 및 요구사항"] --> B["작업 범위 정의"]
    B --> C["AI-Assisted Implementation"]
    C --> D["Unity Compile"]
    D --> E["Console / Play Test"]
    E --> F{"검증 결과"}
    F -->|수정 필요| C
    F -->|검증 완료| G["Git Commit"]
```

AI를 개발 보조 도구로 활용하며,
기능의 목표와 게임 기획 방향에 맞춰
구현 및 검증을 반복하는 개발 환경을 구성했습니다.

**Reference**

- [Project Development Guidelines](CLAUDE.md)
- [Agent Configuration](.claude/agents/)

---

## Project Structure

```text
Assets/RelicFairy/
│
├── Characters/
│   ├── Player/
│   └── Monster/
│
├── Shared/
│   └── Characters/
│       ├── Input/
│       ├── PlayerState/
│       └── Weapon/
│
├── Systems/
│   ├── Bootstrapper/
│   ├── Managers/
│   ├── Network/
│   └── Stage/
│       ├── GameFlow/
│       ├── MapGen/
│       ├── RunGame/
│       ├── Shop/
│       ├── Stage/
│       ├── StartRoom/
│       └── World/
│
├── Weapon/
├── UI/
├── Editor/
├── Docs/
└── Scenes/
    ├── Build/
    ├── Test/
    └── Shared/
```

---

## Release

### Steam Integration

Steamworks.NET을 활용하여
Steam 플랫폼의 API 생명주기를 관리합니다.

- Steam API 초기화
- Steam Callback 처리
- Steam API 종료
- Steam 계정 기반 저장 경로 연계

**Source:** [SteamManager.cs](Assets/RelicFairy/Systems/Bootstrapper/Scripts/SteamManager.cs)

### Links

| Resource | Link |
| :--- | :--- |
| Steam Store | [RelicFairy](https://store.steampowered.com/app/4488270/) |
| Source Code | [GitHub Repository](https://github.com/bluetree00/RelicFairy) |
| Development History | [Commit History](https://github.com/bluetree00/RelicFairy/commits/main/) |
| Developer | [GitHub Profile](https://github.com/bluetree00) |

---

<p align="center">
  <b>RelicFairy</b><br/>
  Developed by Bluetree Games
</p>
