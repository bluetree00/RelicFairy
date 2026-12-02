using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// 재련소 UI 패널 (Canvas_Popup, Addressable "UI_CruciblePanel").
///
/// 무기 강화 화면(다크 판타지·대장간 톤, ShopUIStyle 재사용). 1600×1000 판(2026-09-20 개편):
///  - 머리줄: 브랜드 · 탭(무기강화/원거리 파츠) · 재화(HUD와 같은 칸) · 나가기
///  - 무대(좌 60%): 모루 위 무기 한 자루 — 단계 방패 · 달굼 빛 · 공격력 · 게이지. 강화하면 망치 → 불꽃 → 판정
///  - 정보(우 35%): 성공률 한 숫자 → 표 5줄 → [강화하기 · 비용] → [진화]
///  - 대사 밴드(하단): 대장장이 초상 · 대사 · 이벤트/위험 배지
///
/// 제물(sacrifice) 메커닉은 제거됨 — 한 무기에 집중하는 강화. 데이터/계산/결정성은 CrucibleRoomController가 권위.
///
/// v3 「한눈에」(10-14)는 이 구운 판을 Bind 때 창 1560×880 · 왼쪽 판(무엇이 좋아지나) · 오른쪽 판(될까 · 얼마)으로 다시 앉힌다 —
/// <c>UI_CruciblePanel.V3.cs</c>. 위 배치(무대 60% · 정보 35% · 대사 밴드)는 굽기 · 코드 빌드가 만드는 바탕이다.
/// </summary>
public sealed partial class UI_CruciblePanel : UI_Popup
{
    public override bool BlocksGameplay => true; // 재련 중 시간정지 + 입력잠금
    public override bool CloseOnEscape  => true; // ESC = 나가기(기존 동작, EscKeyListener 공용 경로)

    // 전체화면 탭형 레이아웃 — 재련소 개편 시안(2026-09-20). 판 크기는 디자인 의뢰서의 1600×1000.
    // 머리줄 74 · 무대/정보 748 · 대사 밴드 108을 빈 띠 없이 쌓는다(무대 60% · 정보 35% · 밴드 11%).
    // 예전 합성본 좌표계(1167×834)는 위쪽 10%가 빈 띠였고, 판에 비해 정보창 글자가 작았다.
    // 창 크기는 UIWindowFitter가 화면에 맞춰 키운다 — 여기 숫자는 그대로 두면 된다.
    private const float MockW = 1600f, MockH = 1000f;

    // 머리줄 — 브랜드 · 탭 2 · 재화 2 · 나가기
    private const float HdrY     = 18f;
    private const float TabY     = 16f,    TabW  = 236f, TabH  = 78f;    // 탭 아트 390×131(2.98) ≈ 236×78(3.03)
    private const float Tab0X    = 342f,   Tab1X = 590f;
    private const float PillY    = 30f,    PillW = 176f, PillH = 50f;
    private const float MatPillX = 1078f,  OrePillX = 1264f;
    private const float ExitX    = 1458f,  ExitY = 30f,  ExitW = 118f, ExitH = 50f;
    private const float ExchangeX = 878f,  ExchangeW = 150f;   // 11-02 Q18 탭(~826)과 재화 칸(1078) 사이

    // 본문
    private const float StageX = 24f,   StageY = 108f, StagePanelW = 960f, StagePanelH = 748f;
    private const float InfoX  = 1008f, InfoY  = 108f, InfoW = 568f,       InfoH = 748f;
    private const float LogX   = 24f,   LogY   = 872f, LogW  = 1552f,      LogH  = 108f;

    // 무대 안쪽(무대 960×748 기준 상대 좌표)
    private const float SlotX   = 330f, SlotY   = 120f, SlotWH = 300f;                 // 강화 무기 바탕 524 정사각
    private const float GlowX   = 270f, GlowY   = 60f,  GlowWH = 420f;                 // 달굼 빛(무기 뒤)
    private const float LvTagX  = 405f, LvTagY  = 92f,  LvTagW = 150f, LvTagH = 113f;  // 강화 표기 266×201
    private const float BadgeX = 196f, BadgeY = 34f,  BadgeW = 89f,  BadgeH = 67f;
    private const float RiskX   = 640f, RiskY   = 128f, RiskW  = 180f, RiskH  = 64f;   // 위험 하락 180×64
    private const float AnvilX  = 367f, AnvilY  = 410f, AnvilW = 226f, AnvilH = 142f;  // 재련소 모루 113×71 ×2
    private const float AtkX    = 230f, AtkY    = 566f, AtkW   = 500f, AtkH   = 52f;   // 공격력 표기칸 1128×111
    private const float GaugeX  = 60f,  GaugeY  = 640f, GaugeW = 840f, GaugeH = 92f;
    // 망치가 닿는 점 = 불꽃이 튀는 점(모루 윗면 가운데). 회전축은 그 오른쪽 205px — 0°가 내려친 자세다.
    private const float StrikeX = 495f, StrikeY = 425f, HammerPivotX = 700f, HammerReach = 205f;
    private const int   MaxTicks = 15;   // 게이지 눈금 수 상한(티어 4 강화 상한)

    private const float Margin   = 28f;
    private const float TopBarH  = 92f;
    private const float InfoColW = 440f;    // 우측 강화정보 컬럼 폭
    private const float ColGap   = 26f;

    // ── 연출 노브 (도파민 레이어; 표시층 전용, 결과/데이터 불변) ──
    private const float PunchScale        = 0.14f;  // 성공 카드 스케일 펀치 진폭
    private const float PunchDur          = 0.22f;
    private const float CountStepDur      = 0.07f;  // 레벨 1단계 카운트 시간(초)
    private const float CountMaxDur       = 0.45f;  // 카운트 총 상한
    private const float FlashDur          = 0.28f;  // 카드 색 플래시 감쇠 시간

    // ── 스테이지 중앙 결과 팝업 (판정을 시선 위에서 크게) ──
    private const float ResultPopDur    = 0.12f;  // 등장(큰 글씨 → 제자리)
    private const float ResultHoldDur   = 0.85f;
    private const float ResultFadeDur   = 0.30f;
    private const float StampTierHold   = 1.20f;  // 도장 아래 「스킬 N단계 · E … · R …」 줄이 있으면 더 머문다(세 줄을 읽는 틈 · 11-02)
    private const float SuccessFontSize = 64f;    // 무기 위 한가운데 도장
    private const float SuccessPopScale = 1.35f;
    private const float RejectFontSize  = 32f;    // 거부(재료 부족 등)는 판정이 아니라 안내
    private const float RejectPopScale  = 1.12f;

    private static readonly Color SuccessFlash  = new(0.28f, 0.72f, 0.34f, 1f);

    private static readonly Color GaugeTrack = new(0.05f, 0.05f, 0.08f, 1f);
    private static readonly Color GaugeFillC = new(0.92f, 0.62f, 0.22f, 1f);
    private static readonly Color CardTargetBg = new(0.20f, 0.16f, 0.09f, 1f);

    // ── 무대 연출(개편 09-20) — 포커스 → 망치 → 임팩트 → 판정. 전부 unscaled(팝업은 시간이 멈춘다) ──
    private const float FocusDur         = 0.10f;  // 정보·대사가 흐려지고 무대가 다가오는 시간
    private const float FocusDim         = 0.38f;  // 포커스 중 정보창·대사 밴드 알파
    private const float FocusVeilAlpha   = 0.90f;
    private const float FocusStageScale  = 1.03f;
    private const float HammerRaiseDur   = 0.10f;  // 치기 전 멈칫(더 들어올림)
    private const float HammerDropDur    = 0.30f;  // 내려치기 — 끝에서 가속
    private const float HammerRecoverDur = 0.15f;
    private const float HammerFadeDur    = 0.25f;
    private const float HammerRaisedDeg  = -65f;   // 0° = 내려친 자세
    private const float HammerWindDeg    = -76f;
    private const float HammerReboundDeg = -14f;
    private const float ImpactPunchPx    = 7f;     // 임팩트 순간 창이 아래로 꺼지는 거리
    private const float ImpactPunchDur   = 0.16f;
    private const float StageFlashDur    = 0.42f;
    private const float AtkCountDur      = 0.52f;  // 공격력 카운트
    private const float SettleDur        = 0.25f;  // 판정 뒤 여운(대사가 읽히는 틈)
    private const float SparkGravity     = 900f;   // 불꽃 낙하(px/s²)
    private const int   StrikeSparks     = 36;
    private const int   JackpotSparks    = 60;
    private const int   SparkPool        = 64;
    private const int   EmberPool        = 24;
    private const float EmberRate        = 8f;     // 초당 불씨 수

    private const string AtkHoldFormat = "공격 {0:1}";
    private const string AtkUpFormat   = "공격 <color=#7AD46E>{0:1}</color>";
    private const string AtkDownFormat = "공격 <color=#FF7A6A>{0:1}</color>";

    private static readonly Color WindowEdge   = new(0.54f, 0.36f, 0.16f, 1f);    // 창 청동 테두리
    private static readonly Color WindowInk    = new(0.06f, 0.043f, 0.035f, 1f);
    private static readonly Color WindowShade  = new(0.04f, 0.03f, 0.02f, 0.62f);
    private static readonly Color StageEdge    = new(0.48f, 0.31f, 0.13f, 1f);
    private static readonly Color StageInk     = new(0.047f, 0.031f, 0.024f, 1f);
    private static readonly Color StageShade   = new(0.03f, 0.02f, 0.016f, 0.22f);
    private static readonly Color TextMuted    = new(0.70f, 0.64f, 0.55f, 1f);
    private static readonly Color RateGold     = new(1f, 0.76f, 0.35f, 1f);
    private static readonly Color LevelGold    = new(1f, 0.89f, 0.63f, 1f);
    private static readonly Color LevelTagFill = new(0.10f, 0.07f, 0.05f, 0.92f);
    private static readonly Color DangerFill   = new(0.42f, 0.14f, 0.16f, 1f);
    private static readonly Color TabIdle      = new(0.72f, 0.68f, 0.62f, 0.55f);
    private static readonly Color BronzeEdge   = new(0.60f, 0.42f, 0.20f, 1f);
    private static readonly Color BronzeFill   = new(0.19f, 0.12f, 0.05f, 1f);
    private static readonly Color BronzeInk    = new(0.96f, 0.86f, 0.68f, 1f);
    private static readonly Color PortraitInk  = new(0.10f, 0.06f, 0.035f, 1f);
    private static readonly Color EventEdge    = new(0.71f, 0.33f, 0.17f, 1f);
    private static readonly Color EventFill    = new(0.24f, 0.08f, 0.035f, 0.85f);
    private static readonly Color EventInk     = new(1f, 0.76f, 0.63f, 1f);
    private static readonly Color RowLine      = new(1f, 0.78f, 0.55f, 0.12f);
    private static readonly Color TickDim      = new(0.70f, 0.62f, 0.52f, 1f);   // 09-25: 0.49 → 0.70(검은 막대 밑에서 안 읽혔다)
    private static readonly Color GhostColor   = new(1f, 0.55f, 0.20f, 0.55f);   // 다음 한 칸 미리보기(맥박)
    private static readonly Color TickLine     = new(1f, 0.78f, 0.55f, 0.18f);
    private static readonly Color MatTint      = new(0.90f, 0.55f, 0.20f, 1f);    // HUD 강화재료 테두리색
    private static readonly Color OreTint      = new(0.35f, 0.70f, 0.95f, 1f);    // HUD 원석 테두리색
    private static readonly Color CostInk      = new(1f, 0.89f, 0.66f, 1f);
    private static readonly Color GlowColor    = new(1f, 0.59f, 0.24f, 0f);
    private static readonly Color LegendGlow   = new(1f, 0.82f, 0.36f, 0f);   // 11-02 전설 승급 — 달굼 빛을 금빛으로
    private static readonly Color LegendArtTint = new(1f, 0.94f, 0.80f, 1f);  //   · 검 그림을 옅은 금빛으로(전설 전용 그림 없이)
    private static readonly Color ForgeGlowColor = new(1f, 0.43f, 0.12f, 0.42f);
    private static readonly Color HeatColor    = new(1f, 0.35f, 0.08f, 0f);
    private static readonly Color EmberColor   = new(1f, 0.59f, 0.24f, 1f);
    private static readonly Color SparkGold    = new(1f, 0.82f, 0.47f, 1f);
    private static readonly Color SparkJackpot = new(1f, 0.88f, 0.55f, 1f);
    private static readonly Color RaysColor    = new(1f, 0.84f, 0.47f, 0f);
    private static readonly Color JackpotInk   = new(1f, 0.91f, 0.63f, 1f);
    // 판정 빛 — 처음엔 0.75~0.85였는데 무대 전체가 한 색으로 덮여 무기·도장이 묻혔다(실측 09-20).
    private static readonly Color StageFlashSuccess = new(1f, 0.80f, 0.43f, 0.60f);
    private static readonly Color HammerWood   = new(0.42f, 0.27f, 0.14f, 1f);
    private static readonly Color HammerEdge   = new(0.17f, 0.18f, 0.21f, 1f);
    private static readonly Color HammerSteel  = new(0.60f, 0.63f, 0.68f, 1f);
    private static readonly Color HammerShine  = new(0.91f, 0.93f, 0.95f, 0.9f);
    // 진화 갈래 성격 — 원색을 피한 두 결: 서늘한 강철빛(빠른 검) · 화로의 잉걸빛(묵직한 검)
    private static readonly Color FastTint  = new(0.62f, 0.80f, 0.95f, 1f);
    private static readonly Color HeavyTint = new(0.95f, 0.62f, 0.32f, 1f);
    private static readonly string[] EvStatNames = { "공격력", "공격 속도", "사거리", "범위" };
    // 고르기 화면 · 카드 바탕은 불투명 — 반투명이면 뒤 무대 글자가 비치고, 고른 카드의 금빛 테두리가 바탕째 물든다(10-01 실측)
    private static readonly Color ChooserVeil = new(0.035f, 0.024f, 0.018f, 1f);
    private static readonly Color CardSolid   = new(0.10f, 0.07f, 0.05f, 1f);

    // 진화 선택 · 연출(10-01 개편)
    private const float EvCardW = 640f, EvCardH = 700f, EvCardY = 128f, EvCardGap = 64f;   // 10-08 시안 02 — 형 · 작동 그림 3컷이 들어가며 높아졌다 · 10-26 머리 그림(230)이 들어가며 700
    private const float EvolveStrikeGap = 0.12f;   // 망치 두 번 사이
    private const float EvolvePopDur    = 0.42f;   // 새 형태가 맺혔다 부푸는 시간
    private const float EvolveStampSize = 60f;

    private static Sprite _vignette;   // 코드로 그린 비네트(한 번 만들어 계속 쓴다)

    private CrucibleRoomController _controller;
    private int _targetSlot = PlayerWeaponManager.Slot0;

    // 헤더
    [SerializeField] private TMP_Text _fuelText;
    [SerializeField] private TMP_Text _oreText;
    [SerializeField] private TMP_Text _dialogText;

    // 슬롯 카드(2)
    private readonly Image[]         _cardBg        = new Image[2];
    private readonly TMP_Text[]      _cardName      = new TMP_Text[2];
    private readonly TMP_Text[]      _cardLevel     = new TMP_Text[2];
    private readonly TMP_Text[]      _cardAtk       = new TMP_Text[2];
    private readonly RectTransform[] _cardGaugeFill = new RectTransform[2];

    // 원거리 파츠 — 완성본 원거리 탭은 4슬롯(활·분열·관통·빈). 슬롯 UI는 레이아웃, 로직은 Phase 3.
    // 파츠 5종 = 5행. 내장형이라 '슬롯'이 아니라 파츠 정의 목록의 인덱스가 곧 행 번호다.
    private const int PartRows = 5;
    private readonly Image[]    _partsSlots = new Image[PartRows];
    private readonly Image[]    _partsFrames = new Image[PartRows];   // 행 테두리(납품 아트 9-slice 사본, InitRuntimeFx)
    private bool _partRowArt;                                          // 행 아트가 입혀졌는가(색 규칙이 갈린다)
    private static Sprite _rowBgSliced, _rowFrameSliced;
    private readonly TMP_Text[] _partsMark  = new TMP_Text[PartRows];

    // 전체화면 탭형 재설계 — 스킨/탭/스테이지 컨테이너
    private CrucibleSkinSO _skin;
    [SerializeField] private RectTransform  _meleeStage, _rangedStage;
    [SerializeField] private TMP_Text       _stageResult;      // 스테이지 중앙 결과 팝업(두 탭 공용)
    private int            _stageResultSeq;   // 연타 시 이전 페이드가 새 결과를 지우지 않게 하는 세대 번호
    private TMP_Text       _stampTier;        // 판정 도장 아래 단계 줄(10-13) — 구운 프리팹에 없어 처음 쓸 때 만든다
    private string         _stampTierNext;    // 다음 도장에 붙일 단계 줄(ShowStageResult가 한 번 쓰고 비운다)
    // 스킬 각인 택1 — 구운 프리팹에 없고 처음 필요할 때 만든다(EnsureEngravePanel).
    private GameObject _engravePanel;
    private TMP_Text   _engraveTitle, _engraveEyebrow;
    private readonly TMP_Text[] _engraveName = new TMP_Text[2], _engraveDesc = new TMP_Text[2], _engraveKind = new TMP_Text[2], _engraveBest = new TMP_Text[2];
    private readonly UI_EngraveDiagram[] _engraveDiagram = new UI_EngraveDiagram[2];   // 11-02 카드 그림
    private readonly RectTransform[] _engraveEdge = new RectTransform[2];
    private readonly List<SkillSO.EngravingDef> _engraveOptions = new();
    private WeaponData _engraveWeapon;
    private SkillSO    _engraveSkill;
    // 형 단련 택1 — 정식판(시안 03)은 UI_CruciblePanel.Form.cs(10-08).
    // 전설 승급 택1 — 진화가 끝난 검이 최대 강화에 닿으면 연다(09-27 복원: 승급 줄이 숨겨져 아무도 닿지 못했다).
    private GameObject _legendPanel;
    private readonly List<GameObject> _legendCards = new();
    // 진화 선택(10-01 개편) — 카드 두 장 · 고른 뒤 확정. 구운 프리팹엔 없고 처음 열 때 _evolvePanel 안에 짓는다.
    private RectTransform _evolveContent;
    private TMP_Text      _evolveTitle, _evolveSub, _evolveConfirmLbl;
    private Button        _evolveConfirm;
    private readonly EvolveCard[] _evolveCards = new EvolveCard[2];
    private int           _evolvePick = -1;

    // 들어올 때 고르기(10-01) — 근거리 무기와 원거리 파츠 중 무엇을 벼릴지 먼저 고른다. 구운 프리팹에 없고 처음 필요할 때 만든다.
    private GameObject _chooser;
    private TMP_Text   _chooserSub;
    private readonly Button[]   _chooseCard  = new Button[2];
    private readonly TMP_Text[] _chooseName  = new TMP_Text[2], _chooseBig   = new TMP_Text[2];
    private readonly TMP_Text[] _chooseLine1 = new TMP_Text[2], _chooseLine2 = new TMP_Text[2];
    private readonly UIThinFrame[] _chooseFrame = new UIThinFrame[2];   // 1px 테 — 할 수 있는 쪽이 금(준비됨) · 후광 없음(10-11)
    private readonly CanvasGroup[] _chooseHint  = new CanvasGroup[2];   // 「눌러서 들어간다」 — 호버 때만
    [SerializeField] private Image          _tabWeaponImg, _tabRangedImg;
    private int            _activeTab;   // 0=무기강화 1=원거리 파츠

    // 근접 집중 카드 — 안전/도박 구간 배지(10-18 재련 개편 뒤 늘 꺼짐) + 진화 마일스톤(실데이터: 레벨/승급)
    [SerializeField] private Image    _zoneBg;
    [SerializeField] private TMP_Text _zoneTag;
    [SerializeField] private TMP_Text _milestoneLabel;

    // 이벤트 배너(HasEvent — Discount/Fever) + 진화 선택 패널(선택 연출)
    [SerializeField] private GameObject _eventBanner;
    [SerializeField] private TMP_Text   _eventBannerText;
    [SerializeField] private GameObject _evolvePanel;
    [SerializeField] private Button     _evolveBtn;

    // 디테일 콘텐츠 — 무기 타입·티어 라인 + "다음 강화 상세"(성공/실패/잭팟) + 정보 잭팟·이벤트효과
    [SerializeField] private TMP_Text _focusTypeText;
    [SerializeField] private TMP_Text _detailSuccess, _detailFail, _detailJackpot;
    [SerializeField] private TMP_Text _dockTypeText;
    [SerializeField] private TMP_Text _eventEffectText;

    // 정보
    [SerializeField] private TMP_Text _successText;
    [SerializeField] private TMP_Text _costText;
    [SerializeField] private TMP_Text _streakText;
    [SerializeField] private TMP_Text _resultText;

    [SerializeField] private Button   _enhanceBtn;
    [SerializeField] private TMP_Text _enhanceLabel;

    // 원거리 무기(슬롯1) 강화 행 — 파츠 슬롯을 여는 유일한 투자 경로.

    // ── 원거리 탭(2차 레이아웃) ──
    [SerializeField] private TMP_Text _slotSummary;
    [SerializeField] private TMP_Text _partKindText;
    [SerializeField] private TMP_Text _partGrowthText;
    [SerializeField] private TMP_Text _partDescText;
    [SerializeField] private TMP_Text _partSynergyText;
    [SerializeField] private TMP_Text _partCostText;
    [SerializeField] private Button   _partEnhanceBtn;
    [SerializeField] private TMP_Text _partEnhanceLabel;

    // 슬롯 카드 내부 — 클릭 없이 조합을 읽으려면 카드가 스스로 내용을 말해야 한다.
    private readonly TMP_Text[] _slotKind = new TMP_Text[PartRows];
    private readonly TMP_Text[] _slotVal  = new TMP_Text[PartRows];
    private readonly TMP_Text[] _slotName = new TMP_Text[PartRows];
    private readonly TMP_Text[] _slotLv   = new TMP_Text[PartRows];
    private readonly RectTransform[] _slotBar = new RectTransform[PartRows];
    // 행마다 강화 버튼을 둔다 — 이 화면의 질문이 "어디에 몰아줄까"라, 비용이 한 번에
    // 하나씩만 보이면(예전의 상세 패널 버튼 1개) 5종 비교가 성립하지 않는다.
    private readonly Button[]   _slotBtn   = new Button[PartRows];
    private readonly TMP_Text[] _slotBtnLbl= new TMP_Text[PartRows];
    [SerializeField] private RectTransform _promoteRow;
    private readonly List<Button> _legendBtns = new();

    private bool _built;
    private bool _closing;
    private bool _animating;   // 연출 재생 중(결과는 이미 확정 — 표시층만 진행 중)
    private static UI_CruciblePanel s_open;

    // 10-30 사용자 「재련되는 검 리소스도 변경 — 무형검부터」 · 「실제 재련하는 리소스도 UI에」 — 모루 위 무기 그림(재련 · 진화 연출이 같은 그림을 쓴다).
    // 예전엔 WeaponSO.icon(HUD 칸 아이콘 — 무형검은 옛 붉은 카드 그림)을 그대로 키워 썼다. HUD 아이콘은 그대로 둔다.
    public const string NamelessArtKey   = "UI/CrucibleWeapon/Nameless";
    public const string KatanaArtKey     = "UI/CrucibleWeapon/Katana";
    public const string GreatswordArtKey = "UI/CrucibleWeapon/Greatsword";
    private static Sprite s_namelessArt, s_katanaArt, s_greatswordArt;
    private static bool s_weaponArtTried;

    /// <summary>재련소 연출 중인가(10-15) — 증강 고르기 창(MeleeAugmentDraftHost)이 망치 · 결과 도장이 끝난 뒤 뜨게 기다린다.</summary>
    public static bool Revealing => s_open != null && s_open._animating;
    private bool _skipAnim;    // 재입력이 들어와 진행 중 연출을 즉시 끝내는 중
    private Action _queued;    // 연출 중 눌린 다음 강화(항상 최신 1개만 유지)

    // ── 개편(09-20) 무대 연출 참조 — 구운 프리팹에 저장되도록 직렬화한다 ──
    [SerializeField] private RectTransform _window;       // 임팩트 펀치·실패 흔들림
    [SerializeField] private RectTransform _stageArea;    // 포커스 확대
    [SerializeField] private Image         _veil;
    [SerializeField] private Image         _heat;         // 도박 구간 가장자리 열기
    [SerializeField] private CanvasGroup   _infoGroup, _bandGroup;   // 포커스 때 흐려지는 쪽
    [SerializeField] private Image         _weaponImg, _weaponGlow, _forgeGlow;
    [SerializeField] private RectTransform _hammer;
    [SerializeField] private CanvasGroup   _hammerGroup;
    [SerializeField] private RectTransform _sparkRoot, _emberRoot;
    [SerializeField] private Image         _stageFlash, _rays;
    [SerializeField] private TMP_Text      _jackpotBanner;
    [SerializeField] private Image         _gaugeFillImg;
    [SerializeField] private Image         _gaugeGhost;   // 다음 한 칸(성공 시 여기까지) — 맥박은 AmbientLoopAsync
    [SerializeField] private TMP_Text[]    _ticks;
    [SerializeField] private TMP_Text      _rateLabel;
    [SerializeField] private TMP_Text[]    _rowLabels;
    [SerializeField] private TMP_Text      _enhanceCost;
    [SerializeField] private TMP_Text      _evolveLabel;
    [SerializeField] private GameObject    _matPill, _orePill;

    // 런타임 전용 — 코드로 그린 스프라이트·입자 풀은 프리팹에 저장할 수 없어 Bind에서 만든다.
    private bool      _fxReady;
    private float     _heatLevel01;     // 무기 달굼 목표(단계/상한)
    private bool      _isLegend;        // 11-02 전설로 승급한 무기 — 그림 금빛 · 달굼 빛 금빛
    private float     _glowShown;       // 화면에 보이는 달굼(목표를 따라 천천히)
    private float     _focus01;
    private int       _hammerGen, _flashGen;
    private Image[]   _sparks, _embers;
    private Vector2[] _sparkPos, _sparkVel, _emberPos, _emberVel;
    private float[]   _sparkLife, _sparkDecay, _emberLife, _emberDecay;
    private int       _sparksAlive, _sparkNext;
    private float     _emberSpawn;

    // ── Lifecycle ───────────────────────────────────────────

    public override void Init()
    {
        base.Init();
        BuildChrome();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();   // 차단 잠금 누수 방지(UI_Popup)
        if (s_open == this) s_open = null;
        if (_controller != null)
        {
            _controller.OnCrucibleChanged -= RefreshAll;
            _controller.NotifyPanelClosed();
        }
        RangedPartsDraft.OnChosen -= OnPartCardChosen;
        MeleeAugmentDraft.Chosen  -= OnAugmentCardChosen;
        WeaponFormService.Granted -= OnFormGranted;
    }

    // ── Public API ──────────────────────────────────────────

    public void Bind(CrucibleRoomController controller)
    {
        s_open = this;
        _controller = controller;
        if (_controller != null)
            _controller.OnCrucibleChanged += RefreshAll;
        // 재련 카드를 고르면 가진 증강 · 파츠 목록과 단계가 바뀐다(10-18 재련 개편)
        RangedPartsDraft.OnChosen -= OnPartCardChosen;
        RangedPartsDraft.OnChosen += OnPartCardChosen;
        MeleeAugmentDraft.Chosen  -= OnAugmentCardChosen;
        MeleeAugmentDraft.Chosen  += OnAugmentCardChosen;
        // 10-30 형은 재련 단계에서 저절로 받는다(사용자 「형 고르기는 잘 보기 힘드니 특정 재련 단계에서 지급」 · 47) — 받는 순간 도장
        WeaponFormService.Granted -= OnFormGranted;
        WeaponFormService.Granted += OnFormGranted;

        InitRuntimeFx();
        LoadWeaponArtAsync().Forget();   // 10-30 모루 위 검 그림 — 처음 한 번 불러 두고 다시 칠한다
        EnsureFormUi();          // 성장 길 · 형 칸(10-08) — 판을 줄여 길 자리를 낸다. 고르기 화면보다 먼저
        ApplyUxChrome();         // 위계 · 가독성 v2(10-11) — 구운 글자 · 판 · 대사 띠를 덮어쓴다(재굽기 없이)
        ApplyV3Layout();         // v3 「한눈에」(10-14) — 창 1560×880 · 왼쪽 판(무엇이 좋아지나) · 오른쪽 판(될까 · 얼마) · 아래 말풍선
        ShopUIStyle.PlaySfx("shop_open");
        _targetSlot = PlayerWeaponManager.Slot0;
        BuildLegendButtons();
        Say(_controller.GetDialogue(CrucibleMood.Event));   // 화로 이벤트가 있으면 그 이야기부터(10-15 · 없으면 평상)
        ShowChooser();           // 근거리 · 원거리 중 무엇을 벼릴지 먼저 — 두 쪽 비용을 한눈에 비교한다
        RefreshAll();
        TryShowEngraveOffer();   // 전 방문에 올라 두고 안 고른 각인이 있으면 먼저 묻는다(선택 화면 위로 뜬다)
    }

    public override void ClosePopupUI()
    {
        if (_closing) return;
        _closing = true;
        ShopUIStyle.PlaySfx("shop_close");
        base.ClosePopupUI();
    }

    // ── 빌드 ────────────────────────────────────────────────

    private void BuildChrome()
    {
        if (_built) return;
        _built = true;
        // 프리팹이 구워져 있으면 <b>짓지 않고 잇기만 한다</b> — 다시 지으면 UI가 두 벌 겹친다.
        if (transform.childCount > 0) { BindBakedHierarchy(); return; }

        _skin = UISkin.Crucible;

        ShopUIStyle.Stretch(GetComponent<RectTransform>());

        var veil = ShopUIStyle.MakeImage(transform, "Veil", ShopUIStyle.Veil, raycast: true);
        ShopUIStyle.Stretch(veil.rectTransform);
        _veil = veil;

        // 도박 구간 열기 — 화면 가장자리가 달아오른다. 비네트 스프라이트는 코드로 그려 Bind에서 얹는다.
        _heat = ShopUIStyle.MakeImage(transform, "Heat", HeatColor);
        ShopUIStyle.Stretch(_heat.rectTransform);

        // 창 — 1600×1000 판. 바깥 Image가 청동 테두리(2px), 안쪽 Backdrop이 배경 아트를 <b>덮어</b> 깐다.
        // 배경 아트(1676×798 = 2.1)를 1.6 판에 그냥 늘리면 마법진이 가로로 눌린다 — 넘치는 좌우는 잘라낸다.
        // 화면 맞춤은 UIWindowFitter가 한다 — 자식이 비율 앵커라 통째로 따라온다.
        var window = ShopUIStyle.MakeImage(transform, "Window", WindowEdge, raycast: true);
        var wrt = window.rectTransform;
        wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0.5f, 0.5f);
        wrt.anchoredPosition = Vector2.zero;
        wrt.sizeDelta = new Vector2(MockW, MockH);
        window.gameObject.AddComponent<UIWindowFitter>().Configure(maxScale: UIWindowFitter.ContentScreen);
        _window = wrt;
        var w = window.transform;

