using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;

/// <summary>
/// 절차적(하데스형) 격리 룸 진행 오케스트레이터.
/// RunSequencer로 출구를 롤하고, GameRunBootstrapper.BuildProcRoomAsync로 방을 빌드,
/// ProcRoomGate로 다음 방 전환을 트리거한다.
///
/// 물리 연결 없음 — 방 1개씩 고정 앵커에 격리 빌드하고, 통과 시 이전 방을 디스폰한다.
/// 레거시 contiguous 경로(ZoneProgressionService 등)와 병행하며 서로 간섭하지 않는다.
/// </summary>
public class RunFlowController : MonoBehaviour
{
    [SerializeField] private RunStructureConfig _structureConfig;
    [SerializeField, Tooltip("_structureConfig 비었을 때 Addressables로 로드할 키. 런타임 AddComponent 생성 경로 대응(에셋만 만들고 인스펙터 배선 불가).")]
    private string _structureConfigKey = "RUN_STRUCTURE_DEFAULT";
    // 해석된 런 구조(IRunStructure): CSV(RUN_STRUCTURE) 정본 → SO 폴백. 인터페이스라 [SerializeField] 불가하여 별도 보유.
    private IRunStructure _resolvedStructure;
    // 테스트 전용 보스 임계값 오버라이드. RunFlowController는 씬에 배치되지 않고 런타임 AddComponent로만
    // 생성되므로 인스펙터로 못 만진다 → GameRunBootstrapper가 자기 직렬화 값을 여기에 주입한다.
    private int _bossThresholdOverride;

    /// <summary>0이면 무시(정상 진행). 1 이상이면 그 방 수만큼 지난 뒤 보스 전방이 나온다 — 테스트용.</summary>
    public void SetBossThresholdOverride(int value) => _bossThresholdOverride = Mathf.Max(0, value);

    [SerializeField] private string _poolKey = "CHAPTER_1_ROOM_POOL";
    [SerializeField, Tooltip("시작 방 pool_key. 비우면 첫 Normal 방 사용.")]
    private string _startPoolKey;
    [SerializeField, Tooltip("방을 빌드할 고정 앵커. 비우면 원점.")]
    private Transform _anchor;
    [SerializeField, Tooltip("0이면 매 런 랜덤 시드.")]
    private int _seed;

    [Header("전환 연출 (방 진입 와이프)")]
    // 09-26: 0.12/0.20초는 화면이 「갑자기」 덮였다(사용자) — 잉크 와이프가 페이드와 함께 번질 시간을 준다.
    [SerializeField, Tooltip("덮기 시간(초). 페이드와 함께 번진다 — 너무 짧으면 순간 등장으로 읽힌다.")]   private float          _coverDuration  = 0.30f;
    [SerializeField, Tooltip("드러내기 시간(초). 복귀 후 디졸브로 생성 노출.")] private float          _revealDuration = 0.45f;
    [SerializeField, Tooltip("디졸브 시작 후 복귀까지 지연(초). 디졸브 진행 중에 들어가게.")] private float _revealDelay = 0.3f;
    [SerializeField] private AnimationCurve _coverCurve  = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private AnimationCurve _revealCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    [Header("게이트 문 (봉인 → 정보 공개)")]
    [SerializeField, Tooltip("클리어 시 문 정보 공개(색 전환+글로우) 시간(초).")] private float _gateRevealDuration = 0.6f;
    // (제거됨) _gateGlowIntensity — 공개 글로우는 꺼진 marker 머티리얼에 적용돼 화면에 나타나지 않았다.
    //          공개 연출은 석문 상승이 담당하고, 문 너머 통로는 MapBuilder.BuildDoorCorridor가 이미 깔아둔다.

    // 봉인(전투 중 막힌 문) / 입구 잠금 색 — 중립 톤
    private static readonly Color SealedColor = new Color(0.10f, 0.11f, 0.13f);
    private static readonly Color LockedColor = new Color(0.06f, 0.06f, 0.07f);

    private RunSequencer                 _sequencer;
    private RunPlan                      _runPlan; // 런 시작 시 산출한 명시적 일정표(가시성/미리보기/드리프트 검증용)
    private List<ZonePoolEntry>          _pool;
    private System.Random                _rng;
    private ProcRoomResult               _current;
    private RoomWaveController           _currentWave;

    /// <summary>현재 활성 런 플로우. 재련소/상점/서약 등이 행동 확정 시 SaveNow를 호출하기 위한 진입점.</summary>
    public static RunFlowController Active { get; private set; }

    /// <summary>방이 화면에 드러나고 입장 대사까지 끝난 순간(10-15) — 서비스 방이 돌발 이벤트를 이때 알린다(전환 덮개 뒤에서 외치지 않게).</summary>
    public static event System.Action<GameObject> RoomRevealed;

    private bool     _currentRoomCleared;   // 현재 방 클리어 여부(세이브 기록)
    private bool     _resumedRoomCleared;   // 이어하기: 저장 당시 방이 클리어 상태였는가(1회성)
    // 클리어 보상 오브젝트가 스폰됐지만 아직 [F]로 수령되지 않았는가(= 미수령). 세이브 기록.
    // 이게 없으면 "클리어 → 보상 안 줍고 종료 → 이어하기"에서 보상이 통째로 사라지고,
    // 반대로 무조건 되살리면 이미 받은 보상까지 다시 줘 이중지급이 된다. 수령 시점에 false로 내린다.
    private bool     _currentRoomRewardPending;
    private bool     _resumedRewardPending; // 이어하기: 저장 당시 미수령 보상이 있었는가(1회성)
    // 세이브 규칙(10-10 사용자 결정 · Hades식): 방 입장 · 클리어 · 보상 · 상점 · 재련소마다 저장하고,
    // 피해를 받으면 잠근다 — 다음 저장(클리어 · 다음 방 입장)이 풀기 전에 끄면 이어하기에서 그 런은 사망으로 정산된다.
    // 09-25의 「챕터 시작만 저장」은 망한 방을 되감는 구멍을 막으려던 것인데, 죽기 직전에 끄면 챕터째 무한히 다시 할 수 있었다.
    private bool     _combatLocked;
    // 이번 챕터에 「방 모양 보여 주기」(부감 팬 · 석문 낙하)를 한 번 했는가 — 그 뒤 전투방은 빠른 입장(10-01 f5 판단).
    private bool     _chapterCombatIntroShown;

    // 클리어 보상 수령 전 출구 보류(09-30 사용자 결정) — 예전엔 문이 보상보다 먼저 열려 룬을 그냥 지나칠 수 있었다.
    // 출구는 클리어 시점에 굴려 두고(시퀀서·시드 순서 그대로) <b>공개만</b> 미룬다.
    // 보류의 주인 = 그 보상을 굴린 RoomClearGate. 주인이 자기 보상 오브젝트가 사라진 것을 보고 푼다.
    private RoomClearGate  _exitHoldOwner;
    private List<DoorPlan> _heldExits;

    // 지금 방의 계획. ⚠️ 런 구조 자동 실측(RunStructureAutoPlayEditor)이 <b>리플렉션으로</b> 읽는다 —
    // 코드 검색에 안 걸리니 이름을 바꾸거나 지우면 그 도구가 매 틱 NRE를 낸다(09-25 실제로 났다).
    private DoorPlan _lastPlan;
    private bool     _hasLastPlan;
    private DoorEdge _lastEdge;     // 방 도중 저장(SaveNow)이 쓰는 입장 방향 · 미러 — 입장 저장과 같은 값
    private int      _lastMirror;
    private readonly List<GateView>      _gates = new();
    private GameObject                   _entranceLock;
    private CancellationTokenSource      _cts;

    // 게이트 포탈 VFX — 런타임 AddComponent 생성이라 인스펙터 배선 불가 → Addressable 프리로드 캐시.
    private const string GatePortalKey = "ProcGatePortal";
    private GameObject _gatePortalPrefab;
    private bool       _gatePortalTried;

    /// <summary>게이트 1개의 시각/물리 구성요소 묶음. 봉인 시 blocker로 막고, 공개 시 marker 색 전환.</summary>
    private sealed class GateView
    {
        public ProcRoomGate gate;
        public Renderer     marker;
        public Collider     blocker; // 봉인: solid(통과 차단) / 공개: 비활성
        public GameObject   portal;  // 게이트 포탈 VFX — 봉인 시 비활성, 공개 시 활성(열림 연출)
        public Transform    door;    // 봉인 석문 — 봉인 시 닫힘(낙하), 공개 시 위로 올라가며 열림
        public float        openH;   // 개구부 높이(문 낙하/상승 거리)
        public Vector3      sealedLocalPos; // 석문의 닫힘(봉인) 로컬 위치 — 낙하 대기 중에도 목표를 잃지 않게 보관
        public bool         opening;        // 공개(상승) 시작됨 — 진행 중인 낙하가 이걸 보고 물러난다

        /// <summary>true면 낙하가 아니라 <b>바닥에서 자라오르는</b> 문(뿌리·덩굴). 위치 대신 세로 스케일을 애니메이션한다.</summary>
        public bool         grows;
        /// <summary>다 자란 상태의 스케일 — Grow 연출의 목표값.</summary>
        public Vector3      fullScale;

        /// <summary>젖힘 문(10-06 · 나무문) 경첩. null이면 젖힘이 아니다.</summary>
        public Transform[]  hinges;
        /// <summary>바깥(통로 쪽)이 문 로컬 +z면 +1(<see cref="OutwardSign"/>).</summary>
        public float        outward = 1f;
        /// <summary>지금 젖혀진 정도(0 닫힘 · 1 열림) — 도중에 반대 연출이 와도 이 각도에서 이어받는다.</summary>
        public float        swingK;
        /// <summary>디졸브 문(10-06) — 봉인 때 나타나고 열릴 때 사라진다.</summary>
        public bool         dissolves;
    }

    /// <summary>젖힘 문 — 열림은 감속해 멎고(무거운 문), 닫힘은 가속해 쾅.</summary>
    private const float SwingOpenSeconds  = 0.9f;
    private const float SwingCloseSeconds = 0.32f;
    /// <summary>디졸브 문 — 지나온 입구가 등 뒤로 나타나기 전 잠깐 열어 두는 시간(통로를 지나온 게 읽히게).</summary>
    private const float EntranceDissolveDelay = 0.6f;
    /// <summary>디졸브 문 — 카메라가 입구 평면에서 방 안쪽으로 이만큼(m) 들어온 뒤에 나타난다.</summary>
    private const float EntranceCameraClear = 1f;

    /// <summary>방 진입 안개 베일이 걷히는 시간(초). 디졸브 조립 구간을 덮을 만큼은 길어야 한다.</summary>
    private const float FogVeilClearSeconds = 1.6f;
    /// <summary>챕터 첫 전투방 — 화면이 드러난 뒤 석문이 떨어지기까지 · 떨어진 뒤 웨이브까지(초 · 11-02 부감 대신 짧은 한 박자).</summary>
    private const float RoomSealLead = 0.3f;
    private const float RoomSealHold = 0.7f;
    /// <summary>방 종류가 바뀔 때 곡을 넘기는 시간(초 · 12-03) — 화면 덮개 · 드러남과 비슷한 길이.</summary>
    private const float RoomBgmFade = 0.6f;

    private Vector3 _baseAnchor;
    private int     _anchorToggle;
    private int     _heading; // 현재 진행 방향(0=N,1=E,2=S,3=W). 탄 출구 엣지로 갱신 → 다음 방 회전에 사용.
    private int     _masterSeed; // 런 마스터 시드 (세이브/이어하기 결정성).
    // 현재 챕터의 시퀀서 시드. Ch1은 마스터 시드 그대로, Ch2+는 마스터 시드에서 챕터별로 파생된다.
    // 이걸 저장하지 않던 시절엔 Ch2+ 이어하기가 시퀀서를 '마스터 시드'로 되살려
    // 저장 당시와 다른 방 순서를 만들었다(같은 방을 재생성해도 이후 진행이 어긋남).
    private int     _chapterSeed;
    private bool    _resuming;   // 이어하기 재생성 중 — 중복 저장 억제용.
    private string  _resolvedStructureKey; // 이번 런의 챕터별 구조 config 키(StartRun/Resume에서 주입). 비면 _structureConfigKey.

    // ── Public ──────────────────────────────────────

    /// <summary>이번 런의 명시적 일정표(깊이별 출구 종류). 맵 미리보기 UI 등의 데이터 소스. 시작 전엔 null.</summary>
    public RunPlan RunPlan => _runPlan;

    /// <summary>피해를 받은 뒤 아직 저장으로 풀리지 않았다 — 지금 끄면 그 런은 이어하기에서 사망 정산(ESC 「게임 종료」 확인용).</summary>
    public bool IsCombatLocked => _combatLocked;

    /// <summary>
    /// 지금 방의 클리어 보상 굴림 시드 — 첫 굴림(RoomClearGate)과 이어하기 복원 굴림이 같은 후보를 내게 한다(10-11).
    /// 예전엔 첫 굴림이 시드 없이 돌아, 보상을 보고 끈 뒤 이어하면 복원 굴림이 다른 후보를 냈다.
    /// </summary>
    public int? CurrentRewardSeed => _sequencer != null ? RunSequencer.Combine(_chapterSeed ^ 0x2C1A, _sequencer.VisitCount) : (int?)null;

    /// <summary>절차 런 시작 — 풀 로드 → 시퀀서 생성 → 첫 방 진입.
    /// anchor: 방을 빌드할 고정 월드 위치(허브와 겹치지 않게 먼 곳). null이면 _anchor 또는 원점.
    /// poolKeyOverride: 챕터별 룸 풀 키(CHAPTER_N_ROOM_POOL). 비우면 직렬화된 _poolKey 사용.
    /// structureKeyOverride: 챕터별 레벨 스파인 키(CHAPTER_N_RUN_STRUCTURE). 비우면 _structureConfigKey 공유 기본.
    /// startAtBossApproach: 테스트 허브 전용 — 일반 방 없이 보스 대기방(PreBoss)부터 시작한다.</summary>
    public async UniTask StartRunAsync(Vector3? anchor = null, string poolKeyOverride = null, string structureKeyOverride = null,
                                       bool startAtBossApproach = false)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
        var ct = _cts.Token;
        _baseAnchor = anchor ?? (_anchor != null ? _anchor.position : Vector3.zero);
        _resolvedStructureKey = structureKeyOverride;

        var poolKey = !string.IsNullOrEmpty(poolKeyOverride) ? poolKeyOverride : _poolKey;
        _pool = await Managers.ZoneLayout.LoadPoolAsync(poolKey);
        if (_pool == null || _pool.Count == 0)
        {
            Debug.LogError($"[RunFlow] 풀 로드 실패: {poolKey}");
            return;
        }

        await EnsureStructureConfigAsync();

        int seed     = _seed != 0 ? _seed : Environment.TickCount;
        _masterSeed  = seed;
        _chapterSeed = seed;   // Ch1(런 시작) = 마스터 시드
        _rng        = new System.Random(seed);
        _sequencer  = new RunSequencer(_pool, _resolvedStructure, seed, _bossThresholdOverride)
        {
            // 런의 첫 챕터 — 재화 방 횟수 문턱(테스트 허브가 Ch2+에서 시작하면 걸지 않는다)
            GateCurrencyRooms = (GameRunBootstrapper.Instance?.Run?.CurrentChapter ?? ChapterId.Chapter1) == ChapterId.Chapter1,
            MidBossPlanned    = MidBossPlannedNow(),
        };
        _runPlan    = _sequencer.BuildPlan(); // 시작 시 전체 일정표 1회 산출(시드+config 순수 함수)
        DumpRunPlan(seed);

        if (startAtBossApproach)
        {
            // 진입을 문 통과와 똑같이 확정해야 이 방의 출구가 보스방으로 나온다.
            var approach = _sequencer.BeginBossApproach();
            if (approach.entry != null)
            {
                _sequencer.CommitEntry(approach);
                Debug.Log($"[RunFlow] 테스트: 보스 대기방 직행 — {approach.entry.pool_key}");
                _chapterCombatIntroShown  = false;
                await EnterRoomAsync(approach, DoorEdge.North, ct);
                return;
            }
            Debug.LogWarning("[RunFlow] 테스트: 풀에 보스 대기방이 없다 — 일반 시작으로 진행");
        }

        var startEntry = FindStartEntry();
        if (startEntry == null)
        {
            Debug.LogError("[RunFlow] 시작 방 없음");
            return;
        }