        var backdrop = ShopUIStyle.MakeImage(w, "Backdrop", WindowInk);
        ShopUIStyle.Stretch(backdrop.rectTransform, 2f);
        backdrop.gameObject.AddComponent<RectMask2D>();
        MakeCoverArt(backdrop.transform, "Art", _skin?.background);
        var shade = ShopUIStyle.MakeImage(backdrop.transform, "Shade", WindowShade);
        ShopUIStyle.Stretch(shade.rectTransform);

        BuildTopBar(w);
        BuildStages(w);
        BuildInfoColumn(w);
        BuildActionsColumn(w);
        BuildDialogueBand(w);
        BuildCornerDiamonds(w);
        BuildEvolvePanel(w);   // 선택 연출 오버레이(최상단, 기본 비활성)

        // 승급행은 폐기 예정이나 BuildLegendButtons가 non-null을 요구 → 숨긴 컨테이너만 유지.
        var promo = ShopUIStyle.MakeRect(w, "PromoteRow", typeof(HorizontalLayoutGroup));
        _promoteRow = (RectTransform)promo.transform;
        _promoteRow.gameObject.SetActive(false);

        SelectTab(0);
    }

    /// <summary>
    /// 구워진 프리팹을 잇는다 — <b>계층·좌표·아트는 프리팹이 갖고, 코드는 배선만 한다.</b>
    ///
    /// <para>파츠 행 배열들은 <c>readonly</c>라 직렬화되지 않는다(Unity는 readonly 필드를 저장하지 않는다).
    /// 행 이름 <c>PartRow{i}</c>로 찾아 다시 채우고, 클릭·호버도 그때 같이 건다.</para>
    /// </summary>
    private void BindBakedHierarchy()
    {
        _skin = UISkin.Crucible;

        for (int i = 0; i < PartRows; i++)
        {
            var row = FindDeep($"PartRow{i}");
            if (row == null) continue;

            _partsSlots[i] = row.GetComponent<Image>();
            _partsFrames[i] = row.Find("RowFrame")?.GetComponent<Image>();
            _slotKind[i]   = Txt(row, "Mark");
            _slotName[i]   = Txt(row, "Nm");
            _slotVal[i]    = Txt(row, "Val");
            _slotLv[i]     = Txt(row, "Lv");
            // 채움을 잡는다(빌드 경로 BuildBar와 같게) — 트랙을 잡으면 SetBar가 트랙을 행 전체로 늘리고, 막대.parent가 행이 된다(10-14 v3 실측: 행이 막대 자리로 줄었다)
            var lvBar      = row.Find("LvBar");
            _slotBar[i]    = (lvBar != null ? lvBar.Find("Fill") as RectTransform : null) ?? lvBar as RectTransform;
            _partsMark[i]  = Txt(row, "Lock");

            var enhance = row.Find("RowEnhance");
            if (enhance != null && enhance.TryGetComponent<Button>(out var eb))
            {
                _slotBtn[i]    = eb;
                _slotBtnLbl[i] = enhance.GetComponentInChildren<TMP_Text>(true);
                eb.onClick.RemoveAllListeners();   // 행마다 강화는 10-18 재련 개편으로 없앴다 — 버튼은 늘 꺼 둔다(RefreshRangedParts)
            }

            int idx = i;
            if (row.TryGetComponent<Button>(out var rowBtn))
            {
                rowBtn.onClick.RemoveAllListeners();
                rowBtn.onClick.AddListener(() => SelectPartSlot(idx));
            }
            if (row.TryGetComponent<EventTrigger>(out var hover))
            {
                hover.triggers.Clear();
                AddTrigger(hover, EventTriggerType.PointerEnter, () => { _hoverPartSlot = idx; RefreshRangedCard(); });
                AddTrigger(hover, EventTriggerType.PointerExit,  () => { _hoverPartSlot = -1;  RefreshRangedCard(); });
            }
        }

        // ── 무기 카드 재바인딩 ──
        // 카드 참조 배열들은 readonly라 직렬화되지 않는다 — 구운 프리팹에서는 전부 null로 되살아난다.
        // RefreshAll은 _cardBg[0].color를 가드 없이 만지므로, 여기서 잇지 않으면 화면이 열리는 순간 죽는다.
        var target = FindDeep("TargetCard");
        if (target != null)
        {
            _cardBg[0]      = target.GetComponent<Image>();
        }
        _cardName[0]      = FindDeep("WeaponName")?.GetComponent<TMP_Text>();
        _cardLevel[0]     = FindDeep("LevelTag")?.Find("Level")?.GetComponent<TMP_Text>();
        _cardAtk[0]       = FindDeep("Atk")?.GetComponent<TMP_Text>();
        _cardGaugeFill[0] = FindDeep("GaugeTrack")?.Find("Fill") as RectTransform;

        var partDetail = FindDeep("PartDetail");
        if (partDetail != null)
        {
            _cardBg[1]        = partDetail.GetComponent<Image>();
            _cardName[1]      = Txt(partDetail, "Name");
            _cardLevel[1]     = Txt(partDetail, "Level");
            _cardAtk[1]       = Txt(partDetail, "Delta");
            _cardGaugeFill[1] = partDetail.Find("LevelBar")?.Find("Fill") as RectTransform;
        }

        Rewire(_enhanceBtn, OnEnhanceClicked);
        Rewire(_evolveBtn,  ShowEvolvePanel);
        Rewire(FindDeep("Exit")?.GetComponent<Button>(),          ClosePopupUI);
        // 11-05 #10 사용자 「재련소에도 환전소 넣기」 — 11-02 Q18 버튼은 짓는 길(BuildChrome)에만 넣어 구운 프리팹엔 없었다 → 없으면 여기서 짓는다(v3가 머리 줄로 옮긴다)
        var exchange = FindDeep("Exchange")?.GetComponent<Button>();
        if (exchange == null && _window != null) exchange = MakeExchangeButton(_window);
        Rewire(exchange, () => OpenExchangeAsync().Forget());

        // 탭 클릭은 람다로 건 <b>비영속 리스너</b>라 프리팹에 저장되지 않는다 —
        // 다시 걸지 않으면 구운 화면에서 원거리 파츠 탭으로 갈 길 자체가 없다.
        Rewire(FindDeep("TabWeapon")?.GetComponent<Button>(), () => ClickTab(0));
        Rewire(FindDeep("TabRanged")?.GetComponent<Button>(), () => ClickTab(1));
        SelectTab(0);
    }

    private Transform FindDeep(string name)
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    private static TMP_Text Txt(Transform p, string n) => p.Find(n)?.GetComponent<TMP_Text>();

    /// <summary>같은 팝업이 다시 열려도 리스너가 겹쳐 쌓이지 않도록 지우고 건다.</summary>
    private static void Rewire(Button btn, UnityEngine.Events.UnityAction fn)
    {
        if (btn == null) return;
        btn.onClick.RemoveAllListeners();
        btn.onClick.AddListener(fn);
    }

    private void BuildTopBar(Transform w)
    {
        // 브랜드 — 모루 + 「재련소」 + 한 줄 소개. 모루 아트 113×71 → 76×48.
        var anvil = ShopUIStyle.MakeImage(w, "Anvil", ShopUIStyle.Gold);
        Place(anvil.rectTransform, 24f, HdrY + 13f, 76f, 48f);
        anvil.preserveAspect = true;
        ShopUIStyle.Skin(anvil, _skin?.anvilIcon);

        var title = ShopUIStyle.MakeText(w, "Title", 40f, FontStyles.Bold,
                                         TextAlignmentOptions.BottomLeft, ShopUIStyle.Gold);
        title.text = "재련소";
        title.textWrappingMode = TextWrappingModes.NoWrap;   // 줄바꿈이 켜져 있으면 좁은 칸에서 세 줄로 쪼개진다
        Place(title.rectTransform, 112f, HdrY, 210f, 46f);

        var sub = MakeLabel(w, "Subtitle", 16f, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
        sub.text = "쇠를 두들겨 운을 시험한다";
        sub.textWrappingMode = TextWrappingModes.NoWrap;
        Place(sub.rectTransform, 112f, HdrY + 48f, 220f, 24f);

        // 탭 — 무기강화 / 원거리 파츠
        _tabWeaponImg = MakeTab(w, "TabWeapon", "무기강화",    Tab0X, () => ClickTab(0));
        _tabRangedImg = MakeTab(w, "TabRanged", "원거리 파츠", Tab1X, () => ClickTab(1));

        // 재화 — HUD와 같은 칸. 이 방에서 쓰는 강화재료가 앞, 원석이 뒤.
        _matPill = MakeCurrencyPill(w, "MatPill", MatPillX, _skin?.MaterialIcon, MatTint, out _fuelText);
        _orePill = MakeCurrencyPill(w, "OrePill", OrePillX, _skin?.OreIcon,      OreTint, out _oreText);

        // 나가기 — 청동. 신규 납품 「나가기 버튼」은 파란 판이라 이 화면의 청동·주황 톤에서 혼자 튀었다.
        var exitBtn = MakeStyledButton(w, "Exit", "나가기", out var exitLbl);
        Place((RectTransform)exitBtn.transform, ExitX, ExitY, ExitW, ExitH);
        exitBtn.GetComponent<Image>().color = BronzeEdge;
        var exitFill = ShopUIStyle.MakeImage(exitBtn.transform, "Fill", BronzeFill);
        ShopUIStyle.Stretch(exitFill.rectTransform, 1.5f);
        exitFill.transform.SetAsFirstSibling();   // 라벨 뒤
        ShopUIStyle.ApplyButtonColors(exitBtn, exitFill);
        exitLbl.color = BronzeInk;
        exitBtn.onClick.AddListener(ClosePopupUI);

        // 11-02 Q18 환전소 — 나가기와 같은 청동 · 닫으면 재화 칸을 새로 그린다
        MakeExchangeButton(w).onClick.AddListener(() => OpenExchangeAsync().Forget());
    }

    /// <summary>환전소 버튼(나가기와 같은 청동) — 짓는 길과 구운 프리팹(없을 때) 둘 다 쓴다. 동작은 부르는 쪽이 건다.</summary>
    private static Button MakeExchangeButton(Transform w)
    {
        var exBtn = MakeStyledButton(w, "Exchange", "환전소", out var exLbl);
        Place((RectTransform)exBtn.transform, ExchangeX, ExitY, ExchangeW, ExitH);
        exBtn.GetComponent<Image>().color = BronzeEdge;
        var exFill = ShopUIStyle.MakeImage(exBtn.transform, "Fill", BronzeFill);
        ShopUIStyle.Stretch(exFill.rectTransform, 1.5f);
        exFill.transform.SetAsFirstSibling();
        ShopUIStyle.ApplyButtonColors(exBtn, exFill);
        exLbl.color = BronzeInk;
        return exBtn;
    }

    /// <summary>
    /// 재화 칸 — HUD와 <b>같은 조각·같은 색</b>(칸_바탕 + 재화색으로 물든 칸_테두리 + 아이콘 + 숫자).
    /// 런 내내 보던 칸이 재련소에서도 그대로 보여야 "이 숫자가 그 재료"라는 게 한눈에 이어진다.
    /// 이름은 HUD처럼 칸 안에 쓰지 않고 툴팁으로 둔다(InitRuntimeFx).
    /// </summary>
    private GameObject MakeCurrencyPill(Transform w, string name, float x, Sprite icon, Color tint, out TMP_Text value)
    {
        var pill = ShopUIStyle.MakeImage(w, name, ShopUIStyle.GoldPillBg, raycast: true);   // raycast = 툴팁 호버면
        Place(pill.rectTransform, x, PillY, PillW, PillH);
        ShopUIStyle.Skin(pill, _skin?.CurrencyInner, sliced: true);

        if (_skin?.CurrencyFrame != null)
        {
            var frame = ShopUIStyle.MakeImage(pill.transform, "Frame", tint);
            ShopUIStyle.Stretch(frame.rectTransform);
            ShopUIStyle.Skin(frame, _skin.CurrencyFrame, sliced: true, tint: tint);
        }

        var ic = ShopUIStyle.MakeImage(pill.transform, "Icon", tint);
        PlaceIn(ic.rectTransform, 18f, 10f, 30f, 30f, PillW, PillH);
        ic.preserveAspect = true;
        ShopUIStyle.Skin(ic, icon);

        value = ShopUIStyle.MakeText(pill.transform, "Value", 24f, FontStyles.Bold,
                                     TextAlignmentOptions.MidlineRight, Color.white);
        value.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(value.rectTransform, 56f, 4f, 102f, 42f, PillW, PillH);
        return pill.gameObject;
    }

    /// <summary>상단 탭 하나 — 두 탭 모두 미선택 아트를 쓰고, 선택은 밝기와 금빛 밑줄로 보여준다(ApplyTab).</summary>
    private Image MakeTab(Transform w, string name, string label, float xFromLeft, Action onClick)
    {
        var tab = ShopUIStyle.MakeImage(w, name, ShopUIStyle.BandFill, raycast: true);
        Place(tab.rectTransform, xFromLeft, TabY, TabW, TabH);
        var t = ShopUIStyle.MakeText(tab.transform, "L", 20f, FontStyles.Bold,
                                     TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        t.text = label;
        ShopUIStyle.Stretch(t.rectTransform);
        var btn = tab.gameObject.AddComponent<Button>();
        ShopUIStyle.ApplyButtonColors(btn, tab);
        btn.onClick.AddListener(() => onClick?.Invoke());

        var line = ShopUIStyle.MakeImage(tab.transform, "Underline", ShopUIStyle.Gold);
        PlaceIn(line.rectTransform, TabW * 0.14f, TabH + 2f, TabW * 0.72f, 4f, TabW, TabH);
        line.gameObject.SetActive(false);
        return tab;
    }

    /// <summary>탭 · 첫 화면 카드를 눌렀을 때 — 고르기 소리 + 탭 전환. 코드가 부르는 <see cref="SelectTab"/>은 소리를 내지 않는다.</summary>
    private void ClickTab(int tab)
    {
        ShopUIStyle.PlaySfx(SoundEvent.UiSelect);
        SelectTab(tab);
    }

    /// <summary>탭 전환 — 스테이지 표시 토글 + 대상 슬롯 전환 + 탭 아트 갱신 + 갱신.</summary>
    private void SelectTab(int tab)
    {
        // 탭을 고르면(첫 화면 카드든 머리줄 탭이든) 선택 화면을 걷는다.
        if (_chooser != null) _chooser.SetActive(false);
        _activeTab = tab;
        if (_meleeStage != null)  _meleeStage.gameObject.SetActive(tab == 0);
        if (_rangedStage != null) _rangedStage.gameObject.SetActive(tab == 1);

        if (_v3Ready)
        {
            // v3(10-14) — 탭은 글자 + 금 밑줄
            ApplyTabV3(_tabWeaponImg, tab == 0);
            ApplyTabV3(_tabRangedImg, tab == 1);
        }
        else
        {
            ApplyTab(_tabWeaponImg, _skin?.tabWeaponOff, tab == 0);
            ApplyTab(_tabRangedImg, _skin?.tabRangedOff, tab == 1);
        }

        // 액션 컬럼의 강화·진화 버튼은 <b>근접 탭 전용</b>이다.
        // 파츠 탭에는 행마다 강화 버튼이 있고, 진화(승급)는 근접 무기 대상이라
        // 원거리 화면에 남겨두면 "지금 무엇을 올리는 버튼인지"가 어긋난다.
        // v3(10-14)는 두 탭이 같은 두 판이라 [강화하기]가 두 탭 공용이다 — 파츠 탭에선 고른 파츠를 올린다(OnEnhanceClicked가 가른다).
        if (_enhanceBtn != null) _enhanceBtn.gameObject.SetActive(tab == 0 || _v3Ready);
        if (_evolveBtn  != null && tab == 1) _evolveBtn.gameObject.SetActive(false);
        if (tab == 0)
        {
            if (_enhanceLabel != null) _enhanceLabel.text = "강화하기";
            if (!_v3Ready) SkinButton(_enhanceBtn, _skin?.enhanceButton, _enhanceLabel);   // v3는 그림 없이 금 1px 테 · 글자
        }

        // 강화 대상 슬롯은 <b>항상 근접</b>이다. 원거리 무기 강화를 폐지했으므로 탭을 옮겨도 바뀌지 않는다.
        // 예전엔 탭1에서 Slot1로 바꿨는데, 연출 큐에 남은 예약이 탭 전환 뒤 실행되면
        // 엉뚱한 슬롯을 강화할 수 있는 경로였다.
        _targetSlot = PlayerWeaponManager.Slot0;

        // 결과 줄은 직전 행동의 결과다 — 탭을 옮기면 다른 대상의 결과(「성공! +6」)가 남아 보였다(실측 09-20).
        if (_resultText != null) _resultText.text = "";
        // 판정 도장(두 탭 공용 · 무대 위)도 걷는다 — 근접 「성공! +5」 · 단계 줄이 파츠 행 위에 겹쳤다(10-14 v3 실측)
        HideStageResult();
        if (_stampTier != null) _stampTier.gameObject.SetActive(false);

        // 정보창은 탭 전환에도 살아 있는 공용 컬럼이다 — 파츠 탭에서는 발사 미리보기로 쓴다.
        if (_infoTitle != null) _infoTitle.text = tab == 0 ? "강화 정보" : "발사 미리보기";

        if (tab == 1)
        {
            // 첫 파츠를 골라 둔다 — 가운데 상세가 「파츠를 고르세요」 빈 판으로 열렸다(09-25). 다시 누르면 해제는 그대로.
            // 10-19 ⑰ v3 — 목록은 읽기 전용 현황이다(재련 = 무작위 카드). 첫 행이 금으로 켜져 「이 파츠를 고른다」로 읽혔다
            if (_v3Ready) _selectedPartSlot = -1;
            else if (_selectedPartSlot < 0 && (Managers.WeaponParts?.All?.Count ?? 0) > 0) _selectedPartSlot = 0;
            RefreshRangedParts();   // 파츠 레벨·비용을 열 때마다 최신으로
            RefreshRangedCard();
        }
        if (_controller != null) RefreshAll();
    }

    /// <summary>
    /// 탭 아트. 선택 탭도 <b>미선택 아트</b>를 쓴다 — 선택 아트(금판 위 주황 글자)는 대비가 낮아 글자가 묻혔다
    /// (09-19 전수 검수). 선택은 밝기(흐림 해제)와 금빛 밑줄로 보여준다. 아트에 탭 이름이 구워져 있어 코드 라벨은 끈다.
    /// </summary>
    private static void ApplyTab(Image img, Sprite art, bool active)
    {
        if (img == null) return;
        var lbl = img.GetComponentInChildren<TMP_Text>(true);
        if (art != null)
        {
            ShopUIStyle.Skin(img, art, sliced: true);
            img.color = active ? Color.white : TabIdle;
            if (lbl != null) lbl.gameObject.SetActive(false);
        }
        else
        {
            img.color = active ? ShopUIStyle.GoldPillBg : ShopUIStyle.BandFill;
            if (lbl != null) lbl.gameObject.SetActive(true);
        }
        var line = img.transform.Find("Underline");
        if (line != null) line.gameObject.SetActive(active);
    }

    private void BuildStages(Transform w)
    {
        var area = ShopUIStyle.MakeRect(w, "StageArea").GetComponent<RectTransform>();
        Place(area, StageX, StageY, StagePanelW, StagePanelH);
        _stageArea = area;

        _meleeStage  = MakeStage(area, "MeleeStage");
        _rangedStage = MakeStage(area, "RangedStage");

        BuildMeleeCard(_meleeStage);
        BuildRangedCard(_rangedStage);

        BuildStageResult(area);   // 마지막 형제 = 두 스테이지 위에 겹쳐 그려진다
    }

    /// <summary>
    /// 스테이지 중앙 결과 팝업. 성공/실패/잭팟 판정이 반대편 정보창 여덟째 줄에만 뜨면
    /// 시선(카드·게이지)과 어긋나 판정을 놓친다 — 같은 문구를 카드 바로 위에 크게 겹쳐 띄운다.
    /// 두 탭 스테이지가 같은 자리에 겹치므로 탭 컨테이너가 아니라 StageArea에 직접 붙인다.
    /// </summary>
    private void BuildStageResult(Transform area)
    {
        var t = ShopUIStyle.MakeText(area, "StageResult", SuccessFontSize, FontStyles.Bold,
                                     TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        // 무기 위 한가운데 — 망치가 닿는 순간 판정이 시선 자리에 찍힌다.
        PlaceIn(t.rectTransform, 30f, 250f, StagePanelW - 60f, 100f, StagePanelW, StagePanelH);
        t.textWrappingMode = TextWrappingModes.NoWrap;
        _stageResult = t;
        t.gameObject.SetActive(false);
    }

    /// <summary>
    /// 결과 팝업 표시. 문구는 정보창(<see cref="_resultText"/>)이 방금 만든 것을 그대로 쓴다 —
    /// 두 곳에서 각자 문장을 만들면 판정이 어긋날 수 있다.
    /// </summary>
    private void ShowStageResult(string richText, float fontSize, float popScale)
    {
        if (_stageResult == null || string.IsNullOrEmpty(richText)) return;
        // 원거리 탭(10-15) — 도장 자리가 근거리 무대(모루) 칸이라 파츠 목록 위에 겹쳤다. 결과는 오른쪽 판 결과 글 · 상세 칸 번쩍임 · 대장장이 말이 맡는다.
        if (_v3Ready && _activeTab == 1) { _stampTierNext = null; return; }
        if (_v3Ready) fontSize = StampV3(fontSize);   // v3 — 주인공은 초점 숫자 72 · 도장은 무기 열 안에서 한 단계 작게
        _stageResult.text     = richText;
        _stageResult.fontSizeMax = fontSize;   // 자동 크기가 켜져 있어 최대를 같이 올려야 잭팟 도장이 커진다
        _stageResult.fontSize    = fontSize;
        SetStampTier(_stampTierNext);
        _stampTierNext = null;
        _stageResultSeq++;
        StageResultAsync(_stageResultSeq, popScale).Forget();
    }

    /// <summary>
    /// 판정 도장 아래 한 줄 — 「스킬 2단계 — E 관통 5 · R 연참 +2」(10-12 요청 7). 도장의 자식이라 같이 튀어나오고 같이 꺼진다.
    /// 빈 글이면 숨긴다. 구운 프리팹엔 없어 처음 쓸 때 만든다(구운 프리팹 함정).
    /// </summary>
    private void SetStampTier(string line)
    {
        bool on = !string.IsNullOrEmpty(line);
        if (_stampTier == null)
        {
            if (!on) return;
            _stampTier = ThinText(_stageResult.transform, "StampTier", UITheme.Thin.Lead, UIWeight.Medium, TextAlignmentOptions.Center, FormInk);
            _stampTier.richText = true;
            _stampTier.enableAutoSizing = true;   // 변화 글이 긴 무기는 20 → 15까지 줄여 한 줄에
            _stampTier.fontSizeMin = UITheme.Thin.Small;
            _stampTier.fontSizeMax = UITheme.Thin.Lead;
            _stampTier.overflowMode = TextOverflowModes.Ellipsis;
            var rt = _stampTier.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot     = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -2f);
            rt.sizeDelta = new Vector2(0f, 32f);
            if (_v3Ready)
            {
                // v3 — 도장이 무기 열(356) 안이라 접는다 · 본문 최소 16 · 단계 · E · R 세 줄(접히면 여섯 줄까지 — 104는 다섯째 줄이 잘렸다 · 11-02)
                _stampTier.textWrappingMode = TextWrappingModes.Normal;
                _stampTier.alignment   = TextAlignmentOptions.Top;
                _stampTier.fontSizeMin = FMin;
                _stampTier.fontSizeMax = FTable;
                _stampTier.fontSize    = FTable;
                rt.sizeDelta = new Vector2(0f, 128f);
            }
            TMPOutlineHelper.ApplySoftShadow(_stampTier);   // 무대 마법진 위에서 읽히게
        }
        _stampTier.text  = on ? line : string.Empty;
        _stampTier.alpha = 1f;
        _stampTier.gameObject.SetActive(on);
    }

    /// <summary>
    /// 이번 성공으로 스킬 단계 임계를 넘었으면 「스킬 N단계 — E … · R …」, 아니면 null.
    /// 근접 = 강화 단계, 원거리 = 파츠 레벨 합(<see cref="SkillTierResolver"/>). 성공 뒤라 무기 · 파츠는 이미 오른 값이다.
    /// </summary>
    private string TierReachedLine(EnhanceResult r, bool part)
    {
        var w = _controller.GetSlot(part ? PlayerWeaponManager.Slot1 : PlayerWeaponManager.Slot0);
        if (w == null || SkillTierResolver.IsRanged(w) != part) return null;
        int after  = part ? (RangedPartsState.Current?.TotalLevel ?? 0) : r.afterLevel;
        int before = after - (r.afterLevel - r.beforeLevel);
        var ms = SkillTierResolver.Milestones(w);
        bool crossed = false;
        for (int i = 0; i < ms.Length; i++) crossed |= ms[i] > before && ms[i] <= after;
        if (!crossed) return null;
        int tier = SkillTierResolver.Resolve(w);
        // 11-02 — E · R 변화를 「 · 」로 한 줄에 이으면 무기 열(356)에서 「…」로 잘렸다 → 단계 · E · R을 줄로 나눈다
        string e    = w.skillE != null ? w.skillE.ChangeAtTier(tier) : null;
        string q    = w.skillQ != null ? w.skillQ.ChangeAtTier(tier) : null;
        string line = Loc.F("스킬 {0}단계", tier);
        if (e != null) line += "\nE " + e;
        if (q != null) line += "\nR " + q;
        return line;
    }

    private void HideStageResult()
    {
        _stageResultSeq++;   // 굴러가던 페이드는 세대가 바뀌어 스스로 물러난다
        if (_stageResult != null) _stageResult.gameObject.SetActive(false);
        _stampTierNext = null;
    }

    /// <summary>등장 → 유지 → 페이드. 연출 잠금 바깥에서 굴러 연타를 막지 않는다(세대가 바뀌면 즉시 물러남).</summary>
    private async UniTaskVoid StageResultAsync(int seq, float popScale)
    {
        var rt = _stageResult.rectTransform;
        _stageResult.gameObject.SetActive(true);
        _stageResult.alpha = 1f;

        try
        {
            float t = 0f;
            while (t < 1f)
            {
                if (seq != _stageResultSeq) return;
                t = Mathf.Min(t + Time.unscaledDeltaTime / ResultPopDur, 1f);
                rt.localScale = Vector3.one * Mathf.Lerp(popScale, 1f, t);
                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }

            t = 0f;
            float hold = ResultHoldDur + (_stampTier != null && _stampTier.gameObject.activeSelf ? StampTierHold : 0f);
            while (t < hold)
            {
                if (seq != _stageResultSeq) return;
                t += Time.unscaledDeltaTime;
                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }

            t = 0f;
            while (t < ResultFadeDur)
            {
                if (seq != _stageResultSeq) return;
                t += Time.unscaledDeltaTime;
                _stageResult.alpha = 1f - t / ResultFadeDur;
                if (_stampTier != null) _stampTier.alpha = _stageResult.alpha;
                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }
        }
        catch (OperationCanceledException) { return; }   // 패널 파괴

        if (seq != _stageResultSeq) return;
        _stageResult.gameObject.SetActive(false);
        _stageResult.alpha = 1f;
    }

    /// <summary>
    /// 탭별 무대 — StageArea를 채우는 청동 테두리 판. 안쪽에 마법진 아트(바탕 2264×1476 = 1.53)를 <b>덮어</b> 깐다.
    /// 무대(960×748 = 1.28)에 늘려 끼우면 마법진이 가로로 눌린다 — 넘치는 좌우는 안쪽 마스크가 자른다.
    /// 바깥 마스크는 불꽃·빛살이 무대 밖(정보창·머리줄)으로 새지 않게 한다.
    /// </summary>
    private RectTransform MakeStage(Transform parent, string name)
    {
        var img = ShopUIStyle.MakeImage(parent, name, StageEdge, raycast: true);
        ShopUIStyle.Stretch(img.rectTransform);
        img.gameObject.AddComponent<RectMask2D>();

        var ink = ShopUIStyle.MakeImage(img.transform, "Ink", StageInk);
        ShopUIStyle.Stretch(ink.rectTransform, 2f);
        ink.gameObject.AddComponent<RectMask2D>();
        MakeCoverArt(ink.transform, "Art", _skin?.stagePanel);
        var shade = ShopUIStyle.MakeImage(ink.transform, "Shade", StageShade);
        ShopUIStyle.Stretch(shade.rectTransform);
        return img.rectTransform;
    }

    /// <summary>
    /// 아트를 칸을 <b>덮도록</b>(cover) 깐다. 넘치는 쪽은 부모의 RectMask2D가 자른다.
    /// 비율이 다른 칸에 그냥 늘리면 원형 문양(마법진)이 타원으로 눌린다.
    /// </summary>
    private static void MakeCoverArt(Transform parent, string name, Sprite sprite)
    {
        if (sprite == null) return;
        var img = ShopUIStyle.MakeImage(parent, name, Color.white);
        img.sprite = sprite;
        var fit = img.gameObject.AddComponent<AspectRatioFitter>();
        fit.aspectMode  = AspectRatioFitter.AspectMode.EnvelopeParent;
        fit.aspectRatio = sprite.rect.width / sprite.rect.height;
    }

    /// <summary>창 네 모서리 마름모 — 의뢰서 테두리 장식. 모서리에서 6px 밖으로 걸친다.</summary>
    private void BuildCornerDiamonds(Transform w)
    {
        if (_skin?.diamondDecor == null) return;
        const float size = 34f, out_ = 6f;
        PlaceDiamond(w, -out_,                -out_);
        PlaceDiamond(w, MockW - size + out_,  -out_);
        PlaceDiamond(w, -out_,                MockH - size + out_);
        PlaceDiamond(w, MockW - size + out_,  MockH - size + out_);
    }

    private void PlaceDiamond(Transform w, float x, float y)
    {
        var d = ShopUIStyle.MakeImage(w, "Diamond", Color.white);
        Place(d.rectTransform, x, y, 34f, 34f);
        d.preserveAspect = true;
        ShopUIStyle.Skin(d, _skin.diamondDecor);
    }

    /// <summary>입자·연출용 빈 층 — 무대를 꽉 채운다. 자식은 무대 좌상단 기준 px로 움직인다.</summary>
    private static RectTransform MakeLayer(RectTransform stage, string name)
    {
        var rt = ShopUIStyle.MakeRect(stage, name).GetComponent<RectTransform>();
        ShopUIStyle.Stretch(rt);
        return rt;
    }

    /// <summary>
    /// 강화 게이지 — 검은 트랙 + 불꽃 채움(Filled: 늘리지 않고 잘라 보인다) + 테두리 + 단계 눈금.
    /// 트랙·채움 792×30, 테두리 840×58(시안 좌표). 눈금은 상한만큼 켜서 RefreshTicks가 칸을 나눈다.
    /// fill의 RectTransform을 돌려준다(_cardGaugeFill[0]).
    /// </summary>
    private RectTransform BuildGauge(RectTransform stage)
    {
        var box = ShopUIStyle.MakeRect(stage, "Gauge").GetComponent<RectTransform>();
        PlaceIn(box, GaugeX, GaugeY, GaugeW, GaugeH, StagePanelW, StagePanelH);

        var track = ShopUIStyle.MakeImage(box, "GaugeTrack", GaugeTrack);
        PlaceIn(track.rectTransform, 24f, 18f, GaugeW - 48f, 30f, GaugeW, GaugeH);
        ShopUIStyle.Skin(track, _skin?.gaugeTrack, sliced: true);

        var fill = ShopUIStyle.MakeImage(track.transform, "Fill", GaugeFillC);
        ShopUIStyle.Stretch(fill.rectTransform);
        ShopUIStyle.Skin(fill, _skin?.gaugeFill);
        fill.type       = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 0f;
        _gaugeFillImg = fill;

        // 다음 한 칸 — 성공하면 여기까지 찬다(룬 선택의 「놓을 자리」처럼 결과를 미리 보인다). 칸 위치는 SetGauge가 맞춘다.
        _gaugeGhost = ShopUIStyle.MakeImage(track.transform, "NextGhost", GhostColor);
        _gaugeGhost.raycastTarget = false;
        var gRT = _gaugeGhost.rectTransform;
        gRT.anchorMin = Vector2.zero;
        gRT.anchorMax = new Vector2(0f, 1f);
        gRT.offsetMin = gRT.offsetMax = Vector2.zero;

        if (_skin?.gaugeFrame != null)
        {
            var frame = ShopUIStyle.MakeImage(box, "GaugeFrame", Color.white);
            PlaceIn(frame.rectTransform, 0f, 4f, GaugeW, 58f, GaugeW, GaugeH);
            ShopUIStyle.Skin(frame, _skin.gaugeFrame, sliced: true);
        }

        var ticks = ShopUIStyle.MakeRect(box, "Ticks").GetComponent<RectTransform>();
        PlaceIn(ticks, 24f, 58f, GaugeW - 48f, 34f, GaugeW, GaugeH);
        _ticks = new TMP_Text[MaxTicks];
        for (int i = 0; i < MaxTicks; i++)
        {
            var t = MakeLabel(ticks, $"Tick{i}", 18f, FontStyles.Bold, TextAlignmentOptions.TopLeft, TickDim);   // 16 → 18
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.margin = new Vector4(6f, 4f, 0f, 0f);
            var line = ShopUIStyle.MakeImage(t.transform, "Line", TickLine);
            ShopUIStyle.Anchor(line.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                               Vector2.zero, new Vector2(1.5f, 0f));
            t.gameObject.SetActive(false);
            _ticks[i] = t;
        }
        return fill.rectTransform;
    }

    /// <summary>
    /// 무기강화 무대 — 모루 위 무기 한 자루. 위에서부터 이름 · 단계 방패 · 무기 칸(+달굼 빛) · 위험 배지 · 모루 ·
    /// 공격력 한 줄 · 게이지. 망치·불꽃·빛살·배너는 연출 때만 보인다.
    /// 예전의 「무기 카드 ▸ 결과 카드」 두 장은 같은 무기를 두 번 그렸다 — 한 칸으로 합치고 단계는 방패가 말한다.
    /// </summary>
    private void BuildMeleeCard(RectTransform stage)
    {
        // 화로 빛 — 무대 아래에서 올라오는 주황 빛. 불씨가 그 위로 떠오른다(스프라이트는 Bind에서).
        _forgeGlow = ShopUIStyle.MakeImage(stage, "ForgeGlow", ForgeGlowColor);
        PlaceIn(_forgeGlow.rectTransform, -160f, 460f, StagePanelW + 320f, 620f, StagePanelW, StagePanelH);
        _emberRoot = MakeLayer(stage, "Embers");

        // 무기 이름(+전설) · 타입/티어 — 무대 맨 위 가운데
        _cardName[0] = MakeLabel(stage, "WeaponName", 26f, FontStyles.Bold,
                                 TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        PlaceIn(_cardName[0].rectTransform, 40f, 18f, StagePanelW - 80f, 36f, StagePanelW, StagePanelH);
        _focusTypeText = MakeLabel(stage, "TypeTier", 16f, FontStyles.Normal, TextAlignmentOptions.Center, TextMuted);
        PlaceIn(_focusTypeText.rectTransform, 40f, 56f, StagePanelW - 80f, 24f, StagePanelW, StagePanelH);

        // 잭팟 빛살 · 달굼 빛 — 무기 칸 뒤
        _rays = ShopUIStyle.MakeImage(stage, "Rays", RaysColor);
        PlaceIn(_rays.rectTransform, 180f, -30f, 600f, 600f, StagePanelW, StagePanelH);
        _rays.gameObject.SetActive(false);
        _weaponGlow = ShopUIStyle.MakeImage(stage, "WeaponGlow", GlowColor);
        PlaceIn(_weaponGlow.rectTransform, GlowX, GlowY, GlowWH, GlowWH, StagePanelW, StagePanelH);

        // 무기 칸 — 「강화 무기 바탕」(524 정사각). 연출(펀치·플래시) 대상이라 무기 그림을 자식으로 단다.
        var slot = ShopUIStyle.MakeImage(stage, "TargetCard", ShopUIStyle.CardFill);
        PlaceIn(slot.rectTransform, SlotX, SlotY, SlotWH, SlotWH, StagePanelW, StagePanelH);
        ShopUIStyle.Skin(slot, _skin?.slotFrame);
        _cardBg[0]      = slot;

        // 무기 그림 — 장착 무기 아이콘(WeaponData.icon, RefreshAll). 없으면 「무기 예시」.
        _weaponImg = ShopUIStyle.MakeImage(slot.transform, "Weapon", Color.white);
        PlaceIn(_weaponImg.rectTransform, 50f, 50f, SlotWH - 100f, SlotWH - 100f, SlotWH, SlotWH);
        _weaponImg.preserveAspect = true;
        if (_skin?.weaponExample != null) ShopUIStyle.Skin(_weaponImg, _skin.weaponExample);
        else _weaponImg.color = new Color(1f, 1f, 1f, 0.12f);

        // 단계 방패 — 「강화 표기」 위에 +단계 / 상한
        var tag = ShopUIStyle.MakeImage(stage, "LevelTag", LevelTagFill);
        PlaceIn(tag.rectTransform, LvTagX, LvTagY, LvTagW, LvTagH, StagePanelW, StagePanelH);
        ShopUIStyle.Skin(tag, _skin?.LevelTag);
        _cardLevel[0] = ShopUIStyle.MakeText(tag.transform, "Level", 44f, FontStyles.Bold,
                                             TextAlignmentOptions.Center, LevelGold);
        _cardLevel[0].textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(_cardLevel[0].rectTransform, 8f, 10f, LvTagW - 16f, 70f, LvTagW, LvTagH);

        // 위험 배지 — 도박 구간(실패 시 하락)에서만. 아트에 「위험-하락」이 구워져 있다.
        _zoneBg = ShopUIStyle.MakeImage(stage, "ZoneBg", DangerFill);
        PlaceIn(_zoneBg.rectTransform, RiskX, RiskY, RiskW, RiskH, StagePanelW, StagePanelH);
        ShopUIStyle.Skin(_zoneBg, _skin?.riskBadge);
        _zoneTag = MakeLabel(_zoneBg.transform, "ZoneTag", 18f, FontStyles.Bold,
                             TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        _zoneTag.text = "위험 · 하락";
        ShopUIStyle.Stretch(_zoneTag.rectTransform);
        _zoneTag.gameObject.SetActive(_skin?.riskBadge == null);   // 아트가 있으면 글자는 이미 그려져 있다
        _zoneBg.gameObject.SetActive(false);

        // 모루
        var anvil = ShopUIStyle.MakeImage(stage, "StageAnvil", ShopUIStyle.Gold);
        PlaceIn(anvil.rectTransform, AnvilX, AnvilY, AnvilW, AnvilH, StagePanelW, StagePanelH);
        anvil.preserveAspect = true;
        ShopUIStyle.Skin(anvil, _skin?.anvilIcon);

        _hammer    = BuildHammer(stage);
        _sparkRoot = MakeLayer(stage, "Sparks");

        // 공격력 전→후. 무대가 보여주는 건 단계뿐이라 "그래서 얼마나 세지나"를 여기 한 줄로 둔다.
        // 공격력 표기칸 아트를 글자 <b>뒤에</b> 깐다 — 형제 순서가 곧 그리기 순서라 먼저 만든다.
        if (_skin?.atkPlate != null)
        {
            var atkPlate = ShopUIStyle.MakeImage(stage, "AtkPlate", Color.white);
            PlaceIn(atkPlate.rectTransform, AtkX, AtkY, AtkW, AtkH, StagePanelW, StagePanelH);
            ShopUIStyle.Skin(atkPlate, _skin.atkPlate);
        }
        _cardAtk[0] = MakeLabel(stage, "Atk", 28f, FontStyles.Bold, TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        _cardAtk[0].textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(_cardAtk[0].rectTransform, AtkX, AtkY, AtkW, AtkH, StagePanelW, StagePanelH);

        _cardGaugeFill[0] = BuildGauge(stage);

        // 판정 빛(무대 전체) · 잭팟 배너 — 맨 위
        _stageFlash = ShopUIStyle.MakeImage(stage, "Flash", Color.clear);
        // 무기 칸 둘레로 번지는 빛(반경 500×400) — 무대 가장자리는 거의 물들지 않는다.
        PlaceIn(_stageFlash.rectTransform, StagePanelW * 0.5f - 500f, 270f - 400f, 1000f, 800f, StagePanelW, StagePanelH);
        _jackpotBanner = ShopUIStyle.MakeText(stage, "JackpotBanner", 64f, FontStyles.Bold,
                                              TextAlignmentOptions.Center, JackpotInk);
        _jackpotBanner.text = "◆ JACKPOT ◆";
        _jackpotBanner.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(_jackpotBanner.rectTransform, 0f, 30f, StagePanelW, 84f, StagePanelW, StagePanelH);
        _jackpotBanner.gameObject.SetActive(false);
    }

    /// <summary>
    /// 망치(자리 표시) — 손잡이 끝이 회전축, 머리는 왼쪽 <see cref="HammerReach"/>px. 0°가 내려친 자세다.
    /// 대장장이 망치질 아트가 오면 이 그림만 갈아끼운다. 평소엔 투명(연출 때만 보인다).
    /// 회전이 목적이라 자식은 비율 앵커가 아니라 축 기준 px로 단다.
    /// </summary>
    private RectTransform BuildHammer(RectTransform stage)
    {
        var root = ShopUIStyle.MakeRect(stage, "Hammer", typeof(CanvasGroup)).GetComponent<RectTransform>();
        var pivot = new Vector2(HammerPivotX / StagePanelW, 1f - StrikeY / StagePanelH);
        ShopUIStyle.Anchor(root, pivot, pivot, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        root.localRotation = Quaternion.Euler(0f, 0f, HammerRaisedDeg);

        var mid = new Vector2(0.5f, 0.5f);
        var handle = ShopUIStyle.MakeImage(root, "Handle", HammerWood);
        ShopUIStyle.Anchor(handle.rectTransform, mid, mid, new Vector2(1f, 0.5f), Vector2.zero,
                           new Vector2(HammerReach - 12f, 16f));

        var head = ShopUIStyle.MakeFrame(root, "Head", HammerEdge, HammerSteel, 3f);
        ShopUIStyle.Anchor((RectTransform)head.transform.parent, mid, mid, mid,
                           new Vector2(-HammerReach, 0f), new Vector2(54f, 90f));
        var shine = ShopUIStyle.MakeImage(head.transform, "Shine", HammerShine);
        ShopUIStyle.Anchor(shine.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                           new Vector2(7f, 0f), new Vector2(8f, -14f));

        _hammerGroup = root.GetComponent<CanvasGroup>();
        _hammerGroup.alpha          = 0f;
        _hammerGroup.blocksRaycasts = false;
        _hammerGroup.interactable   = false;
        return root;
    }

    // ── 원거리 탭 레이아웃 상수 (스테이지 754×491 = StagePanelW×H, 좌상단 기준) ──
    //
    // 이 탭에는 <b>행동이 하나</b>다 — 파츠 강화. 원거리 무기 강화는 폐지했다:
    // 그건 파츠 슬롯 게이지를 채우려고 붙은 것이고, 내장형 전환으로 슬롯이 사라지면서 이유도 사라졌다
    // (원래 기획 2026-07-18도 "무기 자체 레벨 강화 없음 · 성장은 파츠로만"이었다).
    // 공격력·공격속도는 캐릭터 스탯이 담당하므로 파츠는 '발사 형태'만 다룬다.
    //
    // 예전엔 옛 스테이지(1257×599) 좌표를 배율 레이어(×0.6)로 통째로 줄였는데, 창 fitter의 글자 배율과
    // 겹쳐 실제 글자가 10~13px까지 내려갔다(실측 09-08). 이제 스테이지 실크기 좌표로 짜서 비율 앵커로
    // 굳히고(PlaceIn) fitter 배율만 받는다 — 근접 탭과 같은 규약. 3띠(헤더/본문 2열)·좌우 폭 비율은 그대로다.
    // 개편(09-20): 무대가 754×491 → 960×748로 커지며 행·글자를 키웠다(행 74 → 108, 글자 14~17 → 17~21).
    private const float RxPad     = 28f;    // 무대 좌우 여백
    private const float RxHeadY   = 22f;    // 헤더 띠 y
    private const float RxHeadH   = 36f;
    private const float RxBodyY   = 84f;    // 본문 y
    private const float RxBodyH   = 596f;   // 5행 × 108 + 4갭 × 14 (본문 높이와 정확히 일치)
    private const float RxColLW   = 440f;   // 좌 — 파츠 목록
    private const float RxColRX   = 492f;   // 우 — 상세 시작 x
    private const float RxColRW   = 440f;   // 492 + 440 = 932 = 960 − 28
    private const float RxRowH    = 108f;   // 파츠 행
    private const float RxRowGap  = 14f;

    /// <summary>목업 좌상단 기준 사각형을 창(<see cref="MockW"/>×<see cref="MockH"/>) 기준 비율 앵커로 굳힌다.</summary>
    private static void Place(RectTransform rt, float x, float y, float w, float h)
        => UIProportional.Place(rt, x, y, w, h, MockW, MockH);

    /// <summary>목업 좌표를 <b>부모 사각형 기준</b>으로 앉힌다(스테이지 안쪽 요소용).</summary>
    private static void PlaceIn(RectTransform rt, float x, float y, float w, float h, float pw, float ph)
        => UIProportional.Place(rt, x, y, w, h, pw, ph);

    private static void PlaceTL(RectTransform rt, float x, float y, float w, float h)
    {
        var tl = new Vector2(0f, 1f);
        ShopUIStyle.Anchor(rt, tl, tl, tl, new Vector2(x, -y), new Vector2(w, h));
    }

    /// <summary>
    /// 원거리 파츠 탭 — 3단 구성.
    ///  · 헤더  : 제목 + 슬롯 요약
    ///  · 본문  : 좌 조합 4칸(2×2) / 우 선택 파츠 상세 + 파츠 강화 버튼
    ///  · 무기행: 원거리 무기 정보 + 투자 게이지 + 무기 강화 버튼
    /// </summary>
    private void BuildRangedCard(RectTransform stage)
    {
        _dockTypeText = MakeLabel(stage, "RangedTitle", 26f, FontStyles.Bold,
                                  TextAlignmentOptions.MidlineLeft, ShopUIStyle.Gold);
        PlaceIn(_dockTypeText.rectTransform, RxPad, RxHeadY, RxColLW, RxHeadH, StagePanelW, StagePanelH);
        _dockTypeText.text = "원거리 파츠";

        _slotSummary = MakeLabel(stage, "SlotSummary", 17f, FontStyles.Normal,
                                 TextAlignmentOptions.MidlineRight, TextMuted);
        PlaceIn(_slotSummary.rectTransform, RxColRX - 40f, RxHeadY, RxColRW + 40f, RxHeadH, StagePanelW, StagePanelH);

        BuildRangedParts(stage);
        BuildPartDetail(stage);
    }

    /// <summary>
    /// 우측 상세 패널. 고른 파츠 하나를 깊게 보여주고 <b>같은 패널 안에서 강화</b>한다 —
    /// 읽은 자리에서 바로 누르고, 결과(레벨·효과)도 이 패널에서 갱신되므로 연타 시 시선이 왕복하지 않는다.
    /// 연출 대상 <c>_cardBg[1]</c>도 이 패널이라 성공 펀치·플래시가 누른 자리에서 터진다.
    /// </summary>
    private void BuildPartDetail(RectTransform stage)
    {
        var panel = ShopUIStyle.MakeImage(stage, "PartDetail", new Color(0.11f, 0.09f, 0.14f, 1f));
        PlaceIn(panel.rectTransform, RxColRX, RxBodyY, RxColRW, RxBodyH, StagePanelW, StagePanelH);
        // 정보창과 같은 「강화정보 칸」(1028×1484 = 0.69 ≈ 패널 0.74). 옛 「원거리 강화 바탕」(316×233)은
        // 이 패널에선 세로로 2.6배 늘어나 모서리 사선이 뭉개졌다.
        ShopUIStyle.Skin(panel, _skin?.infoPanel, sliced: true);
        _cardBg[1]      = panel;
        var c = panel.transform;

        const float padX = 24f;
        float innerW = RxColRW - padX * 2f;

        _cardName[1] = MakeLabel(c, "Name", 26f, FontStyles.Bold, TextAlignmentOptions.TopLeft, ShopUIStyle.TextPrimary);
        PlaceIn(_cardName[1].rectTransform, padX, 26f, innerW, 36f, RxColRW, RxBodyH);

        _partKindText = MakeLabel(c, "Kind", 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft, ShopUIStyle.Gold);
        PlaceIn(_partKindText.rectTransform, padX, 66f, innerW, 26f, RxColRW, RxBodyH);

        _cardLevel[1] = MakeLabel(c, "Level", 22f, FontStyles.Bold, TextAlignmentOptions.TopLeft, ShopUIStyle.Gold);
        PlaceIn(_cardLevel[1].rectTransform, padX, 108f, innerW, 30f, RxColRW, RxBodyH);

        _cardGaugeFill[1] = BuildBar(c, "LevelBar", padX, 144f, innerW, 12f, RxColRW, RxBodyH);

        _cardAtk[1] = MakeLabel(c, "Delta", 22f, FontStyles.Bold, TextAlignmentOptions.TopLeft, ShopUIStyle.TextPrimary);
        PlaceIn(_cardAtk[1].rectTransform, padX, 172f, innerW, 34f, RxColRW, RxBodyH);

        _partGrowthText = MakeLabel(c, "Growth", 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
        PlaceIn(_partGrowthText.rectTransform, padX, 214f, innerW, 26f, RxColRW, RxBodyH);

        _partDescText = MakeLabel(c, "Desc", 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft, ShopUIStyle.TextPrimary);
        PlaceIn(_partDescText.rectTransform, padX, 254f, innerW, 170f, RxColRW, RxBodyH);

        _partSynergyText = MakeLabel(c, "Synergy", 17f, FontStyles.Normal,
                                     TextAlignmentOptions.TopLeft, new Color(0.50f, 0.89f, 1f));
        PlaceIn(_partSynergyText.rectTransform, padX, 434f, innerW, 54f, RxColRW, RxBodyH);

        // 강화 버튼은 좌열의 각 행으로 옮겼다 — 이 패널은 이제 <b>결과 전담</b>이다.
        // (_partEnhanceBtn / _partCostText 는 null로 남으며, 갱신 함수들이 null을 걸러낸다.)
        _partCostText = MakeLabel(c, "PartCost", 17f, FontStyles.Normal, TextAlignmentOptions.TopLeft, TextMuted);
        PlaceIn(_partCostText.rectTransform, padX, RxBodyH - 60f, innerW, 30f, RxColRW, RxBodyH);
    }

    /// <summary>단순 진행 막대(트랙 + 채움). 채움 RectTransform을 돌려준다.</summary>
    private RectTransform BuildBar(Transform parent, string name, float x, float y, float w, float h,
                                   float pw, float ph)
    {
        var track = ShopUIStyle.MakeImage(parent, name, new Color(0.10f, 0.09f, 0.12f, 1f));
        PlaceIn(track.rectTransform, x, y, w, h, pw, ph);
        // 근접 「강화 게이지바」(2048x234 = 8.75:1)는 이 얇은 막대(최대 30:1)엔 3.5배 늘어난다.
        // 호출처가 둘 다 원거리이므로 근접 아트를 걷어내고 무지 판으로 둔다.

        var fill = ShopUIStyle.MakeImage(track.transform, "Fill", ShopUIStyle.Gold);
        var fr = fill.rectTransform;
        fr.anchorMin = new Vector2(0f, 0f); fr.anchorMax = new Vector2(0f, 1f); fr.pivot = new Vector2(0f, 0.5f);
        fr.offsetMin = Vector2.zero; fr.offsetMax = Vector2.zero;
        return fr;
    }


    /// <summary>
    /// 파츠 슬롯 4칸. 내용은 <see cref="RangedPartsState"/>가 정하고, 클릭하면 강화 대상으로 선택된다.
    /// 슬롯 해금 수는 원거리 무기 강화 레벨에 종속되므로 잠긴 칸은 회색으로 남는다.
    /// </summary>
    private void BuildRangedParts(Transform c)
    {
        // 5행 리스트. 행 = 파츠 정의 목록의 인덱스이며 슬롯이 아니다 —
        // 파츠는 항상 5종 전부 존재하고 레벨(0=꺼짐)만 다르다.
        var data = Managers.WeaponParts;

        for (int i = 0; i < PartRows; i++)
        {
            float ry = RxBodyY + i * (RxRowH + RxRowGap);

            var row = ShopUIStyle.MakeImage(c, $"PartRow{i}", new Color(0.10f, 0.08f, 0.13f, 1f));
            PlaceIn(row.rectTransform, RxPad, ry, RxColLW, RxRowH, StagePanelW, StagePanelH);
            // 납품 카드 아트(316×233)는 가로로 긴 행에 그대로 늘리면 테두리선이 뭉개진다 —
            // 런타임에 9-slice 사본을 만들어 입힌다(ApplyPartRowArt). 여기선 자리만 만든다.
            _partsSlots[i] = row;
            var rowFrame = ShopUIStyle.MakeImage(row.transform, "RowFrame", new Color(1f, 1f, 1f, 0f));
            ShopUIStyle.Stretch(rowFrame.rectTransform);
            rowFrame.raycastTarget = false;
            _partsFrames[i] = rowFrame;

            // 행 108px 안 3줄: 표식·이름·레벨 / 효과값 / 레벨 막대. 버튼은 오른쪽 세로 중앙.
            _slotKind[i] = MakeLabel(row.transform, "Mark", 20f, FontStyles.Bold,
                                     TextAlignmentOptions.Center, ShopUIStyle.Gold);
            PlaceIn(_slotKind[i].rectTransform, 14f, 14f, 26f, 32f, RxColLW, RxRowH);

            _slotName[i] = MakeLabel(row.transform, "Nm", 21f, FontStyles.Bold,
                                     TextAlignmentOptions.MidlineLeft, ShopUIStyle.TextPrimary);
            PlaceIn(_slotName[i].rectTransform, 48f, 12f, 210f, 36f, RxColLW, RxRowH);

            _slotLv[i] = MakeLabel(row.transform, "Lv", 18f, FontStyles.Bold,
                                   TextAlignmentOptions.MidlineLeft, ShopUIStyle.Gold);
            PlaceIn(_slotLv[i].rectTransform, 262f, 14f, 64f, 32f, RxColLW, RxRowH);

            _slotVal[i] = MakeLabel(row.transform, "Val", 17f, FontStyles.Normal,
                                    TextAlignmentOptions.MidlineLeft, TextMuted);
            PlaceIn(_slotVal[i].rectTransform, 48f, 52f, 278f, 26f, RxColLW, RxRowH);

            _slotBar[i] = BuildBar(row.transform, "LvBar", 48f, 86f, 278f, 8f, RxColLW, RxRowH);

            // 행 강화 버튼 — 누른 자리에서 결과(레벨·게이지)가 바로 갱신된다.
            _slotBtn[i] = MakeStyledButton(row.transform, "RowEnhance", "강화", out _slotBtnLbl[i]);
            PlaceIn((RectTransform)_slotBtn[i].transform, 334f, 24f, 94f, 60f, RxColLW, RxRowH);

            // 잠금·미해금 문구용 중앙 텍스트. 평시엔 꺼둔다.
            _partsMark[i] = ShopUIStyle.MakeText(row.transform, "Lock", 15f, FontStyles.Normal,
                                                 TextAlignmentOptions.Center, ShopUIStyle.TextDim);
            ShopUIStyle.Stretch(_partsMark[i].rectTransform);
            _partsMark[i].gameObject.SetActive(false);

            int idx = i;
            var btn = row.gameObject.AddComponent<Button>();
            ShopUIStyle.ApplyButtonColors(btn, row);
            btn.onClick.AddListener(() => SelectPartSlot(idx));

            // 호버 미리보기 — 손만 올려도 상세가 그 파츠를 보여준다. 클릭은 대상 고정 전용.
            var hover = row.gameObject.AddComponent<EventTrigger>();
            AddTrigger(hover, EventTriggerType.PointerEnter, () => { _hoverPartSlot = idx; RefreshRangedCard(); });
            AddTrigger(hover, EventTriggerType.PointerExit,  () => { _hoverPartSlot = -1;  RefreshRangedCard(); });
        }

        RefreshRangedParts();
    }

    private static void AddTrigger(EventTrigger t, EventTriggerType type, System.Action fn)
    {
        var e = new EventTrigger.Entry { eventID = type };
        e.callback.AddListener(_ => fn());
        t.triggers.Add(e);
    }

    // ── 투자 진척 · 파츠 지급 ───────────────────────────────

    /// <summary>마우스가 올라간 슬롯. -1이면 없음. 선택(_selectedPartSlot)과 별개로 상세만 미리 보여준다.</summary>
    private int _hoverPartSlot = -1;



    /// <summary>강화 대상으로 고른 파츠 행. -1이면 미선택.</summary>
    private int _selectedPartSlot = -1;

    /// <summary>
    /// 파츠 행 클릭 — 상세 판에 보일 파츠 선택 전용(다시 누르면 해제). 재련은 오른쪽 [재련] 하나(10-18 — 파츠는 카드로 고른다).
    /// index는 파츠 정의 목록의 인덱스다(슬롯이 아니다).
    /// </summary>
    private void SelectPartSlot(int index)
    {
        if (_v3Ready) return;   // 10-19 ⑰ — 행을 눌러 고르지 않는다(손을 올리면 상세만)
        var all = Managers.WeaponParts?.All;
        if (all == null || index < 0 || index >= all.Count) return;
        ShopUIStyle.PlaySfx(SoundEvent.UiSelect);

        if (_selectedPartSlot == index)
        {
            _selectedPartSlot = -1;
            RefreshRangedParts();
            RefreshRangedCard();
            return;
        }

        _selectedPartSlot = index;
        RefreshRangedParts();
        RefreshRangedCard();
    }

    /// <summary>5행을 파츠 정의 목록으로 채운다. 파츠 탭을 열거나 강화한 뒤 호출.</summary>
    private void RefreshRangedParts()
    {
        var state = RangedPartsState.Current;
        var all   = Managers.WeaponParts?.All;
        int have  = _controller != null ? _controller.FuelAmount : 0;

        if (_slotSummary != null && state != null)
            _slotSummary.text = Loc.F("켠 파츠 {0} / {1}   ·   보유 재료 {2}", state.ActiveCount, (all?.Count ?? 0), have);

        for (int i = 0; i < PartRows; i++)
        {
            if (_partsSlots[i] == null) continue;

            var def = all != null && i < all.Count ? all[i] : null;
            bool exists = def != null;

            SetSlotDetailVisible(i, exists);
            _partsMark[i].gameObject.SetActive(!exists);
            if (_slotBtn[i] != null) _slotBtn[i].gameObject.SetActive(false);   // 입구는 오른쪽 [재련] 하나(v3 10-15 · 행마다 강화는 10-18 재련 개편으로 없앴다)

            if (!exists)
            {
                // 정의가 없는 남는 행 — 데이터가 5종보다 적을 때만 보인다.
                _partsMark[i].text   = "";
                _partsSlots[i].color = new Color(0.09f, 0.07f, 0.11f, 1f);
                continue;
            }

            int level = state != null ? state.LevelOf(def.part_id) : 0;
            int max   = _v3Ready ? RangedPartsDraft.CapOf(def) : def.max_level > 0 ? def.max_level : Mathf.Max(1, level);   // 10-19 상한 Lv10(데이터 12가 아니다)
            bool on   = level > 0;

            // 꺼짐(Lv0)도 목록에 그대로 남긴다 — 없는 것과 안 켠 것은 다르다.
            _slotKind[i].text  = on ? "◆" : "◇";
            _slotKind[i].color = on ? UITheme.Thin.Ink : ShopUIStyle.TextDim;
            _slotName[i].text  = def.part_name;
            // 효과가 한눈에 — 꺼진 파츠는 켜면 얻는 것, 켠 파츠는 지금 → 다음 강화(09-29 사용자 「효과를 알 수 있는 디자인」).
            _slotVal[i].text   = _v3Ready ? ReforgeStepLine(def, level, brief: true) : PartStepLine(def, level, brief: true);
            _slotLv[i].text    = on ? $"Lv.{level}" : "—";
            SetBar(_slotBar[i], max > 0 ? (float)level / max : 0f);

            bool sel = !_v3Ready && i == _selectedPartSlot;   // 10-19 v3 — 금 강조 없음(읽기 전용)
            if (_v3Ready) StylePartRowV3(i, sel, on);
            else if (_partRowArt)
            {
                // 아트 행 — 바탕은 밝기로, 테두리는 선택(금빛) · 켬(흰) · 꺼짐(옅게)
                _partsSlots[i].color = sel ? Color.white : on ? new Color(0.88f, 0.88f, 0.88f, 1f) : new Color(0.72f, 0.72f, 0.72f, 1f);
                if (_partsFrames[i] != null)
                    _partsFrames[i].color = sel ? new Color(1f, 0.84f, 0.45f, 1f)
                                          : on  ? new Color(1f, 1f, 1f, 0.70f) : new Color(1f, 1f, 1f, 0.38f);
            }
            else
                _partsSlots[i].color = sel  ? new Color(0.18f, 0.14f, 0.09f, 1f)
                                     : on   ? new Color(0.12f, 0.10f, 0.15f, 1f)
                                            : new Color(0.09f, 0.07f, 0.11f, 1f);
            _slotName[i].color   = sel || on ? ShopUIStyle.TextPrimary : ShopUIStyle.TextDim;   // 고른 행은 금 테가 말한다

            // 기억의 제단에서 아직 열지 않은 파츠 — 재련 카드에 나오지 않는다. 꺼짐(◇)과 같은 모양이라 잠긴 줄 몰랐다
            // (10-24 사용자 「원거리 파츠의 해금이 필요한 내용은 제대로 표기 — 잠겨 있다던지 · 열려 있으면 재련할 수 있게」).
            if (!on && !RangedPartsDraft.IsUnlocked(def.part_id))
            {
                var node = RangedPartsDraft.UnlockNodeOf(def.part_id);
                string where = node != null ? MemoryAltarCatalog.Get(node)?.DisplayName ?? node : "기억의 제단";
                _slotKind[i].text  = "■";
                _slotKind[i].color = UITheme.Thin.InkA(0.30f);
                _slotName[i].color = UITheme.Thin.InkA(0.40f);
                _slotLv[i].text    = "잠김";
                _slotVal[i].text   = Loc.F("<color={0}>기억의 제단 「{1}」에서 연다</color>", HexMute, where);   // 열면 재련 카드에 나온다(긴 꼬리는 줄 끝에서 잘렸다)
                SetBar(_slotBar[i], 0f);
            }
        }
    }

    private void SetSlotDetailVisible(int i, bool on)
    {
        if (_slotKind[i] != null) _slotKind[i].gameObject.SetActive(on);
        if (_slotVal[i]  != null) _slotVal[i].gameObject.SetActive(on);
        if (_slotName[i] != null) _slotName[i].gameObject.SetActive(on);
        if (_slotLv[i]   != null) _slotLv[i].gameObject.SetActive(on);
        if (_slotBar[i]  != null) _slotBar[i].parent.gameObject.SetActive(on);
    }

    private static void SetBar(RectTransform fill, float ratio01)
    {
        if (fill == null) return;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(Mathf.Clamp01(ratio01), 1f);
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
    }

    /// <summary>카드용 짧은 종류 이름(카드 폭이 좁아 설명 부분은 뺀다).</summary>
    private static string PartKindShort(WeaponPartEntry def) => def.Kind switch
    {
        RangedPartKind.Split   => "분열",
        RangedPartKind.Pierce  => "관통",
        RangedPartKind.Explode => "폭발",
        RangedPartKind.Homing  => "유도",
        _                      => "거력",
    };

    /// <summary>
    /// 우측 강화 정보 — 위계: 성공률 한 숫자(72px) → 표 5줄(이름 | 값) → 연속·이벤트 → 직전 결과 → [강화하기 · 비용] → [진화].
    /// 탭마다 표의 이름이 바뀐다(무기: 필요 재료·성공 시… / 파츠: 확산·관통…) — 값 칸은 같은 필드를 쓴다.
    /// </summary>
    private void BuildInfoColumn(Transform w)
    {
        var panel = ShopUIStyle.MakeImage(w, "InfoPanel", ShopUIStyle.BandFill);
        Place(panel.rectTransform, InfoX, InfoY, InfoW, InfoH);
        ShopUIStyle.Skin(panel, _skin?.infoPanel, sliced: true);
        _infoGroup = panel.gameObject.AddComponent<CanvasGroup>();
        var p = panel.transform;

        _infoTitle = MakeLabel(p, "InfoTitle", 26f, FontStyles.Bold, TextAlignmentOptions.Center, ShopUIStyle.Gold);
        _infoTitle.text = "강화 정보";
        PlaceIn(_infoTitle.rectTransform, 0f, 26f, InfoW, 38f, InfoW, InfoH);

        _rateLabel = MakeLabel(p, "RateLabel", 18f, FontStyles.Normal, TextAlignmentOptions.Center, TextMuted);
        _rateLabel.text = "성공률";
        PlaceIn(_rateLabel.rectTransform, 0f, 72f, InfoW, 26f, InfoW, InfoH);

        _successText = ShopUIStyle.MakeText(p, "Rate", 72f, FontStyles.Bold, TextAlignmentOptions.Center, RateGold);
        _successText.richText = true;
        _successText.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(_successText.rectTransform, 0f, 98f, InfoW, 86f, InfoW, InfoH);

        var top = ShopUIStyle.MakeImage(p, "RowLineTop", RowLine);
        PlaceIn(top.rectTransform, RowPad, RowY0, RowW, 1f, InfoW, InfoH);
        _rowLabels = new TMP_Text[InfoRows];
        _costText       = InfoRow(p, 0);
        _detailSuccess  = InfoRow(p, 1);
        _detailFail     = InfoRow(p, 2);
        _detailJackpot  = InfoRow(p, 3);
        _milestoneLabel = InfoRow(p, 4);
        SetRowLabels(MeleeRowLabels);

        float y = RowY0 + InfoRows * RowH + 10f;
        _streakText = MakeLabel(p, "Streak", 16f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMuted);
        PlaceIn(_streakText.rectTransform, RowPad, y, RowW, 26f, InfoW, InfoH);
        _eventEffectText = MakeLabel(p, "EventEffect", 16f, FontStyles.Bold, TextAlignmentOptions.MidlineRight, ShopUIStyle.Gold);
        PlaceIn(_eventEffectText.rectTransform, RowPad, y, RowW, 26f, InfoW, InfoH);

        _resultText = MakeLabel(p, "Result", 18f, FontStyles.Bold, TextAlignmentOptions.Center, ShopUIStyle.TextPrimary);
        _resultText.richText = true;
        PlaceIn(_resultText.rectTransform, RowPad, y + 30f, RowW, 28f, InfoW, InfoH);
    }

    /// <summary>정보창 제목 — 탭에 따라 「강화 정보」 / 「발사 미리보기」.</summary>
    [SerializeField] private TMP_Text _infoTitle;

    // 표 격자 — 정보창(568×748) 기준. 행 52px(값은 두 줄까지 접힌다), 이름 칸 132px.
    private const int   InfoRows  = 5;
    private const float RowPad    = 38f, RowW = 492f, RowY0 = 196f, RowH = 52f, RowLabelW = 132f;
    // 무기 탭은 3줄만(09-29 사용자 「방해 요소가 많다」) — 성공 시는 무대 공격 줄, 다음 목표는 게이지 눈금이 말한다.
    // 10-18 재련 개편 — 잭팟 줄은 걷었다(빈 이름 · 빈 값).
    private static readonly string[] MeleeRowLabels  = { "필요 재료", "실패 시", "", "", "" };
    private static readonly string[] MaxedRowLabels  = { "상태", "다음", "마스터리", "", "" };
    private const int WeaponRowCount = 3;
    private static readonly string[] RangedRowLabels = { "확산", "관통", "폭발", "유도", "배율" };

    /// <summary>표 한 줄 — 왼쪽 이름(탭별로 바뀐다) · 오른쪽 값 · 아래 구분선.</summary>
    private TMP_Text InfoRow(Transform p, int i)
    {
        float y = RowY0 + i * RowH;
        _rowLabels[i] = MakeLabel(p, $"RowLabel{i}", 18f, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TextMuted);
        PlaceIn(_rowLabels[i].rectTransform, RowPad, y, RowLabelW, RowH, InfoW, InfoH);

        var t = MakeLabel(p, $"Row{i}", 20f, FontStyles.Bold, TextAlignmentOptions.MidlineRight, ShopUIStyle.TextPrimary);
        t.richText = true;
        PlaceIn(t.rectTransform, RowPad + RowLabelW, y, RowW - RowLabelW, RowH, InfoW, InfoH);

        var line = ShopUIStyle.MakeImage(p, $"RowLine{i}", RowLine);
        PlaceIn(line.rectTransform, RowPad, y + RowH - 1f, RowW, 1f, InfoW, InfoH);
        return t;
    }

    private void SetRowLabels(string[] labels)
    {
        if (_rowLabels == null) return;
        for (int i = 0; i < _rowLabels.Length && i < labels.Length; i++)
            if (_rowLabels[i] != null) _rowLabels[i].text = labels[i];
    }

    private Transform[] _rowLines;

    /// <summary>표에서 앞의 n줄만 보인다(이름 · 값 · 구분선). 무기 탭 3줄, 파츠 탭 5줄.</summary>
    private void SetRowCount(int n)
    {
        if (_rowLines == null)
        {
            _rowLines = new Transform[InfoRows];
            for (int i = 0; i < InfoRows; i++) _rowLines[i] = FindDeep($"RowLine{i}");
        }
        for (int i = 0; i < InfoRows; i++)
        {
            bool on = i < n;
            if (_rowLabels != null && i < _rowLabels.Length && _rowLabels[i] != null) _rowLabels[i].gameObject.SetActive(on);
            var val = RowValue(i);
            if (val != null) val.gameObject.SetActive(on);
            if (_rowLines[i] != null) _rowLines[i].gameObject.SetActive(on);
        }
        if (_v3Ready)
        {
            // v3 — 표는 원거리 탭(발사 미리보기 5줄)에만. 결과 문구는 버튼 위 고정 자리(LayoutV3Right)
            if (_rowLineTop != null) _rowLineTop.gameObject.SetActive(n > 0);
            return;
        }
        // 결과 문구는 표 바로 아래 — 3줄로 줄자 버튼 위 빈 칸 한가운데 떴다. 파츠 탭(5줄)은 연속·이벤트 줄 밑 그대로.
        float y0 = _compact ? CRowY0 : RowY0, rh = _compact ? CRowH : RowH;
        if (_resultText != null)
            PlaceIn(_resultText.rectTransform, RowPad, n >= InfoRows ? y0 + InfoRows * rh + 40f : y0 + n * rh + (_compact ? 4f : 18f),
                    RowW, 30f, InfoW, InfoHNow);
    }

    private TMP_Text RowValue(int i) => i switch
    {
        0 => _costText,
        1 => _detailSuccess,
        2 => _detailFail,
        3 => _detailJackpot,
        _ => _milestoneLabel,
    };

    private TMP_Text _rateBreak;

    /// <summary>
    /// 성공률 아래 한 줄 — 무엇이 확률을 움직였는지(기본 · 인장 · 화로 이벤트). 구운 프리팹에 없어 처음 쓸 때 만든다.
    /// 사용자(09-29) 「강화 확률 증가 내용과 이벤트 강화 확률 같은 건 즉시 피드백」.
    /// </summary>
    private TMP_Text EnsureRateBreak()
    {
        if (_rateBreak != null) return _rateBreak;
        var panel = _infoGroup != null ? _infoGroup.transform : FindDeep("InfoPanel");
        if (panel == null) return null;
        var found = panel.Find("RateBreak");
        _rateBreak = found != null ? found.GetComponent<TMP_Text>()
                                   : MakeLabel(panel, "RateBreak", 17f, FontStyles.Normal, TextAlignmentOptions.Center, TextMuted);
        Restyle(_rateBreak, UIWeight.Regular, UITheme.Thin.Body, MuteInk);
        _rateBreak.richText         = true;
        _rateBreak.textWrappingMode = TextWrappingModes.NoWrap;
        // 큰 숫자는 48 · Noto 300(10-11 — 72/64 굵은 숫자가 화면에서 가장 무거웠다) · 그 아래 한 줄 — 표 첫 줄과 겹치지 않게.
        if (_successText != null)
        {
            Restyle(_successText, UIWeight.Light, UITheme.Thin.H1, UITheme.Thin.Ink);
            _successText.enableAutoSizing = false;
            PlaceIn(_successText.rectTransform, 0f, _compact ? 66f : 94f, InfoW, _compact ? 66f : 74f, InfoW, InfoHNow);
        }
        PlaceIn(_rateBreak.rectTransform, 0f, _compact ? 134f : 168f, InfoW, 26f, InfoW, InfoHNow);
        TMPOutlineHelper.ApplySoftShadow(_rateBreak);
        return _rateBreak;
    }

    /// <summary>
    /// 강화하기(비용 포함) · 진화 — 정보창 아래쪽. 판단(성공률·표)을 읽은 자리에서 바로 누르게 한다.
    /// 강화하기 아트 629×172 → 470×128. 아트에 「강화하기」가 구워져 있어 코드 라벨은 끄고, 비용만 글자 오른쪽 빈자리에 얹는다.
    /// </summary>
    private void BuildActionsColumn(Transform w)
    {
        var p = _infoGroup.transform;

        _enhanceBtn = MakeStyledButton(p, "Enhance", "강화하기", out _enhanceLabel);
        PlaceIn((RectTransform)_enhanceBtn.transform, (InfoW - 470f) * 0.5f, 536f, 470f, 128f, InfoW, InfoH);
        SkinButton(_enhanceBtn, _skin?.enhanceButton, _enhanceLabel);
        _enhanceBtn.onClick.AddListener(OnEnhanceClicked);

        // 비용 — 아트의 글자는 폭의 72%까지 차 있다(실측). 그 오른쪽 빈자리에 재료 아이콘 + 숫자.
        // 아이콘은 숫자의 자식이다 — 비용이 없을 때(최대 강화) 아이콘만 덩그러니 남지 않게 통째로 감춘다.
        _enhanceCost = ShopUIStyle.MakeText(_enhanceBtn.transform, "Cost", 24f, FontStyles.Bold,
                                            TextAlignmentOptions.MidlineLeft, CostInk);
        _enhanceCost.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(_enhanceCost.rectTransform, 384f, 38f, 64f, 52f, 470f, 128f);
        var costIcon = ShopUIStyle.MakeImage(_enhanceCost.transform, "CostIcon", MatTint);
        PlaceIn(costIcon.rectTransform, -32f, 8f, 28f, 36f, 64f, 52f);
        costIcon.preserveAspect = true;
        ShopUIStyle.Skin(costIcon, _skin?.MaterialIcon);

        // 진화 — 진화가 있는 무기면 늘 보인다. 조건(최대 강화)을 채우기 전엔 잠겨서 "어디서 열리는지"를 말한다.
        _evolveBtn = MakeStyledButton(p, "Evolve", "◆ 진화", out _evolveLabel);
        PlaceIn((RectTransform)_evolveBtn.transform, (InfoW - 470f) * 0.5f, 674f, 470f, 52f, InfoW, InfoH);
        _evolveBtn.onClick.AddListener(ShowEvolvePanel);
        _evolveBtn.gameObject.SetActive(false);
    }

    /// <summary>
    /// 하단 대사 밴드 — 이 화면의 주역(의뢰서). 초상 · 이름 · 큰 흰 대사(27px) · 오른쪽 배지(돌발 이벤트 / 위험 구간).
    /// 결과에 대장장이가 반응하는 곳이 여기라, 강화 연출이 끝나는 자리도 여기다.
    /// </summary>
    private void BuildDialogueBand(Transform w)
    {
        var band = ShopUIStyle.MakeImage(w, "DialogueBand", ShopUIStyle.BandFill);
        Place(band.rectTransform, LogX, LogY, LogW, LogH);
        ShopUIStyle.Skin(band, _skin?.dialogueBand, sliced: true);   // 신규 「대장장이칸」
        _bandGroup = band.gameObject.AddComponent<CanvasGroup>();
        var b = band.transform;

        // 초상 — 대장장이 초상 아트가 없어 모루로 자리를 지킨다. 아트가 오면 Portrait의 Art 스프라이트만 바꾼다.
        var por = ShopUIStyle.MakeFrame(b, "Portrait", BronzeEdge, PortraitInk, 2f);
        PlaceIn((RectTransform)por.transform.parent, 26f, 10f, 88f, 88f, LogW, LogH);
        var porArt = ShopUIStyle.MakeImage(por.transform, "Art", ShopUIStyle.Gold);
        var mid = new Vector2(0.5f, 0.5f);
        ShopUIStyle.Anchor(porArt.rectTransform, mid, mid, mid, Vector2.zero, new Vector2(62f, 40f));
        porArt.preserveAspect = true;
        ShopUIStyle.Skin(porArt, _skin?.anvilIcon);

        var who = MakeLabel(b, "Speaker", 20f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, ShopUIStyle.Gold);
        who.text = "대장장이";
        who.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceIn(who.rectTransform, 134f, 0f, 104f, LogH, LogW, LogH);

        _dialogText = ShopUIStyle.MakeText(b, "Dialog", 27f, FontStyles.Normal,
                                           TextAlignmentOptions.MidlineLeft, Color.white);
        _dialogText.fontSizeMin = 20f;
        PlaceIn(_dialogText.rectTransform, 248f, 8f, 970f, LogH - 16f, LogW, LogH);
        _dialogText.text = "쇠는 두드릴수록 강해지지… 운이 따라준다면 말이야.";

        BuildEventBanner(b);
    }

    // ── 배지(대사 밴드 오른쪽) — 돌발 이벤트가 있으면 그 문구, 없으면 무기 탭의 도박 구간 경고 ──
    private void BuildEventBanner(Transform band)
    {
        var fill = ShopUIStyle.MakeFrame(band, "EventBanner", EventEdge, EventFill, 1.5f);
        var brt  = (RectTransform)fill.transform.parent;
        PlaceIn(brt, 1236f, 26f, 292f, 56f, LogW, LogH);
        _eventBanner = brt.gameObject;
        _eventBannerText = MakeLabel(fill.transform, "Text", 16f, FontStyles.Bold, TextAlignmentOptions.Center, EventInk);
        ShopUIStyle.Stretch(_eventBannerText.rectTransform, 6f);
        _eventBanner.SetActive(false);
    }

    // ── 진화 (10-01 개편 — 사용자 「장비에도 이름이 있고 성능이 묵직한 검 · 빠른 검이라, 진화 연출과 선택지가 제대로 만들어져야 해」) ──

    /// <summary>창 전체 암막 호스트만 만든다 — 카드 · 버튼은 처음 열 때 <see cref="EnsureEvolveContent"/>가 짓는다(구운 화면과 같은 경로).</summary>
    private void BuildEvolvePanel(Transform w)
    {
        var dim = ShopUIStyle.MakeImage(w, "EvolveDim", ChooserVeil, raycast: true);
        ShopUIStyle.Stretch(dim.rectTransform);
        _evolvePanel = dim.gameObject;
        _evolvePanel.SetActive(false);
    }

    /// <summary>현재 장착 무기의 진화 분기(WeaponEvolutionSO). 진화 불가면 빈 목록.</summary>
    private IReadOnlyList<WeaponEvolutionSO.Branch> CurrentBranches
    {
        get
        {
            var wd = _controller?.GetSlot(PlayerWeaponManager.Slot0);   // 진화는 근접 칸 무기 — 원거리를 들고 있어도(10-06)
            return wd?.evolution != null ? wd.evolution.Branches : System.Array.Empty<WeaponEvolutionSO.Branch>();
        }
    }

    private void ShowEvolvePanel()
    {
        if (_evolvePanel == null || _controller == null) return;

        var wd       = _controller.GetSlot(PlayerWeaponManager.Slot0);   // 진화는 근접 칸 — 활을 든 채 열어도 근접 기준(검토 I3)
        var branches = CurrentBranches;

        if (branches.Count == 0)
        {
            if (_controller.CanTemperForm(PlayerWeaponManager.Slot0, out _, out _)) { ShowTemperPanel(); return; }
            if (IsPromoteRoute(_controller.GetSlot(PlayerWeaponManager.Slot0))) { ShowLegendPanel(); return; }
            if (_resultText != null) _resultText.text = "<color=#9A8FB5>이 무기는 더 진화하지 않는다</color>";
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }

        EnsureEvolveContent();
        FitOverlayToV3(_evolvePanel);   // v3 — 판(1560×880) 안을 덮는다
        // 켠 뒤에 채운다 — 꺼진 채 처음 만든 글자는 TMP 초기화 전이라 폭을 0에 가깝게 재서 칩 테가 글자보다 작았다(10-08 실측 EV_1)
        _evolvePanel.transform.SetAsLastSibling();
        _evolvePanel.SetActive(true);
        int lv = wd?.enhanceLevel ?? 0;
        _evolveTitle.text = Loc.F("{0} — 진화할 무기를 고른다", Loc.T(wd?.displayName ?? Loc.T("무기")));   // 10-18 — 큰 버튼 [진화 — 무기 고르기]와 같은 말
        bool free = true;
        foreach (var b in branches) if (b != null && b.cost > 0) free = false;
        _evolveSub.text   = Loc.F("고른 검으로 바뀐다(되돌릴 수 없다) · 재련 {0}회와 증강 · 각인은 그대로 이어진다", Reforges(lv))
                          + (free ? " · 진화 비용 없음" : "");
        for (int k = 0; k < _evolveCards.Length; k++)
            FillEvolveCard(_evolveCards[k], k < branches.Count ? branches[k] : null, wd);
        PickEvolveCard(-1);

        _evolvePanel.transform.SetAsLastSibling();
        _evolvePanel.SetActive(true);
        ShopUIStyle.PlaySfx("shop_open");
    }

    /// <summary>진화 갈래의 성격 — 표식 · 색 · 한 줄. 한 줄은 무기 데이터(tagline)가 있으면 그것을.</summary>
    private static (string tag, Color tint, string line) Persona(WeaponSO so)
    {
        var (tag, tint, line) = so.weaponType switch
        {
            WeaponType.Katana     => ("빠른 검",   FastTint,  "짧고 빠른 연격으로 몰아친다"),
            WeaponType.Greatsword => ("묵직한 검", HeavyTint, "느리지만 넓고 무겁게 내려친다"),
            _                     => ("새 형(形)",  ShopUIStyle.Gold, ""),
        };
        return (tag, tint, string.IsNullOrEmpty(so.tagline) ? line : Loc.T(so.tagline));
    }

    /// <summary>
    /// 진화 뒤 수치 미리 보기 — 진화와 같은 규칙(차트 값으로 덮은 뒤 강화 단계 계승, PlayerWeaponManager.EvolveCurrentWeaponAsync).
    /// 무기 데이터를 실제로 만들지는 않는다 — 차트 덮어쓰기가 애니메이션 세트 사본을 만들어서.
    /// </summary>
    private static float[] PreviewStats(WeaponSO so, int enhanceLevel)
    {
        var entry = Managers.ServerEquipment?.GetById(so.name);
        float raw = entry != null ? entry.base_attack : so.baseAttack;
        return new[]
        {
            WeaponEnhanceCurve.Evaluate(raw, enhanceLevel, null),
            entry != null ? entry.attack_speed   : so.attackSpeed,
            entry != null ? entry.attack_range   : so.attackRange,
            entry != null ? entry.area_of_effect : so.areaOfEffect,
        };
    }

    private static string StatText(int i, float v) => i switch
    {
        0 => $"{v:0}",
        1 => Loc.F("{0:0.0#}/초", v),
        _ => $"{v:0.0#} m",
    };

    /// <summary>지금 무기 대비 — 네 수치 모두 클수록 좋다(빠르게 · 멀리 · 넓게).</summary>
    private static string DeltaText(int i, float d)
    {
        if (Mathf.Abs(d) < 0.005f) return "<color=#9A98A0>그대로</color>";
        string num = i == 0 ? $"{Mathf.Abs(d):0}" : $"{Mathf.Abs(d):0.0#}";
        return d > 0f ? $"<color=#7AD46E>▲ {num}</color>" : $"<color=#FF7A6A>▼ {num}</color>";
    }

    /// <summary>「~로 / ~으로」 — 받침이 있으면(ㄹ 받침 제외) 「으로」.</summary>
    private static string Ro(string word)
    {
        if (Loc.Current != Loc.Language.Korean) return string.Empty;   // 11-02 Q11 조사는 한국어에만
        if (string.IsNullOrEmpty(word)) return "로";
        char c = word[word.Length - 1];
        if (c < 0xAC00 || c > 0xD7A3) return "로";
        int jong = (c - 0xAC00) % 28;
        return jong == 0 || jong == 8 ? "로" : "으로";
    }

    private void HideEvolvePanel()
    {
        if (_evolvePanel != null) _evolvePanel.SetActive(false);
    }

    private void OnBranchClicked(int branch) => EvolveAsync(branch).Forget();

    /// <summary>
    /// 진화 실행 + 연출 — 포커스 → 무기가 달아오름 → 망치 두 번 → 금빛 판정 빛 아래 새 형태로 바뀌며 부풂 → 「성격 / 이름」 도장.
    /// 무기 교체(새 무브셋 클립 미리 읽기 포함)는 망치질과 겹쳐 돌리고, 공개는 판정 빛 아래에서 한다(새 그림이 순간 등장하지 않게).
    /// 강화 레벨 · 각인은 계승된다(PlayerWeaponManager가 처리).
    /// </summary>
    private async UniTaskVoid EvolveAsync(int branchIndex)
    {
        var branches = CurrentBranches;
        if (branchIndex < 0 || branchIndex >= branches.Count)
        {
            HideEvolvePanel();
            if (_resultText != null) _resultText.text = "<color=#FF7A6A>진화 분기가 없다</color>";
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }

        var b  = branches[branchIndex];
        var wm = _controller?.Run?.Player?.WeaponManager;
        if (wm != null && wm.CurrentSlotIndex != PlayerWeaponManager.Slot0)
            await wm.SwitchToSlotAsync(PlayerWeaponManager.Slot0);   // 진화는 근접 칸 — EvolveCurrentWeaponAsync가 들고 있는 칸을 바꾸므로 먼저 쥔다
        var wd = wm?.CurrentWeaponData;
        if (wm == null || wd == null) { HideEvolvePanel(); return; }
        if (wm.CurrentSlotIndex != PlayerWeaponManager.Slot0)   // 전환 중이라 못 바꿨다 — 그대로 진화하면 원거리 칸이 바뀐다(검토 M1)
        {
            HideEvolvePanel();
            if (_resultText != null) _resultText.text = "<color=#FF7A6A>무기를 바꾸는 중 — 잠시 뒤 다시</color>";
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }

        // 조건: 강화 레벨
        // 거절 사유는 진화 패널이 <b>덮고 있는</b> 정보창에 뜬다 — 패널을 닫아야 그 줄이 보인다
        // (성공 경로와 같은 처리).
        if (!WeaponEvolutionSO.IsUnlocked(b, wd.enhanceLevel))
        {
            HideEvolvePanel();
            if (_resultText != null)
                _resultText.text = Loc.F("<color=#FF7A6A>재련 {0}회 이상이어야 한다</color>", Reforges(b.requiredEnhanceLevel));
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }

        // 조건: 재료(설정된 경우만 차감)
        var fuel = _controller.Run?.FuelBank;
        if (b.cost > 0 && !(fuel?.TrySpend(FuelKind.EnhanceMaterial, b.cost) ?? false))
        {
            HideEvolvePanel();
            if (_resultText != null) _resultText.text = "<color=#FF7A6A>재료가 부족하다</color>";
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }

        HideEvolvePanel();
        if (_activeTab != 0) SelectTab(0);   // 무대는 근접 탭에 있다
        _animating = true;
        HideStageResult();

        bool ok;
        try
        {
            var evolving = wm.EvolveCurrentWeaponAsync(b, this.GetCancellationTokenOnDestroy());
            _heatLevel01 = 1f;   // 무기가 끝까지 달아오른다(앰비언트 루프가 천천히 따라간다)
            await ForgeStrikeAsync();
            await Hold(EvolveStrikeGap);
            await ForgeStrikeAsync();
            ok = await evolving;
            if (ok) await EvolveRevealAsync(b);
        }
        catch (System.OperationCanceledException) { return; }

        ApplyFocus(0f);
        HideHammer();
        _animating = false;
        _skipAnim  = false;

        if (ok)
        {
            var (tag, _, _) = Persona(b.target);
            // ⑧ 환영 이식(10-18) — 무형검 증강이 남았으면 등 뒤 환영이 이어서 쓴다는 것을 결과 글에 한 번
            int phantom = 0;
            var evolved = wm.CurrentWeaponData;
            if (MeleeAugmentCatalog.HasPhantom(evolved))
                foreach (var (id, _) in evolved.AugmentList())
                    if (MeleeAugmentCatalog.RunsAsPhantom(MeleeAugmentCatalog.Get(id), evolved)) phantom++;
            if (_resultText != null) _resultText.text = Loc.F("<color=#9D7EE6>진화 — {0} · {1}</color>", Loc.T(b.target.displayName), tag)
                                                      + (phantom > 0 ? Loc.F("  ·  <color=#C9D3E6>무형검 환영이 증강 {0}개를 이어서 씀</color>", phantom) : "");   // 결과 칸은 한 줄(30px · NoWrap · 자동 크기)
            Say(_controller.GetDialogue(CrucibleMood.Evolve));
        }
        else
        {
            // 실패 시 재료 환불(차감했다면)
            if (b.cost > 0) fuel?.Add(FuelKind.EnhanceMaterial, b.cost);
            if (_resultText != null) _resultText.text = "<color=#FF7A6A>진화에 실패했다</color>";
            ShopUIStyle.PlaySfx("shop_reject");
        }

        RefreshAll();
        if (ok && TryShowEngraveOffer()) { _queued = null; return; }   // 진화한 무기의 스킬에 고를 거리가 생길 수 있다

        // 연출 중 눌린 강화는 진화가 반영된 뒤에 이어 실행한다(강화 연출과 같은 규칙).
        var next = _queued;
        _queued = null;
        next?.Invoke();
    }

    /// <summary>공개 — 금빛 판정 빛 아래에서 새 그림 · 이름 · 공격력으로 바뀌고, 불꽃과 「성격 / 이름」 도장.</summary>
    private async UniTask EvolveRevealAsync(WeaponEvolutionSO.Branch b)
    {
        var (tag, tint, _) = Persona(b.target);
        ShopUIStyle.PlaySfx("crucible_evolve");   // 진화는 강화 성공보다 한 급 위(10-12 C6)
        HitFeelService.HitStop(0.6f, 0.05f);
        FlashStage(StageFlashSuccess);
        RefreshAll();
        BurstSparks(JackpotSparks, SparkJackpot, StrikeX, StrikeYNow);
        ShowStageResult($"<size=55%><color=#{ColorUtility.ToHtmlStringRGB(tint)}>{tag}</color></size>\n{Loc.T(b.target.displayName)}",
                        EvolveStampSize, SuccessPopScale);
        if (_v3Ready)
        {
            // v3 이정표 1.5초 — 새 형태가 부풀고 · 초점 펀치 · 형 칸(이제 「단련」)이 두 번 빛난다
            await UniTask.WhenAll(PopWeaponAsync(), FocusAsync(false), PunchFocalAsync(_v3Focal, FormInk, V3SuccessDur, V3PunchAmp),
                                  MilestoneGlowAsync(V3MilestoneDur));
            return;
        }
        await UniTask.WhenAll(PopWeaponAsync(), FocusAsync(false));
        await Hold(SettleDur * 2f);
    }

    /// <summary>재련소 검 그림(10-30) — 진화 전(분기가 남은 무기) = 무형검, 그 뒤 = 카타나 · 대검. 그림이 없으면 무기 아이콘.</summary>
    private static Sprite WeaponArt(WeaponData w)
    {
        if (w == null) return null;
        Sprite art = w.evolution != null && w.evolution.Branches.Count > 0 ? s_namelessArt
                   : w.weaponType == WeaponType.Katana     ? s_katanaArt
                   : w.weaponType == WeaponType.Greatsword ? s_greatswordArt
                   : null;
        return art != null ? art : w.icon;
    }

    private async UniTaskVoid LoadWeaponArtAsync()
    {
        if (s_weaponArtTried || Managers.AddressableManager == null) return;
        s_weaponArtTried = true;
        s_namelessArt   = await Managers.AddressableManager.TryLoadAssetAsync<Sprite>(NamelessArtKey);
        s_katanaArt     = await Managers.AddressableManager.TryLoadAssetAsync<Sprite>(KatanaArtKey);
        s_greatswordArt = await Managers.AddressableManager.TryLoadAssetAsync<Sprite>(GreatswordArtKey);
        if (this != null && _controller != null) RefreshAll();
    }

    /// <summary>새 형태가 작게 맺혔다가 한 번 부풀고 제자리 — 판정 빛이 걷히는 동안(순간 등장 없이).</summary>
    private async UniTask PopWeaponAsync()
    {
        if (_weaponImg == null) return;
        var rt = _weaponImg.rectTransform;
        float t = 0f;
        while (t < EvolvePopDur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / EvolvePopDur);
            float s = k < 0.6f ? Mathf.Lerp(0.72f, 1.10f, k / 0.6f) : Mathf.Lerp(1.10f, 1f, (k - 0.6f) / 0.4f);
            rt.localScale = Vector3.one * s;
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        rt.localScale = Vector3.one;
    }

    // ── 들어올 때 고르기 (10-01 사용자 「근거리 페이즈를 처음에 고정하기보다 선택을 주는 게 좋아 보여」) ──

    /// <summary>
    /// 재련소에 들어오면 먼저 무엇을 벼릴지 고른다. 예전엔 늘 근거리 탭으로 열려, 같은 강화재료를 근거리에 쓰는 동안
    /// 다음 페이지의 원거리 파츠 비용을 모른 채 재료가 떨어졌다. 매 방문 뜬다 — 재료 · 비용이 방문마다 달라 두 쪽 비교를 겸한다.
    /// 머리줄(재화 · 탭 · 나가기)과 대사 밴드는 덮지 않는다. 카드나 탭을 누르면 걷히고, ESC는 지금처럼 재련소를 나간다.
    /// </summary>
    private void ShowChooser()
    {
        EnsureChooser();
        _chooser.transform.SetAsLastSibling();
        _chooser.SetActive(true);
    }

    // 고르기 카드(10-11 v2) — 두 장이 같은 형식 네 줄: 머리(무엇 · 대상) → 큰 수(48 · 300) → 성공 · 하락 → 비용. 왼쪽 정렬.
    // 예전엔 굵은 글 6줄 가운데 정렬 + 3px 테 + 15px 후광이 두 장에 똑같이 켜져 「어느 쪽」을 말하지 못했다(리서치 C §1).
    private const float ChCardW = 640f, ChCardH = 460f, ChGap = 64f, ChPad = 48f, ChHeadH = 112f;   // 10-19 높이 360 → 460(판 720에서 위아래 124씩 비었다)
    private const float ChCornerPx = 42f, ChFrameInset = 24f;   // 10-19 쇠 틀 — 9칸 모서리 크기 · 금 테를 들이는 거리
    private const float ChooserArtAlpha = 0.9f;                   // 10-22 카드 그림 — 글자(흰 · 그림자)가 올라가도 읽히게 살짝 눌러 둔다

    private void EnsureChooser()
    {
        if (_chooser != null) return;
        var host = _v3Ready ? _v3Root : _window != null ? (Transform)_window : transform;
        float top    = _compact ? GtY : StageY;   // 줄인 판이면 성장 길까지 덮는다(10-08)
        float bottom = _compact ? StageY + BodyShift + CStageH : StageY + StagePanelH;
        float bodyW  = InfoX + InfoW - StageX, bodyH = bottom - top;
        if (_v3Ready) { bodyW = V3W - V3LeftX * 2f; bodyH = V3BoardH; }   // v3 — 두 판 자리만 덮는다(머리 · 아래 말풍선은 그대로)
        var dim = ShopUIStyle.MakeImage(host, "ForgeChooser", _v3Ready ? V3Base : ChooserVeil, raycast: true);
        if (_v3Ready) PlaceIn(dim.rectTransform, V3LeftX, V3BoardY, bodyW, bodyH, V3W, V3H);
        else          Place(dim.rectTransform, StageX, top, bodyW, bodyH);
        _chooser = dim.gameObject;
        var d = dim.transform;

        // 제목 · 한 줄 · 카드 두 장을 한 덩어리로 세로 가운데
        float y0 = Mathf.Max(24f, (bodyH - ChHeadH - ChCardH) * 0.5f);
        var title = ThinText(d, "ChooserTitle", UITheme.Thin.H2, UIWeight.Medium, TextAlignmentOptions.Center, UITheme.Thin.Ink);
        title.text = "무엇을 재련할까";   // 10-19 ⑰ — 카드 「무기 재련 · 파츠 재련」과 같은 말
        PlaceIn(title.rectTransform, 0f, y0, bodyW, 48f, bodyW, bodyH);
        _chooserSub = ThinText(d, "ChooserSub", UITheme.Thin.Body, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.65f));
        _chooserSub.richText = true;
        PlaceIn(_chooserSub.rectTransform, 0f, y0 + 54f, bodyW, 28f, bodyW, bodyH);

        float left = (bodyW - ChCardW * 2f - ChGap) * 0.5f;
        for (int k = 0; k < 2; k++)
        {
            int tab = k;
            var bg = ShopUIStyle.MakeImage(d, k == 0 ? "ChooseMelee" : "ChooseRanged", _v3Ready ? V3Card : CardSolid, raycast: true);
            var c  = bg.rectTransform;
            PlaceIn(c, left + k * (ChCardW + ChGap), y0 + ChHeadH, ChCardW, ChCardH, bodyW, bodyH);
            var chooserArt = UISkin.Crucible?.ChooserCardFrame;
            if (chooserArt != null)
            {
                // 10-19 ⑯ 쇠 틀 가로 카드(9칸 · 바탕 포함) — 준비 · 고른 금 테는 쇠 테 안쪽(테 두께 ≈ 22px)
                ShopUIStyle.Skin(bg, chooserArt, sliced: true);
                if (chooserArt.border.x > 0f) bg.pixelsPerUnitMultiplier = chooserArt.border.x / ChCornerPx;
            }
            // 10-22 ⑦ 카드 그림(힉스필드) — 쇠 틀 안쪽 오른쪽 · 왼쪽은 그림 자체가 투명하게 흐려져 글자 자리가 비어 있다.
            //   두 카드가 글자만이라 한눈에 갈리지 않았다(사용자 「처음 재련소를 눌렀을 때 선택지 — 가시성 좋은 리소스」).
            var cardArt = k == 0 ? UISkin.Crucible?.ChooserMeleeArt : UISkin.Crucible?.ChooserRangedArt;
            if (cardArt != null)
            {
                var art = ShopUIStyle.MakeImage(c, "Art", Color.white, raycast: false);
                art.sprite = cardArt;
                art.preserveAspect = true;
                var artRt = art.rectTransform;
                artRt.anchorMin = new Vector2(0f, 0f); artRt.anchorMax = new Vector2(1f, 1f);
                artRt.offsetMin = new Vector2(ChCardW * 0.30f, ChFrameInset); artRt.offsetMax = new Vector2(-ChFrameInset, -ChFrameInset);
                art.color = new Color(1f, 1f, 1f, ChooserArtAlpha);
            }
            _chooseFrame[k] = UIThinFrame.Create(c, ThinShape.Square,
                chooserArt != null ? new Vector2(ChCardW - ChFrameInset * 2f, ChCardH - ChFrameInset * 2f) : new Vector2(ChCardW, ChCardH));

            _chooseName[k]  = ChooserLine(c, "Head", UITheme.Thin.Title, UIWeight.Medium,  UITheme.Thin.Ink, 52f, 36f);    // 10-19 카드가 커진 만큼 줄 사이도
            _chooseBig[k]   = ChooserLine(c, "Big",  UITheme.Thin.H1,    UIWeight.Light,   UITheme.Thin.Ink, 132f, 72f);
            _chooseLine1[k] = ChooserLine(c, "Rate", UITheme.Thin.Lead,  UIWeight.Regular, UITheme.Thin.Ink, 252f, 32f);
            _chooseLine2[k] = ChooserLine(c, "Cost", UITheme.Thin.Body,  UIWeight.Regular, UITheme.Thin.InkA(0.75f), 302f, 28f);

            // 「눌러서 들어간다」는 손을 올렸을 때만 — 늘 떠 있으면 두 카드의 같은 자리에 같은 글이 한 줄씩 더 쌓인다
            var hint = ChooserLine(c, "Hint", UITheme.Thin.Small, UIWeight.Regular, UITheme.Thin.InkA(0.55f), ChCardH - 48f, 24f);
            hint.alignment = TextAlignmentOptions.MidlineRight;
            hint.text = "눌러서 들어간다  ▶";
            _chooseHint[k] = hint.gameObject.AddComponent<CanvasGroup>();
            _chooseHint[k].alpha = 0f;

            var btn = bg.gameObject.AddComponent<Button>();
            ShopUIStyle.ApplyButtonColors(btn, bg);
            btn.onClick.AddListener(() => ClickTab(tab));
            _chooseCard[k] = btn;
            var hover = bg.gameObject.AddComponent<EventTrigger>();
            AddTrigger(hover, EventTriggerType.PointerEnter, () => ShowChooseHint(tab, true));
            AddTrigger(hover, EventTriggerType.PointerExit,  () => ShowChooseHint(tab, false));
        }
        if (_v3Ready)
        {
            // v3 — 본문 최소 16(안내 15 · 자동 크기 바닥 15를 올린다)
            foreach (var t in _chooser.GetComponentsInChildren<TMP_Text>(true))
            {
                if (t.fontSize < FMin) t.fontSize = FMin;
                t.fontSizeMax = Mathf.Max(t.fontSizeMax, FMin);
                t.fontSizeMin = Mathf.Max(t.fontSizeMin, FMin);
            }
        }
        _chooser.SetActive(false);
    }

    /// <summary>카드 한 줄 — 톤 v2 글자 · 왼쪽 정렬. 긴 이름 · 비용 줄은 칸 안에서만 줄인다(15 아래로는 안 간다).</summary>
    private static TMP_Text ChooserLine(RectTransform c, string name, float size, UIWeight weight, Color color, float y, float h)
    {
        var t = ThinText(c, name, size, weight, TextAlignmentOptions.MidlineLeft, color);
        t.richText         = true;
        t.enableAutoSizing = true;
        t.fontSizeMax      = size;
        t.fontSizeMin      = Mathf.Min(size, Mathf.Max(UITheme.Thin.Small, size * 0.75f));
        PlaceIn(t.rectTransform, ChPad, y, ChCardW - ChPad * 2f, h, ChCardW, ChCardH);
        return t;
    }

    private void ShowChooseHint(int k, bool on)
    {
        var g = _chooseHint[k];
        if (g == null) return;
        if (isActiveAndEnabled) FadeGroupAsync(g, on ? 1f : 0f).Forget();
        else g.alpha = on ? 1f : 0f;
    }

    /// <summary>
    /// 카드 두 장 — 같은 네 줄(머리 · 큰 수 · 성공 · 비용)이라 나란히 견줘진다. 할 수 있는 쪽은 1px 금 테(준비됨)가 그려진다 — 후광 없음.
    /// </summary>
    private void RefreshChooser()
    {
        if (_chooser == null || !_chooser.activeSelf || _controller == null) return;
        int fuel = _controller.FuelAmount;
        string ev = _controller.HasEvent ? Loc.F(" · 화로 {0}", _controller.EventEffectDesc) : "";
        _chooserSub.text = Loc.F("두 쪽이 같은 강화재료를 쓴다 · 보유 {0}{1}", fuel, ev);

        int m = PlayerWeaponManager.Slot0;
        var w = _controller.GetSlot(m);
        _chooseName[0].text = "무기 재련" + ChooseSub(w != null ? Loc.T(w.displayName) : "근거리 무기 없음");
        if (w == null)
        {
            _chooseBig[0].text   = "—";
            _chooseLine1[0].text = _chooseLine2[0].text = "";
        }
        else if (EvolveFirstAt(w.enhanceLevel))
        {
            // 10-18 — 무형검이 진화할 수 있으면 첫 화면도 진화를 먼저 말한다(들어가면 큰 버튼이 [진화 — 무기 고르기])
            int ec = EvolveCostAt(w.enhanceLevel);
            _chooseBig[0].text   = Loc.F("재련 {0}회 <size=50%><color={1}>진화</color></size>", Reforges(w.enhanceLevel), HexForm);
            _chooseLine1[0].text = Loc.F("<color={0}>◆ 다른 검으로 진화할 수 있다</color>", HexForm);
            _chooseLine2[0].text = (ec > 0 ? CostLine("진화", ec, fuel, "") : "진화 비용 없음") + Loc.F(" · 재련 {0}회와 증강은 그대로 이어진다", Reforges(w.enhanceLevel));
        }
        else if (w.enhanceLevel >= _controller.MaxAt(m))
        {
            _chooseBig[0].text   = Loc.F("재련 {0}회 <size=50%><color={1}>최대</color></size>", Reforges(w.enhanceLevel), HexMute);
            _chooseLine1[0].text = _controller.CanPromote(m) || _controller.CanEvolve(m) || _controller.CanTemperForm(m, out _, out _)
                                 ? Loc.F("<color={0}>◆ 진화 · 단련 · 승급을 고를 수 있다</color>", HexForm) : "더 올릴 수 없다";
            _chooseLine2[0].text = "";
        }
        else
        {
            // 10-18 재련 개편 — 실패 · 하락 없음 · +3 확정 · 증강 고르기
            int cost = _controller.ReforgeCost(false);
            int to   = Mathf.Min((w.enhanceLevel / WeaponReforgeService.MeleeStep + 1) * WeaponReforgeService.MeleeStep, _controller.MaxAt(m));
            _chooseBig[0].text   = Loc.F("재련 {0}회 <color={1}>→ {2}회</color>", Reforges(w.enhanceLevel), HexUp, Reforges(to));
            _chooseLine1[0].text = "실패 없음 · 공격력이 오르고 증강 카드 1장을 고른다";
            _chooseLine2[0].text = CostLine(Loc.F("이번 방문 {0}번째 재련", _controller.ReforgeCountThisVisit + 1), cost, fuel, "");
        }

        var rw    = _controller.GetSlot(PlayerWeaponManager.Slot1);
        var state = RangedPartsState.Current;
        _chooseName[1].text  = "파츠 재련" + ChooseSub(rw != null ? Loc.T(rw.displayName) : "원거리 무기");
        _chooseBig[1].text   = Loc.F("파츠 {0} <size=50%><color={1}>/ {2} 켬</color></size>", state.ActiveCount, HexMute, Managers.WeaponParts?.All?.Count ?? 0);
        // 10-18 재련 개편 — 파츠 카드 3장 중 하나(새 파츠 = Lv1 · 가진 파츠 = 다음 눈금)
        bool rangedOk = _controller.CanReforge(true, out string rangedWhy);
        int  rCost    = _controller.ReforgeCost(true);
        _chooseLine1[1].text = Loc.F("실패 없음 · 파츠 카드 {0}장 중 하나를 고른다", RangedPartsDraft.CardCount);
        _chooseLine2[1].text = rangedOk || fuel < rCost ? CostLine(Loc.F("이번 방문 {0}번째 재련", _controller.ReforgeCountThisVisit + 1), rCost, fuel, "")
                                                        : $"<color={HexMute}>{rangedWhy}</color>";

        _chooseFrame[0]?.SetState(MeleeActionable() ? ThinFrameState.Ready : ThinFrameState.Idle, animate: true);
        _chooseFrame[1]?.SetState(rangedOk ? ThinFrameState.Ready : ThinFrameState.Idle, animate: true);
    }

    /// <summary>머리 줄 꼬리 — 대상 이름(17 · 무채). 머리 24의 71%.</summary>
    private static string ChooseSub(string name) => $"  <size=71%><color={HexMute}>{name}</color></size>";

    /// <summary>「다음 강화 · 강화재료 1 · 지금 재료로 5번」 — 모자라면 비용 숫자만 빨강.</summary>
    private static string CostLine(string label, int cost, int have, string tail)
    {
        string c = have >= cost ? Loc.F("강화재료 {0}", cost) : Loc.F("강화재료 <color={0}>{1}</color>", HexDown, cost);
        return string.IsNullOrEmpty(tail) ? $"{label} · {c}" : $"{label} · {c} · {tail}";
    }

    /// <summary>
    /// 탭 안에서도 반대쪽에 할 수 있는 강화가 남았으면 그 탭에 금 ◆ — 한쪽만 올리다 다른 쪽을 놓치지 않게.
    /// 예전엔 탭에도 후광을 켜 [강화하기] 후광과 둘이 다퉜다(10-11 · 후광은 한 화면 한 곳).
    /// </summary>
    private void RefreshTabGlow()
    {
        TabReady(_tabWeaponImg, !Choosing && _activeTab != 0 && MeleeActionable());
        TabReady(_tabRangedImg, !Choosing && _activeTab != 1 && _controller != null && _controller.CanReforge(true, out _));
    }

    /// <summary>근거리 — 지금 재료로 강화하거나, 진화 · 승급을 고를 수 있는가.</summary>
    private bool MeleeActionable()
    {
        int m = PlayerWeaponManager.Slot0;
        if (_controller == null || _controller.GetSlot(m) == null) return false;
        if (_controller.CanPromote(m) || _controller.CanEvolve(m)) return true;
        if (_controller.CanTemperForm(m, out _, out int temperCost) && _controller.FuelAmount >= temperCost) return true;
        return _controller.CanReforge(false, out _);   // 10-18 재련 개편 — 재료 · 상한 · 카드 대기를 함께 본다
    }

    // ── 스킬 각인 (기획 스킬구성_재련소연결 A안 · 09-26 시범: 환영베기 2단계) ──

    /// <summary>
    /// 아직 안 고른 각인이 있으면 둘 중 하나를 고르는 화면을 띄운다(근접 → 원거리 순). 건너뛰기는 없다 —
    /// 창을 닫고 나가도 고를 거리는 무기 상태로 남아 다음에 재련소를 열 때 다시 묻는다.
    /// 고르기 전엔 행동 SO가 각인 없는 예전 분기로 돈다.
    /// </summary>
    private bool TryShowEngraveOffer()
    {
        if (_controller == null || (_engravePanel != null && _engravePanel.activeSelf)) return false;
        for (int i = PlayerWeaponManager.Slot0; i <= PlayerWeaponManager.Slot1; i++)
        {
            var w = _controller.GetSlot(i);
            if (!SkillEngravingService.TryGetPendingOffer(w, _engraveOptions, out var skill, out int tier)) continue;

            EnsureEngravePanel();
            _engraveWeapon = w;
            _engraveSkill  = skill;
            string skillName = string.IsNullOrEmpty(skill.skillName) ? skill.name : Loc.T(skill.skillName);
            string key = skill == w.skillE ? "E" : "R";
            _engraveEyebrow.text = Loc.F("{0} · {1} 스킬 {2}단계", Loc.T(w.displayName), key, tier);
            _engraveTitle.text   = Loc.F("{0} {1} — 효과 하나를 고른다", key, skillName);   // 10-30 「각인」만으로는 무엇인지 몰랐다
            // 기획은 「둘 중 하나」 — 같은 단계에 셋 이상 넣으면 앞의 둘만 보인다.
            for (int k = 0; k < 2; k++)
            {
                _engraveKind[k].text = $"{key} {skillName}";
                _engraveName[k].text = Loc.T(_engraveOptions[k].displayName);
                _engraveDesc[k].text = UIKeywordInk.Values(Loc.T(_engraveOptions[k].description));   // 수치만 Noto 500(10-15 설명 글 강조)
                string best = _engraveOptions[k].bestFor;
                _engraveBest[k].text = string.IsNullOrEmpty(best) ? "" : "◇ " + Loc.T(best);
                bool great = w.weaponType == WeaponType.Greatsword;   // 대검 = 속성 고리(호박색) · 카타나 = X자 베기(붉은 섬광)
                _engraveDiagram[k].Show(_engraveOptions[k].illustration, great ? UIProceduralSprites.Ring(0.09f, 64) : UISkin.Crucible?.EngraveSlash,   // 고리는 가늘게(0.22는 도넛처럼 무거웠다)
                                        skill.IconForTier(tier), great ? EgBurstTint : EgCutTint);
                SetBoxLine(_engraveEdge[k], UITheme.Thin.LineIdle);
            }
            _engravePanel.transform.SetAsLastSibling();
            _engravePanel.SetActive(true);
            ShopUIStyle.PlaySfx("shop_open");
            return true;
        }
        return false;
    }

    private void OnEngravePicked(int k)
    {
        if (_engraveWeapon == null || _engraveSkill == null || k >= _engraveOptions.Count) return;
        var def = _engraveOptions[k];
        bool ok = SkillEngravingService.Choose(_engraveWeapon, _engraveSkill, def.id);
        _engravePanel.SetActive(false);
        _engraveWeapon = null;
        _engraveSkill  = null;
        if (ok)
        {
            RunFlowController.Active?.SaveNow("crucible-engrave");
            if (_resultText != null) _resultText.text = Loc.F("<color=#9D7EE6>각인 — {0}</color>", Loc.T(def.displayName));
            ShopUIStyle.PlaySfx("enhance_success");
        }
        RefreshAll();
        TryShowEngraveOffer();   // E·R이 함께 열렸으면 이어서 묻는다
    }

    /// <summary>
    /// 진화 · 재련 뒤 스킬 효과 고르기(각인) — 제목 + 카드 두 장. 취소 버튼은 없다.
    /// 10-30 사용자 「처음 장비 진화를 하고 효과를 선택하는 팝업 — 리소스가 레거시」: 옛 상점 틀(굵은 금 제목 · 3px 회색 카드 ·
    /// 반투명 암막이라 뒤 재련 비용 「20」이 제목과 겹쳐 비쳤다)을 걷고 재련소 v3 톤 — 불투명 판 · 1px 금선 카드 · Noto 글자.
    /// </summary>
    private void EnsureEngravePanel()
    {
        if (_engravePanel != null) return;
        var host = _v3Ready ? _v3Root : _window != null ? (Transform)_window : transform;   // v3 — 판(1560×880) 안을 덮는다
        var veil = ShopUIStyle.MakeImage(host, "EngraveDim", EgVeil, raycast: true);
        ShopUIStyle.Stretch(veil.rectTransform);
        _engravePanel = veil.gameObject;

        // 10-30 사용자 「진화 직후 스킬 고르기는 있던 리소스를 활용해서」 — 증강 고르기 창과 같은 금 매듭 창(9칸 · 모서리 48px로 맞춘다)
        var panelImg = ShopUIStyle.MakeImage(veil.transform, "Panel", EgPanelC, raycast: true);
        var panel = panelImg.rectTransform;
        panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
        panel.anchoredPosition = Vector2.zero;
        panel.sizeDelta = new Vector2(EgPanelW, EgPanelH);
        var panelArt = UISkin.Crucible?.AugmentPanelFrame;
        if (panelArt != null)
        {
            ShopUIStyle.Skin(panelImg, panelArt, sliced: true);
            if (panelArt.border.x > 0f) panelImg.pixelsPerUnitMultiplier = panelArt.border.x / EgPanelCornerPx;
        }
        else UIThinBox.Create(panel, "Edge", Vector2.zero, Vector2.one, 0f, UITheme.Thin.LineActive, UITheme.Thin.TickGold, Color.clear);

        // 머리 — 무기 · 스킬 단계(작게) / 「R 환영베기 — 효과 하나를 고른다」(가운데) / 재련소 장식_1 금선(청동 마름모 양끝) / 규칙 한 줄
        _engraveEyebrow = NewText(panel, "EngraveEyebrow", 17f, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.6f));
        PlaceIn(_engraveEyebrow.rectTransform, EgPad, 40f, EgPanelW - EgPad * 2f, 26f, EgPanelW, EgPanelH);
        _engraveTitle = NewText(panel, "EngraveTitle", UITheme.Thin.H2, UIWeight.Medium, TextAlignmentOptions.Center, UITheme.Thin.Gold);
        PlaceIn(_engraveTitle.rectTransform, EgPad, 66f, EgPanelW - EgPad * 2f, 46f, EgPanelW, EgPanelH);
        var rule = ShopUIStyle.MakeImage(panel, "TitleRule", UITheme.Thin.LineActive);
        PlaceIn(rule.rectTransform, (EgPanelW - EgRuleW) * 0.5f, 118f, EgRuleW, EgRuleH, EgPanelW, EgPanelH);
        if (_skin?.decor1 != null) { ShopUIStyle.Skin(rule, _skin.decor1); rule.preserveAspect = true; }
        var sub = NewText(panel, "EngraveSub", 17f, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.62f));
        sub.text = "고른 효과가 이 스킬에 붙는다 · 고르면 바꿀 수 없다 · 재련 횟수와 증강은 그대로";
        PlaceIn(sub.rectTransform, EgPad, 132f, EgPanelW - EgPad * 2f, 28f, EgPanelW, EgPanelH);
        sub.textWrappingMode = TextWrappingModes.NoWrap;   // 11-03 영어가 창 양옆으로 잘렸다 — 한 줄에 줄여 넣는다
        sub.enableAutoSizing = true;
        sub.fontSizeMin = 12f;
        sub.fontSizeMax = 17f;

        float x0 = (EgPanelW - EgCardW * 2f - EgCardGap) * 0.5f;
        for (int k = 0; k < 2; k++)
        {
            int captured = k;
            var pick = BuildSkillChoiceCard(panel, k, x0 + k * (EgCardW + EgCardGap));
            pick.onClick.AddListener(() => OnEngravePicked(captured));
        }
        var foot = NewText(panel, "EngraveFoot", 16f, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.5f));
        foot.text = "카드를 누르면 고른다";
        PlaceIn(foot.rectTransform, EgPad, EgPanelH - 46f, EgPanelW - EgPad * 2f, 24f, EgPanelW, EgPanelH);
        _engravePanel.SetActive(false);
    }

    // 10-30 스킬 효과 고르기 창 — 증강 고르기 창(UI_MeleeAugmentPopup)과 같은 판 · 카드 치수와 색
    private const float EgPanelW = 1000f, EgPanelH = 736f, EgPad = 56f, EgPanelCornerPx = 48f;
    private const float EgCardW = 300f, EgCardH = 472f, EgCardGap = 64f, EgCardY = 176f, EgCardPad = 30f, EgFrameLineInset = 22f;
    private const float EgRuleW = 520f, EgRuleH = 18f;   // 재련소 장식_1(2452×82)을 제목 아래 금선으로
    private static readonly Color EgVeil   = new(0.02f, 0.02f, 0.035f, 0.80f);
    private static readonly Color EgPanelC = new(0.055f, 0.051f, 0.086f, 0.97f);
    private static readonly Color EgCardC  = new(0.090f, 0.086f, 0.140f, 1f);
    private static readonly Color EgKindC  = new(0.80f, 0.82f, 0.88f, 1f);
    private static readonly Color EgBestC  = new(1f, 0.80f, 0.302f, 0.78f);   // 금(얇은 톤) — 「언제 고르나」 한 줄
    private static readonly Color EgCutTint   = new(1f, 0.70f, 0.66f, 1f);    // 각인 그림 — 카타나 X자(붉은 섬광)
    private static readonly Color EgBurstTint = new(1f, 0.72f, 0.36f, 1f);    //   · 대검 속성 고리(호박색)
    private const float EgDiagramH = 150f;

    /// <summary>
    /// 스킬 효과 카드 — 세로 쇠 틀(augmentCardFrame) · 위: 스킬 이름 / 효과 이름 / 1px 선 / 그림(11-02) / 설명 / 언제 고르나 / 아래: 고르기 안내.
    /// 손을 올리면 안쪽 선이 밝아진다.
    /// </summary>
    private Button BuildSkillChoiceCard(RectTransform panel, int k, float x)
    {
        var bg = ShopUIStyle.MakeImage(panel, $"EngraveCard{k}", EgCardC, raycast: true);
        var rt = bg.rectTransform;
        PlaceIn(rt, x, EgCardY, EgCardW, EgCardH, EgPanelW, EgPanelH);
        var cardArt = UISkin.Crucible?.AugmentCardFrame;
        if (cardArt != null) ShopUIStyle.Skin(bg, cardArt);
        _engraveEdge[k] = UIThinBox.Create(rt, "Edge", Vector2.zero, Vector2.one, cardArt != null ? EgFrameLineInset : 0f,
                                           UITheme.Thin.LineIdle, cardArt != null ? Color.clear : UITheme.Thin.InkA(0.4f), Color.clear);
        float w = EgCardW - EgCardPad * 2f;

        _engraveKind[k] = NewText(rt, "Kind", 16f, UIWeight.Medium, TextAlignmentOptions.Center, EgKindC);
        PlaceIn(_engraveKind[k].rectTransform, EgCardPad, 40f, w, 24f, EgCardW, EgCardH);
        var name = NewText(rt, "Name", 28f, UIWeight.Medium, TextAlignmentOptions.Center, UITheme.Thin.Gold);
        name.enableAutoSizing = true;
        name.fontSizeMax = 28f;
        name.fontSizeMin = 20f;
        PlaceIn(name.rectTransform, EgCardPad, 68f, w, 40f, EgCardW, EgCardH);
        _engraveName[k] = name;
        var line = ShopUIStyle.MakeImage(rt, "Rule", UITheme.Thin.LineIdle);
        PlaceIn(line.rectTransform, EgCardPad + 20f, 116f, w - 40f, 1f, EgCardW, EgCardH);
        // 11-02 그림 칸(240×150) — 효과가 들어가는 모양을 되풀이한다
        var diagram = ShopUIStyle.MakeRect(rt, "Diagram", typeof(CanvasGroup));
        PlaceIn((RectTransform)diagram.transform, EgCardPad, 128f, w, EgDiagramH, EgCardW, EgCardH);
        _engraveDiagram[k] = diagram.AddComponent<UI_EngraveDiagram>();
        var desc = NewText(rt, "Desc", UITheme.Thin.Lead, UIWeight.Regular, TextAlignmentOptions.TopLeft, UITheme.Thin.InkA(0.85f));
        desc.textWrappingMode = TextWrappingModes.Normal;
        desc.enableAutoSizing = true;
        desc.fontSizeMax = UITheme.Thin.Lead;
        desc.fontSizeMin = 16f;
        desc.overflowMode = TextOverflowModes.Ellipsis;
        PlaceIn(desc.rectTransform, EgCardPad, 288f, w, 96f, EgCardW, EgCardH);
        _engraveDesc[k] = desc;
        var best = NewText(rt, "Best", 16f, UIWeight.Regular, TextAlignmentOptions.Center, EgBestC);
        PlaceIn(best.rectTransform, EgCardPad, 388f, w, 24f, EgCardW, EgCardH);
        best.textWrappingMode = TextWrappingModes.NoWrap;   // 영어 「When enemies are packed together」가 카드 폭에 꽉 찼다
        best.enableAutoSizing = true;
        best.fontSizeMin = 12f;
        best.fontSizeMax = 16f;
        _engraveBest[k] = best;
        var hint = NewText(rt, "Hint", 16f, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.55f));
        hint.text = "눌러서 고른다";
        PlaceIn(hint.rectTransform, EgCardPad, EgCardH - 54f, w, 24f, EgCardW, EgCardH);

        var btn = bg.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.None;
        var hover = bg.gameObject.AddComponent<EventTrigger>();
        var edge = _engraveEdge[k];
        AddTrigger(hover, EventTriggerType.PointerEnter, () => SetBoxLine(edge, UITheme.Thin.LineReady));
        AddTrigger(hover, EventTriggerType.PointerExit,  () => SetBoxLine(edge, UITheme.Thin.LineIdle));
        return btn;
    }

    private static string RomanTier(int t) => t switch { 2 => "Ⅱ", 3 => "Ⅲ", _ => "Ⅰ" };

    /// <summary>
    /// 고르기 카드(각인 · 전설 승급 공용) — 10-30 얇은 톤: 판보다 한 단계 밝은 남색 바탕 + 1px 금선 · 모서리 눈금 · Noto 글자
    /// (옛 3px 회색 상점 틀 · 굵은 금 이름은 레거시였다).
    /// </summary>
    private static Button BuildEngraveCard(Transform d, float xCenter, out TMP_Text nameText, out TMP_Text descText,
                                           string hintText = "눌러서 고른다")
    {
        var go = ShopUIStyle.MakeRect(d, "Engrave", typeof(Image));
        var rt = (RectTransform)go.transform;
        ShopUIStyle.Anchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                           new Vector2(xCenter, -20f), new Vector2(400, 320));
        var bg = go.GetComponent<Image>();
        bg.color = EngraveCardFill;
        bg.raycastTarget = true;
        UIThinBox.Create(rt, "Edge", Vector2.zero, Vector2.one, 0f, UITheme.Thin.LineActive, UITheme.Thin.TickGold, Color.clear);
        var c = go.transform;

        nameText = NewText(c, "Name", UITheme.Thin.Title + 2f, UIWeight.Medium, TextAlignmentOptions.Center, UITheme.Thin.Gold);
        ShopUIStyle.Anchor(nameText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                           new Vector2(0, -36), new Vector2(-40, 40));

        descText = NewText(c, "Desc", FLead, UIWeight.Regular, TextAlignmentOptions.Top, UITheme.Thin.Ink);
        descText.textWrappingMode = TextWrappingModes.Normal;
        ShopUIStyle.Anchor(descText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0.5f, 1),
                           new Vector2(0, -96), new Vector2(-56, 160));

        var hint = NewText(c, "Hint", FMin, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.55f));
        hint.text = hintText;
        ShopUIStyle.Anchor(hint.rectTransform, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0.5f, 0),
                           new Vector2(0, 24), new Vector2(-32, 26));

        var pick = go.AddComponent<Button>();
        ShopUIStyle.ApplyButtonColors(pick);
        return pick;
    }

    private static readonly Color EngraveCardFill = new(0.086f, 0.078f, 0.125f, 1f);   // (22,20,32) — v3 판(14,13,22)보다 한 단계 밝게

    // ── 전설 승급 (09-27 복원) ──

    /// <summary>진화 분기가 없는(마지막 형태) 검 — 끝에서 전설로 승급한다. 이미 승급했으면 아니다.</summary>
    private bool IsPromoteRoute(WeaponData w) =>
        w != null && string.IsNullOrEmpty(w.legendId) && CurrentBranches.Count == 0
        && (w.weaponType == WeaponType.Katana || w.weaponType == WeaponType.Greatsword);

    /// <summary>
    /// 전설 택1. 이 무기에 맞는 전설만 보이고(타입 필터), 기억의 제단이 아직 안 연 전설은 잠긴 칸에 이름과 해금처.
    /// 재료가 모자라면 값을 붉게 — 눌러도 거절 문구가 결과 칸에 뜬다.
    /// </summary>
    private void ShowLegendPanel()
    {
        var w = _controller?.GetSlot(PlayerWeaponManager.Slot0);
        if (w == null || !_controller.CanPromote(PlayerWeaponManager.Slot0)) return;
        if (_engravePanel != null && _engravePanel.activeSelf) return;   // 각인 택1이 먼저다(강제 선택)
        EnsureLegendPanel();
        foreach (var g in _legendCards) if (g != null) Destroy(g);
        _legendCards.Clear();

        var all     = _controller.Table != null ? _controller.Table.Legends : System.Array.Empty<EnhanceTableSO.LegendDef>();
        var allowed = _controller.Legends;
        var fit = new List<(EnhanceTableSO.LegendDef def, bool open)>();
        foreach (var legend in all)
        {
            if (legend.weaponFilter != WeaponType.None && legend.weaponFilter != w.weaponType) continue;
            bool open = System.Array.Exists(allowed, a => a.legendId == legend.legendId);
            fit.Add((legend, open));
        }
        if (fit.Count == 0) return;

        const float CardW = 400f, Gap = 40f;
        float startX = -(fit.Count * CardW + (fit.Count - 1) * Gap) * 0.5f + CardW * 0.5f;
        int have = _controller.FuelAmount;
        var node = MemoryAltarCatalog.Get(MemoryAltarCatalog.WeaponEvolve);
        var d = _legendPanel.transform;
        for (int i = 0; i < fit.Count; i++)
        {
            var (legend, open) = fit[i];
            float x = startX + i * (CardW + Gap);
            if (!open)
            {
                var locked = UILockedSlot.Build(d, $"LegendLocked_{legend.legendId}", new Vector2(x, -20f), new Vector2(CardW, 320f),
                    Loc.F("기억의 제단 「{0}」에서 해금", node?.DisplayName ?? Loc.T("전설 무기")));
                var lt = ShopUIStyle.FindDeep(locked.transform, "LockTitle");
                if (lt != null && lt.TryGetComponent<TMP_Text>(out var ltt)) ltt.text = Loc.T(legend.displayName);
                _legendCards.Add(locked);
                continue;
            }
            string id = legend.legendId;
            bool afford = have >= legend.promoteCost;
            var pick = BuildEngraveCard(d, x, out var nameText, out var descText, "눌러서 승급한다");
            nameText.text = Loc.T(legend.displayName);
            descText.text = UIKeywordInk.Values(Loc.F("공격력 +{0:0}%", (legend.attackBonusMult - 1f) * 100f)) + Loc.T("\n승급 재료 ")   // 효과 수치만 Noto 500(10-15)
                          + Loc.F("<color={0}>{1}</color>  (보유 {2})", (afford ? "#E8D9B0" : "#FF7A6E"), legend.promoteCost, have);
            pick.onClick.AddListener(() => { HideLegendPanel(); OnPromoteClicked(id); });
            Halo(pick, afford);   // 재료가 되면 은은한 불 — 재화를 쓰는 버튼 공통(10-01) · 8px(10-11)
            _legendCards.Add(pick.gameObject);
        }
        _legendPanel.transform.SetAsLastSibling();
        _legendPanel.SetActive(true);
        ShopUIStyle.PlaySfx("shop_open");
    }

    private void HideLegendPanel()
    {
        if (_legendPanel != null) _legendPanel.SetActive(false);
    }

    /// <summary>진화·각인 선택 화면과 같은 틀(창 전체 암막 + 제목). 승급은 선택이라 취소가 있다.</summary>
    private void EnsureLegendPanel()
    {
        if (_legendPanel != null) return;
        var host = _v3Ready ? _v3Root : _window != null ? (Transform)_window : transform;   // v3 — 판(1560×880) 안을 덮는다
        var dim = ShopUIStyle.MakeImage(host, "LegendDim", _v3Ready ? V3Base : new Color(0.02f, 0.02f, 0.04f, 0.97f), raycast: true);   // 10-30 각인 창과 같은 얇은 톤
        ShopUIStyle.Stretch(dim.rectTransform);
        _legendPanel = dim.gameObject;
        var d = dim.transform;

        var title = NewText(d, "LegendTitle", UITheme.Thin.H2, UIWeight.Medium, TextAlignmentOptions.Center, UITheme.Thin.Gold);
        title.text = "전설 승급 — 전설 검 하나를 고른다";
        ShopUIStyle.Anchor(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                           new Vector2(0, -150), new Vector2(1100, 50));
        var sub = NewText(d, "LegendSub", FLead, UIWeight.Regular, TextAlignmentOptions.Center, UITheme.Thin.InkA(0.7f));
        sub.text = "검에 전설의 이름이 붙고 공격력이 오른다 · 고르면 되돌릴 수 없다";
        ShopUIStyle.Anchor(sub.rectTransform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1),
                           new Vector2(0, -206), new Vector2(900, 30));

        var cancel = MakeStyledButton(d, "LegendCancel", "취소", out _);
        ShopUIStyle.Anchor((RectTransform)cancel.transform, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0),
                           new Vector2(0, 56), new Vector2(200, 50));
        cancel.onClick.AddListener(HideLegendPanel);
        _legendPanel.SetActive(false);
    }

    private void BuildLegendButtons()
    {
        foreach (var b in _legendBtns) if (b != null) Destroy(b.gameObject);
        _legendBtns.Clear();
        if (_controller == null || _promoteRow == null) return;

        foreach (var legend in _controller.Legends)
        {
            string legendId = legend.legendId;
            var btn = MakeStyledButton(_promoteRow, $"Legend_{legendId}", Loc.F("승급: {0}", Loc.T(legend.displayName)), out _);
            btn.onClick.AddListener(() => OnPromoteClicked(legendId));
            _legendBtns.Add(btn);
        }
    }

    private static Button MakeStyledButton(Transform parent, string name, string label, out TMP_Text labelText)
    {
        var go = ShopUIStyle.MakeRect(parent, name, typeof(Image), typeof(Button));
        var img = go.GetComponent<Image>();
        img.color = ShopUIStyle.BuyFill;
        var btn = go.GetComponent<Button>();
        ShopUIStyle.ApplyButtonColors(btn, img);
        labelText = ShopUIStyle.MakeText(go.transform, "Label", 18f, FontStyles.Bold,
                                         TextAlignmentOptions.Center, ShopUIStyle.Gold);
        labelText.text = label;
        ShopUIStyle.Stretch(labelText.rectTransform);
        return btn;
    }

    /// <summary>MakeText + 읽기 하한(16px) — 자동 크기가 칸에 맞추느라 16 아래로 내려가지 않게 묶는다.</summary>
    private static TMP_Text MakeLabel(Transform parent, string name, float size, FontStyles style,
                                      TextAlignmentOptions align, Color color)
    {
        var t = ShopUIStyle.MakeText(parent, name, size, style, align, color);
        t.fontSizeMin = Mathf.Min(size, 16f);
        return t;
    }

    /// <summary>
    /// 버튼에 아트를 얹는다. 재련소 버튼 아트(강화하기·전환·나가기·파츠 강화하기)는 <b>글자가 이미 구워져 있어</b>
    /// 아트가 붙는 순간 코드 라벨을 꺼야 한다 — 안 그러면 "강화하가기"처럼 두 벌이 겹쳐 읽힌다.
    /// 아트가 없을 때만 라벨이 남아 색 폴백에서도 무슨 버튼인지 알 수 있다.
    /// </summary>
    private static void SkinButton(Button btn, Sprite art, TMP_Text label = null, bool bakedLabel = true)
    {
        if (btn == null) return;
        if (art == null) return;

        var img = btn.GetComponent<Image>();
        ShopUIStyle.Skin(img, art, sliced: true);
        if (!bakedLabel) return;   // 글자 없는 판 아트 — 라벨을 그대로 둔다
        var lbl = label != null ? label : btn.GetComponentInChildren<TMP_Text>(true);
        if (lbl != null) lbl.gameObject.SetActive(false);
    }

    // ── 핸들러 ──────────────────────────────────────────────

    /// <summary>
    /// 연출 중 재입력 처리. 강화는 반복 행위라 매회 연출이 끝날 때까지 잠그면 대기가 곧 불편이 된다 —
    /// 다시 누르면 진행 중 연출을 즉시 완료(<see cref="_skipAnim"/>)시키고 그 동작을 예약해 이어서 실행한다.
    /// 결과·재료 차감은 컨트롤러가 이미 확정한 뒤이고 연출은 표시층 전용이라, 스킵해도 데이터는 그대로다.
    /// </summary>
    private bool QueueWhileAnimating(Action again)
    {
        if (!_animating) return false;
        _skipAnim = true;
        _queued   = again;   // 덮어쓰기 = 예약은 1개 — 연타가 쌓여 나중에 몰아서 터지지 않게
        return true;
    }

    private void OnEnhanceClicked()
    {
        if (_controller == null) return;
        if (QueueWhileAnimating(OnEnhanceClicked)) return;

        // 원거리 탭 = 파츠 재련(카드 3장 중 하나 · 10-18 재련 개편) — 고를 파츠를 미리 정하지 않는다.
        if (_activeTab == 1) { ReforgeRangedNow(); return; }

        // 10-18 사용자 「무형검에서 다른 검으로 형 진화를 자연스럽게 — 강화하다 강화 버튼에서 선택하는 걸로」 —
        // 무형검이 진화할 수 있으면 큰 버튼은 [진화 — 무기 고르기]다(RenderMeleeV3). 무형검 그대로 강화는 버튼 아래 작은 글(OnKeepEnhanceClicked).
        if (EvolveFirstAt(_controller.GetSlot(PlayerWeaponManager.Slot0)?.enhanceLevel ?? 0)) { ShowEvolvePanel(); return; }
        EnhanceMeleeNow();
    }

    /// <summary>
    /// 진화를 미루고 무형검 그대로 강화(10-18) — 큰 버튼이 [진화 — 무기 고르기]일 때 버튼 아래 작은 글이 부른다.
    /// 지금 규칙(무형검 상한 +12 · 진화 조건 +10)은 미루기를 막지 않는다 — 길은 남기되 주인공 자리에서 내렸다.
    /// </summary>
    private void OnKeepEnhanceClicked()
    {
        if (_controller == null || _activeTab != 0) return;
        if (QueueWhileAnimating(OnKeepEnhanceClicked)) return;
        EnhanceMeleeNow();
    }

    /// <summary>
    /// 근접 재련(10-18 · 설계 기획/RelicFairy_재련개편_설계_20261018.md) — 재료를 내면 강화 +3이 확정되고(실패 · 하락 없음) 증강 고르기 창이 열린다
    /// (창은 MeleeAugmentDraftHost가 연출이 끝난 뒤 연다). 연출은 예전 「성공」 길을 그대로 쓴다 — 망치 · 판정 빛 · 결과 도장.
    /// </summary>
    private void EnhanceMeleeNow()
    {
        V3SnapshotBefore();   // v3 — 망치가 닿기 전까지 보일 값(「다음」 · 형 칸)
        var w = _controller.GetSlot(PlayerWeaponManager.Slot0);
        int before = w?.enhanceLevel ?? 0, cost = _controller.ReforgeCost(false);
        EnhanceResult result;
        if (!_controller.CanReforge(false, out string why))
            result = EnhanceResult.Reject(why == "이미 최대 강화" ? EnhanceOutcome.RejectMaxed
                                        : _controller.FuelAmount < cost ? EnhanceOutcome.RejectNoFuel : EnhanceOutcome.RejectInvalid);
        else if (_controller.TryReforge(false))
            result = new EnhanceResult { outcome = EnhanceOutcome.Success, beforeLevel = before, afterLevel = w.enhanceLevel, spent = cost, chance = 1f };
        else
            result = EnhanceResult.Reject(EnhanceOutcome.RejectInvalid);
        PlayEnhanceSequence(result, EnhanceView.MeleeWeapon).Forget();
    }

    /// <summary>원거리 재련(10-18) — 재료를 내면 파츠 카드가 열린다(창은 호스트가 망치가 닿은 뒤 연다). 고르기 전엔 파츠가 바뀌지 않는다.</summary>
    private void ReforgeRangedNow()
    {
        if (!_controller.CanReforge(true, out string why))
        {
            if (_resultText != null) _resultText.text = $"<color=#FF7A6A>{why}</color>";
            ShopUIStyle.PlaySfx("shop_reject");
            return;
        }
        if (!_controller.TryReforge(true)) { ShopUIStyle.PlaySfx("shop_reject"); return; }
        RangedReforgeSequenceAsync().Forget();
    }

    private async UniTaskVoid RangedReforgeSequenceAsync()
    {
        _animating = true;
        try { await PartStrikeAsync(); }
        catch (System.OperationCanceledException) { return; }
        finally { _animating = false; }
        if (_resultText != null) _resultText.text = "<color=#7AD46E>재련 — 파츠 카드 하나를 고른다</color>";
        RefreshAll();
    }

    private void OnPartCardChosen(RangedPartOffer card)
    {
        if (_resultText != null && card.Def != null)
            _resultText.text = card.isNew ? Loc.F("<color=#7AD46E>{0} — 새로 켬 · Lv{1}</color>", Loc.T(card.Def.part_name), card.toLevel)
                                          : $"<color=#7AD46E>{card.Def.part_name} — Lv{card.fromLevel} → Lv{card.toLevel}</color>";
        RefreshAll();
    }

    private void OnAugmentCardChosen(WeaponData w, string id, int rank) => RefreshAll();

    /// <summary>재련으로 형을 받았다 — 「형 Ⅱ · 쌍풍」 도장 + 한 줄(무엇이 바뀌나). 증강 고르기 창이 바로 뒤에 뜬다.</summary>
    private void OnFormGranted(WeaponData w, int tier, WeaponFormSO.VariantDef v)
    {
        string name = string.IsNullOrEmpty(v.displayName) ? "" : Loc.T(v.displayName);
        ShowStageResult(Loc.F("<size=50%><color=#C9A6FF>형 {0}</color></size>\n{1}", RomanTier(tier), name), EvolveStampSize, SuccessPopScale);
        if (_resultText != null && !string.IsNullOrEmpty(v.line))
            _resultText.text = Loc.F("<color=#C9A6FF>형 {0} {1}</color> — {2}", RomanTier(tier), name, Loc.T(v.line));
    }

    /// <summary>지금 강화 대상으로 선택된 파츠 id. 미선택/무효면 null.</summary>
    private string SelectedPartId()
    {
        var all = Managers.WeaponParts?.All;
        if (all == null || _selectedPartSlot < 0 || _selectedPartSlot >= all.Count) return null;
        return all[_selectedPartSlot].part_id;
    }

    /// <summary>선택 파츠의 정의. 미선택이면 null.</summary>
    private WeaponPartEntry SelectedPartDef()
    {
        string id = SelectedPartId();
        return id == null ? null : Managers.WeaponParts?.GetById(id);
    }

    private void OnPromoteClicked(string legendId)
    {
        if (_controller == null || _animating) return;
        PromoteAsync(legendId).Forget();
    }

    /// <summary>
    /// 전설 승급 + 연출 — 진화와 같은 결: 포커스 → 망치 두 번 → 금빛 판정 빛 아래 「전설 / 이름」 도장 · 무기가 한 번 부풂.
    /// 예전엔 패널 여는 소리 한 번과 결과 글자뿐이라, 가장 비싼 재료 소비가 가장 밋밋했다(10-01 사용자 「소모할 수 있는 재화가 있는 버튼은 연출이 있어야」).
    /// 결과(재료 차감 · 승급)는 누른 순간 확정되고 여기선 그것을 보여 줄 뿐이다.
    /// </summary>
    private async UniTaskVoid PromoteAsync(string legendId)
    {
        var result = _controller.TryPromote(_targetSlot, legendId);
        if (!result.IsSuccess)
        {
            ShowPromoteResult(result);
            RefreshAll();
            return;
        }

        string name = legendId;
        foreach (var l in _controller.Legends) if (l.legendId == legendId) { name = Loc.T(l.displayName); break; }

        if (_activeTab != 0) SelectTab(0);   // 무대는 근접 탭에 있다
        _animating = true;
        HideStageResult();
        try
        {
            _heatLevel01 = 1f;
            await ForgeStrikeAsync();
            await Hold(EvolveStrikeGap);
            await ForgeStrikeAsync();
            ShopUIStyle.PlaySfx("crucible_promote");   // 전설 승급 — 런 안에서 가장 큰 연출(10-12 C7)
            HitFeelService.HitStop(0.6f, 0.05f);
            FlashStage(StageFlashSuccess);
            RefreshAll();
            BurstSparks(JackpotSparks, SparkJackpot, StrikeX, StrikeY);
            ShowStageResult(Loc.F("<size=55%><color=#FFD24A>전설</color></size>\n{0}", name), EvolveStampSize, SuccessPopScale);
            if (_v3Ready)
                await UniTask.WhenAll(PopWeaponAsync(), FocusAsync(false), PunchFocalAsync(_v3Focal, UITheme.Thin.Gold, V3SuccessDur, V3PunchAmp),
                                      Hold(V3MilestoneDur));   // v3 이정표 1.5초
            else
            {
                await UniTask.WhenAll(PopWeaponAsync(), FocusAsync(false));
                await Hold(SettleDur * 2f);
            }
        }
        catch (OperationCanceledException) { return; }

        ApplyFocus(0f);
        HideHammer();
        _animating = false;
        _skipAnim  = false;
        ShowPromoteResult(result);
        RefreshAll();
    }

    // ── 도파민 연출 시퀀스 (표시층 전용; 결과/데이터/세이브 불변) ──

    /// <summary>
    /// 한 시퀀스를 공유하는 강화 대상. 탭만으로는 갈리지 않는다 —
    /// 원거리 탭의 1번 카드는 파츠를 그리고, 원거리 무기는 자기 레벨 셀이 없다.
    /// (파츠 한 단계 강화는 10-18 재련 개편으로 없앴다 — 원거리 재련은 RangedReforgeSequenceAsync)
    /// </summary>
    private enum EnhanceView { MeleeWeapon, RangedWeapon }

    /// <summary>
    /// 강화 결과를 비동기 연출로 재생. 연출 종료 후 RefreshAll로 최종 확정.
    /// 무기 강화는 <b>포커스 → 망치 → 임팩트 → 판정</b> 순서다 — 결과는 이미 확정돼 있지만,
    /// 망치가 닿기 전에 단계·공격력·대사가 바뀌면 판정이 새어 나가 한 번의 강화가 "큰 순간"이 되지 못한다.
    /// 재련(10-18)은 실패 · 하락 · 잭팟이 없다 — 거부가 아니면 성공 연출 하나다.
    /// </summary>
    private async UniTaskVoid PlayEnhanceSequence(EnhanceResult r, EnhanceView view)
    {
        if (r.IsReject)
        {
            ShowResultText(r);
            ShowStageResult(_resultText.text, RejectFontSize, RejectPopScale);
            if (r.outcome != EnhanceOutcome.RejectMaxed) ShopUIStyle.PlaySfx("crucible_fail");
            RefreshAll();
            return;
        }

        _animating = true;
        // 직전 판정 도장이 아직 떠 있으면 걷는다 — 다음 망치질 동안 옛 결과가 무대에 남으면 두 판정이 섞여 읽힌다(실측 09-20).
        HideStageResult();

        bool isMelee = view == EnhanceView.MeleeWeapon;
        int slot = isMelee ? _targetSlot : RangedCard;
        int max  = _controller.MaxAt(isMelee ? PlayerWeaponManager.Slot0 : PlayerWeaponManager.Slot1);
        // 원거리 무기는 자기 레벨 셀이 없다 — 1번 카드는 파츠를 그린다. 남의 셀에 무기 단계를 찍으면
        // 연출 0.5초 동안 파츠가 엉뚱한 레벨로 보인다. 카운트만 생략하고 카드 반응은 그대로 준다.
        bool count = view != EnhanceView.RangedWeapon;

        // 카운트 연출이 레벨 셀을 소유하도록 시작 단계로 되돌림
        // (RefreshAll이 이미 afterLevel로 세팅했으나 다음 렌더 전 동일 프레임에서 덮어씀 → 깜빡임 없음).
        if (count && IsCardSlot(slot)) { _cardLevel[slot].text = FormatLevel(r.beforeLevel, max); SetGauge(slot, r.beforeLevel, max); }

        if (isMelee) HoldBeforeState(r, max);
        else         ShowResultText(r);
        if (r.outcome == EnhanceOutcome.Success && view != EnhanceView.RangedWeapon) _stampTierNext = TierReachedLine(r, false);

        try
        {
            if (isMelee)
            {
                await ForgeStrikeAsync();
                ShowResultText(r);   // 망치가 닿는 순간 공개 — 결과 문구·대장장이 대사
                V3Reveal();          // v3 두 판도 이 순간에 지금 값으로
            }

            if (r.outcome == EnhanceOutcome.Success)
                await SuccessSequence(slot, r, max, count, isMelee);
        }
        catch (OperationCanceledException) { return; } // 패널 파괴 — 정적 서비스는 자립적, 정리 불필요

        if (isMelee) { ApplyFocus(0f); HideHammer(); }   // 스킵으로 끊겼어도 포커스·망치는 제자리로
        _animating = false;
        _skipAnim  = false;
        RefreshAll(); // 연출 후 최종 확정

        // 단계에 올라 각인을 고를 차례면 그 화면이 먼저 — 예약된 다음 강화는 버린다(고르기 전에 또 오르면 순서가 꼬인다).
        if (TryShowEngraveOffer()) { _queued = null; return; }

        // 연출 중 눌린 재입력을 여기서 이어 실행한다 — 결과가 확정·반영된 뒤라야 다음 강화가 올바른 값에 걸린다.
        var next = _queued;
        _queued = null;
        next?.Invoke();
    }

    /// <summary>
    /// 망치가 닿기 전까지 무대를 <b>강화 전 모습</b>으로 붙잡는다(단계·게이지는 호출부가 되돌렸다) —
    /// 공격력 · 달굼 · 눈금.
    /// </summary>
    private void HoldBeforeState(EnhanceResult r, int max)
    {
        var w = _controller.GetSlot(PlayerWeaponManager.Slot0);
        if (w != null && _cardAtk[0] != null) _cardAtk[0].SetText(Loc.T(AtkHoldFormat), AttackAt(w, r.beforeLevel));
        _heatLevel01 = max > 0 ? Mathf.Clamp01((float)r.beforeLevel / max) : 0f;

        RefreshTicks(w, r.beforeLevel, max);

        if (_v3Ready) V3HoldBefore(r, max);
    }

    private async UniTask SuccessSequence(int slot, EnhanceResult r, int max, bool count, bool melee)
    {
        if (_v3Ready) { await SuccessSequenceV3(slot, r, max, count, melee); return; }
        ShopUIStyle.PlaySfx("crucible_success");
        HitFeelService.HitStop(0.6f, 0.05f); // 시간정지 팝업에선 timeScale 무효(무해) — 카메라측 반응만
        ShowStageResult(_resultText.text, SuccessFontSize, SuccessPopScale);   // 망치가 닿는 순간 = 판정 순간
        if (melee)
        {
            FlashStage(StageFlashSuccess);
            _heatLevel01 = max > 0 ? Mathf.Clamp01((float)r.afterLevel / max) : 0f;
        }
        await UniTask.WhenAll(count ? CountLevel(slot, r.beforeLevel, r.afterLevel, max) : UniTask.CompletedTask,
                              melee ? CountAttackAsync(r.beforeLevel, r.afterLevel) : UniTask.CompletedTask,
                              melee ? FocusAsync(false) : UniTask.CompletedTask,
                              PunchCard(slot, PunchScale, PunchDur),
                              FlashCard(slot, SuccessFlash));
        if (melee) await Hold(SettleDur);
    }

    // ── v3 결과 연출(10-14 · 설계 §1-2 디아블로 4 원칙) — 길이는 결과 무게에 비례 · 카메라 · 화면 흔들림 없음 ──
    // 평범한 성공 0.4초(「+N」 펀치) · 이정표(형 열림) 1.5초. 시간은 망치가 닿은 뒤부터. (잭팟 · 실패는 10-18 재련 개편으로 없다)

    private async UniTask SuccessSequenceV3(int slot, EnhanceResult r, int max, bool count, bool melee)
    {
        bool milestone = melee && IsFormMilestone(r);
        if (milestone && _stampTierNext == null) _stampTierNext = FormAwakeLine();   // 도장 아래 「형이 깨어난다 — 칼바람 또는 무게」
        ShopUIStyle.PlaySfx("crucible_success");
        HitFeelService.HitStop(0.6f, 0.05f); // 시간정지 팝업에선 timeScale 무효(무해) — 흔들림 아님
        ShowStageResult(_resultText.text, SuccessFontSize, SuccessPopScale);
        if (melee)
        {
            FlashStage(StageFlashSuccess);
            _heatLevel01 = max > 0 ? Mathf.Clamp01((float)r.afterLevel / max) : 0f;
        }
        await UniTask.WhenAll(count ? CountLevel(slot, r.beforeLevel, r.afterLevel, max) : UniTask.CompletedTask,
                              melee ? FocusAsync(false) : UniTask.CompletedTask,
                              PunchFocalAsync(FocalFor(slot), UITheme.Thin.Gold, V3SuccessDur, V3PunchAmp),
                              PunchCard(slot, PunchScale, PunchDur),
                              FlashCard(slot, SuccessFlash),
                              milestone ? MilestoneGlowAsync(V3MilestoneDur) : UniTask.CompletedTask);
    }

    private void ShowResultText(EnhanceResult r)
    {
        switch (r.outcome)
        {
            case EnhanceOutcome.Success:
                // 재련(10-18) — 실패 · 잭팟 · 연속이 없다. 오른 단계와 다음 할 일(증강 고르기)만
                _resultText.text  = Loc.F("<color=#7AD46E>재련 {0}회째 — 증강 하나를 고른다</color>", Reforges(r.afterLevel));
                _resultText.color = UITheme.Thin.Ink;
                Say(_controller.GetDialogue(CrucibleMood.Success));
                break;
            case EnhanceOutcome.RejectNoFuel:
                _resultText.text = "<color=#FF7A6A>강화재료 부족</color>";
                Say(_controller.GetDialogue(CrucibleMood.NoFuel));
                break;
            case EnhanceOutcome.RejectMaxed:
                _resultText.text = "<color=#9A98A0>이미 최대 재련</color>";
                break;
            default:
                _resultText.text = _controller.CanReforge(false, out string why) ? "<color=#FF7A6A>재련할 수 없다</color>" : $"<color=#FF7A6A>{why}</color>";
                break;
        }
    }

    private bool IsCardSlot(int slot) => slot >= 0 && slot < 2 && _cardLevel[slot] != null;

    /// <summary>1번 카드는 원거리 <b>파츠</b>를 그린다(무기가 아님). 강화 단위가 달라 표기도 갈린다.</summary>
    private const int RangedCard = 1;

    private static string FormatLevel(int level, int max, bool isPart = false)
        => isPart
            ? $"Lv.{level} <size=90%><color=#9A98A0>/ {max}</color></size>"
            : Loc.F("재련 {0}회 <size=75%><color=#9A98A0>/ {1}</color></size>", Reforges(level), Reforges(max));   // 10-19 — 「+N」 대신 재련 횟수   // v3 — 단계 글자 24 · 「/ 6」 18(본문 최소 16 · 10-14)

    private void SetGauge(int slot, int level, int max)
    {
        if (slot < 0 || slot >= 2 || _cardGaugeFill[slot] == null) return;
        float ratio = max > 0 ? Mathf.Clamp01((float)level / max) : 0f;
        // 무기 게이지는 Filled — 불꽃 아트를 늘리지 않고 잘라 보인다.
        if (slot == 0 && _gaugeFillImg != null)
        {
            _gaugeFillImg.fillAmount = ratio;
            if (_gaugeGhost != null)
            {
                bool next = max > 0 && level < max;
                _gaugeGhost.gameObject.SetActive(next);
                if (next)
                {
                    var g = _gaugeGhost.rectTransform;
                    g.anchorMin = new Vector2((float)level / max, 0f);
                    g.anchorMax = new Vector2((float)(level + 1) / max, 1f);
                    g.offsetMin = g.offsetMax = Vector2.zero;
                }
            }
            return;
        }
        var f = _cardGaugeFill[slot];
        f.anchorMin = new Vector2(0f, 0f);
        f.anchorMax = new Vector2(ratio, 1f);
        f.offsetMin = Vector2.zero; f.offsetMax = Vector2.zero;
    }

    /// <summary>레벨 셀 + 게이지를 before→after로 한 단계씩 표기(카운트업/다운).</summary>
    private async UniTask CountLevel(int slot, int before, int after, int max)
    {
        if (!IsCardSlot(slot)) return;
        int step  = after >= before ? 1 : -1;
        int steps = Mathf.Max(1, Mathf.Abs(after - before));
        float perStep = Mathf.Min(CountStepDur, CountMaxDur / steps);

        int lvl = before;
        _cardLevel[slot].text = FormatLevel(lvl, max);
        SetGauge(slot, lvl, max);
        while (lvl != after)
        {
            if (_skipAnim) break;
            await Hold(perStep);
            lvl += step;
            _cardLevel[slot].text = FormatLevel(lvl, max, slot == RangedCard);
            SetGauge(slot, lvl, max);
        }

        // 스킵으로 중간에 끊겨도 표기는 최종값이어야 한다(RefreshAll이 뒤에 오지만, 그 사이 프레임이 남는다).
        _cardLevel[slot].text = FormatLevel(after, max, slot == RangedCard);
        SetGauge(slot, after, max);
    }

    /// <summary>카드 스케일 펀치(ShopSlot PopAsync 이식). unscaledDeltaTime.</summary>
    private async UniTask PunchCard(int slot, float amp, float dur)
    {
        if (slot < 0 || slot >= 2 || _cardBg[slot] == null) return;
        var rt = _cardBg[slot].rectTransform;
        float t = 0f;
        while (t < 1f)
        {
            if (_skipAnim) break;
            t = Mathf.Min(t + Time.unscaledDeltaTime / dur, 1f);
            float s = 1f + amp * Mathf.Sin(t * Mathf.PI);
            rt.localScale = Vector3.one * s;
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        rt.localScale = Vector3.one;
    }

    /// <summary>카드 배경색 플래시 → 원색 복귀(감쇠). unscaledDeltaTime.</summary>
    private async UniTask FlashCard(int slot, Color flash)
    {
        if (slot < 0 || slot >= 2 || _cardBg[slot] == null) return;
        var img = _cardBg[slot];
        Color baseCol = img.color;
        float t = 0f;
        while (t < FlashDur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            img.color = Color.Lerp(flash, baseCol, t / FlashDur);
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        img.color = baseCol;
    }

    private async UniTask Hold(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            if (_skipAnim) return;
            t += Time.unscaledDeltaTime;
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
    }

    private void ShowPromoteResult(PromoteResult r)
    {
        _resultText.text = r.outcome switch
        {
            PromoteOutcome.Success             => "<color=#FFD24A>전설로 승급!</color>",
            PromoteOutcome.RejectNoFuel        => "<color=#FF7A6A>강화재료 부족</color>",
            PromoteOutcome.RejectNotMaxed      => "<color=#FF7A6A>강화 MAX 필요</color>",
            PromoteOutcome.RejectAlreadyLegend => "<color=#9A98A0>이미 승급됨</color>",
            _                                  => "<color=#FF7A6A>승급 불가</color>",
        };
        if (!r.IsSuccess) ShopUIStyle.PlaySfx("shop_reject");   // 성공 소리는 승급 연출(판정 빛)이 낸다
        if (r.IsSuccess) Say(_controller.GetDialogue(CrucibleMood.Promote));
        else if (r.outcome == PromoteOutcome.RejectNoFuel) Say(_controller.GetDialogue(CrucibleMood.NoFuel));
    }

    // ── 무대 연출 층 (개편 09-20; 표시층 전용 — 결과/데이터/세이브 불변) ──────────

    /// <summary>
    /// 런타임 전용 연출 준비 — 코드로 그린 스프라이트(빛·빛살·비네트)와 입자 풀은 프리팹에 저장할 수 없어 Bind에서 만든다.
    /// 재화 칸 툴팁(UITooltipTrigger)도 내용이 직렬화되지 않아 여기서 건다. 한 번만.
    /// </summary>
    private void InitRuntimeFx()
    {
        if (_fxReady) return;
        _fxReady = true;

        var dot = UI_RuneSelectPopup.SoftDot;
        if (_weaponGlow != null) _weaponGlow.sprite = dot;
        if (_forgeGlow  != null) _forgeGlow.sprite  = dot;
        if (_stageFlash != null) _stageFlash.sprite = dot;
        if (_rays       != null) _rays.sprite       = UI_RuneSelectPopup.Rays;
        if (_heat       != null) _heat.sprite       = Vignette;

        _sparks     = MakePool(_sparkRoot, "Spark", SparkPool, dot);
        _embers     = MakePool(_emberRoot, "Ember", EmberPool, dot);
        _sparkPos   = new Vector2[SparkPool]; _sparkVel   = new Vector2[SparkPool];
        _sparkLife  = new float[SparkPool];   _sparkDecay = new float[SparkPool];
        _emberPos   = new Vector2[EmberPool]; _emberVel   = new Vector2[EmberPool];
        _emberLife  = new float[EmberPool];   _emberDecay = new float[EmberPool];

        // HUD 재화 칸과 같은 툴팁 문구(HudView) — 이름을 칸 안에 쓰지 않는 대신 여기서 알려 준다.
        if (_matPill != null) UITooltipTrigger.Attach(_matPill, "강화재료", "재련소에서 무기를 강화·진화한다.\n런이 끝나면 사라진다.", MatTint);
        if (_orePill != null) UITooltipTrigger.Attach(_orePill, "원석", "정제소에서 무작위 룬을 뽑는다.\n런이 끝나면 사라진다.", OreTint);

        ApplyPartRowArt();
        AmbientLoopAsync().Forget();
    }

    /// <summary>
    /// 원거리 파츠 행에 납품 카드 아트(원거리 강화 바탕·테두리)를 입힌다. 원본은 9-slice 경계가 없어
    /// 440×108 행에 늘리면 테두리선이 뭉개지므로, 같은 텍스처로 경계를 준 <b>런타임 사본</b>을 만든다(.meta는 건드리지 않는다).
    /// 아트가 없거나 사본을 못 만들면 예전 색 판 그대로.
    /// </summary>
    private void ApplyPartRowArt()
    {
        _rowBgSliced    ??= ShopUIStyle.SlicedCopy(_skin?.rangedGaugeFill,  Vector4.one * 34f);
        _rowFrameSliced ??= ShopUIStyle.SlicedCopy(_skin?.rangedGaugeFrame, Vector4.one * 34f);
        if (_rowBgSliced == null || _rowFrameSliced == null) return;

        for (int i = 0; i < PartRows; i++)
        {
            if (_partsSlots[i] != null)
            {
                _partsSlots[i].sprite = _rowBgSliced;
                _partsSlots[i].type   = Image.Type.Sliced;
            }
            if (_partsFrames[i] != null)
            {
                _partsFrames[i].sprite = _rowFrameSliced;
                _partsFrames[i].type   = Image.Type.Sliced;
            }
        }
        _partRowArt = true;
        RefreshRangedParts();
    }

    /// <summary>가장자리만 불투명한 타원 비네트(흰색) — 열기 색은 Image.color가 입힌다.</summary>
    private static Sprite Vignette => _vignette != null ? _vignette
        : (_vignette = UI_RuneSelectPopup.MakeProcSprite("Crucible_Vignette", 64, 64, (u, v) =>
          {
              float dx = (u - 0.5f) * 2f, dy = (v - 0.5f) * 2f;
              float k  = Mathf.InverseLerp(0.75f, 1.4f, Mathf.Sqrt(dx * dx + dy * dy));
              return k * k * (3f - 2f * k);
          }));

    private static Image[] MakePool(RectTransform root, string name, int n, Sprite sprite)
    {
        if (root == null) return null;
        var pool = new Image[n];
        var tl   = new Vector2(0f, 1f);
        for (int i = 0; i < n; i++)
        {
            var img = ShopUIStyle.MakeImage(root, name, Color.white);
            img.sprite = sprite;
            ShopUIStyle.Anchor(img.rectTransform, tl, tl, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 8f));
            img.gameObject.SetActive(false);
            pool[i] = img;
        }
        return pool;
    }

    /// <summary>
    /// 상시 연출 — 불씨가 떠오르고, 무기 뒤 빛이 단계만큼 달아오른다(숨쉬기). 도박 구간 가장자리 열기는 10-18 재련 개편(하락 없음)으로 걷었다.
    /// 불꽃 입자도 여기서 움직인다. 할당 없음(풀·배열은 InitRuntimeFx에서 한 번).
    /// </summary>
    private async UniTaskVoid AmbientLoopAsync()
    {
        float time = 0f;
        try
        {
            while (true)
            {
                float dt = Time.unscaledDeltaTime;
                time += dt;
                bool melee = _activeTab == 0;

                _glowShown = Mathf.MoveTowards(_glowShown, _heatLevel01, dt * 1.5f);
                if (_weaponGlow != null)
                {
                    var c = _isLegend ? LegendGlow : GlowColor;
                    c.a = _isLegend
                        ? 0.42f + 0.12f * Mathf.Sin(time * 1.6f)   // 전설 — 다 달군 뒤에도 금빛으로 천천히 숨 쉰다
                        : (0.15f + 0.6f * _glowShown) * (0.85f + 0.15f * Mathf.Sin(time * 2.2f));
                    _weaponGlow.color = c;
                }
                if (_gaugeGhost != null && _gaugeGhost.gameObject.activeSelf)
                {
                    var g = GhostColor;
                    g.a *= 0.55f + 0.45f * Mathf.Sin(time * 3.2f);   // 숨쉬듯 — 아직 안 찬 칸
                    _gaugeGhost.color = g;
                }
                if (melee && _embers != null) TickEmbers(dt);
                if (_sparksAlive > 0) TickSparks(dt);
                if (_v3Ready) TickV3(dt, time);

                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }
        }
        catch (OperationCanceledException) { }
    }

    private void TickEmbers(float dt)
    {
        _emberSpawn = Mathf.Min(_emberSpawn + dt * EmberRate, 1f);   // 풀이 가득 차 있으면 쌓아 두지 않는다
        for (int i = 0; i < _embers.Length; i++)
        {
            var img = _embers[i];
            if (_emberLife[i] <= 0f)
            {
                if (_emberSpawn < 1f) continue;
                _emberSpawn -= 1f;
                _emberPos[i]   = new Vector2(UnityEngine.Random.Range(180f, 780f), StageHNow + 8f);
                _emberVel[i]   = new Vector2(UnityEngine.Random.Range(-12f, 12f), -UnityEngine.Random.Range(36f, 108f));
                _emberLife[i]  = 1f;
                _emberDecay[i] = UnityEngine.Random.Range(0.22f, 0.42f);
                float d = UnityEngine.Random.Range(6f, 12f);   // 부드러운 원이라 밝은 심은 지름의 1/3쯤이다
                img.rectTransform.sizeDelta = new Vector2(d, d);
                img.gameObject.SetActive(true);
            }
            _emberLife[i] -= _emberDecay[i] * dt;
            if (_emberLife[i] <= 0f) { img.gameObject.SetActive(false); continue; }
            _emberPos[i] += _emberVel[i] * dt;
            var c = EmberColor;
            c.a = _emberLife[i] * 0.9f;
            img.color = c;
            img.rectTransform.anchoredPosition = new Vector2(_emberPos[i].x, -_emberPos[i].y);
        }
    }

    /// <summary>불꽃 n개 — 위쪽 반원으로 튀어 중력에 떨어진다. 풀이 차면 오래된 것부터 덮어쓴다.</summary>
    private void BurstSparks(int n, Color color, float x, float y)
    {
        if (_sparks == null) return;
        for (int k = 0; k < n; k++)
        {
            int i = _sparkNext;
            _sparkNext = (_sparkNext + 1) % _sparks.Length;
            if (_sparkLife[i] <= 0f) _sparksAlive++;

            float a = -Mathf.PI * UnityEngine.Random.value;   // 위쪽 반원(무대 좌표는 아래가 +)
            float v = UnityEngine.Random.Range(180f, 520f);
            _sparkPos[i]   = new Vector2(x, y);
            _sparkVel[i]   = new Vector2(Mathf.Cos(a) * v, Mathf.Sin(a) * v);
            _sparkLife[i]  = 1f;
            _sparkDecay[i] = UnityEngine.Random.Range(1.3f, 2.4f);

            var img = _sparks[i];
            img.color = color;
            float d = UnityEngine.Random.Range(12f, 22f);
            img.rectTransform.sizeDelta = new Vector2(d, d);
            img.rectTransform.anchoredPosition = new Vector2(x, -y);
            img.gameObject.SetActive(true);
        }
    }

    private void TickSparks(float dt)
    {
        for (int i = 0; i < _sparks.Length; i++)
        {
            if (_sparkLife[i] <= 0f) continue;
            _sparkLife[i] -= _sparkDecay[i] * dt;
            var img = _sparks[i];
            if (_sparkLife[i] <= 0f)
            {
                img.gameObject.SetActive(false);
                _sparksAlive--;
                continue;
            }
            _sparkVel[i].y += SparkGravity * dt;
            _sparkPos[i]   += _sparkVel[i] * dt;
            var c = img.color;
            c.a = _sparkLife[i];
            img.color = c;
            img.rectTransform.anchoredPosition = new Vector2(_sparkPos[i].x, -_sparkPos[i].y);
        }
    }

    /// <summary>포커스 → 망치(들어올림 멈칫 → 내려치기) → 임팩트(창 펀치 · 불꽃). 판정 직전까지.</summary>
    private async UniTask ForgeStrikeAsync()
    {
        await FocusAsync(true);
        await SwingHammerAsync();
        ShopUIStyle.PlaySfx("crucible_hit");
        BurstSparks(StrikeSparks, SparkGold, StrikeX, StrikeYNow);
        _hammerGen++;
        HammerRecoverAsync(_hammerGen).Forget();
        if (!_v3Ready) await PunchWindowAsync();   // v3 — 창(화면)이 꺼지는 펀치 없음(설계 §1-2 흔들림 없음) · 망치 · 불꽃이 충격을 말한다
    }

    /// <summary>포커스 — 정보창·대사 밴드가 흐려지고 암막이 짙어지며 무대가 살짝 다가온다(끄면 되돌림).</summary>
    private async UniTask FocusAsync(bool on)
    {
        float from = _focus01, to = on ? 1f : 0f;
        float dur  = on ? FocusDur : FocusDur * 2f;
        float t = 0f;
        while (t < dur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            ApplyFocus(Mathf.Lerp(from, to, t / dur));
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        ApplyFocus(to);
    }

    private void ApplyFocus(float k)
    {
        _focus01 = k;
        float a = Mathf.Lerp(1f, FocusDim, k);
        if (_infoGroup != null) _infoGroup.alpha = a;
        if (_bandGroup != null) _bandGroup.alpha = a;
        if (_trackGroup != null) _trackGroup.alpha = a;
        if (_v3PathGroup != null) _v3PathGroup.alpha = a;   // v3 — 단계 점 · 「다음」 · 형 칸도 판정 전엔 흐리게(결과가 새지 않게)
        if (_veil != null)
        {
            var c = ShopUIStyle.Veil;
            c.a = Mathf.Lerp(ShopUIStyle.Veil.a, FocusVeilAlpha, k);
            _veil.color = c;
        }
        if (_stageArea != null) _stageArea.localScale = Vector3.one * Mathf.Lerp(1f, FocusStageScale, k);
    }

    private async UniTask SwingHammerAsync()
    {
        if (_hammer == null) return;
        _hammerGen++;   // 이전 회수 연출이 남아 있으면 물러나게 한다
        if (_hammerGroup != null) _hammerGroup.alpha = 1f;
        await RotateHammerAsync(HammerRaisedDeg, HammerWindDeg, HammerRaiseDur, easeIn: false);
        await RotateHammerAsync(HammerWindDeg, 0f, HammerDropDur, easeIn: true);
    }

    private async UniTask RotateHammerAsync(float from, float to, float dur, bool easeIn)
    {
        float t = 0f;
        while (t < dur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / dur);
            k = easeIn ? k * k * k : 1f - (1f - k) * (1f - k);
            _hammer.localRotation = Quaternion.Euler(0f, 0f, Mathf.LerpUnclamped(from, to, k));
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        _hammer.localRotation = Quaternion.Euler(0f, 0f, to);
    }

    /// <summary>튕겨 오른 뒤 사라진다. 다음 강화가 먼저 시작되면(세대 교체) 즉시 물러난다.</summary>
    private async UniTaskVoid HammerRecoverAsync(int gen)
    {
        try
        {
            float t = 0f;
            while (t < HammerRecoverDur + HammerFadeDur)
            {
                if (gen != _hammerGen) return;
                if (_skipAnim) break;
                t += Time.unscaledDeltaTime;
                float up = Mathf.Clamp01(t / HammerRecoverDur);
                _hammer.localRotation = Quaternion.Euler(0f, 0f, HammerReboundDeg * (1f - (1f - up) * (1f - up)));
                if (_hammerGroup != null) _hammerGroup.alpha = 1f - Mathf.Clamp01((t - HammerRecoverDur) / HammerFadeDur);
                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }
        }
        catch (OperationCanceledException) { return; }
        if (gen == _hammerGen) HideHammer();
    }

    private void HideHammer()
    {
        _hammerGen++;
        if (_hammerGroup != null) _hammerGroup.alpha = 0f;
        if (_hammer != null) _hammer.localRotation = Quaternion.Euler(0f, 0f, HammerRaisedDeg);
    }

    /// <summary>임팩트 — 창이 한 번 아래로 꺼졌다 돌아온다.</summary>
    private async UniTask PunchWindowAsync()
    {
        if (_window == null) return;
        float t = 0f;
        while (t < ImpactPunchDur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Clamp01(t / ImpactPunchDur);
            _window.anchoredPosition = new Vector2(0f, -ImpactPunchPx * k * k);
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        _window.anchoredPosition = Vector2.zero;
    }

    /// <summary>판정 빛 — 무대 한가운데서 번졌다가 걷힌다. 새 빛이 오면 이전 것은 물러난다.</summary>
    private void FlashStage(Color color)
    {
        if (_stageFlash == null) return;
        _flashGen++;
        FlashStageAsync(_flashGen, color).Forget();
    }

    private async UniTaskVoid FlashStageAsync(int gen, Color color)
    {
        try
        {
            float t = 0f;
            while (t < StageFlashDur)
            {
                if (gen != _flashGen) return;
                if (_skipAnim) break;
                t += Time.unscaledDeltaTime;
                var c = color;
                c.a = color.a * (1f - Mathf.Clamp01(t / StageFlashDur));
                _stageFlash.color = c;
                await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
            }
        }
        catch (OperationCanceledException) { return; }
        if (gen == _flashGen) _stageFlash.color = Color.clear;
    }

    /// <summary>공격력 카운트 — 판정 순간부터 전→후로 굴러간다(끝나면 RefreshAll이 「전 → 다음」 한 줄로 되돌린다).</summary>
    private async UniTask CountAttackAsync(int beforeLevel, int afterLevel)
    {
        var w   = _controller?.GetSlot(PlayerWeaponManager.Slot0);
        var atk = _cardAtk[0];
        if (w == null || atk == null) return;

        float from = AttackAt(w, beforeLevel), to = AttackAt(w, afterLevel);
        string fmt = Loc.T(to >= from ? AtkUpFormat : AtkDownFormat);   // 11-02 Q11
        float t = 0f;
        while (t < AtkCountDur)
        {
            if (_skipAnim) break;
            t += Time.unscaledDeltaTime;
            float k = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / AtkCountDur), 3f);
            atk.SetText(fmt, Mathf.Lerp(from, to, k));
            await UniTask.Yield(PlayerLoopTiming.Update, destroyCancellationToken);
        }
        atk.SetText(fmt, to);
    }

    /// <summary>11-02 Q18 환전소 창 — 닫히면 재화 칸 · 버튼 상태를 새로 그린다.</summary>
    private async UniTaskVoid OpenExchangeAsync()
    {
        await ExchangePopupView.OpenAsync(GameRunBootstrapper.Instance?.Run, this.GetCancellationTokenOnDestroy());
        if (this != null) RefreshAll();
    }

    // ── 렌더 ────────────────────────────────────────────────

    private void RefreshAll()
    {
        if (_controller == null) return;

        // 재화 칸은 HUD처럼 숫자만 — 이름은 아이콘·툴팁이 말한다.
        CurrencyCounter.Apply(_fuelText, _controller.FuelAmount);
        if (_oreText != null)
            CurrencyCounter.Apply(_oreText, _controller.Run?.FuelBank?.RuneOre ?? 0);

        RefreshEvolveButton();

        // 0번 카드 = 근접 무기(실제 슬롯 카드). 스킨이면 흰색, 아니면 대상 하이라이트 색.
        {
            const int i = 0;
            var w = _controller.GetSlot(i);
            _cardBg[i].color = _skin != null ? Color.white : (i == _targetSlot ? CardTargetBg : ShopUIStyle.CardFill);

            if (w == null)
            {
                _cardName[i].text = "—";
                _cardLevel[i].text = "";
                if (_cardAtk[i] != null)      _cardAtk[i].text = "";
                if (_focusTypeText != null)   _focusTypeText.text = "";
                SetGauge(i, 0, 1);
                _heatLevel01 = 0f;
                _isLegend = false;
            }
            else
            {
                int max = _controller.MaxAt(i);
                string legend = string.IsNullOrEmpty(w.legendId) ? "" : $"  <color=#FFD24A>[{LegendName(w.legendId)}]</color>";
                _cardName[i].text  = $"{Loc.T(w.displayName)}{legend}";
                _cardLevel[i].text = FormatLevel(w.enhanceLevel, max);
                if (_cardAtk[i] != null)    _cardAtk[i].text = AttackLine(w, !_controller.CanEnhance(i));
                if (_focusTypeText != null) _focusTypeText.text = TypeTierLabel(w, max, i);
                SetGauge(i, w.enhanceLevel, max);
                RefreshTicks(w, w.enhanceLevel, max);
                _heatLevel01 = max > 0 ? Mathf.Clamp01((float)w.enhanceLevel / max) : 0f;
                // 무기 그림 — 재련소 검 그림(10-30 · 없으면 장착 무기 아이콘). 진화로 무기가 바뀌면 그림도 따라 바뀐다.
                var art = WeaponArt(w);
                _isLegend = !string.IsNullOrEmpty(w.legendId);
                if (_weaponImg != null && art != null) { _weaponImg.sprite = art; _weaponImg.color = _isLegend ? LegendArtTint : Color.white; }
            }
        }

        RefreshRangedParts();   // 파츠 5행 — 강화·연료 변동으로도 버튼 상태가 바뀐다
        RefreshRangedCard();
        RefreshFocusExtras();
        RefreshInfo();
        RefreshBandBadge();
        RefreshPromoteRow();
        RefreshChooser();
        RefreshTabGlow();
        RefreshFormUi();   // 성장 길 · 형 칸(10-08)
        RefreshV3();       // v3 두 판(10-14) — 맨 끝: 성장 길이 고친 「다음」 글을 읽고, 위의 v2 값(숫자 색 · 표 줄 수)을 v3 규칙으로 덮는다
    }

    /// <summary>진화 · 승급 중 지금 재료로 고를 수 있는 것이 있는가 — 여는 버튼의 불은 「할 수 있다」일 때만.</summary>
    private bool CanAffordNextForm(bool promote)
    {
        int have = _controller.FuelAmount;
        if (promote)
        {
            foreach (var l in _controller.Legends) if (have >= l.promoteCost) return true;
            return false;
        }
        foreach (var b in CurrentBranches) if (b != null && have >= b.cost) return true;
        return false;
    }

    /// <summary>
    /// 진화 버튼 — 진화가 있는 무기면 무기 탭에서 늘 보인다. 최대 강화 전엔 잠겨서 "어디서 열리는지"를 말하고,
    /// 조건을 채우면 보라빛으로 열린다. 진화가 없는 무기(이미 진화함 등)는 감춘다.
    /// </summary>
    private void RefreshEvolveButton()
    {
        if (_evolveBtn == null) return;
        if (_v3Ready) { RefreshFormRowV3(); return; }   // v3 — 왼쪽 판 형 칸 한 줄(같은 버튼 · 같은 ShowEvolvePanel)
        // 진화 분기가 남았으면 진화, 마지막 형태의 검이면 같은 자리에서 전설 승급.
        int  m       = PlayerWeaponManager.Slot0;
        bool evolve  = CurrentBranches.Count > 0;
        bool temper  = !evolve && _controller.CanTemperForm(m, out _temperTierShown, out _temperCostShown);
        bool promote = !evolve && !temper && IsPromoteRoute(_controller.GetSlot(m));
        // D6(10-06): 진화는 갈래 조건(+5), 승급은 최대 강화, 단련은 형이 있고 Ⅲ 전이면 늘 열린다.
        // 열렸을 때만 보인다 — 잠긴 「◆ 진화 — +6에서 열림」은 게이지 끝 눈금(◆)과 같은 말이라 읽을 거리만 늘렸다(09-29).
        bool ready = evolve ? _controller.CanEvolve(m) : temper || (promote && _controller.CanPromote(m));
        bool show  = _activeTab == 0 && (evolve || temper || promote) && ready;
        bool afford = temper ? _controller.FuelAmount >= _temperCostShown : CanAffordNextForm(promote);
        // 후광은 한 화면 한 곳(10-11) — [강화하기]를 지금 누를 수 있으면 그쪽, 아니면 여기
        bool enhanceFirst = _controller.CanReforge(false, out _);   // 10-18 재련 개편 — 무기 · 상한 · 재료 · 카드 대기를 함께 본다
        _evolveBtn.gameObject.SetActive(show);
        Halo(_evolveBtn, show && afford && !enhanceFirst && !Choosing);   // 조건만 채워도 켜져, 재료가 모자란 갈래만 있을 때도 불이 들어왔다(10-01)
        if (!show) return;

        // 단련은 재료가 모자라면 꺼진다(시안 ③ — 진화 확정 버튼과 같은 규칙). 진화 · 승급은 창 안 확정 버튼이 막는다.
        bool usable = ready && (!temper || afford);
        _evolveBtn.interactable = usable;
        // 채움 주 버튼은 [강화하기] 하나(10-11 · 리서치 C P1) — 여기는 채움 없이 1px 테 · 보라 글자(보라 = 진화 글자에만)
        if (_evolveBtn.TryGetComponent<Image>(out var img)) img.color = Color.clear;
        SetBoxLine(_evolveEdge, !usable ? UITheme.Thin.LineIdle : afford && !enhanceFirst ? UITheme.Thin.LineReady : UITheme.Thin.LineActive);
        if (_evolveLabel != null)
        {
            string verb = promote ? "승급" : "진화";
            string temperCost = afford ? _temperCostShown.ToString() : $"<color=#FF7A6A>{_temperCostShown}</color>";
            _evolveLabel.text  = temper ? Loc.F("◆ 형 단련 {0} — 변주를 고른다 · 강화재료 {1}", RomanTier(_temperTierShown), temperCost)
                               : ready  ? (promote ? "◆ 승급 — 전설을 고른다" : "◆ 진화 — 형을 고른다")
                                        : Loc.F("◆ {0} — +{1}에서 열림", verb, _controller.MaxAt(PlayerWeaponManager.Slot0));
            _evolveLabel.color = usable ? FormInk : UITheme.Thin.InkA(0.5f);
            _evolveLabel.richText = true;
        }
    }

    /// <summary>
    /// 대사 밴드 배지 — 돌발 이벤트가 있으면 그 문구(10-18 재련 개편 — 도박 구간 경고 · 저주는 없다).
    /// 얇은 선 칩 한 줄(10-11) — 금 「▲ 화로 · 재료 비용 50%」.
    /// </summary>
    private void RefreshBandBadge()
    {
        if (_eventBanner == null || _controller == null) return;
        bool ev   = _controller.HasEvent;
        _eventBanner.SetActive(ev);
        var tone  = UITheme.Thin.Gold;
        if (_eventBannerText != null)
        {
            _eventBannerText.text  = ForgeEventLine();
            _eventBannerText.color = tone;
        }
        SetBoxLine(_bannerEdge, UITheme.Thin.WithA(tone, 0.55f));
    }

    /// <summary>
    /// 게이지 눈금 — 상한만큼 칸을 나눠 +1…+상한을 적는다. 지나온 단계는 밝게,
    /// 끝 칸은 금빛(진화가 있으면 ◆). 상한이 눈금 수보다 크면 고르게 건너뛴다.
    /// </summary>
    private void RefreshTicks(WeaponData w, int level, int max)
    {
        if (_ticks == null || max <= 0) return;
        int n = Mathf.Min(max, _ticks.Length);
        int  evoAt = EvolveAt();
        var  tiers = w != null && !SkillTierResolver.IsRanged(w) ? SkillTierResolver.Milestones(w) : System.Array.Empty<int>();
        for (int j = 0; j < _ticks.Length; j++)
        {
            var t = _ticks[j];
            if (t == null) continue;
            bool on = j < n;
            t.gameObject.SetActive(on);
            if (!on) continue;

            int lv = n == max ? j + 1 : Mathf.RoundToInt((j + 1) * (float)max / n);
            var rt = t.rectTransform;
            rt.anchorMin = new Vector2((float)j / n, 0f);
            rt.anchorMax = new Vector2((float)(j + 1) / n, 1f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            bool last   = lv >= max;
            bool evo    = lv == evoAt;
            int  skill  = System.Array.IndexOf(tiers, lv);   // 0 → 2단계, 1 → 3단계
            string mark = evo ? " ◆" : skill >= 0 ? " ◇" : "";
            t.text = $"+{lv}{mark}";

            t.color = lv <= level ? ShopUIStyle.TextPrimary : evo || skill >= 0 ? FormInk
                    : lv == level + 1 || last ? UITheme.Thin.Ink : TickDim;
            TickTip(t, w, lv, evo, skill);
        }
    }

    /// <summary>눈금 풍선 머리 — 근접 = 「재련 n회」 · 원거리 = 「파츠 합 n」(10-19).</summary>
    private static string TickHead(WeaponData w, int lv) => SkillTierResolver.IsRanged(w) ? Loc.F("파츠 합 {0}", lv) : Loc.F("재련 {0}회", Reforges(lv));

    /// <summary>표시가 있는 눈금(◆ 진화 · ◇ 스킬 단계)에 손을 올리면 그 단계에서 무엇이 바뀌는지. 표시 없는 눈금은 호버를 받지 않는다.</summary>
    private void TickTip(TMP_Text t, WeaponData w, int lv, bool evo, int skill, int form = 0)
    {
        bool on = w != null && (evo || skill >= 0 || form > 0);
        t.raycastTarget = on;
        if (!on) return;
        if (evo)
        {
            if (CurrentBranches.Count == 0 && w.form != null)   // 10-30 — 진화한 뒤엔 지난 일로(예전엔 「형이 깨어난다 — 칼바람 또는 무게」가 남았다)
            {
                UITooltipTrigger.Attach(t.gameObject, Loc.F("{0} · 진화했다", TickHead(w, lv)),
                    Loc.F("{0} — 형 「{1}」이 깨어났다", Loc.T(w.displayName), Loc.T(w.form.DisplayName)), ShopUIStyle.Gold);
                return;
            }
            var (fa, fb) = BranchForms();
            UITooltipTrigger.Attach(t.gameObject, Loc.F("{0} · 진화", TickHead(w, lv)),
                Loc.F("다른 검으로 바뀌고 평타 마지막 타가 바뀐다 — {0} 또는 {1}\n재련 횟수와 증강 · 고른 스킬 효과는 그대로 이어진다", fa?.DisplayName ?? "?", fb?.DisplayName ?? "?"), ShopUIStyle.Gold);
            return;
        }
        if (form > 0 && w.form != null && w.form.TryGetReforgeVariant(form, out var fv))
        {
            string skillLine = skill >= 0 ? TierChangeBody(w, skill + 2) : null;
            UITooltipTrigger.Attach(t.gameObject, Loc.F("{0} · 형 {1} {2}", TickHead(w, lv), RomanTier(form), Loc.T(fv.displayName)) + (skill >= 0 ? Loc.F(" · 스킬 {0}단계", skill + 2) : ""),
                fv.line + (skillLine != null ? "\n" + skillLine.Replace(" · R ", "\nR ") : ""), FormInk);
            return;
        }
        string body = TierChangeBody(w, skill + 2);
        UITooltipTrigger.Attach(t.gameObject, Loc.F("{0} · 스킬 {1}단계", TickHead(w, lv), skill + 2),
            body != null ? body.Replace(" · R ", "\nR ") : "스킬이 한 단계 오른다", FormInk);
    }

    /// <summary>
    /// 1번 카드 = 선택한 <b>파츠</b>. 예전엔 여기에 원거리 무기를 그려서 탭 이름("원거리 파츠")과
    /// 내용이 어긋났고, 강화 버튼이 올리는 대상과 카드가 보여주는 대상이 달랐다.
    /// </summary>
    private void RefreshRangedCard()
    {
        if (_cardName[RangedCard] == null) return;

        // 호버가 있으면 그쪽을 임시로 보여준다 — 대상을 바꾸지 않고 4칸을 훑어볼 수 있게.
        // 10-19 ⑰ v3 — 고른 파츠가 없다(읽기 전용 목록): 손을 올리지 않았으면 재련 규칙을 말한다.
        var def = HoveredPartDef() ?? (_v3Ready ? null : SelectedPartDef());
        var state = RangedPartsState.Current;

        if (def == null && _v3Ready)
        {
            _cardName[RangedCard].text = "재련 = 파츠 카드";
            _partKindText.text = Loc.F("무작위 {0}장 중 하나를 고른다", RangedPartsDraft.CardCount);
            _cardLevel[RangedCard].text = "";
            _cardAtk[RangedCard].text = Loc.T("새 파츠는 <color=#7AD46E>Lv1</color>로 켜진다 · 가진 파츠는 다음 눈금(1 · 4 · 7 · 10)까지");
            _partGrowthText.text = Loc.F("<color=#9A98A0>최대 Lv{0} — 최대인 파츠는 카드에 안 나온다 · 다시 뽑기 {1}번</color>", RangedPartsDraft.PartCap, RangedPartsDraft.RerollsLeft);
            _partSynergyText.text = "";
            _partDescText.text = "왼쪽 목록에 손을 올리면 그 파츠가 카드로 나왔을 때 무엇이 바뀌는지 보인다.";
            SetBar(_cardGaugeFill[RangedCard], 0f);
            _cardGaugeFill[RangedCard].parent.gameObject.SetActive(false);
            RefreshPartFocalV3();
            return;
        }
        if (def == null)
        {
            _cardName[RangedCard].text = "파츠를 고르세요";
            _partKindText.text = "";
            _cardLevel[RangedCard].text = "";
            _cardAtk[RangedCard].text = "";
            _partGrowthText.text = "";
            _partSynergyText.text = "";
            _partDescText.text = "왼쪽 목록에서 파츠를 고르면 여기에 결과가 나온다.";
            SetBar(_cardGaugeFill[RangedCard], 0f);
            // 고른 파츠가 없을 땐 레벨 막대 트랙도 감춘다 — 아트 바탕 위에 빈 띠만 남아 보인다.
            _cardGaugeFill[RangedCard].parent.gameObject.SetActive(false);
            RefreshPartFocalV3();
            return;
        }
        _cardGaugeFill[RangedCard].parent.gameObject.SetActive(true);

        int level = state.LevelOf(def.part_id);
        int max   = _v3Ready ? RangedPartsDraft.CapOf(def) : def.max_level > 0 ? def.max_level : level;   // 10-19 상한 Lv10
        bool maxed = _v3Ready ? level >= max : def.max_level > 0 && level >= def.max_level;

        _cardName[RangedCard].text  = def.part_name;
        _partKindText.text          = PartKindLabel(def);
        _cardLevel[RangedCard].text = $"Lv.{level} <size=90%><color=#9A98A0>/ {max}</color></size>";   // 90% — 18의 90% ≈ 16(본문 최소)
        _cardAtk[RangedCard].text   = _v3Ready ? ReforgeStepLine(def, level, brief: false) : PartEffectLine(def, level);
        _partGrowthText.text        = _v3Ready ? ReforgeGrowthLine(level, max) : PartGrowthLine(def, level, maxed);
        _partDescText.text          = Loc.T(def.description);
        _partSynergyText.text       = PartSynergyLine(def, state);
        SetBar(_cardGaugeFill[RangedCard], max > 0 ? (float)level / max : 0f);

        // 파츠 한 단계 강화 비용 줄(_partCostText)은 10-18 재련 개편으로 걷었다 — 재련 비용은 오른쪽 판이 말한다.
        RefreshPartFocalV3();   // v3 초점 「Lv 3 → 4」도 손을 올린 파츠를 따라간다
    }

    /// <summary>마우스가 올라간 슬롯의 파츠. 없으면 null.</summary>
    private WeaponPartEntry HoveredPartDef()
    {
        var all = Managers.WeaponParts?.All;
        if (all == null || _hoverPartSlot < 0 || _hoverPartSlot >= all.Count) return null;
        return all[_hoverPartSlot];
    }

    /// <summary>파츠 효과 한 줄(상세) — 「지금 2발 → Lv7에 3발」 · 꺼짐 「Lv1에 켜짐: 2발」 · 더 오를 값이 없으면 「최대」.</summary>
    private static string PartEffectLine(WeaponPartEntry def, int level) => PartStepLine(def, level, brief: false);

    /// <summary>
    /// 지금 값 · 다음 계단(레벨 · 값) — <see cref="WeaponPartEntry.TryGetNextStep"/>(10-12 A10). 예전엔 Lv0을 Lv1 값으로 읽어
    /// 꺼진 파츠가 켜진 것처럼 보였고(「다음 단계까지 0강 · 4강」), 계단형 Lv10 · 11은 상한 밖 Lv13을, 계단 사이 목록은 「2발 → 2발」을 보였다.
    /// brief = 왼쪽 목록(278px) — 「지금」 · 폭발 피해 비율(고정)을 빼고, 바로 다음 레벨에 오르는 연속형은 「LvN에」도 뺀다.
    /// </summary>
    private static string PartStepLine(WeaponPartEntry def, int level, bool brief)
    {
        bool next = def.TryGetNextStep(level, out int nextLv, out float nextVal);
        if (level <= 0) return Loc.F("<color=#9A98A0>Lv{0}에 켜짐:</color> {1}", nextLv, (brief ? PartStepValue(def, nextVal) : PartValueText(def, nextVal)));
        float cur = def.ValueAt(level);
        string now = brief ? PartStepValue(def, cur) : Loc.F("지금 {0}", PartValueText(def, cur));
        if (!next) return Loc.F("{0}  <color=#9A98A0>최대</color>", now);
        string at = brief && nextLv == level + 1 ? "" : Loc.F("Lv{0}에 ", nextLv);
        return $"{now} <color=#7AD46E>→ {at}{PartStepValue(def, nextVal)}</color>";
    }

    /// <summary>
    /// 재련 카드 기준 한 줄(10-19 ⑰) — 카드 한 장 = 다음 눈금(<see cref="RangedPartsDraft.NextLevel"/>): 꺼짐 「카드면 Lv1: 2발」 ·
    /// 켬 「3발 → Lv7 4발」 · 최대 「최대 — 카드에 안 나옴」. 예전 줄은 데이터 계단(Lv+1 · 상한 12)을 보여 실제 카드 결과와 달랐다.
    /// </summary>
    private static string ReforgeStepLine(WeaponPartEntry def, int level, bool brief)
    {
        int cap = RangedPartsDraft.CapOf(def);
        int to  = RangedPartsDraft.NextLevel(level, cap);
        string toVal = brief ? PartStepValue(def, def.ValueAt(to)) : PartValueText(def, def.ValueAt(to));
        if (level <= 0) return Loc.F("<color=#9A98A0>카드면 Lv{0}:</color> {1}", to, toVal);
        string now = brief ? PartStepValue(def, def.ValueAt(level)) : Loc.F("지금 {0}", PartValueText(def, def.ValueAt(level)));
        if (level >= cap) return Loc.F("{0}  <color=#9A98A0>최대 — 카드에 안 나옴</color>", now);
        return Loc.F("{0} <color=#7AD46E>→ 카드면 Lv{1} {2}</color>", now, to, PartStepValue(def, def.ValueAt(to)));
    }

    /// <summary>자라는 규칙 한 줄(10-19 ⑰) — 눈금 1 · 4 · 7 · 10 · 재련 카드 한 장 = 한 눈금(예전 「계단형 3강마다 … 상한까지 8강」은 옛 강화 말).</summary>
    private static string ReforgeGrowthLine(int level, int cap)
        => level >= cap ? "<color=#9A98A0>최대 — 더 오르지 않는다</color>"
                        : Loc.F("눈금 1 · 4 · 7 · 10  <color=#9A98A0>재련 카드 한 장 = 한 눈금 · 최대 Lv{0}</color>", cap);

    /// <summary>계단 값 짧게 — 폭발은 피해 비율이 고정이라 반경만(한 줄에 들어가게). 나머지는 <see cref="PartValueText"/> 그대로.</summary>
    private static string PartStepValue(WeaponPartEntry def, float v)
        => def.Kind == RangedPartKind.Explode ? Loc.F("반경 {0:0.##}m", v) : PartValueText(def, v);

    /// <summary>파츠 종류별 단위를 붙인 효과값 표기 — 숫자만 띄우면 무엇이 오르는지 읽히지 않는다.</summary>
    internal static string PartValueText(WeaponPartEntry def, float v) => def.Kind switch
    {
        RangedPartKind.Split   => Loc.F("{0}발 · 갈래 피해 {1:0}%", Mathf.RoundToInt(v) + 1, CombatSpawner.SplitExtraWeight(Mathf.RoundToInt(v) + 1) * 100f),
        RangedPartKind.Pierce  => Loc.F("관통 {0}", Mathf.RoundToInt(v)),
        RangedPartKind.Explode => Loc.F("반경 {0:0.##}m · 피해 {1:0}%", v, RangedPartsState.ExplodeDamageRatio * 100f),
        RangedPartKind.Homing  => Loc.F("유도 {0:F0}°/s", v),
        _                      => Loc.F("위력·크기 +{0:F0}%", v * 100f),
    };

    /// <summary>
    /// 강화하면 어떻게 자라는지 한 줄. 계단형(분열·관통)은 임계마다 한 단계씩 오르므로
    /// "왜 올렸는데 안 변하지"가 생긴다 — 규칙을 명시해 그 구간을 납득시킨다.
    /// </summary>
    private static string PartGrowthLine(WeaponPartEntry def, int level, bool maxed)
    {
        if (maxed) return "<color=#9A98A0>강화</color>  더 올릴 수 없다";

        int left = def.max_level > 0 ? def.max_level - level : 0;
        string cap = left > 0 ? Loc.F("  <color=#9A98A0>상한까지 {0}강</color>", left) : "";   // 크기 태그 없이(18의 85% = 15 — 본문 최소 16 · 10-14)

        return def.milestone_every > 0
            ? Loc.F("계단형  {0}강마다 한 단계 오른다{1}", def.milestone_every, cap)
            : Loc.F("연속형  1강마다 꾸준히 오른다{0}", cap);
    }

    /// <summary>
    /// 다른 파츠와의 관계. 이미 낀 조합은 <b>발동 중</b>으로, 아직 아닌 조합은 힌트로 보여준다 —
    /// 슬롯이 유한하므로 무엇과 같이 낄지가 실제 결정이다.
    /// </summary>
    private static string PartSynergyLine(WeaponPartEntry def, RangedPartsState state)
    {
        bool hasPierce = HasKind(state, RangedPartKind.Pierce);
        bool hasHoming = HasKind(state, RangedPartKind.Homing);
        bool hasSplit  = HasKind(state, RangedPartKind.Split);

        switch (def.Kind)
        {
            case RangedPartKind.Homing:
                return hasPierce
                    ? "<color=#7AD46E>연계 발동</color>  관통을 다 쓰면 되돌아와 다시 때린다"
                    : "<size=90%><color=#9A98A0>관통과 함께 끼면 되돌아와 재타격한다</color></size>";

            case RangedPartKind.Pierce:
                return hasHoming
                    ? "<color=#7AD46E>연계 발동</color>  유도와 맞물려 되돌아온다"
                    : "<size=90%><color=#9A98A0>유도와 함께 끼면 꿰뚫은 뒤 되돌아온다</color></size>";

            case RangedPartKind.Explode:
                return hasSplit
                    ? "<color=#7AD46E>연계 발동</color>  갈래마다 터진다 — 분열과 곱해진다"
                    : "<size=90%><color=#9A98A0>분열과 함께 끼면 갈래마다 터진다</color></size>";

            case RangedPartKind.Split:
                return HasKind(state, RangedPartKind.Power)
                    ? "<color=#FF7A6A>상충</color>  거력은 단발 강공, 분열은 다발 약공 — 축이 반대다"
                    : "<size=90%><color=#9A98A0>폭발과 함께 끼면 갈래마다 터진다</color></size>";

            default:   // Power
                return hasSplit
                    ? "<color=#FF7A6A>상충</color>  분열과 축이 반대다 — 한쪽에 몰아주는 편이 세다"
                    : "<size=90%><color=#9A98A0>단발 강공 축 — 분열과는 서로 깎아먹는다</color></size>";
        }
    }

    private static bool HasKind(RangedPartsState state, RangedPartKind kind)
    {
        if (state == null) return false;
        var data = Managers.WeaponParts;
        var list = state.Equipped_;
        for (int i = 0; i < list.Count; i++)
        {
            var d = data?.GetById(list[i].partId);
            if (d != null && d.Kind == kind) return true;
        }
        return false;
    }

    private static string PartKindLabel(WeaponPartEntry def) => def.Kind switch
    {
        RangedPartKind.Split   => "분열 — 투사체 수",
        RangedPartKind.Pierce  => "관통 — 적 통과",
        RangedPartKind.Explode => "폭발 — 착탄 범위",
        RangedPartKind.Homing  => "유도 — 궤적 조작",
        _                      => "거력 — 위력·크기",
    };

    /// <summary>이 무기가 <paramref name="level"/>강일 때의 공격력(연출의 전→후 카운트용). 테이블이 없으면 현재값.</summary>
    private float AttackAt(WeaponData w, int level)
    {
        if (w == null) return 0f;
        var table = _controller?.Table;
        if (table == null) return w.baseAttack;

        float raw = w.baseAttackRaw > 0f ? w.baseAttackRaw : w.baseAttack;
        return raw * table.AttackMult(level, w.legendId);
    }

    /// <summary>카드 아래 공격력 한 줄 — 「공격 5.0 → 5.4 (+8%)」(10-12 요청 7). 지금 · 성공 시 값은 강화 서비스가 낸다.</summary>
    private string AttackLine(WeaponData w, bool maxed)
    {
        if (w == null) return "";
        var t = _controller?.Table;
        float now = WeaponEnhanceService.EffectiveAttack(w, t);
        if (maxed) return Loc.F("공격 {0:F1}  <size=70%><color=#9A98A0>(최대)</color></size>", now);

        float next = WeaponEnhanceService.EffectiveAttackAt(w, t, w.enhanceLevel + 1);
        float pct  = now > 0f ? (next / now - 1f) * 100f : 0f;
        return Loc.F("공격 {0:F1} <color=#7AD46E>→ {1:F1}</color>", now, next)
             + $" <size=70%><color=#9A98A0>(+{pct:0}%)</color></size>";
    }

    /// <summary>무기 탭 — 표의 값(실패 시 / 다음 목표). 도박 구간 · 잭팟은 10-18 재련 개편(실패 · 하락 · 잭팟 없음)으로 걷었다.</summary>
    private void RefreshFocusExtras()
    {
        var w = _controller.GetSlot(PlayerWeaponManager.Slot0);
        if (w == null)
        {
            if (_milestoneLabel != null) _milestoneLabel.text = "";
            return;
        }

        int  max   = _controller.MaxAt(PlayerWeaponManager.Slot0);
        bool maxed = !_controller.CanEnhance(PlayerWeaponManager.Slot0);

        // 다음 목표(진화까지 N강 · 스킬 단계)는 게이지 끝 눈금(◆)이 말한다 — 표에서 걷었다(09-29).
        if (_milestoneLabel != null) _milestoneLabel.text = "";

        if (_detailSuccess == null) return;
        if (maxed)
        {
            string mastery = MasteryText(w);
            _detailSuccess.text = w.CanEvolve ? "진화하면 다음 구간이 열린다" : "—";
            _detailFail.text    = string.IsNullOrEmpty(mastery) ? "—" : mastery;
            _detailJackpot.text = "";
        }
        else
        {
            // 무기 탭 3줄: [0] 필요 재료(RefreshInfo) · [1] 실패 시 · [2] 빈 줄(옛 잭팟). 성공 시 공격은 무대의 공격 줄이 말한다.
            _detailSuccess.text = "하락 없음";   // 재련(10-18) — 실패 · 하락이 없다
            _detailFail.text    = "";
            _detailJackpot.text = "";
        }
    }

    /// <summary>
    /// 마일스톤 한 줄. 진화 전에는 "진화까지", 진화 후에는 마스터리 구간을 가리킨다.
    /// 진화가 강화의 종점이 아니라는 걸 이 줄에서 읽히게 하는 게 목적.
    /// </summary>
    private string MilestoneText(WeaponData w, int max, bool maxed)
    {
        int left = Mathf.Max(0, max - w.enhanceLevel);
        string line;

        if (w.CanEvolve)
            line = maxed ? "◆ 진화 가능!" : Loc.F("◆ 진화까지 {0}강", left);
        else if (w.evolutionStage > 0)
        {
            int mastery = WeaponEnhanceService.MasteryLevel(w, _controller.Table);
            if (maxed)           line = Loc.F("◆ 마스터리 {0}단계 (최종)", mastery);
            else if (mastery > 0) line = Loc.F("◆ 마스터리 {0}단계 · 앞으로 {1}강", mastery, left);
            else line = Loc.F("◆ 마스터리 개방까지 {0}강", Mathf.Max(0, WeaponEnhanceService.BaseEnhanceCap(w, _controller.Table) - w.enhanceLevel));
        }
        else
            line = maxed ? "" : Loc.F("◆ 최대까지 {0}강", left);

        return AppendSkillTier(w, max, line);
    }

    /// <summary>
    /// 스킬 단계 안내 — 강화가 스킬에 닿는다는 걸 이 줄에서 읽히게 한다.
    /// 다음 임계가 이 무기의 상한 밖이면 표시하지 않는다.
    /// 둘째 줄에 그 단계에서 <b>무엇이 바뀌는지</b>를 미리 보인다(09-25 — 예전엔 「N단계까지 M강」뿐이라 강화의 목적이 안 보였다).
    /// </summary>
    private static string AppendSkillTier(WeaponData w, int max, string line)
    {
        if (SkillTierResolver.IsRanged(w)) return line;   // 원거리는 파츠 탭이 담당
        if (!SkillTierResolver.TryGetNext(w, max, out int nextTier, out int remaining)) return line;
        string skill = Loc.F("◇ 스킬 {0}단계까지 {1}강", nextTier, remaining);
        string head  = string.IsNullOrEmpty(line) ? skill : $"{line}  {skill}";
        string change = TierChangeLine(w, nextTier);
        return change == null ? head : $"{head}\n{change}";
    }

    /// <summary>
    /// 다음 단계에서 E·R 스킬이 바뀌는 것 한 줄(작게). 둘 다 없으면 null. R 스킬은 <c>skillQ</c>(필드명 레거시).
    /// 스킬 이름 대신 HUD 키(E·R)로 적는다 — 행 폭(360px)에 16px 글자로 들어가게.
    /// </summary>
    private static string TierChangeLine(WeaponData w, int tier)
    {
        string body = TierChangeBody(w, tier);
        return body == null ? null : $"<size=80%><color=#C9A6FF>{body}</color></size>";
    }

    internal static string TierChangeBody(WeaponData w, int tier)
    {
        string e = w.skillE != null ? w.skillE.ChangeAtTier(tier) : null;
        string r = w.skillQ != null ? w.skillQ.ChangeAtTier(tier) : null;
        if (e == null && r == null) return null;
        return e != null && r != null ? $"E {e} · R {r}" : e != null ? $"E {e}" : $"R {r}";
    }

    /// <summary>마스터리 한 줄 — 지금 → 다음 단계(최대면 지금만). 없으면 빈 문자열.</summary>
    private string MasteryText(WeaponData w)
    {
        var table = _controller.Table;
        int mastery = WeaponEnhanceService.MasteryLevel(w, table);
        if (table == null || mastery <= 0) return "";
        int next = WeaponEnhanceService.IsMaxed(w, table) ? mastery
                 : mastery + Mathf.Max(1, Mathf.Min(WeaponReforgeService.MeleeStep, _controller.MaxAt(PlayerWeaponManager.Slot0) - w.enhanceLevel));
        return Loc.F("<color=#C9A6FF>재련 보너스</color>  {0}", MasteryDelta(w, mastery, next));   // 10-30 「마스터리 9」는 무엇인지 몰랐다 · 다음 = 재련 한 번 몫
    }

    /// <summary>
    /// 마스터리 전후 — 「E 재사용 5.0 → 4.85초 · 스킬 피해 +6% → +12%」(10-12 요청 7 · A9). 초는 실제 시전과 같은 셈(<see cref="SkillCooldownPreview"/>).
    /// E 칸이 비면 R. 단계가 같으면(최대) 지금 값만 · 0단계에서 여는 줄은 피해 「+0% →」를 뺀다.
    /// </summary>
    private string MasteryDelta(WeaponData w, int from, int to)
    {
        var table = _controller.Table;
        if (table == null) return "";
        var player = _controller.Run?.Player;
        var slot   = w.skillE != null ? SkillType.E : SkillType.R;
        string key = slot == SkillType.E ? "E" : "R";
        float s0 = SkillCooldownPreview.Seconds(player, w, slot, from), s1 = SkillCooldownPreview.Seconds(player, w, slot, to);
        float d0 = table.MasterySkillDamage(from) * 100f, d1 = table.MasterySkillDamage(to) * 100f;
        bool same = from == to;
        string cd = s0 <= 0f ? "" : same ? Loc.F("{0} 재사용 {1:0.0#}초 · ", key, s0) : Loc.F("{0} 재사용 {1:0.0#} <color=#7AD46E>→ {2:0.0#}초</color> · ", key, s0, s1);
        string dmg = same ? Loc.F("스킬 피해 +{0:0}%", d0) : d0 <= 0f ? Loc.F("스킬 피해 <color=#7AD46E>+{0:0}%</color>", d1)
                          : Loc.F("스킬 피해 +{0:0}% <color=#7AD46E>→ +{1:0}%</color>", d0, d1);
        return cd + dmg;
    }

    private void RefreshInfo()
    {
        // 파츠 탭은 무기가 아니라 파츠를 올린다 — 무기 성공률/재료를 띄우면 실제로 드는 비용과 다른 숫자가 된다.
        if (_activeTab == 1)
        {
            // 정보창은 공용이라 RefreshFocusExtras가 방금 채운 근접 무기 문구가 남는다
            // ("◆ 진화까지 3강" 같은 것이 파츠 탭에 그대로 보였다).
            if (_milestoneLabel != null) _milestoneLabel.text = "";
            SetRowCount(InfoRows);
            if (EnsureRateBreak() != null) _rateBreak.text = string.Empty;
            Halo(_enhanceBtn, false);
            RefreshPartInfo();
            return;
        }
        SetRowCount(WeaponRowCount);
        var rateBreak = EnsureRateBreak();

        // 무기 탭 복귀 — 예전엔 여기서 무조건 켰다. 무기가 없거나 최대치거나 재료가 모자라도 눌리는 버튼이라
        // 누르면 거절 문구만 뜨는 '고장난 버튼'이 됐다. 아래 분기가 조건을 만족할 때만 다시 켠다
        // (파츠 강화·원거리 강화 버튼과 같은 규약).
        if (_enhanceBtn != null) _enhanceBtn.interactable = false;

        var w = _controller.GetSlot(_targetSlot);
        if (w == null)
        {
            SetRowLabels(MeleeRowLabels);
            if (_successText != null)     _successText.text = "—";
            if (_costText != null)        _costText.text = "";
            if (_streakText != null)      _streakText.text = "";
            if (_eventEffectText != null) _eventEffectText.text = "";
            if (rateBreak != null)        rateBreak.text = string.Empty;
            SetEnhanceCost(0, true);
            Halo(_enhanceBtn, false);
            return;
        }

        bool maxed = !_controller.CanEnhance(_targetSlot);
        if (maxed)
        {
            SetRowLabels(MaxedRowLabels);
            if (_rateLabel != null) _rateLabel.text = "강화 단계";
            _successText.text = "MAX";
            _costText.text    = w.CanEvolve ? "<color=#C9A6FF>진화 대기</color>" : "<color=#9A98A0>최대 강화 도달</color>";
            if (rateBreak != null) rateBreak.text = string.Empty;
            SetEnhanceCost(0, true);
            Halo(_enhanceBtn, false);
        }
        else
        {
            SetRowLabels(MeleeRowLabels);
            // 10-18 재련 개편 — 성공률이 없다: 큰 숫자 = 재련 비용(v3 RenderMeleeV3와 같은 말)
            int cost = _controller.ReforgeCost(false);
            int have = _controller.FuelAmount;
            bool can = _controller.CanReforge(false, out _);
            if (_rateLabel != null) _rateLabel.text = "재련 비용";
            if (rateBreak != null)  rateBreak.text  = string.Empty;
            _successText.text = cost.ToString();
            _costText.text = have >= cost
                ? Loc.F("{0} <size=85%><color=#9A98A0>· 보유 {1}</color></size>", cost, have)
                : Loc.F("<color=#FF7A6A>{0}</color> <size=85%><color=#9A98A0>· 보유 {1}</color></size>", cost, have);
            SetEnhanceCost(cost, have >= cost);

            if (_enhanceBtn != null) _enhanceBtn.interactable = can;
            Halo(_enhanceBtn, can && !Choosing);   // 누를 수 있을 때만 은은한 불(09-29) · 한 화면 한 곳 8px(10-11)
        }

        // 연속 · 이벤트 효과 줄은 비운다(09-29 · 10-18 재련 개편 뒤 연속 · 잭팟은 없다).
        if (_streakText != null)      _streakText.text = "";
        if (_eventEffectText != null) _eventEffectText.text = "";
    }

    private const string NoneMark = "<color=#8C8497>없음</color>";

    /// <summary>강화하기 버튼의 비용 칸. 비용이 없으면(최대 강화·파츠 탭) 아이콘째 감춘다.</summary>
    private void SetEnhanceCost(int cost, bool affordable)
    {
        if (_enhanceCost == null) return;
        bool show = cost > 0;
        _enhanceCost.gameObject.SetActive(show);
        if (!show) return;
        _enhanceCost.text  = cost.ToString();
        _enhanceCost.color = affordable ? CostInk : DownRed;
    }

    /// <summary>
    /// 파츠 탭 정보창. 확정 상승이라 성공률 칸에는 확률 대신 <b>무엇이 바뀌는지</b>를 쓴다.
    /// 개별 파츠 상세는 무대 우측 패널이 맡고, 여기서는 <b>조합의 총합</b>만 말한다 —
    /// 파츠를 여럿 끼웠을 때 "내 화살이 결국 몇 발 나가고 뭘 뚫는가"를 볼 자리가 그동안 없었다.
    /// </summary>
    private void RefreshPartInfo()
    {
        // 계산은 실제 발사 퍼널을 그대로 돌린다(표시용 수식을 따로 두면 코드가 바뀔 때 화면만 옛 값을 말한다).
        var req = ProjectileRequest.Create("preview", Vector3.zero, Vector3.forward, 100f, null,
                                           RangedParts.RangedSlot);
        RangedParts.Apply(ref req);

        int  shots  = Mathf.Max(1, req.count);
        bool hasExp = req.explodeRadius > 0f;
        bool hasHom = req.homingStrength > 0f;

        SetRowLabels(RangedRowLabels);
        if (_rateLabel != null) _rateLabel.text = "투사체 — 현재 조합의 총합";
        _successText.text   = Loc.F("{0}발", shots);
        _costText.text      = shots > 1 ? $"{req.spreadDeg:F0}°" : NoneMark;
        _detailSuccess.text = req.pierce > 0 ? Loc.F("{0}회", req.pierce) : NoneMark;
        _detailFail.text    = hasExp
            ? Loc.F("반경 {0:F2}", req.explodeRadius)
              + Loc.F(" <size=85%><color=#9A98A0>· 피해 {0:F0}%</color></size>", req.explodeDamageRatio * 100f)
            : NoneMark;
        _detailJackpot.text = hasHom
            ? $"{req.homingStrength:F0}°/s"
              + (req.returnOnPierce ? Loc.T(" <size=85%><color=#9A98A0>· 관통 후 복귀</color></size>") : "")
            : NoneMark;
        _milestoneLabel.text = Loc.F("피해 ×{0:F2} · 크기 ×{1:F2}", req.damageMult, req.sizeMult);   // 스킬 단계 안내 = 성장 길 「다음」(10-08)
        _streakText.text     = "2번 키(원거리)로 쏠 때만 적용된다";
        SetEnhanceCost(0, true);

        // 강화 버튼은 무대 행 안으로 옮겼다 — 정보창의 버튼은 파츠 탭에서 쓰지 않는다.
        if (_eventEffectText != null)
            _eventEffectText.text = ForgeEventLine();
    }

    /// <summary>
    /// 무기 타입·티어 라벨(카드 상단 디테일). 티어는 강화 상한(6/9/12/15)으로 추정.
    ///
    /// 두 예외를 둔다.
    ///  · <b>무형검</b>(근접 슬롯 · 진화 0단계): weaponType이 Katana라 그대로 찍으면 "카타나 · 티어 1"이 된다.
    ///    하지만 이 무기의 정체성은 <b>아직 형태가 정해지지 않았다</b>는 것 자체다 — 진화 전에는 타입을 말하지 않는다.
    ///  · <b>원거리</b>: 진화 트리가 없고 공용 파츠 강화로만 성장한다. 티어를 붙이면 없는 승급 체계를 암시한다.
    /// </summary>
    private string TypeTierLabel(WeaponData w, int max, int slotIndex)
    {
        if (w == null) return "";

        // 진화 전 주무기 = 무형검. 타입·티어를 숨긴다.
        if (slotIndex == PlayerWeaponManager.Slot0 && w.evolutionStage <= 0 && !w.HasForm)
            return "무형 · 형태 없음";
        // 형이 깨어난 검 — 성격 · 형 · 단련 단계(10-08)
        if (slotIndex == PlayerWeaponManager.Slot0 && w.HasForm)
        {
            string tag = w.weaponType == WeaponType.Katana ? "빠른 검" : w.weaponType == WeaponType.Greatsword ? "묵직한 검" : "검";
            return Loc.F("{0} · 형 「{1}」 {2}", tag, Loc.T(w.form.DisplayName), RomanTier(w.formTier));
        }

        string type = w.weaponType switch
        {
            WeaponType.Katana     => "카타나",
            WeaponType.Greatsword => "대검",
            WeaponType.Bow        => "활",
            WeaponType.Crossbow   => "석궁",
            WeaponType.Staff      => "지팡이",
            _                     => w.weaponType.ToString(),
        };

        if (slotIndex != PlayerWeaponManager.Slot0) return type;   // 원거리 — 티어 개념 없음

        int tier = max <= 6 ? 1 : max <= 9 ? 2 : max <= 12 ? 3 : 4;
        return Loc.F("{0} · 티어 {1}", type, tier);
    }

    private void RefreshPromoteRow()
    {
        // legendId 승급행 폐기 예정 — 진화 패널(WeaponEvolutionSO)로 대체. 지금은 숨겨 레이아웃 정리.
        if (_promoteRow != null) _promoteRow.gameObject.SetActive(false);
    }

    private string LegendName(string legendId)
    {
        if (_controller?.Table != null && _controller.Table.TryGetLegend(legendId, out var l))
            return Loc.T(l.displayName);
        return legendId;
    }
}