        _chapterCombatIntroShown  = false;
        await EnterRoomAsync(new DoorPlan { kind = RoomPlanKind.Normal, entry = startEntry }, DoorEdge.North, ct);
    }

    /// <summary>
    /// 이어하기: 저장된 마스터 시드 + 시퀀서 상태로 절차 흐름을 복원하고,
    /// 저장된 현재 방을 동일 시드로 재생성해 입구에서 재개한다.
    /// 방 내부 전투 상태(적 위치/HP)는 직렬화하지 않으므로 전투는 새로 시작된다(하데스식).
    /// </summary>
    public async UniTask ResumeAsync(RunMetaSnapshot meta, Vector3 anchor, string poolKey, CancellationToken externalCt, string structureKeyOverride = null)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(externalCt, this.GetCancellationTokenOnDestroy());
        var ct = _cts.Token;
        _chapterCombatIntroShown = false;   // 이어하기 뒤 첫 전투방은 방 모양을 다시 보여 준다

        _resolvedStructureKey = structureKeyOverride;
        _baseAnchor   = anchor;
        _masterSeed   = meta.masterSeed;
        _anchorToggle = meta.anchorToggle;
        _heading      = meta.heading;

        // 챕터 시드 복원. 구버전 세이브(필드 없음 → 0)는 마스터 시드+현재 챕터로 같은 공식을 다시 태워
        // 저장 당시 값을 그대로 재현한다(Ch1이면 마스터 시드 = 기존 동작 그대로). 무손실 마이그레이션.
        int resumeChapter = (int)(GameRunBootstrapper.Instance?.Run?.CurrentChapter ?? ChapterId.Chapter1);
        _chapterSeed = meta.chapterSeed != 0
            ? meta.chapterSeed
            : ChapterSeed(_masterSeed, resumeChapter);

        // 저장 당시 방이 클리어 상태였는가 → true면 재생성 시 몹을 스폰하지 않고 출구만 연다.
        _resumedRoomCleared = meta.currentRoomCleared;
        // 저장 당시 아직 안 받은 클리어 보상이 있었는가 → true면 재생성 시 보상만 다시 세운다.
        _resumedRewardPending = meta.currentRoomRewardPending;

        // 재련소 결정적 롤 스트림 재개 위치 — 방 안 저장 후 재접속해도 같은 롤을 다시 굴리지 못하게.
        var resumeSession = GameRunBootstrapper.Instance?.Run;
        if (resumeSession != null)
        {
            resumeSession.CrucibleRollIndex = meta.crucibleRollIndex;
            // 부활 소모 여부와 해금 조건 집계도 함께 복원 — 안 하면 부활이 되살아나고 진척이 0으로 돌아간다.
            resumeSession.RestoreAltarProgress(meta.metaReviveUsed, meta.killCount, meta.eliteKillCount, meta.bossKillCount,
                                               meta.shopUseCount, meta.refineUseCount, meta.maxEnhanceLevel,
                                               meta.potionUsedThisRun, meta.specialRoomVisits, meta.flawlessChapters);
            // 순환 중 저장이면 깊이도 되돌린다 — 방을 짓기 전에 해야 몬스터 배율이 맞는다.
            resumeSession.RestoreAbyssDepth(meta.abyssDepth);
        }

        var key = !string.IsNullOrEmpty(poolKey) ? poolKey : _poolKey;
        _pool = await Managers.ZoneLayout.LoadPoolAsync(key);
        if (_pool == null || _pool.Count == 0)
        {
            Debug.LogError($"[RunFlow] 이어하기 풀 로드 실패: {key}");
            return;
        }

        await EnsureStructureConfigAsync();

        _rng       = new System.Random(_chapterSeed);
        _sequencer = new RunSequencer(_pool, _resolvedStructure, _chapterSeed, _bossThresholdOverride)
        {
            GateCurrencyRooms = resumeChapter == (int)ChapterId.Chapter1,
            MidBossPlanned    = MidBossPlannedNow(),
        };
        _sequencer.RestoreState(meta.visitCount, meta.seqPhase, meta.shopUsed, meta.eventUsed, meta.cooldowns,
                                meta.crucibleUsed, meta.refineryUsed,
                                meta.shopMiss, meta.eventMiss, meta.crucibleMiss, meta.refineryMiss,
                                // 구 세이브(hasBossProgress=false)는 -1로 넘겨 visitCount 폴백을 태운다.
                                // 직전 진입 방 = 지금 복원 중인 방이므로 currentRoomKind가 곧 _lastCommittedKind다.
                                meta.hasBossProgress ? meta.bossProgress : -1,
                                meta.currentRoomKind);
        _runPlan   = _sequencer.BuildPlan(); // 이어하기: 동일 시드+config로 일정표 재생성(직렬화 없음, 원본과 동일)
        DumpRunPlan(_chapterSeed);

        var entry = !string.IsNullOrEmpty(meta.currentRoomPoolKey)
            ? _pool.Find(p => string.Equals(p.pool_key, meta.currentRoomPoolKey, StringComparison.OrdinalIgnoreCase))
            : null;
        if (entry == null) entry = FindStartEntry();

        var plan = new DoorPlan { kind = (RoomPlanKind)meta.currentRoomKind, entry = entry, danger = meta.currentRoomDanger, runeFocus = meta.currentRoomFocus };

        _resuming = true;
        try
        {
            await EnterRoomAsync(plan, (DoorEdge)meta.heading, ct, meta.currentRoomMirror);
        }
        finally { _resuming = false; }

        Debug.Log($"[RunFlow] 이어하기 완료 — visit={meta.visitCount}, room={meta.currentRoomPoolKey}");
    }

    /// <summary>
    /// 보스 클리어 후 다음 챕터로 procgen을 이어서 재시작한다(씬 유지).
    /// 현재 방(보스 아레나)은 새 시작 방 진입 시 디스폰되고, 런 상태(인벤토리/버프)는 GameRunSession에 유지된다.
    /// 시드는 마스터 시드+챕터 번호로 결정적이라 이어하기 재현에 안전하다.
    /// GameRunBootstrapper.AdvanceChapterAsync가 챕터 갱신·키 해석 후 호출한다.
    /// </summary>
    public async UniTask StartNextChapterAsync(string poolKey, string structureKey)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();

        // 이전 챕터 웨이브 구독·게이트 정리
        if (_currentWave != null) { _currentWave.OnRoomCleared -= HandleRoomCleared; _currentWave = null; }
        ClearGates();

        _resolvedStructureKey = structureKey;
        _structureConfig      = null; // 새 챕터 스파인 재로드 강제

        var key  = !string.IsNullOrEmpty(poolKey) ? poolKey : _poolKey;
        var pool = await Managers.ZoneLayout.LoadPoolAsync(key);
        if (pool == null || pool.Count == 0)
        {
            Debug.LogError($"[RunFlow] 다음 챕터 풀 로드 실패: {key}");
            return;
        }
        _pool = pool;
        await EnsureStructureConfigAsync();

        int chapterNum = (int)(GameRunBootstrapper.Instance?.Run?.CurrentChapter ?? 0);
        int seed       = ChapterSeed(_masterSeed, chapterNum); // 챕터별 결정적 시드
        _chapterSeed   = seed;                                 // 세이브로 넘겨 이어하기에서 같은 시드로 복원
        _rng           = new System.Random(seed);
        _sequencer     = new RunSequencer(_pool, _resolvedStructure, seed, _bossThresholdOverride)
        {
            MidBossPlanned = MidBossPlannedNow(),
        };
        _runPlan       = _sequencer.BuildPlan();
        DumpRunPlan(seed);

        _heading = (int)DoorEdge.North;

        var startEntry = FindStartEntry();
        if (startEntry == null)
        {
            Debug.LogError("[RunFlow] 다음 챕터 시작 방 없음");
            return;
        }

        _chapterCombatIntroShown  = false;
        await EnterRoomAsync(new DoorPlan { kind = RoomPlanKind.Normal, entry = startEntry }, DoorEdge.North, ct);
        Debug.Log($"[RunFlow] 챕터 {chapterNum} 진행 시작 — pool={key}");
    }

    // ── Private ─────────────────────────────────────

    /// <summary>챕터별 시퀀서 시드. Ch1은 마스터 시드 그대로, Ch2+는 마스터 시드에서 결정적으로 파생.
    /// 진행(StartNextChapterAsync)과 이어하기 폴백이 같은 공식을 쓰도록 한 곳에 둔다.</summary>
    private static int ChapterSeed(int masterSeed, int chapterNum)
        => chapterNum <= 1 ? masterSeed : RunSequencer.Combine(masterSeed, 7000 + chapterNum);

    /// <summary>이 챕터에 정예 보스가 예정됐나(10-12 번갈이) — 런 시드 + 런 안 챕터 순번(= 마친 챕터 수). 둘 다 RunStats라 세이브에 실린다.
    /// 챕터 번호가 아니라 순번이라 리치 추방 · 심연 루프로 Ch1에 돌아가도 번갈이가 이어진다.
    /// 마스터 시드는 챕터 씬마다 새로 뽑혀 쓰면 안 된다(10-14 5회차 — Ch1 · Ch2 연속 없음). 세션이 없을 때(디버그 패널)만 마스터 시드.</summary>
    private bool MidBossPlannedNow()
    {
        var stats   = GameRunBootstrapper.Instance?.Run?.RunStats;
        int seed    = stats != null ? stats.MidBossSeed : _masterSeed;
        int ordinal = stats?.ChapterEndCount ?? 0;
        bool planned = RunSequencer.MidBossScheduled(seed, ordinal);
        Debug.Log($"[RunFlow] 정예 보스 번갈이 — 런 시드 {seed} · 챕터 순번 {ordinal} → {(planned ? "예정" : "없음")}");
        return planned;
    }

    /// <summary>런 구조(IRunStructure)를 해석한다. 우선순위: 인스펙터 SO(명시 오버라이드)
    /// → CSV 정본(RUN_STRUCTURE, 서버 CDN) → SO 오프라인 폴백(Addressables) → null(전 방 Normal 안전동작).
    /// 실패해도 진행은 막지 않음 — null이면 RunSequencer가 전 방 Normal로 동작(구조만 비활성).</summary>
    private async UniTask EnsureStructureConfigAsync()
    {
        var chapter = GameRunBootstrapper.Instance?.Run?.CurrentChapter ?? ChapterId.Chapter1;

        // 0순위: 인스펙터 직접 배선(개발자 명시 오버라이드).
        if (_structureConfig != null)
        {
            _resolvedStructure = _structureConfig;
            LogResolvedStructure("Inspector-SO", chapter);
            return;
        }

        // 1순위: CSV 정본 — RUN_STRUCTURE(CDN). 챕터는 현재 런 세션에서 해석.
        _resolvedStructure = Managers.RunStructureData?.Get(chapter);
        if (_resolvedStructure != null)
        {
            LogResolvedStructure("CSV", chapter);
            return;
        }

        // 2순위: SO 오프라인 폴백 — Addressables(챕터별 키 → 공유 기본 키).
        string key = !string.IsNullOrEmpty(_resolvedStructureKey) ? _resolvedStructureKey : _structureConfigKey;
        if (!string.IsNullOrEmpty(key))
            _resolvedStructure = await Managers.AddressableManager.TryLoadAssetAsync<RunStructureConfig>(key);

        if (_resolvedStructure == null && !string.IsNullOrEmpty(_structureConfigKey) && key != _structureConfigKey)
        {
            Debug.Log($"[RunFlow] 챕터 구조 '{key}' 없음 — 공유 기본 '{_structureConfigKey}' 폴백.");
            _resolvedStructure = await Managers.AddressableManager.TryLoadAssetAsync<RunStructureConfig>(_structureConfigKey);
        }

        if (_resolvedStructure == null)
            Debug.LogWarning($"[RunFlow] 런 구조 로드 실패: {key} — 전 방 Normal로 진행(구조 비활성).");
        else
            LogResolvedStructure($"Addressable-SO({key})", chapter);
    }

    // 해석된 런 구조의 실제 수치를 한 줄로 출력 — CSV/SO 어느 소스가 들어갔는지 확인용.
    // RUN_STRUCTURE CDN 업로드 여부에 따라 소스가 갈리므로 진단 가치가 남아 있어 유지한다.
    // 릴리즈 빌드에서는 Conditional이 호출문과 본문(StringBuilder 조립 포함)을 전부 제거한다.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void LogResolvedStructure(string source, ChapterId chapter)
    {
        var s = _resolvedStructure;
        if (s == null) return;
        var ms = new System.Text.StringBuilder();
        for (int v = 1; v <= s.BossThreshold; v++)
        {
            var k = s.GetMilestoneKind(v);
            if (k.HasValue) ms.Append($"{v}:{k.Value} ");
        }
        RFLog.D($"[RunStructure검증] {chapter} 소스={source} boss@{s.BossThreshold} " +
                  $"shop{s.ShopChance:0.##}/{s.ShopMaxPerChapter} event{s.EventChance:0.##}/{s.EventMaxPerChapter} elite{s.EliteChance:0.##} " +
                  $"diff[0→{s.DifficultyAt(0):0.##} / {s.BossThreshold}→{s.DifficultyAt(s.BossThreshold):0.##}] ms{{{ms.ToString().Trim()}}}");
    }

    private ZonePoolEntry FindStartEntry()
    {
        if (!string.IsNullOrEmpty(_startPoolKey))
        {
            var byKey = _pool.Find(p => string.Equals(p.pool_key, _startPoolKey, StringComparison.OrdinalIgnoreCase));
            if (byKey != null) return byKey;
        }
        return _pool.Find(p => string.Equals(p.category, "Normal", StringComparison.OrdinalIgnoreCase)) ?? _pool[0];
    }

    private async UniTask EnterRoomAsync(DoorPlan plan, DoorEdge fromEdge, CancellationToken ct, int forcedMirror = -1)
    {
        var grb = GameRunBootstrapper.Instance;
        if (grb == null || plan.entry == null) return;

        // 출구 보류는 방 단위 — 새 방으로 넘어오면 버린다. 이전 방 보상은 방 전환 정리(RoomScopedDrop)로
        // 뒤늦게 사라지는데, 그때 오는 해제가 새 방 출구를 열지 않게 주인을 먼저 비운다.
        _exitHoldOwner = null;
        _heldExits     = null;

        // 게이트 포탈 VFX 참조 — 부트스트래퍼 직렬화 참조만 사용. null이면 포탈 없음(석문이 시각 담당).
        // (Addressable 폴백 제거 — 문짝에 안 맞는 대형 스킬 VFX가 되살아나는 문제)
        if (!_gatePortalTried)
        {
            _gatePortalTried = true;
            _gatePortalPrefab = grb.GatePortalPrefab;
        }

        // 방 종류를 런 세션에 알린다 — 클리어 보상(RoomRewardTable)이 이 값으로 갈린다.
        // 방 빌드보다 먼저 세팅해야 RoomClearGate가 붙는 시점(AttachRoomClearController)에 이미 유효하다.
        // 이어하기 재생성은 특수방 방문으로 세지 않는다 — ResumeAsync가 RestoreAltarProgress로
        // 저장된 SpecialRoomVisits(그 방문이 이미 포함된 값)를 되돌려놓기 때문에 여기서 또 올리면 이중 계상된다.
        grb.Run?.SetCurrentRoomKind(plan.kind, countSpecialVisit: !_resuming, danger: plan.danger, runeFocus: plan.runeFocus);   // 10-29 F4 위험한 문 · 11-02 Q10 문에 걸린 속성

        var dir = WipeDir(fromEdge);
        _heading = (int)fromEdge; // 탄 출구의 절대 방향 = 새 진행 방향 → 다음 방을 이만큼 회전

        // 보스방은 직전 방의 회전이 어떻게 들어갔든 항상 정면(회전 0)으로 입장한다.
        // _heading은 방 빌드 회전(BuildProcRoomAsync)과 카메라 heading 스냅(MovePlayer→SetHeadingImmediate) 둘 다의 소스라,
        // 여기서 0(North=정면)으로 강제하면 방·카메라·이동 입력 기준이 모두 정면으로 일치한다.
        // (카메라가 heading 0으로 스냅되면 PlayerController가 불연속 스냅을 감지해 이동 기준도 정면으로 재정렬한다.)
        if (plan.kind == RoomPlanKind.Boss) _heading = (int)DoorEdge.North;

        float tStart = Time.realtimeSinceStartup;   // 입장 단계 기록(전투방 한 줄 로그) — 방 체류 압축 실측용
        await ScreenFade.CoverAsync(dir, KindColor(plan.kind), _coverDuration, _coverCurve, ct); // 짧게 덮어 텔레포트 가림
        float tCovered = Time.realtimeSinceStartup;

        var prevRoom = _current?.roomGO; // 새 방 준비까지 이전 방 유지 → 플레이어 발판 보존(추락 방지)

        // 리프프로그 앵커: 이전 방과 겹치지 않게 z를 번갈아 배치 (최대 2개 방만 잠깐 공존)
        var roomAnchor = _baseAnchor + new Vector3(0f, 0f, (_anchorToggle++ % 2) * 300f);

        // 미러: 이어하기는 저장값 강제, 신규는 방별 자식 시드로 결정적 산출
        int mirrorRoll = forcedMirror >= 0
            ? forcedMirror
            : (new System.Random(RunSequencer.Combine(_masterSeed ^ 0x1357, _sequencer.VisitCount)).Next(2));
        bool mirror = mirrorRoll == 1;
        // 방 빌드 RNG — 같은 (마스터 시드, visitCount)면 스포너 플랜까지 동일(이어하기 시 방 완전 재현)
        var roomRng = new System.Random(RunSequencer.Combine(_masterSeed, _sequencer.VisitCount));
        // 외형 RNG — 블록 배리언트·장식 회전용. roomRng와 스트림을 분리한 이유:
        // roomRng는 스포너 플랜 다음에 상점/재련소 구성 롤에도 쓰인다. 외형 뽑기를 같은 스트림에서
        // 소비하면 그 뒤 롤이 전부 밀려 기존 세이브의 상점 구성이 달라진다. 별도 시드로 격리한다.
        var visualRng = new System.Random(RunSequencer.Combine(_masterSeed ^ 0x5EED, _sequencer.VisitCount));
        var result  = await grb.BuildProcRoomAsync(plan.entry, roomAnchor, mirror, _heading, ct, roomRng, visualRng); // 블록 숨김 상태로 빌드(디졸브는 여기서)
        if (result == null)
        {
            await ScreenFade.RevealAsync(dir, _revealDuration, _revealCurve, ct);
            return;
        }

        _current = result;
        MovePlayer(result.entryPos);
        float tBuilt = Time.realtimeSinceStartup;
        // 12-03 방 종류별 곡 — 화면이 덮인 지금 넘긴다(같은 곡이면 그대로 이어진다). 보스 곡은 보스방 전투 시작(BossRoomController)이 튼다.
        Managers.Sound?.CrossfadeBgmAsync(RoomBgmKey((int)grb.ResolveCurrentChapter(), plan.kind, result.roomGO), RoomBgmFade).Forget();

        // 빠른 입장(10-01 f5 판단 — 방 체류 압축): 챕터 첫 전투방만 부감 팬 · 석문 낙하로 방 모양을 보여 주고,
        // 그 뒤 일반 · 정예 전투방은 화면이 드러나는 즉시(안개 베일이 걷히는 동안) 문을 닫고 웨이브를 연다.
        // 디졸브는 기다리지 않는다 — 바닥 콜라이더는 디졸브 시작 때 이미 켜지고, 몬스터는 베일 속에서 나타난다.
        bool quickEntry = _chapterCombatIntroShown
                          && plan.kind != RoomPlanKind.Boss
                          && !(_resuming && _resumedRoomCleared)
                          && result.roomGO != null && result.roomGO.GetComponent<RoomWaveController>() != null;
        // 석문은 화면이 덮여 있는 지금 닫힌 채로 세운다 — 드러난 뒤에 세우면 순간 등장한다(순간 등장 금지 규약).
        if (quickEntry) SealRoom(SealDoorEntry.Closed);

        // 방 진입 연출(디졸브·리빌·대사·봉인) 동안 입력 잠금 — 봉인이 리빌/대사 뒤에 서므로,
        // 그 전에 플레이어가 출구로 달려나가면 뒤에서 석문이 떨어져 통로에 갇히는 문제를 막는다.
        // 봉인 완료 후 해제한다(SetPlayerInput(true)). 취소 경로들에서도 반드시 해제.
        SetPlayerInput(false);

        // [서약] 방 진입 통보
        GameRunBootstrapper.Instance?.Run?.CovenantHandler?.OnRoomEnter();
        // [아이템 효과] 방 진입 통보 — 성검 · 낫 방 시작 생성 · 방 보호막 · 강타 첫 타 · 보스 조건 · 증강 방 리셋(10-24 — 05-26 뒤로 안 불렸다)
        GameRunBootstrapper.Instance?.Run?.NotifyItemRoomEnter(plan.kind == RoomPlanKind.Boss);
        // 이동 완료 후 이전 방 디스폰 — 자식 배치 파괴로 단발 Destroy 스파이크를 분산(플레이어는 이미 신규 방).
        if (prevRoom != null)
        {
            DestroyRoomStaggeredAsync(prevRoom, ct).Forget();
        }
        else
        {
            // 첫 절차 방 진입: 허브 대기방(BlockMap_zone_0_)이 원점에 잔존하면 보스룸 등과 겹친다 → 정리.
            var waitingRoom = grb.ConsumeWaitingRoomMap();
            if (waitingRoom != null) DestroyRoomStaggeredAsync(waitingRoom, ct).Forget();
        }

        // 디졸브 먼저 시작 → 약간 지연 → 화면 복귀(디졸브 진행 중 진입) → 완료 대기. 첫 방 포함 모든 절차 방에 적용.
        // 파도는 <b>진입 지점 기준 방사형</b> — 구석부터 격자가 조립되는 것처럼 보이던 대각선 스윕을 대체한다.
        var dissolve = result.blocks != null
            ? new DissolveEntrance(result.entryPos).PlayAsync(result.blocks, default, ct)
            : UniTask.CompletedTask;

        // 안개 베일 — 화면 복귀 후에도 남은 조립 구간을 덮는다. 안개 '색'은 챕터 라이팅 것을 그대로 쓴다.
        // ⚠️ <b>절대 await 하지 않는다.</b> 이 뒤로 입력 잠금 해제(SetPlayerInput(true))까지 이어지므로
        //    기다리면 베일 시간만큼 플레이어가 문 앞에서 못 움직인다. 순수 연출이라 배경에서 흘려보낸다.
        //    (ct에 묶여 있고 finally에서 안개를 원복하므로 방 전환이 끊겨도 정리는 보장된다.)
        // 보스방은 아레나가 연출 스위치를 가진다 — 커스텀 아레나엔 가릴 조립이 없어 베일을 끌 수 있다.
        var bossRoom = plan.kind == RoomPlanKind.Boss && result.roomGO != null
            ? result.roomGO.GetComponentInChildren<BossRoomController>(true)
            : null;
        if (bossRoom == null || !bossRoom.SuppressEntryFogVeil)
            EntranceFogVeil.PlayAsync(FogVeilClearSeconds, ct).Forget();

        if (_revealDelay > 0f)
            await UniTask.Delay(TimeSpan.FromSeconds(_revealDelay), ignoreTimeScale: true, cancellationToken: ct);
        await ScreenFade.RevealAsync(dir, _revealDuration, _revealCurve, ct);
        float tRevealed = Time.realtimeSinceStartup;
        if (quickEntry) dissolve.Forget();
        else            await dissolve;
        float tDissolved = Time.realtimeSinceStartup;

        // 전환 중 컨트롤러 파괴/취소(플레이 종료 등) 가드 — 이후 transform 접근 시 MissingReferenceException 방지
        if (this == null || ct.IsCancellationRequested) { SetPlayerInput(true); return; }

        // 방 입장 대사 이벤트 — 보스룸 등 특정 방 진입 시 챕터별/방문변형 대사 재생.
        await PlayRoomEntryDialogueAsync(plan.kind, bossRoom != null && bossRoom.EntryDialogueAsBark, ct);
        if (this == null || ct.IsCancellationRequested) { SetPlayerInput(true); return; }
        float tDialogue = Time.realtimeSinceStartup;
        RoomRevealed?.Invoke(result.roomGO);
        // 10-29 quickEntry면 SealRoom(문틀 등록)이 위 모으기(목록 비움)보다 먼저라 출구 · 입구 잠금 문틀이 빠졌다(챕터 둘째 전투방부터) — 다시 보탠다
        ReAddGateFramesToFader();

        _lastPlan    = plan;
        _lastEdge    = fromEdge;
        _lastMirror  = mirrorRoll;
        _hasLastPlan = true;

        // 새 방 진입 → 방 스코프 상태 리셋. (이어하기 재생성 중에는 복원값을 덮지 않는다)
        if (!_resuming)
        {
            _currentRoomCleared = false;
            _currentRoomRewardPending = false;
            var s = GameRunBootstrapper.Instance?.Run;
            if (s != null) s.CrucibleRollIndex = 0;   // 방마다 시드가 다르므로 롤 카운터도 새로
        }

        // 방 입장 저장(10-10 Hades식) — 방마다 여기서 저장하고 잠금을 푼다. 전투방에서 피해를 받기 전에 끄면 이 방 입구로 돌아온다.
        // 자리가 중요하다: 방 단위 초기화 <b>뒤</b>(앞 방의 cleared가 안 실리게), 클리어 처리 <b>앞</b>(출구를 굴리기 전 상태 —
        // 비전투 방은 곧바로 클리어되어 출구를 굴리므로, 그 뒤에 저장하면 이어하기에서 한 번 더 굴린다).
        // 죽으면 세이브는 런 종료 경로(ClearLocalRun)가 지운다. 이어하기 재생성 중에는 생략.
        if (!_resuming)
        {
            SaveRunState(plan, fromEdge, mirrorRoll);
            Debug.Log("[RunFlow] 방 입장 저장");
        }

        // 이어하기 + '저장 당시 이미 클리어된 방'이면 몬스터를 다시 스폰하지 않고 출구만 연다.
        // (이게 없으면 보상은 챙긴 채 몹이 부활해 중복 파밍이 된다.)
        bool restoreCleared = _resuming && _resumedRoomCleared;
        _resumedRoomCleared = false;   // 1회성 — 다음 방으로 새어나가지 않게

        // 저장 당시 스폰돼 있던 '미수령' 보상만 복원 대상. 이미 받은 보상은 pending=false로 저장돼 걸러진다.
        bool restoreReward = restoreCleared && _resumedRewardPending;
        _resumedRewardPending = false;   // 1회성

        // 출구 문 봉인 + 입구 잠금. entry로 석문 등장 방식을 고른다.
        void SealRoom(SealDoorEntry entry)
        {
            CreateSealedGates(entry);
            if (result.hasEntrance) LockEntrance(result.entrance);
        }
        // 봉인 없이 출구만 세운다(잠그지 않음) — 비전투 방(상점/재련소)은 자유 통행.
        void OpenGatesOnly() { CreateGatesUnsealed(); }

        // 실제 전투가 있는 방인가 = 스포너로 RoomWaveController가 붙은 방.
        // 봉인의 목적은 '전투 중 도주 차단'이므로, 이 여부가 봉인 여부를 결정한다.
        //   - 전투방(Normal/Elite/PreBoss/Boss, Event 전투 챌린지): 봉인 → 클리어까지 가둠
        //   - 비전투방(Shop/Crucible, 비전투 Event): 봉인 안 함 → 즉시 봉인·해제하던 깜빡임 제거
        // (방 종류 무관하게 무조건 봉인 → 상점·보스에서도 강제 작동하던 문제 해소)
        bool hasCombat = result.roomGO != null
                         && result.roomGO.GetComponent<RoomWaveController>() != null;
        // 보스방은 procgen 봉인 석문(입구 잠금·출구 게이트)·부감 팬·낙하/슬램 연출을 일절 하지 않는다.
        // 경계(전투 중 이탈 차단)와 출구는 커스텀 아레나 프리팹이 소유하기 때문 — 아래 isBossRoom 분기 참조.
        bool isBossRoom  = plan.kind == RoomPlanKind.Boss;
        bool freshCombat = !restoreCleared && hasCombat && !isBossRoom;

        if (isBossRoom)
        {
            // 보스방: procgen 봉인 석문을 입구·출구 어디에도 만들지 않는다(오브젝트·연출 모두 없음).
            //   · 전투 중 이탈 차단(경계)은 커스텀 아레나 프리팹(BossRoomController의 barrier/introWalls)이 소유.
            //   · 출구는 보스 처치 후 BossExitPath→ChapterGate가 담당 — RollExits가 Phase.Done이라
            //     RevealGates가 애초에 호출되지 않으므로 여기서 게이트를 세워도 영영 공개되지 않는다(순수 사장).
            // 입구 석문 슬램·출구 석문 낙하가 보스 등장 연출을 깨던 문제 제거.
            ClearGates();   // 이전 방 게이트 잔재만 정리 — 새 게이트는 만들지 않는다
        }
        else if (freshCombat && !quickEntry)
        {
            _chapterCombatIntroShown = true;
            // 신규 전투방(챕터 첫 전투방): 석문이 떨어져 닫히는 한 박자 뒤에 몬스터가 나온다.
            // (몬스터 Activate는 이 await 뒤 웨이브 분기에서 실행 → 연출 종료 전까지 스폰 안 됨)
            // 11-02 사용자 「모든 방 진입 때 천장을 보여주고 돌아오는 연출 폐기 → 적당히 짧은 연출 하나로」 — 상공 48 m 부감(2.6초)을 걷었다.
            // 카메라는 플레이어에 머물고, 흔들림 · 소리는 대표 문 하나(약 1초).
            //
            // 게이트(통과 차단 콜라이더)는 연출 <b>전</b>에 세운다 — 석문이 떨어지기 전에 통로로 나간 플레이어가
            // 뒤에서 떨어진 석문에 통로에 갇히지 않게. 낙하 <b>연출</b>만 한 박자 미룬다.
            SealRoom(SealDoorEntry.Parked);
            await UniTask.Delay(TimeSpan.FromSeconds(RoomSealLead), ignoreTimeScale: true, cancellationToken: ct);
            PlaySealDoorDrops();
            await UniTask.Delay(TimeSpan.FromSeconds(RoomSealHold), ignoreTimeScale: true, cancellationToken: ct);
            if (this == null || ct.IsCancellationRequested) { SetPlayerInput(true); return; }
        }
        else if (hasCombat)
        {
            // 빠른 입장 전투방(위에서 화면이 덮인 동안 이미 봉인) · 이어하기 클리어 전(재생성) 전투방 — 연출 없이 닫힌 상태로 봉인
            // (보스방은 위 분기에서 처리)
            if (!quickEntry) SealRoom(SealDoorEntry.Closed);
        }
        else
        {
            OpenGatesOnly();     // 비전투방 — 문은 세우되 봉인하지 않는다
        }

        if (hasCombat)
        {
            float tReady = Time.realtimeSinceStartup;
            Debug.Log($"[RunFlow] 입장 단계(초) — 덮기 {tCovered - tStart:0.00} · 짓기 {tBuilt - tCovered:0.00} · 드러내기 {tRevealed - tBuilt:0.00} · " +
                      $"디졸브 대기 {tDissolved - tRevealed:0.00} · 대사 {tDialogue - tDissolved:0.00} · 부감·봉인 {tReady - tDialogue:0.00} · " +
                      (quickEntry ? "빠른 입장" : "방 모양 보여 주기"));
        }

        // 봉인/게이트가 서고 나서야 조작 복원 — 리빌·대사 창 동안 출구로 못 나가게 잠갔던 것을 푼다.
        SetPlayerInput(true);

        // 보스방은 하데스식 — 이어하기에서도 항상 보스 전투를 다시 시작한다.
        // restoreCleared 단축 경로를 타면 NotifyBossRoomCleared가 즉시 발행돼
        // 보스 트리거 없이 포탈·벽 제거가 먼저 실행되므로 제외한다.
        if (restoreCleared && !isBossRoom)
        {
            if (result.roomGO != null && result.roomGO.TryGetComponent<RoomWaveController>(out var clearedWave))
            {
                clearedWave.enabled = false;   // Activate() 미호출 + 비활성 → 몬스터 스폰 없음

                // 클리어는 했지만 [F]로 안 받은 보상이 있었으면 그 보상만 다시 세운다.
                // 연료(원석/강화재료)는 클리어 시점에 이미 은행에 들어가 저장됐으므로 재지급하지 않는다.
                // 후보 굴림은 방 시드로 고정 — 재접속을 반복해도 같은 3지선다가 나와 save-scum이 막힌다.
                if (restoreReward)
                    clearedWave.SpawnPendingClearReward(result.roomGO.transform.position, CurrentRewardSeed ?? 0);
            }
            // 끝낸 이벤트방 — 상호작용 · 놀이 컴포넌트를 걷는다(10-29 B3). 남겨 두면 이어하기로 돌아와 같은 보상을 또 받았다
            // (도박 상자 자동 개봉 · 신탁 · 제단 · 창고). 걷으면 세운 글자 · 상자도 함께 사라지고, 놀이는 시작하지 않는다.
            if (result.roomGO != null)
                foreach (var done in result.roomGO.GetComponents<IInteractionChallenge>())
                    if (done is MonoBehaviour mb) { mb.enabled = false; Destroy(mb); }
            _currentWave = null;
            // 정상 클리어 경로를 그대로 탄다: 저장은 _resuming 가드로 무시되고,
            // RollExits는 롤 '전' 상태로 저장돼 있었으므로 같은 시드로 동일 출구가 재현된다.
            HandleRoomCleared();
        }
        // 디졸브 후 클리어 알림 구독 → 출구 게이트 공개. 전투 없는 방(스포너 0)은 즉시 공개.
        else if (result.roomGO != null && result.roomGO.TryGetComponent<RoomWaveController>(out _currentWave))
        {
            _currentWave.OnRoomCleared += HandleRoomCleared;
            _currentWave.Activate();
        }
        else
        {
            _currentWave = null;
            // 비전투 방: 상호작용 챌린지(도박 등)가 있으면 해결(OnResolved)까지 클리어 지연, 없으면 즉시 공개.
            var challenge = result.roomGO != null ? result.roomGO.GetComponent<IInteractionChallenge>() : null;
            if (challenge != null)
            {
                System.Action onResolved = null;
                onResolved = () => { challenge.OnResolved -= onResolved; HandleRoomCleared(); };
                challenge.OnResolved += onResolved;
            }
            else
            {
                HandleRoomCleared();
            }
        }
    }

    /// <summary>
    /// 방 도중 저장(방 클리어 · 보상 · 서약 · 상점 · 재련소 · 게임 종료) — 10-10 Hades식으로 되살렸다.
    /// 쓰지 않는 때:
    ///  · 잠금 중(피해를 받은 뒤) — 잠금이 남아야 끄면 사망 정산이 된다. 게임 종료(app-quit) 저장이 잠금을 덮으면 구멍이 다시 열린다.
    ///  · 클리어 전 방 — 전투 도중 상태를 쓰면 이어하기에서 몬스터가 되살아나 처치 드랍을 다시 줍는다. 입장 저장이 정본이다.
    ///  · 보스방 — 클리어 뒤 저장하면 이어하기가 보스전을 다시 열어(보스방은 늘 다시 싸운다) 정수를 또 얻는다. 보스 뒤는 SaveChapterAdvance.
    /// </summary>
    public void SaveNow(string reason)
    {
        if (!_resuming && !_hasLastPlan) { SaveWaitingRoomIfChapterStart(reason); return; }
        if (_resuming || !_hasLastPlan || _combatLocked || !_currentRoomCleared || _lastPlan.kind == RoomPlanKind.Boss) return;
        SaveRunState(_lastPlan, _lastEdge, _lastMirror);
        Debug.Log($"[RunFlow] 자동저장 — {reason}");
    }

    /// <summary>
    /// 대기방(방 정보 없음)에서의 저장(10-11) — 지금 세이브가 「다음 챕터 대기방부터」(보스 뒤 저장)면 지금 상태로 다시 쓴다.
    /// 대기방 서약 제단에서 고른 뒤 끄면 보스 뒤 저장으로 돌아가 다시 고를 수 있었다(세이브 남은 구멍). 첫 챕터 대기방은 런 세이브가 없어 해당 없음.
    /// </summary>
    private void SaveWaitingRoomIfChapterStart(string reason)
    {
        var pm   = RunProgressManager.Instance;
        var prev = pm != null ? pm.LoadLocalRun(pm.ActiveSlotIndex) : null;
        if (prev == null || !prev.chapterStartPending || prev.combatLocked) return;
        bool altarUsed = GameRunBootstrapper.Instance?.Run?.WaitingAltarUsed ?? false;
        SaveRunState(default, DoorEdge.North, 0, chapterStart: true, altarUsed: altarUsed);
        Debug.Log($"[RunFlow] 대기방 저장(다음 챕터 대기방부터{(altarUsed ? " · 제단 씀" : "")}) — {reason}");
    }

    /// <summary>
    /// 플레이어가 실제로 피해를 받았다(PlayerController) — 다음 저장 전까지 잠근다(10-10 Hades식).
    /// 잠긴 채 끄면(강제 종료 · 사망 연출 중 종료 포함) 이어하기에서 그 런을 사망으로 정산한다. 방마다 첫 피해에 한 번만 쓴다.
    /// </summary>
    public void NotifyPlayerDamaged()
    {
        if (_combatLocked || _resuming || !_hasLastPlan) return;
        var session = GameRunBootstrapper.Instance?.Run;
        if (session == null || !session.IsRunning) return;
        _combatLocked = true;
        RunProgressManager.Instance?.SetCombatLock(true);
        Debug.Log("[RunFlow] 피해 — 이어하기 잠금(전투가 끝나기 전에 끄면 사망 정산)");
    }

    /// <summary>
    /// 보스 클리어 뒤 저장(10-10 · D4) — 보상을 받고 다음 챕터로 넘어가는 순간. 이어하면 다음 챕터 대기방부터 연다.
    /// GameRunBootstrapper.AdvanceChapter가 챕터를 올린 뒤(정수 조각까지 주운 뒤) 부른다.
    /// </summary>
    public void SaveChapterAdvance()
    {
        if (_resuming || !_hasLastPlan) return;
        SaveRunState(_lastPlan, _lastEdge, _lastMirror, chapterStart: true);
        Debug.Log("[RunFlow] 보스 클리어 저장 — 이어하면 다음 챕터 대기방부터");
    }

    /// <summary>전투가 끝났다 — 잠금을 푼다. 보스방은 저장하지 않으므로 세이브의 표시만 내린다(이어하면 입장 저장으로 돌아가 보스를 다시 잡는다).</summary>
    private void UnlockCombat()
    {
        if (!_combatLocked) return;
        _combatLocked = false;
        RunProgressManager.Instance?.SetCombatLock(false);
    }

    /// <summary>클리어 보상 오브젝트가 방에 세워졌다(아직 미수령). RoomClearGate가 호출.
    /// 여기서 한 번 더 저장해야 "클리어 저장(보상 스폰 전) → 종료"에서 보상이 사라지지 않는다.</summary>
    public void NotifyClearRewardSpawned()
    {
        if (_currentRoomRewardPending) return;
        _currentRoomRewardPending = true;
        SaveNow("clear-reward-pending");   // 복원 중(_resuming)이면 내부에서 무시
    }

    /// <summary>클리어 보상을 실제로 받았다. ClearRewardTrigger가 지급 확정 직후 호출(저장은 호출측이 이어서 수행).
    /// 이 플래그가 내려가야 이어하기에서 같은 보상을 다시 주지 않는다(이중지급 차단).</summary>
    public void NotifyClearRewardClaimed() => _currentRoomRewardPending = false;

    /// <summary>
    /// 이 방에 클리어 보상이 굴려졌다 — 그 보상을 받을 때까지 출구 공개를 미룬다. RoomClearGate가 굴림 직후 호출.
    /// ⚠️ 클리어 통지(OnRoomCleared · OnResolved)보다 <b>먼저</b> 불려야 한다 — 호출부는 전부 Activate → 통지 순서다.
    /// </summary>
    public void HoldExitsForReward(RoomClearGate owner) => _exitHoldOwner = owner;

    /// <summary>지금 이 게이트의 보상 때문에 출구가 실제로 닫혀 있는가 — 「보상을 받으면 길이 열린다」 안내 조건.</summary>
    public bool IsExitHeldBy(RoomClearGate owner) => _heldExits != null && ReferenceEquals(_exitHoldOwner, owner);

    /// <summary>
    /// 보상 오브젝트가 사라졌다(수령 · 넘기기 · 지급 실패) — 미뤄 둔 출구를 공개한다.
    /// 주인이 다르면 무시한다(이전 방 보상의 뒤늦은 해제).
    /// </summary>
    public void ReleaseExitsForReward(RoomClearGate owner)
    {
        if (!ReferenceEquals(_exitHoldOwner, owner)) return;
        _exitHoldOwner = null;
        if (_heldExits == null) return;   // 아직 클리어 통지 전 — HandleRoomCleared가 곧바로 공개한다

        var exits = _heldExits;
        _heldExits = null;
        Debug.Log("[RunFlow] 클리어 보상 수령 — 출구 공개");
        RevealGates(exits);
    }

    /// <summary>방 입장 대사 이벤트. 현재는 보스룸만 — 챕터별 BossRoom_Ch{N}_Enter를 방문변형(첫/반복)으로 재생.</summary>
    /// <param name="asBark">true면 대사창 대신 자막으로 — 입력을 막지 않고 걸으면서 듣는다(보스방 공용 연출 스위치).</param>
    private async UniTask PlayRoomEntryDialogueAsync(RoomPlanKind kind, bool asBark, CancellationToken ct)
    {
        if (kind != RoomPlanKind.Boss) return;

        var dlg = Managers.DialogueData;
        if (dlg == null) return;
        if (!dlg.IsInitialized) await dlg.InitializeAsync();

        var chapter = GameRunBootstrapper.Instance?.Run?.CurrentChapter ?? ChapterId.Chapter1;
        var lines = dlg.GetVisitLines($"BossRoom_Ch{(int)chapter}_Enter");
        if (lines == null || lines.Length == 0) return;

        if (asBark)
        {
            var loadingOverlay = UI_SceneLoading.Instance;
            if (loadingOverlay != null) await loadingOverlay.HideAsync();
            foreach (var line in lines)
            {
                if (line == null || string.IsNullOrEmpty(line.text)) continue;
                bool narration = line.speaker == DialogueSpeaker.Merlin || line.speaker == DialogueSpeaker.Shadow;
                RelicFairy.UI.UI_BossBark.Show(line.text,
                    narration ? RelicFairy.UI.BossBarkType.MerlinNarration : RelicFairy.UI.BossBarkType.Bark,
                    line.speaker);
            }
            return;
        }

        // 선택/편집 UI가 열려있으면 닫힐 때까지 대기 후 대사.
        await Managers.UI.WaitUntilNoBlockingPopupAsync();

        // 씬 로딩 오버레이를 먼저 내린다. 보스방 이어하기는 이 대사가 방 빌드 체인 안에서 await되고,
        // 오버레이는 그 체인이 끝난 뒤(GameRunBootstrapper의 NotifySceneReady)에야 내려간다 —
        // 즉 대사창이 오버레이 뒤에 가려진 채 클릭을 기다려 "로딩 100%에서 멈춘" 것처럼 보였다.
        // (UI_DialoguePopup은 원시 Input으로 넘기므로 오버레이의 레이캐스트 차단도 안 먹혔다.)
        // 이미 내려가 있으면 HideAsync가 즉시 반환하므로 일반 방 진입엔 영향 없다.
        var loading = UI_SceneLoading.Instance;
        if (loading != null) await loading.HideAsync();

        var popup = await Managers.UI.ShowPopupUIAndGetAsync<UI_DialoguePopup>();
        if (popup == null) return;
        try { await popup.ShowAsync(lines); }
        catch (System.OperationCanceledException) { }
    }

    /// <summary>현재 런 전체 상태를 로컬에 직렬화한다(방 입장 · 클리어 뒤 · 보스 클리어 뒤). 새로 쓰므로 잠금은 풀린 채다.</summary>
    private void SaveRunState(DoorPlan plan, DoorEdge fromEdge, int mirror, bool chapterStart = false, bool altarUsed = false)
    {
        var pm      = RunProgressManager.Instance;
        var session = GameRunBootstrapper.Instance?.Run;
        // 대기방 저장(chapterStart)은 시퀀서가 아직 없다 — 절차 칸은 0으로 둔다(다음 챕터 대기방 이어하기는 절차 칸을 쓰지 않는다).
        if (pm == null || session == null || !session.IsRunning || (_sequencer == null && !chapterStart)) return;

        var cooldowns = new List<CooldownKV>();
        if (_sequencer != null)
            foreach (var kv in _sequencer.Cooldowns)
                cooldowns.Add(new CooldownKV { key = kv.Key, turns = kv.Value });

        var meta = new RunMetaSnapshot
        {
            masterSeed         = _masterSeed,
            chapterSeed        = _chapterSeed,
            visitCount         = _sequencer?.VisitCount ?? 0,
            bossProgress       = _sequencer?.BossProgress ?? 0,
            hasBossProgress    = true,
            seqPhase           = _sequencer?.PhaseInt ?? 0,
            shopUsed           = _sequencer?.ShopUsed ?? 0,
            eventUsed          = _sequencer?.EventUsed ?? 0,
            crucibleUsed       = _sequencer?.CrucibleUsed ?? 0,
            refineryUsed       = _sequencer?.RefineryUsed ?? 0,
            shopMiss           = _sequencer?.ShopMiss ?? 0,
            eventMiss          = _sequencer?.EventMiss ?? 0,
            crucibleMiss       = _sequencer?.CrucibleMiss ?? 0,
            refineryMiss       = _sequencer?.RefineryMiss ?? 0,
            heading            = (int)fromEdge,
            anchorToggle       = _anchorToggle,
            currentRoomPoolKey = plan.entry?.pool_key,
            currentRoomKind    = (int)plan.kind,
            currentRoomMirror  = mirror,
            currentRoomDanger  = plan.danger,   // 10-29 F4 — 이어하기로 돌아와도 위험한 문 방(정예 둘 · Epic)
            currentRoomFocus   = plan.runeFocus,   // 11-02 Q10 — 이어하기로 돌아와도 그 문의 속성 룬
            currentRoomCleared = _currentRoomCleared,
            currentRoomRewardPending = _currentRoomRewardPending,
            crucibleRollIndex  = session.CrucibleRollIndex,
            metaReviveUsed     = session.MetaReviveUsed,
            killCount          = session.KillCount,
            potionUsedThisRun  = session.PotionUsedThisRun,
            specialRoomVisits  = session.SpecialRoomVisits,
            flawlessChapters   = session.FlawlessChapters,
            eliteKillCount     = session.EliteKillCount,
            bossKillCount      = session.BossKillCount,
            shopUseCount       = session.ShopUseCount,
            refineUseCount     = session.RefineUseCount,
            maxEnhanceLevel    = session.MaxEnhanceLevel,
            abyssDepth         = session.AbyssDepth,
            cooldowns          = cooldowns,
            chapterStartPending = chapterStart,
            waitingAltarUsed    = chapterStart && altarUsed,   // 보스 뒤 저장은 늘 false — 다음 챕터 대기방 제단은 새것
        };

        pm.SaveRunLocal(session, meta);
        _combatLocked = false;
        MerlinRuneKeep.CommitClaim(session);   // 11-02 Q32 B4 — 돌려준 룬이 런 세이브에 실렸다 → 맡긴 칸을 비운다
    }

    private void MovePlayer(Vector3 pos)
    {
        // 바인딩된 런 우선(플레이어를 BindPlayer한 세션), 없으면 AppBootstrapper 폴백
        var player = GameRunBootstrapper.Instance?.Run?.Player
                  ?? AppBootstrapper.Instance?.CurrentRun?.Player;
        if (player == null)
        {
            Debug.LogWarning("[RunFlow] MovePlayer: 플레이어 참조 없음 — 이동 불가");
            return;
        }

        // Rigidbody 텔레포트: transform.position만으론 물리 위치/보간이 덮어쓰므로 rb.position 동기화 + 속도 0
        // (FallRecoveryController와 동일 패턴)
        player.transform.position = pos;
        if (player.TryGetComponent<Rigidbody>(out var rb))
        {
            rb.position        = pos;
            rb.linearVelocity  = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
        // 카메라를 새 방의 진행 방향으로 정렬한다.
        //
        // 방은 _heading에 맞춰 90° 단위로 회전해 지어지지만(BuildProcRoomAsync: 입구=뒤, 직진=헤딩),
        // FreeLook의 수평각(m_XAxis)은 이전 값을 그대로 유지한다. 예전엔 SnapToTarget()만 불렀는데
        // 그건 위치만 스냅하고 각도는 건드리지 않아, 출구 방향(N/E/S/W)이 바뀔 때마다
        // "화면 기준 앞쪽"이 방마다 달라졌다.
        // SetHeadingImmediate는 내부에서 PreviousStateIsValid도 꺼주므로 SnapToTarget을 대체한다.
        // 전환 커버로 화면이 가려진 동안 호출되므로 회전이 눈에 띄지 않는다.
        GameCameraController.Instance?.SetHeadingImmediate(_heading * 90f);
        Debug.Log($"[RunFlow] 플레이어 이동 → {pos} (heading={(DoorEdge)_heading})");
    }

    /// <summary>방 진입 연출 동안 플레이어 조작을 잠그거나(false) 푼다(true).
    /// 봉인이 리빌·대사 뒤에 서므로, 그 창에서 출구로 달려나가 통로에 갇히는 것을 막는 컷신 채널.
    /// MovePlayer와 동일하게 바인딩 런 우선 → AppBootstrapper 폴백으로 플레이어를 찾는다.</summary>
    private void SetPlayerInput(bool enabled)
    {
        var player = GameRunBootstrapper.Instance?.Run?.Player
                  ?? AppBootstrapper.Instance?.CurrentRun?.Player;
        player?.SetInputEnabled(enabled);
    }

    /// <summary>이전 방을 바로 끄고, 자식 단위로 몇 프레임에 나눠 파괴해 단발 대량 Destroy 스파이크를 분산한다.
    /// 플레이어는 이미 신규 방으로 이동·이전 방은 화면 밖(리프프로그 앵커)이라 안전하다.</summary>
    private async UniTaskVoid DestroyRoomStaggeredAsync(GameObject room, CancellationToken ct)
    {
        if (room == null) return;

        // 살아있는 몬스터는 방 자식이 아니라 @Pools(DDOL) 밑에 있어 방을 파괴해도 그대로 남는다.
        // → 다음 방까지 따라와 클리어 판정(alive 카운트)과 타겟팅을 오염시키므로 먼저 회수한다.
        RelicFairy.Monster.MonsterBase.DespawnAll();
        // 이전 방의 드랍(골드 코인·클리어 보상·버린 아이템)은 부모가 없어 방 파괴로 안 지워진다.
        // → 다음 방에 흔적으로 떠다니지 않도록 여기서 일괄 정리.
        RoomScopedDrop.ClearAll();
        // 장판(독/빛 등)도 씬 루트 스폰 + 긴 수명이라 방 파괴로 안 지워지고 다음 방 바닥에 남는다.
        GroundFieldBase.DespawnAll();

        // 부수기 전에 먼저 끈다(화면은 아직 덮여 있다). Ch2~4 방은 직속 자식(블록)이 만 개 안팎이라 40개씩 나눠 부수면
        // 에디터에서 1분 넘게 걸렸고, 그사이 다음 방들이 켜진 채 쌓였다 — 다음 방 NavMesh 굽기(장면 전체 수집)가
        // 쌓인 방까지 모아 「짓기」가 방마다 ~1초씩 늘고(Ch3 0.9 → 9.4초), 리프프로그 앵커가 같은 두 방이 겹쳤다(10-02 실측).
        // 꺼진 방은 굽기 · 물리 · 렌더에서 바로 빠진다. 부수기는 그대로 나눠서.
        room.SetActive(false);

        var children = new List<Transform>(room.transform.childCount);
        foreach (Transform c in room.transform) children.Add(c);

        const int PerFrame = 40;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i] != null) Destroy(children[i].gameObject);
            if ((i + 1) % PerFrame == 0)
            {
                try { await UniTask.Yield(ct); }
                catch (OperationCanceledException) { break; } // 취소 시 남은 자식은 아래 Destroy(room)으로 일괄 정리
            }
        }

        if (room != null) Destroy(room); // 부모 파괴로 남은 자식까지 정리
    }

    private void HandleRoomCleared()
    {
        if (_currentWave != null) _currentWave.OnRoomCleared -= HandleRoomCleared;

        // ── S2: 클리어 직후 자동저장 (전투 보상·드랍 획득분 보존) ──
        // ⚠️ 반드시 RollExits() '앞'에서 저장한다. 롤 뒤에 저장하면 시퀀서(shopUsed/eventUsed/쿨다운)가
        //    이미 진행된 상태로 기록되고, 복원 시 RollExits가 한 번 더 돌아 '이중 반영'된다.
        //    롤 전 상태로 저장해두면 복원 때 같은 시드로 다시 굴려 동일한 출구가 재현된다.
        _currentRoomCleared = true;
        UnlockCombat();            // 전투가 끝났다 — 이제 꺼도 사망이 아니다(보스방은 표시만 내리고 저장은 SaveChapterAdvance)
        SaveNow("room-cleared");   // 복원 중(_resuming)이면 내부에서 무시

        var exits = _sequencer.RollExits();
        VerifyAgainstPlan(_sequencer.VisitCount, exits); // 라이브 종류가 일정표와 일치하는지(드리프트) 검증
        if (exits == null || exits.Count == 0)
        {
            Debug.Log("[RunFlow] 출구 없음 — 런 종료(보스 처치 등)");
            return;
        }

        // 클리어 보상이 굴려진 방은 그 보상을 받을 때까지 출구를 열지 않는다 — ReleaseExitsForReward가 이어받는다.
        // 보상이 없는 방(보스 · 상점/재련소/정제소 · 보스 전 통로 · 후보 0 · 방 포기)은 보류가 걸리지 않아 지금처럼 바로 열린다.
        if (_exitHoldOwner != null)
        {
            _heldExits = exits;
            Debug.Log("[RunFlow] 출구 보류 — 클리어 보상 수령 대기");
            return;
        }
        RevealGates(exits);
    }

    /// <summary>산출된 일정표를 한 줄씩 콘솔에 덤프한다 — 레벨디자인 가시성/마일스톤 검증용. 런 시작 1회.</summary>
    private void DumpRunPlan(int seed)
    {
        if (_runPlan == null) return;
        var sb = new System.Text.StringBuilder();
        sb.Append($"[RunPlan] seed={seed} chambers={_runPlan.Chambers.Count}");
        foreach (var ch in _runPlan.Chambers)
        {
            sb.Append($"\n  #{ch.visitIndex} → ");
            for (int i = 0; i < ch.exitKinds.Length; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append(KindKor(ch.exitKinds[i]));
            }
        }
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// 라이브 RollExits 종류를 시작 시점 <b>예보</b>와 대조한다(디버그 정보).
    /// 특수방이 PRD 확률 + 방문 이력으로 정해지도록 바뀐 뒤로 <b>불일치는 정상</b>이다 —
    /// 플레이어가 무엇을 방문했느냐에 따라 이후 방 종류가 실제로 달라지기 때문.
    /// 그래서 경고가 아니라 에디터 전용 로그로만 남긴다.
    /// </summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    private void VerifyAgainstPlan(int visitIndex, List<DoorPlan> liveExits)
    {
        if (_runPlan == null || liveExits == null) return;
        foreach (var ch in _runPlan.Chambers)
        {
            if (ch.visitIndex != visitIndex) continue;
            bool match = ch.exitKinds.Length == liveExits.Count;
            for (int i = 0; match && i < liveExits.Count; i++)
                if (ch.exitKinds[i] != liveExits[i].kind) match = false;
            if (!match)
                RFLog.D($"[RunPlan] 예보와 다름 visit={visitIndex} — 방문 이력(PRD)에 따른 정상 분기.");
            return;
        }
    }

    /// <summary>봉인 석문이 등장하는 방식.</summary>
    private enum SealDoorEntry
    {
        /// <summary>즉시 낙하 연출.</summary>
        Drop,
        /// <summary>개구부 위에 대기 — <see cref="PlaySealDoorDrops"/>가 일제히 낙하시킨다.
        /// 통과 차단 콜라이더는 이미 서 있으므로 대기 중에도 방 밖으로 나갈 수 없다.</summary>
        Parked,
        /// <summary>연출 없이 닫힌 상태로 시작(보스방 — 낙하 연출이 보스 등장을 깬다).</summary>
        Closed,
    }

    /// <summary>빌드 시 모든 출구 슬롯에 봉인(막힌) 게이트를 미리 만든다 — 전투 중엔 통과 불가.</summary>
    private void CreateSealedGates(SealDoorEntry entry = SealDoorEntry.Drop)
    {
        ClearGates();
        if (_current?.exits == null) return;
        foreach (var slot in _current.exits)
            _gates.Add(CreateSealedGate(slot, sealDoor: true, entry));
    }

    /// <summary>대기(Parked) 중인 석문을 일제히 낙하시킨다. 카메라가 방을 넓게 잡은 순간 호출.</summary>
    private void PlaySealDoorDrops()
    {
        bool primaryAssigned = false;
        for (int i = 0; i < _gates.Count; i++)
        {
            var door = _gates[i]?.door;
            if (door == null) continue;
            SealDoorDropAsync(_gates[i], primary: !primaryAssigned).Forget();
            primaryAssigned = true;   // 흔들림·사운드는 대표 문 1회(중복 방지)
        }
    }

    /// <summary>
    /// 비전투 방(상점/재련소 등)용 — 출구 게이트를 만들되 <b>석문 낙하 봉인을 하지 않는다.</b>
    /// 곧바로 HandleRoomCleared→RevealGates가 armed로 전환하므로, 봉인 연출 없이 자유 통행이 된다.
    /// (모든 방을 무조건 봉인해 상점·보스에서도 석문이 떨어지고, 같은 프레임에 해제돼 깜빡이던 문제 해소)
    /// </summary>
    private void CreateGatesUnsealed()
    {
        ClearGates();
        if (_current?.exits == null) return;
        foreach (var slot in _current.exits)
            _gates.Add(CreateSealedGate(slot, sealDoor: false, SealDoorEntry.Drop));
    }

    /// <summary>클리어 시 롤된 출구를 슬롯에 매칭해 색 전환+글로우로 공개하고 통과 가능하게 한다.</summary>
    private void RevealGates(List<DoorPlan> exits)
    {
        int n = Mathf.Min(_gates.Count, exits.Count);
        var marks = new List<(Transform target, string title, string subtitle, Color color)>(n);
        int revealed = 0;
        for (int i = 0; i < n; i++)
        {
            if (_gates[i] == null) continue;

            // 카메라가 정면 고정이라 옆쪽 출구는 화면 밖으로 나간다 —
            // 나침반 HUD로 "어느 방향에 어떤 방"인지 항상 보이게 한다.
            var tr = _gates[i].gate != null ? _gates[i].gate.transform : null;
            // 배지가 붙는 출구는 월드 라벨을 만들지 않는다 — 같은 정보가 두 겹으로 떴다(10-01 전주기 시뮬, f5 판단: 배지 하나로).
            RevealGateAsync(_gates[i], exits[i], withLabel: tr == null).Forget();
            revealed++;
            if (tr != null)
                marks.Add((tr, DoorTitle(exits[i]), DoorSubtitle(exits[i]), DoorColor(exits[i])));
        }
        if (marks.Count > 0) ExitCompassHud.Create().SetExits(marks);
        // 매칭 안 된 여분 슬롯은 봉인 상태 유지(목적지 없음)

        // 목적지는 롤됐는데 공개된 게이트가 하나도 없으면 방을 나갈 수단이 사라진다 = 조용한 소프트락.
        // 정상 경로에선 발생하지 않는다: 출구 0개면 HandleRoomCleared가 앞에서 return하고,
        // 보스방은 RollExits가 Phase.Done이라 애초에 여기 오지 않는다(게이트 0개가 정상인 유일한 방).
        // 즉 이 로그가 뜨면 출구 슬롯 없는 방이 풀에 들어온 데이터 회귀다 — 조용히 갇히지 않게 남긴다.
        if (revealed == 0)
            Debug.LogError($"[RunFlow] 출구 게이트 0개 — 방 탈출 불가(소프트락). " +
                           $"visit={_sequencer?.VisitCount} exits={exits.Count} slots={_gates.Count} " +
                           $"room={(_current?.roomGO != null ? _current.roomGO.name : "?")}");
    }

    /// <param name="sealDoor">true면 봉인 석문을 세워 가둔다(전투방). false면 석문 없이 통과 대기(비전투방).</param>
    /// <param name="entry">석문 등장 방식(즉시 낙하 / 대기 / 연출 없이 닫힘).</param>
    private GateView CreateSealedGate(ProcExitSlot slot, bool sealDoor, SealDoorEntry entry)
    {
        var go = CreateGatePanel("ProcGate_Sealed", slot, SealedColor, out var marker, out var blocker, withPortal: true);

        // 트리거 — 공개 후 통과 감지용 (봉인 중에는 armed=false)
        // 개구부 선(문 칸 중심)에서 <b>바깥쪽(통로)으로만</b> 둔다. 방 안쪽까지 걸치면 싸우거나 보상을 받는 동안 이미
        // 트리거 안에 서 있을 수 있고, 그러면 문이 열린 뒤 「들어옴」이 다시 오지 않아 문을 밟아도 넘어가지 않는다(10-01 전주기 시뮬 Ch4).
        var trig = go.AddComponent<BoxCollider>();
        trig.isTrigger = true;
        trig.size   = new Vector3(MarkerW(slot), MarkerH(slot), GateTriggerDepth);
        trig.center = new Vector3(0f, 0f, OutwardSign(go.transform, slot) * (GateTriggerDepth * 0.5f + GateTriggerInset));

        var gate = go.AddComponent<ProcRoomGate>();
        gate.InitializeSealed(slot.edge, OnGateChosen);

        var portal = go.transform.Find("GatePortalVfx");

        // 출구 봉인 석문 — 전투 시작 시 웅장하게 낙하해 봉인(플레이어가 보는 앞쪽). 클리어 시 위로 열리며 포탈 공개.
        // 비전투방(sealDoor=false)은 석문을 만들지 않는다 → 봉인 낙하/즉시해제 깜빡임 없음.
        float oh   = MarkerH(slot);
        var   door = sealDoor ? SpawnSealDoor(go.transform, MarkerW(slot), oh) : null;
        if (door != null && marker != null) marker.enabled = false; // 석문이 시각 담당(색 패널 숨김)

        var view = new GateView
        {
            gate = gate, marker = marker, blocker = blocker,
            portal = portal != null ? portal.gameObject : null,
            door = door, openH = oh,
            sealedLocalPos = door != null ? door.localPosition : Vector3.zero,
            grows          = _current != null && _current.sealDoorMotion == SealDoorMotion.Grow,
            fullScale      = door != null ? door.localScale : Vector3.one,
            hinges         = _current != null && _current.sealDoorMotion == SealDoorMotion.Swing && SealDoorFit.IsFitted(door)
                                 ? SealDoorFit.BuildHinges(door) : null,
            outward        = OutwardSign(go.transform, slot),
            dissolves      = _current != null && _current.sealDoorMotion == SealDoorMotion.Dissolve,
        };

        // 통과 차단 콜라이더(blocker)는 이 시점에 이미 서 있다 — 석문이 언제 내려오든 방 밖으로 못 나간다.
        if (door != null && entry == SealDoorEntry.Parked && view.dissolves)
            door.gameObject.SetActive(false);   // 디졸브 문은 숨어 기다리다 일제히 나타난다
        else if (door != null && entry == SealDoorEntry.Parked && view.hinges != null)
        {
            view.swingK = 1f;   // 젖힘 문은 열린 채 기다리다 일제히 쾅 닫힌다
            SealDoorFit.SetSwing(view.hinges, view.outward, 1f);
        }
        else if (door != null && entry == SealDoorEntry.Parked)
            door.localPosition = view.sealedLocalPos + Vector3.up * Mathf.Max(1f, oh);   // 낙하 대기 위치
        else if (door != null && entry == SealDoorEntry.Drop)
            SealDoorDropAsync(view, primary: _gates.Count == 0).Forget(); // 첫 문에서만 흔들림·사운드
        // Closed: 생성 위치가 곧 봉인 위치 — 아무것도 하지 않는다.

        return view;
    }

    /// <summary>봉인 석문이 높은 곳에서 강하게 가속 낙하해 "쿵" 봉인 — 웅장한 동적 연출.
    /// primary=대표 문(카메라 흔들림+사운드 1회, 중복 방지). 착지 시 먼지 VFX.</summary>
    private async UniTaskVoid SealDoorDropAsync(GateView view, bool primary)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        if (view?.door == null) return;

        var     door      = view.door;
        float   openH     = view.openH;
        Vector3 sealedPos = view.sealedLocalPos;
        Vector3 upPos = sealedPos + Vector3.up * Mathf.Max(1f, openH); // 개구부 바로 위에서 시작(불필요한 장거리 낙하 제거)
        float   dur       = 0.6f;

        // 유기물 문(뿌리·덩굴)은 하늘에서 떨어지면 컨셉이 깨진다 — 바닥에 붙은 채 자라오른다.
        if (view.grows) { SealDoorGrowAsync(view, grow: true, primary).Forget(); return; }
        // 나무문은 떨어지지 않는다 — 열린 자리에서 쾅 닫힌다(10-06).
        if (view.hinges != null) { SealDoorSwingAsync(view, open: false, primary).Forget(); return; }
        // 디졸브 문은 개구부에 나타난다(10-06).
        if (view.dissolves) { SealDoorDissolveAsync(view, primary).Forget(); return; }

        door.localPosition = upPos;
        try
        {
            // 예비 동작 — 잠깐 떠 있다 떨어짐(무게감/주목)
            await UniTask.Delay(TimeSpan.FromSeconds(0.08), ignoreTimeScale: true, cancellationToken: ct);

            float t = 0f;
            while (t < dur)
            {
                if (door == null || view.opening) return;   // 클리어로 이미 열리기 시작했으면 낙하는 물러난다
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                // SmoothStep — 끝에서 감속 정착(프레임당 이동폭이 커지지 않아 매끄러움). 임팩트는 착지 흔들림·먼지가 담당.
                door.localPosition = Vector3.Lerp(upPos, sealedPos, Mathf.SmoothStep(0f, 1f, k));
                await UniTask.Yield();
            }
            if (view.opening) return;
            door.localPosition = sealedPos;
        }
        catch (OperationCanceledException) { return; }

        PlayDoorImpact(door, openH, primary); // 먼지 + (대표문) 흔들림·사운드
    }

    /// <summary>
    /// 유기물 봉인 문 연출 — <b>바닥에 뿌리를 붙인 채</b> 세로로 자라오르거나(grow=true) 시들어 내려간다.
    /// 위치를 움직이지 않으므로 아래쪽이 항상 지면에 닿아 있다("떠 있는 뿌리" 방지).
    /// 스케일 피벗이 메시 중앙이라, 자라는 동안 아래 끝이 지면에 머물도록 위치를 함께 보정한다.
    /// </summary>
    private async UniTaskVoid SealDoorGrowAsync(GateView view, bool grow, bool primary)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        var door = view?.door;
        if (door == null) return;

        Vector3 full   = view.fullScale;
        Vector3 basePos = view.sealedLocalPos;
        float   halfH  = view.openH * 0.5f;      // 게이트 원점 = 개구부 중앙 → 바닥은 -halfH
        float   dur    = grow ? 0.75f : 0.45f;

        void Apply(float k)
        {
            k = Mathf.Clamp01(k);
            // 세로 배율이 0에 가까우면 끈다 — 납작한 뿌리 메시가 바닥에 남아 법선이 깨진 채
            // 흰 테두리 · 검은 속으로 그려졌다(10-01 f5 전주기 시뮬). 끄면 가림 프록시 콜라이더도 같이 빠진다.
            bool show = k > 0.01f;
            if (door.gameObject.activeSelf != show) door.gameObject.SetActive(show);
            if (!show) return;
            door.localScale = new Vector3(full.x, full.y * k, full.z);
            // 세로 스케일이 줄면 바운즈 중심도 내려온다 → 아래 끝이 항상 지면(-halfH)에 남도록 위치를 보정한다.
            // 유도: 다 자랐을 때(k=1) 바운즈 중심이 개구부 중앙(y=0)이므로 basePos.y = -b.center.y·sy.
            //       임의 k에서 중심 목표는 -halfH + halfH·k → localY = -halfH + k·(halfH + basePos.y).
            door.localPosition = new Vector3(basePos.x, -halfH + (basePos.y + halfH) * k, basePos.z);
        }

        Apply(grow ? 0f : 1f);
        try
        {
            float t = 0f;
            while (t < dur)
            {
                if (door == null) return;
                if (grow && view.opening) return;   // 이미 열리기 시작했으면 봉인은 물러난다
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float k = Mathf.SmoothStep(0f, 1f, t / dur);
                Apply(grow ? k : 1f - k);
                await UniTask.Yield();
            }
            if (grow && view.opening) return;
            Apply(grow ? 1f : 0f);
        }
        catch (OperationCanceledException) { return; }

        if (grow) PlayDoorImpact(door, view.openH, primary);   // 뿌리가 박히는 충격
    }

    /// <summary>
    /// 젖힘 문(10-06 · 나무문) — 경첩을 축으로 바깥(통로 쪽)으로 젖혀 열리고, 봉인 때는 열린 자리에서 쾅 닫힌다.
    /// 바깥으로 젖히므로 방 안 카메라에서 문짝 앞면이 내내 보이고, 다 열린 문짝은 통로 벽 쪽에 붙어 길을 막지 않는다.
    /// 도중에 반대 연출이 오면 지금 각도(<see cref="GateView.swingK"/>)에서 이어받는다.
    /// </summary>
    private async UniTaskVoid SealDoorSwingAsync(GateView view, bool open, bool primary)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        if (view?.hinges == null) return;

        float from = open ? view.swingK : (view.swingK > 0f ? view.swingK : 1f);   // 닫힘은 열린 자리에서 시작
        float to   = open ? 1f : 0f;
        float dur  = open ? SwingOpenSeconds : SwingCloseSeconds;
        view.swingK = from;
        SealDoorFit.SetSwing(view.hinges, view.outward, from);
        try
        {
            if (!open) await UniTask.Delay(TimeSpan.FromSeconds(0.08), ignoreTimeScale: true, cancellationToken: ct);   // 예비 동작
            float t = 0f;
            while (t < dur)
            {
                if (view.door == null) return;
                if (!open && view.opening) return;   // 클리어로 이미 열리기 시작했으면 닫힘은 물러난다
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float u = Mathf.Clamp01(t / dur);
                float e = open ? 1f - (1f - u) * (1f - u) * (1f - u) : u * u;
                view.swingK = Mathf.Lerp(from, to, e);
                SealDoorFit.SetSwing(view.hinges, view.outward, view.swingK);
                await UniTask.Yield();
            }
            if (!open && view.opening) return;
            view.swingK = to;
            SealDoorFit.SetSwing(view.hinges, view.outward, to);
        }
        catch (OperationCanceledException) { return; }

        if (!open) PlayDoorImpact(view.door, view.openH, primary);   // 쾅 — 먼지 · (대표 문) 흔들림 · 사운드
    }

    /// <summary>디졸브 문 봉인(10-06) — 개구부에 나타나며 닫힌다. 대표 문만 봉인 사운드(먼지 · 흔들림은 떨어지는 문 몫).</summary>
    private async UniTaskVoid SealDoorDissolveAsync(GateView view, bool primary)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        if (view?.door == null || view.opening) return;
        view.door.localPosition = view.sealedLocalPos;
        await SealDoorFit.DissolveCloseAsync(view.door.gameObject, ct);
        if (!primary || view.door == null || view.opening) return;
        PlayGateSealSfx(GameRunBootstrapper.Instance);
    }

    /// <summary>석문 착지 임팩트 — 먼지 VFX(모든 문) + 카메라 흔들림·봉인 사운드(대표 문 1회). 리소스 없으면 해당 요소 생략.</summary>
    private void PlayDoorImpact(Transform door, float openH, bool primary)
    {
        if (door == null) return;
        var grb = GameRunBootstrapper.Instance;

        // 먼지 — 개구부 바닥 중앙에 스폰. (게이트 원점 = 개구부 중앙, 지면은 openH/2 아래)
        // 문마다 낸다. 예전엔 primary 체크가 위에 있어 대표 문에서만 먼지가 나서
        // 나머지 문은 소리 없이 툭 내려앉는 것처럼 보였다(문 하나만 제대로 닫히는 느낌).
        var dust = grb != null ? grb.GateSealDustVfx : null;
        if (dust != null)
        {
            Vector3 ground = door.parent != null
                ? door.parent.position + Vector3.down * (openH * 0.5f)
                : door.position;
            var fx = Instantiate(dust, ground, Quaternion.identity);
            Destroy(fx, 3f);
        }

        if (!primary) return;   // 흔들림·사운드만 대표 문 1회 — 중복 재생 방지

        HitFeelService.CameraShake(0.30f, 0.32f);              // 웅장한 착지 임팩트
        PlayGateSealSfx(grb);                                  // 봉인 사운드(사용자 클립 · 없으면 표 이벤트)
    }

    /// <summary>
    /// 봉인 사운드 — @GameRun 슬롯(GateSealSfx)에 클립이 있으면 그것, 비어 있으면 표 이벤트 gate_seal(10-12 D5).
    /// 빌드에 들어가는 @GameRun 프리팹의 슬롯이 비어 있어 석문이 소리 없이 내려앉았다. 프리팹은 고치지 않는다.
    /// </summary>
    private static void PlayGateSealSfx(GameRunBootstrapper grb)
    {
        if (grb != null && grb.GateSealSfx != null) Managers.Sound?.Play(grb.GateSealSfx);
        else Managers.Sound?.PlayEvent(SoundEvent.GateSeal);
    }

    /// <summary>봉인 석문이 위로 올라가며 열림(클리어 공개). 감속 정착.</summary>
    /// <param name="view">봉인 위치·상태를 들고 있는 게이트. 현재 위치에서 열림 위치로 올린다 —
    /// 대기(Parked)·낙하 중 어느 상태에서 불려도 목표가 어긋나지 않는다
    /// (예전엔 호출 시점의 localPosition을 '봉인 위치'로 오인해 낙하 도중 열리면 엉뚱한 높이로 갔다).</param>
    private async UniTaskVoid SealDoorRaiseAsync(GateView view)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        if (view?.door == null) return;

        // 유기물 문은 위로 솟아 열리지 않는다 — 자란 뿌리가 시들어 지면으로 잦아든다.
        if (view.grows) { SealDoorGrowAsync(view, grow: false, primary: false).Forget(); return; }
        // 나무문은 경첩을 축으로 바깥으로 젖혀 열린다 — 방 안 카메라에서 문짝 앞면이 내내 보인다(10-06).
        if (view.hinges != null) { SealDoorSwingAsync(view, open: true, primary: false).Forget(); return; }
        // 디졸브 문은 사라지며 열린다(10-06).
        if (view.dissolves) { SealDoorFit.DissolveOpenAsync(view.door.gameObject, ct).Forget(); return; }

        var     door      = view.door;
        Vector3 sealedPos = door.localPosition;              // 시작 = 지금 있는 자리(중간에서 이어받기)
        Vector3 upPos     = view.sealedLocalPos + Vector3.up * Mathf.Max(1f, view.openH);
        float   dur       = 0.5f;
        try
        {
            float t = 0f;
            while (t < dur)
            {
                if (door == null) return;
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / dur);
                float e = 1f - (1f - k) * (1f - k); // ease-out
                door.localPosition = Vector3.Lerp(sealedPos, upPos, e);
                await UniTask.Yield();
            }
            door.localPosition = upPos;
        }
        catch (OperationCanceledException) { return; }
    }

    /// <summary>들어온 입구를 잠금 패널로 막는다 (되돌아가기 차단). 가벼운 잠금 페이드인 연출.</summary>
    // SM_ArchWall_01a 석문 메시 로컬 바운드(m) — 개구부에 맞춰 스케일 계산용.
    /// <summary>문틀 프리팹을 제작한 기준 개구부(가로·세로). 실제 개구부와의 비로 균등 배율을 낸다.</summary>
    private const float FrameRefW = 20f;
    private const float FrameRefH = 12f;
    private const float GateTorchIntensity = 2.5f;                                   // 방 벽 횃불과 같은 줄
    private static readonly Color GateTorchColor = new Color(1f, 0.72f, 0.45f);      // 횃불 불빛
    private const float SealDoorMeshW = 7f;
    private const float SealDoorMeshH = 11.5f;

    private void LockEntrance(ProcExitSlot slot)
    {
        if (_entranceLock != null) Destroy(_entranceLock);
        _entranceLock = CreateGatePanel("ProcEntranceLock", slot, LockedColor, out var lockMarker, out _, withPortal: false);

        // 갇힘 방지: 봉인 연출(낙하) 중에도 통과를 확실히 막는 풀사이즈 정적 콜라이더.
        // 시각 문은 위에서 내려오지만 이 콜라이더는 처음부터 완전한 크기로 입구를 막는다.
        var hardBlock = new GameObject("EntranceHardBlocker");
        hardBlock.transform.SetParent(_entranceLock.transform, false);
        var bc = hardBlock.AddComponent<BoxCollider>();
        bc.size = new Vector3(MarkerW(slot) + 1f, MarkerH(slot) * 2f + 2f, 2.5f); // 폭·높이 넉넉히 — 뛰어넘기/틈새 통과 차단

        // 석문 오브젝트 리소스(Gothic 석재)를 시각으로 사용 — 큐브 패널 렌더러는 숨겨 콜라이더만 남긴다.
        float oh = MarkerH(slot);
        Transform doorTr = SpawnSealDoor(_entranceLock.transform, MarkerW(slot), oh);
        if (doorTr != null && lockMarker != null) lockMarker.enabled = false;

        // 디졸브 문 — 지나온 입구에 등 뒤로 나타나며 잠긴다(10-06). 통과 차단은 hardBlock이 이미 맡았다.
        if (_current != null && _current.sealDoorMotion == SealDoorMotion.Dissolve && doorTr != null)
        {
            LockEntranceDissolveAsync(doorTr, _entranceLock.transform, OutwardSign(_entranceLock.transform, slot)).Forget();
            return;
        }

        // 나무문 — 지나온 입구가 등 뒤에서 젖혀 닫힌다(10-06). 바깥 = 지나온 통로 쪽.
        if (_current != null && _current.sealDoorMotion == SealDoorMotion.Swing && SealDoorFit.IsFitted(doorTr))
        {
            var view = new GateView
            {
                door = doorTr, openH = oh, sealedLocalPos = doorTr.localPosition,
                hinges = SealDoorFit.BuildHinges(doorTr), outward = OutwardSign(_entranceLock.transform, slot),
                swingK = 1f,
            };
            SealDoorFit.SetSwing(view.hinges, view.outward, 1f);   // 들어올 땐 열려 있다
            SealDoorSwingAsync(view, open: false, primary: true).Forget();
            return;
        }

        LockEntranceAsync(_entranceLock, doorTr, oh).Forget();
    }

    /// <summary>출구 문틀(기둥·상인방·화로)을 개구부에 맞춰 세운다. 프리팹은 20×12 m 기준으로 제작한다.
    /// 석문·포탈과 달리 <b>항상 보이는</b> 구조물이라, 문이 열린 뒤에도 출구 위치가 읽힌다.
    /// 세로·가로를 따로 늘이면 기둥이 찌그러지므로 <b>균등 배율</b>만 쓴다.</summary>
    /// <summary>문틀(입구 잠금 · 출구)을 머리 위 가림 후보에 다시 보탠다 — 방을 모으면 목록이 비워진다(10-29). 겹치면 가림 쪽이 거른다.</summary>
    private void ReAddGateFramesToFader()
    {
        if (_entranceLock != null && _entranceLock.transform.Find("GateFrame") is Transform lockFrame)
            CameraOcclusionFader.AddOverheadArea(lockFrame.gameObject);
        for (int i = 0; i < _gates.Count; i++)
            if (_gates[i]?.gate != null && _gates[i].gate.transform.Find("GateFrame") is Transform frame)
                CameraOcclusionFader.AddOverheadArea(frame.gameObject);
    }

    private void SpawnGateFrame(Transform parent, float ow, float oh)
    {
        var framePrefab = _current?.gateFramePrefab;
        if (framePrefab == null) return;

        var frame = Instantiate(framePrefab, parent);
        frame.name = "GateFrame";
        frame.transform.localPosition = Vector3.zero;
        frame.transform.localRotation = Quaternion.identity;
        float k = Mathf.Min(ow / FrameRefW, oh / FrameRefH);
        frame.transform.localScale = new Vector3(k, k, k);
        // 좁은 개구부(폭이 배율을 정함)에선 문틀이 개구부보다 낮다 — 개구부 가운데에 두면 떴다(10-18 Ch2 대기방 폭 8 m → 3.6 m 위). 바닥에 앉힌다
        frame.transform.localPosition = Vector3.down * ((oh - FrameRefH * k) * 0.5f);

        // 문틀 횃불 — HDRP 원본(SM_Standtorch)의 물리 단위 세기(51.7)가 URP에선 배율 그대로라, 방에 들어선 카메라 3 m 옆에서
        // 통로 벽을 하얗게 태웠다(10-06 실측 — 방 벽 횃불은 0.9~2.5). 방 횃불 수준으로 낮추고 불빛 색을 입힌다.
        foreach (var torch in frame.GetComponentsInChildren<Light>(true))
        {
            torch.intensity = Mathf.Min(torch.intensity, GateTorchIntensity);
            torch.color     = GateTorchColor;
        }

        // 통과 차단은 게이트 blocker가 맡는다 — 문틀 콜라이더는 플레이어를 걸리게만 하므로 제거.
        foreach (var col in frame.GetComponentsInChildren<Collider>()) Destroy(col);
        // 10-26 사용자 「문 위 천장(상인방)이 안 흐려진다」 — 콜라이더가 없고 방 밖에 서서 가림 페이더 어느 판정에도 안 걸렸다
        CameraOcclusionFader.AddOverheadArea(frame);
    }

    /// <summary>봉인 문을 개구부에 세워 닫힘 위치에 둔다(테마 문). 프리팹 없으면 null.</summary>
    private Transform SpawnSealDoor(Transform parent, float ow, float oh)
    {
        // 테마 문 우선 — 문·통로·벽이 같은 팔레트에서 나와야 컨셉이 어긋나지 않는다(숲 방에 고딕 석문 방지).
        var doorPrefab = _current?.sealDoorPrefab ?? GameRunBootstrapper.Instance?.GateSealDoorPrefab;
        if (doorPrefab == null) return null;

        // 10-05 — 실제 문 모델로 세운다(SealDoorFit: 면이 개구부를 보게 · 높이에 맞춘 균등 배율 · 좁으면 쌍문).
        // 예전엔 가로 · 세로를 따로 늘려(깊이 그대로) 누운 뿌리 · 옆으로 놓인 문짝이 얇은 판으로 늘어났다(사용자 「얇은 판」).
        // 문짝들은 「SealDoor」 아래에 앉고, 낙하 · 열림 · 자라기 연출은 이 뿌리 하나를 움직인다.
        var root = new GameObject("SealDoor");
        root.transform.SetParent(parent, false);
        if (SealDoorFit.Place(root.transform, doorPrefab, ow, oh, out var b, out _))
        {
            SetLayerRecursive(root, 8); // Wall 레이어
            // 문 메시의 콜라이더(MeshCollider 등)는 불필요 — 게이트 blocker가 통과 차단 담당. 제거로 인스턴스화·물리 비용 절감.
            foreach (var col in root.GetComponentsInChildren<Collider>()) Destroy(col);
            AddOcclusionProxyCollider(root, true, b);
            return root.transform;
        }
        Destroy(root);

        // 메시가 없는 특수 프리팹 — 기존 규약(코너 피벗 7×11.5)으로 폴백.
        var door = Instantiate(doorPrefab, parent);
        door.name = "SealDoor";
        door.transform.localRotation = Quaternion.identity;
        door.transform.localScale    = new Vector3(ow / SealDoorMeshW, oh / SealDoorMeshH, 1f);
        door.transform.localPosition = new Vector3(-ow * 0.5f, -oh * 0.5f, -0.25f);
        SetLayerRecursive(door, 8);
        foreach (var col in door.GetComponentsInChildren<Collider>()) Destroy(col);
        AddOcclusionProxyCollider(door, false, default);
        return door.transform;
    }

    /// <summary>
    /// 봉인 석문에 개구부 크기 BoxCollider 1개를 남긴다 — <b>카메라 가림 페이드용 프록시</b>.
    ///
    /// <see cref="CameraOcclusionFader"/>는 카메라→플레이어 SphereCast로 <b>콜라이더</b>를 맞춘 뒤
    /// 그 자식 렌더러를 반투명화한다. 위에서 메시 콜라이더를 전부 지우면 문은 Wall 레이어인데도
    /// 캐스트에 걸리지 않아, 플레이어 뒤에서 내려온 입구 석문이 불투명한 채로 시야를 덮어버린다.
    /// 프록시는 문과 함께 움직이므로 문이 열려(위로 올라가) 있는 동안은 자동으로 대상에서 빠진다.
    /// (트리거로 두면 안 된다 — 페이더의 캐스트가 QueryTriggerInteraction.Ignore다.)
    /// </summary>
    private static void AddOcclusionProxyCollider(GameObject door, bool measured, Bounds local)
    {
        var proxy = door.AddComponent<BoxCollider>();
        if (measured)
        {
            // ⚠️ 두께에 메시 Z 깊이를 쓰면 안 된다. 뿌리·덤불처럼 두꺼운 문(SM_roots_*)은 Z가 몇 미터라
            //    솔리드 콜라이더가 문 앞뒤로 튀어나와 <b>플레이어가 문에 끼인다</b>(Wall 레이어라 충돌함).
            //    가림 판정은 문 평면을 막기만 하면 되므로 항상 얇게, 문 평면(z=0)에 둔다.
            proxy.center = new Vector3(local.center.x, local.center.y, 0f);
            proxy.size   = new Vector3(local.size.x, local.size.y, MinDoorProxyThickness);
        }
        else
        {
            // 폴백 규약(코너 피벗 7×11.5) — 스케일 전 로컬 치수로 잡으면 스케일이 개구부에 맞춰준다.
            proxy.center = new Vector3(SealDoorMeshW * 0.5f, SealDoorMeshH * 0.5f, 0f);
            proxy.size   = new Vector3(SealDoorMeshW, SealDoorMeshH, MinDoorProxyThickness);
        }
    }

    /// <summary>문 프록시 콜라이더의 최소 두께(로컬). 판형 메시라도 SphereCast에 안정적으로 걸리게.</summary>
    private const float MinDoorProxyThickness = 0.2f;

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }

    /// <summary>게이트/잠금 패널 공통 생성 — 개구부 크기로 채운 솔리드 큐브. blocker는 통과 차단용 콜라이더.</summary>
    private GameObject CreateGatePanel(string name, ProcExitSlot slot, Color color, out Renderer marker, out Collider blocker, bool withPortal)
    {
        float openW = MarkerW(slot);
        float openH = MarkerH(slot);

        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        go.transform.position = slot.worldPos + new Vector3(0f, openH * 0.5f, 0f);
        if (slot.edge == DoorEdge.East || slot.edge == DoorEdge.West)
            go.transform.localRotation = Quaternion.Euler(0f, 90f, 0f); // 통로를 가로지르게

        // 얇은 색 프레임(=통과 차단 콜라이더 겸 봉인/공개 색 표시). 두께를 얇게 해 포탈이 앞뒤로 보이게.
        var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
        panel.name = "Marker";
        panel.transform.SetParent(go.transform, false);
        panel.transform.localScale = new Vector3(openW, openH, 0.12f);

        panel.TryGetComponent(out blocker);
        // 11-05 #14 봉인 중엔 길찾기 판도 끊는다 — 콜라이더만으론 NavMesh를 따라 걷는 몬스터가 문 밖 복도로 나갔다(해방기 Ch3 「문 뒤 스폰」).
        // 열릴 때(통과 차단 해제) 같이 끈다. 패널 두께 0.12 → 길찾기 판에선 1 m 두께로 깎는다.
        var obstacle = panel.AddComponent<UnityEngine.AI.NavMeshObstacle>();
        obstacle.shape               = UnityEngine.AI.NavMeshObstacleShape.Box;
        obstacle.size                = new Vector3(1f, 1f, 1f / 0.12f);
        obstacle.carving             = true;
        obstacle.carveOnlyStationary = true;
        panel.TryGetComponent(out marker);
        // 빌드에서 프리미티브 기본 머티리얼이 핑크로 스트립되는 문제 → URP/Lit 명시 할당.
        RuntimePrimitiveMaterial.Apply(marker, color);
        // 시각은 석문이 담당 — 색 패널은 통과 차단 콜라이더 역할만, 렌더러는 항상 숨김(레거시 색/글로우 제거).
        marker.enabled = false;

        // 출구 문틀 — 기둥·상인방·화로. 석문이 열려 사라져도 이건 남아서 「여기가 출구」를 알려 준다.
        // (문틀이 없으면 클리어 뒤 개구부에 아무 시각물도 안 남아 어디로 가야 할지 안 보인다 — 09-21 사용자 지적)
        SpawnGateFrame(go.transform, openW, openH);

        // 게이트 포탈 VFX — 봉인 시 비활성으로 심고, 공개 때 활성화(열림 연출). 실패 시 색 패널만.
        if (withPortal && _gatePortalPrefab != null)
        {
            var portal = Instantiate(_gatePortalPrefab, go.transform);
            portal.name = "GatePortalVfx";
            portal.transform.localPosition = Vector3.zero;
            portal.transform.localRotation = Quaternion.identity;
            float s = Mathf.Min(openW, openH) * 0.5f; // 개구부 크기에 맞춤(원본 루트 스케일 (1,10,1) 무시하고 균일화)
            portal.transform.localScale = new Vector3(s, s, s);
            portal.SetActive(false);
        }

        return go;
    }

    private static float MarkerW(ProcExitSlot slot) => slot.openingWidth  > 0.01f ? slot.openingWidth  : 4f;
    private static float MarkerH(ProcExitSlot slot) => slot.openingHeight > 0.01f ? slot.openingHeight : 3f;

    /// <summary>출구 통과 트리거의 깊이(m) — 개구부 선에서 통로 쪽으로.</summary>
    private const float GateTriggerDepth = 3f;
    /// <summary>개구부 선과 트리거 사이 틈(m) — 봉인 패널(두께 0.12)에 붙어 선 플레이어가 공개 전부터 트리거에 걸치지 않게.</summary>
    private const float GateTriggerInset = 0.25f;

    /// <summary>게이트 로컬 +Z가 방 밖을 향하면 +1, 안을 향하면 −1. 방 루트(=방 중심)에서 문 쪽으로 가는 방향으로 판정한다.</summary>
    private float OutwardSign(Transform gateTr, ProcExitSlot slot)
    {
        Vector3 center = _current?.roomGO != null ? _current.roomGO.transform.position : slot.worldPos;
        Vector3 toDoor = slot.worldPos - center;
        toDoor.y = 0f;
        return Vector3.Dot(gateTr.forward, toDoor) >= 0f ? 1f : -1f;
    }


    /// <summary>문 엣지 → 전환 와이프 스크린 방향. 직진=위 / 우턴=오른쪽 / 좌턴=왼쪽.</summary>
    private static Vector2 WipeDir(DoorEdge edge) => edge switch
    {
        DoorEdge.North => Vector2.up,
        DoorEdge.East  => Vector2.right,
        DoorEdge.West  => Vector2.left,
        DoorEdge.South => Vector2.down,
        _              => Vector2.up,
    };

    /// <summary>
    /// 방 종류 → 곡(12-03 「RelicFairy BGM 사용 설명」) — 전투방 Fild · 전투 없는 방 Rest · 정예 보스 Mid-Boss · 보스 앞 · 보스방 Boss Road.
    /// 이벤트 방은 웨이브가 있으면 전투방 곡.
    /// </summary>
    private static string RoomBgmKey(int chapter, RoomPlanKind kind, GameObject room) => kind switch
    {
        RoomPlanKind.Normal or RoomPlanKind.Elite => SoundKey.Bgm.Field(chapter),
        RoomPlanKind.MidBoss                      => SoundKey.Bgm.MidBoss(chapter),
        RoomPlanKind.PreBoss or RoomPlanKind.Boss => SoundKey.Bgm.BossRoad(chapter),
        _ => room != null && room.TryGetComponent<RoomWaveController>(out _) ? SoundKey.Bgm.Field(chapter) : SoundKey.Bgm.Rest(chapter),
    };

    /// <summary>방 종류 → 전환 커버 색 (전투/정예/상점/보스 단서).</summary>
    private static Color KindColor(RoomPlanKind kind) => kind switch
    {
        // 09-26: 진홍은 전환마다 과했다(사용자) — 보스 쪽은 편안한 황혼 보라. 정예(선명한 보라)보다 어둡고 푸르다.
        RoomPlanKind.Boss    => new Color(0.22f, 0.17f, 0.38f),
        RoomPlanKind.PreBoss => new Color(0.18f, 0.16f, 0.30f),
        RoomPlanKind.Elite   => new Color(0.32f, 0.12f, 0.52f),
        RoomPlanKind.Shop    => new Color(0.08f, 0.32f, 0.12f),
        RoomPlanKind.Event   => new Color(0.30f, 0.20f, 0.05f),
        RoomPlanKind.Crucible => new Color(0.52f, 0.25f, 0.08f), // 구리톤(대장간)
        RoomPlanKind.Refinery => new Color(0.10f, 0.30f, 0.45f), // 청록톤(정제소)
        RoomPlanKind.Rest     => new Color(0.30f, 0.18f, 0.08f), // 모닥불 호박빛(쉼터)
        RoomPlanKind.MidBoss  => new Color(0.40f, 0.10f, 0.26f), // 장밋빛 진홍(정예 보스 — 정예 보라와 보스 황혼 사이)
        _                    => new Color(0.05f, 0.06f, 0.10f), // Normal
    };

    private void ClearGates()
    {
        ExitCompassHud.Instance?.Clear();   // 방 전환 — 이전 방 출구 안내 제거
        for (int i = 0; i < _gates.Count; i++)
            if (_gates[i]?.gate != null) Destroy(_gates[i].gate.gameObject);
        _gates.Clear();
        if (_entranceLock != null) { Destroy(_entranceLock); _entranceLock = null; }
    }

    /// <summary>봉인 → 공개: 색 전환 + 글로우 펄스, 차단 콜라이더 해제, 통과 가능(arm).</summary>
    /// <param name="withLabel">게이트 위 월드 라벨을 만들지 — 출구 배지(<see cref="ExitCompassHud"/>)가 붙는 출구는 false.</param>
    private async UniTaskVoid RevealGateAsync(GateView view, DoorPlan plan, bool withLabel)
    {
        var ct  = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        var rend = view.marker;

        // 봉인 석문이 위로 올라가며 열림 → 그 뒤 포탈이 드러난다. + 열림 사운드.
        if (view.door != null)
        {
            view.opening = true;   // 진행 중인 낙하가 있으면 여기서 손을 뗀다
            SealDoorRaiseAsync(view).Forget();
            Managers.Sound?.PlayEvent(SoundEvent.DoorOpen);
        }

        if (view.portal != null) view.portal.SetActive(true);   // 포탈 프리팹이 배선된 경우에만(현재 미사용)

        // (통로는 방 빌드 시 MapBuilder.BuildDoorCorridor가 팔레트 블록으로 이미 깔아둔다 — 여기서 만들지 않는다.)

        // 다음 방 정보 라벨 — 봉인 중엔 없다가 공개와 함께 페이드인(배지가 없는 출구만)
        TextMeshProUGUI label = (rend != null && withLabel) ? CreateGateLabel(rend.transform.parent, plan, rend.transform.localScale.y) : null;

        // ⚠️ 예전엔 여기서 marker 머티리얼의 색/발광을 애니메이션했는데, marker는 생성 시점에
        //    enabled=false로 꺼져 있어(석문이 시각 담당) <b>화면에 아무것도 나타나지 않았다</b> —
        //    라벨만 떠 있는 것처럼 보인 원인. 이제 연출은 석문 상승 + 통로가 담당하고, 여기선 라벨만 페이드인한다.
        // 공개 연출 시간 — 라벨이 없어도(배지 출구) 석문이 오르는 동안은 통과를 막아 둔다(예전과 같은 시점에 열린다).
        float dur = Mathf.Max(0.01f, _gateRevealDuration);
        try
        {
            float t = 0f;
            while (t < dur)
            {
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                if (label != null) { var lc = label.color; lc.a = Mathf.Clamp01(t / dur); label.color = lc; }
                await UniTask.Yield();
            }
        }
        catch (OperationCanceledException) { return; }
        if (label != null) { var lc = label.color; lc.a = 1f; label.color = lc; }

        if (view.blocker != null)
        {
            view.blocker.enabled = false;                                                  // 통과 차단 해제
            if (view.blocker.TryGetComponent<UnityEngine.AI.NavMeshObstacle>(out var ob)) ob.enabled = false;   // 길찾기 판도 다시 잇는다(11-05 #14)
        }
        view.gate?.Reveal(plan);                                 // plan 바인딩 + arm
    }

    /// <summary>게이트에 다음 방 종류 라벨(월드 스페이스)을 만든다. 알파 0으로 시작 — 공개 연출과 함께 페이드인.</summary>
    private TextMeshProUGUI CreateGateLabel(Transform gateTr, DoorPlan plan, float openH)
    {
        var go = new GameObject("GateLabel");
        go.transform.SetParent(gateTr, false);
        // 게이트 원점 = 개구부 중앙(지면에서 openH/2 위). 라벨을 지면 기준 ~2.2m로 내려 화면에 보이게 한다.
        go.transform.localPosition = new Vector3(0f, -openH * 0.5f + 2.2f, 0f);

        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        if (Camera.main != null) go.transform.rotation = Camera.main.transform.rotation; // 카메라 향해 빌보드(1회)

        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta  = new Vector2(420f, 150f);
        rt.localScale = Vector3.one * 0.02f;

        var tmp = go.AddComponent<TextMeshProUGUI>();
        // 2행 — 종류 + 그 방에서 얻는 것. 게이트 앞에서 바로 판단할 수 있게 한다.
        tmp.text      = DoorTitle(plan)
                        + "\n<size=55%><color=#BEC6D6>" + DoorSubtitle(plan) + "</color></size>";
        tmp.fontSize  = 62f;
        tmp.fontStyle = FontStyles.Normal;   // 09-27: 기본 폰트가 이미 굵다 — 가짜 굵게 + 테두리 0.22는 획을 뭉갰다
        tmp.alignment = TextAlignmentOptions.Center;
        // 방 종류별 밝은 색 + 얇은 테두리·부드러운 그림자로 어느 배경에서도 읽히게. 알파 0 시작(공개 시 페이드인).
        var c = DoorColor(plan); c.a = 0f;
        tmp.color            = c;
        TMPOutlineHelper.ApplySoftShadow(tmp);
        // 월드 글이라 게이트 앞에선 화면 가운데를 덮을 만큼 커졌다 — 화면 크기 상한 + 게이트 앞 옅어지기(10-01)
        go.AddComponent<GateLabelScreenCap>().Init(tmp.fontSize * rt.localScale.y);
        return tmp;
    }

    /// <summary>방 종류 → 라벨용 밝은 색(가독성). KindColor는 패널용 어두운 톤이라 텍스트엔 부적합.</summary>
    private static Color KindBrightColor(RoomPlanKind kind) => kind switch
    {
        RoomPlanKind.Boss     => new Color(1f, 0.30f, 0.30f),
        RoomPlanKind.PreBoss  => new Color(1f, 0.45f, 0.45f),
        RoomPlanKind.Elite    => new Color(0.72f, 0.45f, 1f),
        RoomPlanKind.Shop     => new Color(0.40f, 1f, 0.55f),
        RoomPlanKind.Event    => new Color(1f, 0.85f, 0.35f),
        RoomPlanKind.Crucible => new Color(1f, 0.60f, 0.25f),
        RoomPlanKind.Refinery => new Color(0.45f, 0.85f, 1f),
        RoomPlanKind.Rest     => new Color(1f, 0.79f, 0.51f),
        RoomPlanKind.MidBoss  => new Color(1f, 0.48f, 0.72f),
        _                     => new Color(0.85f, 0.90f, 1f), // 전투(Normal)
    };

    /// <summary>방 종류 → 라벨 앞 기호(폰트에 있는 안전한 글리프만).</summary>
    private static string KindGlyph(RoomPlanKind kind) => kind switch
    {
        RoomPlanKind.Boss     => "▲",
        RoomPlanKind.PreBoss  => "▲",
        RoomPlanKind.Elite    => "◆",
        RoomPlanKind.Shop     => "■",
        RoomPlanKind.Event    => "◇",
        // ⚠️ ● ◈ ▪ 는 DNFForgedBlade TTF에 없어 □로 깨진다(폰트 화이트리스트: · × — … ← ↑ → ↓ ↗ ↘ ■ □ ▲ ▶ ▼ ◀ ◆ ◇).
        RoomPlanKind.Crucible => "▼",
        RoomPlanKind.Refinery => "◀",
        RoomPlanKind.Rest     => "□",
        RoomPlanKind.MidBoss  => "◆",   // 설계의 ◈는 폰트에 없다 — 정예와 같은 기호를 이름 · 색으로 가른다
        _                     => "·",
    };

    /// <summary>문 프리뷰 2행 — "그 방에서 무엇을 얻는가". 이동을 결정으로 만드는 정보.
    /// 전투방은 보상 등급·후보 수(RoomRewardTable 실값), 서비스방은 기능을 적는다. 이벤트방은 그 방의 보상(pool_key 열쇠말).
    /// 10-30 사용자 「컨셉 대사처럼이 아닌 직관적인 설명 글」 — 「1방」(한 대로 읽혔다) · 「후보 3」(무엇의 후보인지) · 「결전」 대신
    /// 무엇이 있고 무엇을 받는지(구현설계/글_쉬운말_점검_20261030.md R-07~R-11).</summary>
    private static string KindSubtitle(RoomPlanKind kind, string poolKey = null, string runeFocus = null)
    {
        switch (kind)
        {
            // 재화방은 전투 하나 대신 고르는 문이다(10-24 B2 — 고르면 보스까지 전투 1방 몫)
            case RoomPlanKind.Shop:     return Loc.T("물약 구매 · 전투방 하나 대신");   // 10-30 상점은 물약만 판다
            case RoomPlanKind.Crucible: return Loc.T("무기 재련 · 승급 · 전투방 하나 대신");
            case RoomPlanKind.Refinery: return Loc.T("원석으로 룬 정제 · 전투방 하나 대신");
            // 10-18 「쉬거나 · 벼리거나」 → 결과로 · 10-30 방 안 글(체력 회복 40% · 무료 재련 1회)과 같은 말을 읽는다
            case RoomPlanKind.Rest:     return Loc.F("{0} 또는 {1}", Loc.T(RestRoomController.RestLabel), Loc.T(RestRoomController.ForgeLabel));
            case RoomPlanKind.Event:    return EventRewards.Badge(poolKey);   // 10-29 「시험 · 선택」 → 「시험 · 금화」 · 「시험 · 정수」 …
            case RoomPlanKind.Boss:     return Loc.T("보스전 · 이기면 유물 기억 카드");
            case RoomPlanKind.PreBoss:  return Loc.T("전투 없음 · 다음 방이 보스");
            case RoomPlanKind.MidBoss:  return Loc.F("정예 보스 1마리 · {0} 이상 룬", RarityKor(ItemRarity.Epic));
        }

        var rule  = RoomRewardTable.For(kind);
        string rune = rule.RarityFloor.HasValue ? Loc.F("{0} 이상 룬", RarityKor(rule.RarityFloor.Value)) : Loc.T("룬");
        if (ElementDef.GetById(runeFocus) is { } focus)   // 11-02 Q10 「불 룬 3장 중 1장」 — 속성 이름을 그 색으로
            rune = $"<color=#{ColorUtility.ToHtmlStringRGB(focus.Color)}>{Loc.T(focus.Name)}</color> {rune}";
        return rule.EnhanceMaterial > 0
            ? Loc.F("{0} {1}장 중 1장 · 강화재료 {2}", rune, rule.ChoiceCount, rule.EnhanceMaterial)
            : Loc.F("{0} {1}장 중 1장", rune, rule.ChoiceCount);
    }

    private static string RarityKor(ItemRarity r) => r switch
    {
        ItemRarity.Rare      => "Rare",
        ItemRarity.Epic      => "Epic",
        ItemRarity.Legendary => "Legendary",
        _                    => "Common",
    };

    /// <summary>문 배지 · 라벨 첫 줄(기호 + 제목) — 10-29 F4 위험한 문은 「▲ 위험한 문」.</summary>
    private static string DoorTitle(in DoorPlan p)
        => p.danger ? Loc.T("▲ 위험한 문") : KindGlyph(p.kind) + " " + Loc.T(KindTitle(p.kind, p.entry?.pool_key));   // 11-02 Q11 방 종류 · 이벤트 이름

    /// <summary>문 배지 · 라벨 둘째 줄 — 위험한 문은 보상 먼저(정예 둘이라는 값을 같이). 10-30 「Epic 보상」이 룬이라는 말이 없었다.</summary>
    private static string DoorSubtitle(in DoorPlan p)
        => p.danger ? Loc.F("{0} 이상 룬 · 정예 둘", RarityKor(ItemRarity.Epic)) : KindSubtitle(p.kind, p.entry?.pool_key, p.runeFocus);

    /// <summary>문 글 색 — 위험한 문은 붉게(화면 덮개는 정예 보라 그대로).</summary>
    private static Color DoorColor(in DoorPlan p) => p.danger ? DangerDoorColor : KindBrightColor(p.kind);

    private static readonly Color DangerDoorColor = new(1f, 0.32f, 0.26f);

    /// <summary>문 제목 — 이벤트방은 이벤트 이름(10-29 「들어가기 전에 어떤 보상의 이벤트방인지」), 나머지는 방 종류.</summary>
    private static string KindTitle(RoomPlanKind kind, string poolKey)
        => kind == RoomPlanKind.Event ? EventRewards.Title(poolKey) : KindKor(kind);

    /// <summary>방 종류 → 표시용 한글 라벨.</summary>
    private static string KindKor(RoomPlanKind kind) => kind switch
    {
        RoomPlanKind.Boss    => "보스",
        RoomPlanKind.PreBoss => "보스 전",
        RoomPlanKind.Elite   => "정예",
        RoomPlanKind.Shop    => "상점",
        RoomPlanKind.Event   => "이벤트",
        RoomPlanKind.Crucible => "재련소",
        RoomPlanKind.Refinery => "정제소",
        RoomPlanKind.Rest     => "쉼터",
        RoomPlanKind.MidBoss  => "정예 보스",
        _                    => "전투",
    };

    /// <summary>입구를 봉인 — 무거운 석문이 개구부 위에서 가속 낙하해 "쿵" 닫히고 카메라가 흔들린다(임팩트).
    /// 통과 차단은 EntranceHardBlocker 정적 콜라이더가 처음부터 담당하므로 낙하 중 갇힘이 없다.</summary>
    /// <summary>디졸브 문 입구 잠금(10-06) — 들어올 땐 열려 있다가 잠깐 뒤 나타나며 닫힌다.</summary>
    private async UniTaskVoid LockEntranceDissolveAsync(Transform door, Transform gate, float outward)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        door.gameObject.SetActive(false);
        var cam = Camera.main;
        try
        {
            await UniTask.Delay(TimeSpan.FromSeconds(EntranceDissolveDelay), ignoreTimeScale: true, cancellationToken: ct);
            // 카메라가 입구 안쪽으로 들어온 뒤에 나타난다 — 입장 직후 카메라는 입구 밖 ≈2 m라, 0.6초 뒤 문이 렌즈 바로 앞에
            // 나타나 화면을 덮었다(10-09 전주기 시뮬 · 디졸브 중엔 가림 페이드도 손대지 않는다). 통과 차단은 EntranceHardBlocker가 처음부터 맡는다.
            if (cam != null)
                await UniTask.WaitUntil(() => door == null || gate == null || cam == null
                    || Vector3.Dot(cam.transform.position - gate.position, gate.forward) * outward < -EntranceCameraClear,
                    cancellationToken: ct);
        }
        catch (OperationCanceledException) { return; }
        if (door == null) return;
        await SealDoorFit.DissolveCloseAsync(door.gameObject, ct);
        if (door != null) PlayGateSealSfx(GameRunBootstrapper.Instance);
    }

    private async UniTaskVoid LockEntranceAsync(GameObject lockGo, Transform door, float openH)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        // 석문이 있으면 그걸, 없으면 큐브 패널을 낙하 애니 대상으로.
        Transform tr = door;
        if (tr == null)
        {
            if (lockGo == null) return;
            var rend = lockGo.GetComponentInChildren<Renderer>();
            tr = rend != null ? rend.transform : null;
        }
        if (tr == null) return;

        Vector3 sealedPos = tr.localPosition;              // 닫힘(개구부 봉인) 위치
        float   rise      = Mathf.Max(1f, openH);
        Vector3 upPos     = sealedPos + Vector3.up * rise; // 열림(개구부 위로 올라간) 위치
        float   openDur   = 0.5f;
        float   holdDur    = 0.45f;
        float   fallDur   = 0.5f;
        tr.localPosition = sealedPos;                      // 닫힌 상태에서 시작
        try
        {
            // 1) 열림 — 석문이 위로 올라가며 통로를 연다(감속 정착). "도착 = 통로 확보"
            float t = 0f;
            while (t < openDur)
            {
                if (tr == null) return;
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / openDur);
                float e = 1f - (1f - k) * (1f - k);        // ease-out
                tr.localPosition = Vector3.Lerp(sealedPos, upPos, e);
                await UniTask.Yield();
            }
            tr.localPosition = upPos;

            // 2) 잠깐 열린 채 유지 — 통로가 보이는 순간
            await UniTask.Delay(TimeSpan.FromSeconds(holdDur), ignoreTimeScale: true, cancellationToken: ct);

            // 3) 닫힘 — SmoothStep으로 매끄럽게 낙하 정착(프레임 점프 방지). 임팩트는 착지 연출이 담당.
            t = 0f;
            while (t < fallDur)
            {
                if (tr == null) return;
                ct.ThrowIfCancellationRequested();
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / fallDur);
                tr.localPosition = Vector3.Lerp(upPos, sealedPos, Mathf.SmoothStep(0f, 1f, k));
                await UniTask.Yield();
            }
            tr.localPosition = sealedPos;
        }
        catch (OperationCanceledException) { return; }

        // 4) 착지 임팩트 — 먼지 + 카메라 흔들림 + 봉인 사운드(무거운 석문이 바닥에 꽂히는 피드백).
        PlayDoorImpact(tr, openH, primary: true);
    }

    private async UniTaskVoid TransitionAsync(DoorPlan plan, DoorEdge edge)
    {
        var ct = _cts != null ? _cts.Token : this.GetCancellationTokenOnDestroy();
        try
        {
            foreach (var g in _gates)
                g?.gate?.Disarm();

            ClearGates();
            _sequencer.CommitEntry(plan);

            await EnterRoomAsync(plan, edge, ct); // 빌드 완료 후 이전 방 디스폰(추락 방지)
        }
        catch (OperationCanceledException) { }
    }

    private void Awake() => Active = this;

    /// <summary>
    /// 앱 종료(ESC 메뉴 "게임 종료" / Alt+F4 / 에디터 정지) 직전 현재 상태를 저장한다.
    ///
    /// 저장은 방 경계 + 상점/재련소/서약 확정에서만 일어나므로, 그 뒤에 바뀐 것들
    /// (룬 보드 배치, 정제 결과, 클리어 보상, 무기 강화)이 종료 시 통째로 날아갔다.
    /// SaveRunLocal은 라이브 세션에서 무기 슬롯·룬 셀을 다시 캡처하므로 여기 한 번이면 전부 잡힌다.
    ///
    /// ※ "로비로 가기"는 여기 오지 않는다 — 그 경로는 EndRun()으로 세이브를 의도적으로 폐기한다(런 포기).
    /// ※ 잠금 중(피해를 받은 뒤)이나 클리어 전 전투방이면 SaveNow가 쓰지 않는다 — 잠긴 세이브가 남아 이어하기에서 사망 정산된다(10-10).
    /// </summary>
    private void OnApplicationQuit()
    {
        SaveNow("app-quit");
        // 11-05 랭킹 시계 — 저장을 건너뛴 방(싸우는 중 · 잠금)에서 꺼도 흐른 시간은 남긴다(내용은 그대로 · 이어하면 시간이 되돌아가지 않게)
        if (!_resuming) RunProgressManager.Instance?.SaveRunClock(GameRunBootstrapper.Instance?.Run);
    }

    private void OnDestroy()
    {
        if (Active == this) Active = null;
        if (_currentWave != null) _currentWave.OnRoomCleared -= HandleRoomCleared;
        _cts?.Cancel();
        _cts?.Dispose();
    }

    // ── Event Handlers ──────────────────────────────

    private void OnGateChosen(ProcRoomGate gate)
    {
        TransitionAsync(gate.Plan, gate.Edge).Forget();
    }
}
