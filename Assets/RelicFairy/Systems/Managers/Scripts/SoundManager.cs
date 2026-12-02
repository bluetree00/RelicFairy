using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.Audio;

public sealed class SoundManager
{
    private const string RootName = "@Sound";
    private const string EffectPoolRootName = "EffectPool";
    private const int InitialEffectPoolSize = 16;
    private const float MinReleaseDelay = 0.05f;
    private const string kBgmVolKey    = "sound_bgm_vol";
    private const string kEffectVolKey = "sound_effect_vol";
    private const string kMasterVolKey = "sound_master_vol";
    private const string kUiVolKey     = "sound_ui_vol";
    private const string kMixerParamMaster = "MasterVolume";
    private const string kMixerParamBgm    = "BgmVolume";
    private const string kMixerParamSfx    = "SfxVolume";
    private const string kMixerParamUi     = "UiVolume";
    private const string kMixerGroupBgm = "Master/BGM";
    private const string kMixerGroupSfx = "Master/SFX";
    private const string kMixerGroupUi  = "Master/UI";
    private const string kMixerResourcePath = "GameAudioMixer";
    private const float MinVolumeDb = -80f;

#if UNITY_EDITOR
    /// <summary>편집기 전용 — 이벤트 소리 요청을 확인 도구(UiSfxProbeEditor)에 알린다. (eventId, 표가 고른 주소 · 표에 없으면 null)</summary>
    public static event System.Action<string, string> EditorEventRequested;
#endif

    private readonly AudioSource[] _audioSources = new AudioSource[(int)Define.Sound.MaxCount];
    private readonly Dictionary<string, AudioClip> _audioClips = new();
    private readonly Queue<PooledAudioSource> _availableEffects = new();
    private readonly List<PooledAudioSource> _effectPool = new();

    private Transform _effectPoolRoot;
    private bool _initialized;
    private int _bgmRequestVersion;
    private int _effectPoolVersion;
    private System.Threading.CancellationTokenSource _bgmFadeCts;
    private string _currentBgmKey;   // 지금 틀었거나 틀려는 BGM 주소 — 같은 곡 요청이면 처음부터 다시 틀지 않는다(12-03 방 종류별 곡)
    private int _nextPoolId;
    private float _bgmVolume    = 1f;
    private float _effectVolume = 1f;
    private float _masterVolume = 1f;
    private float _uiVolume     = 1f;
    private SoundEventTableSO _eventTable;
    private AudioMixer _mixer;
    private AudioMixerGroup _bgmGroup;
    private AudioMixerGroup _sfxGroup;
    private AudioMixerGroup _uiGroup;

    public float BgmVolume    => _bgmVolume;
    public float EffectVolume => _effectVolume;
    public float MasterVolume => _masterVolume;
    public float UiVolume     => _uiVolume;
    /// <summary>믹서(Resources/GameAudioMixer)가 연결됐는가 — false면 채널 볼륨은 폴백(곱셈)으로 간다.</summary>
    public bool  HasMixer     => _mixer != null;
    /// <summary>지금 틀었거나 틀려는 BGM 주소 — 꺼졌으면 null. 잠깐 다른 곡을 튼 화면이 닫힐 때 되돌릴 곡.</summary>
    public string CurrentBgmKey => _currentBgmKey;

    private sealed class PooledAudioSource
    {
        public AudioSource Source;
        public int Version;
    }

    /// <param name="save">false면 PlayerPrefs 기록을 건너뛴다. 슬라이더 드래그처럼 값이 초당 수십 번
    /// 바뀌는 경로에서 매번 <c>PlayerPrefs.Save()</c>(윈도우는 레지스트리 flush)를 치면 끊긴다.
    /// 드래그 중엔 false로 즉시 반영만 하고, 손을 뗄 때 <see cref="SaveVolumePrefs"/>로 한 번 저장한다.</param>
    public void SetMasterVolume(float volume, bool save = true)
    {
        _masterVolume = Mathf.Clamp01(volume);
        if (save)
        {
            PlayerPrefs.SetFloat(kMasterVolKey, _masterVolume);
            PlayerPrefs.Save();
        }

        if (_mixer != null)
            _mixer.SetFloat(kMixerParamMaster, LinearToDb(_masterVolume));
        else
            ApplyFallbackBgmVolume(); // 폴백에선 마스터도 ChannelScale에 곱해진다 — 재생 중 BGM에 즉시 반영
    }

    /// <inheritdoc cref="SetMasterVolume(float, bool)" path="/param[@name='save']"/>
    public void SetBgmVolume(float volume, bool save = true)
    {
        _bgmVolume = Mathf.Clamp01(volume);
        if (save)
        {
            PlayerPrefs.SetFloat(kBgmVolKey, _bgmVolume);
            PlayerPrefs.Save();
        }

        if (_mixer != null)
            _mixer.SetFloat(kMixerParamBgm, LinearToDb(_bgmVolume));
        else
            ApplyFallbackBgmVolume(); // 폴백: 채널 곱셈
    }

    /// <inheritdoc cref="SetMasterVolume(float, bool)" path="/param[@name='save']"/>
    public void SetEffectVolume(float volume, bool save = true)
    {
        _effectVolume = Mathf.Clamp01(volume);
        if (save)
        {
            PlayerPrefs.SetFloat(kEffectVolKey, _effectVolume);
            PlayerPrefs.Save();
        }

        if (_mixer != null)
            _mixer.SetFloat(kMixerParamSfx, LinearToDb(_effectVolume));
        // 폴백: 풀 이펙트는 재생 시점에 ChannelScale을 곱하므로 별도 처리 불필요
    }

    /// <summary>드래그 중 save:false로 미뤄 둔 볼륨 값을 한 번에 기록한다.</summary>
    public void SaveVolumePrefs()
    {
        PlayerPrefs.SetFloat(kMasterVolKey, _masterVolume);
        PlayerPrefs.SetFloat(kBgmVolKey,    _bgmVolume);
        PlayerPrefs.SetFloat(kEffectVolKey, _effectVolume);
        PlayerPrefs.SetFloat(kUiVolKey,     _uiVolume);
        PlayerPrefs.Save();
    }

    /// <inheritdoc cref="SetMasterVolume(float, bool)" path="/param[@name='save']"/>
    public void SetUiVolume(float volume, bool save = true)
    {
        _uiVolume = Mathf.Clamp01(volume);
        if (save)
        {
            PlayerPrefs.SetFloat(kUiVolKey, _uiVolume);
            PlayerPrefs.Save();
        }

        if (_mixer != null)
            _mixer.SetFloat(kMixerParamUi, LinearToDb(_uiVolume));
        // 폴백에선 UiChannelScale이 재생 시점에 곱해지므로 여기서 할 일이 없다(효과음과 동형).
    }

    public void SetEventTable(SoundEventTableSO table) => _eventTable = table;

    public void SetMixer(AudioMixer mixer)
    {
        _mixer = mixer;
        if (_mixer == null)
            return;

        _bgmGroup = FindGroup(kMixerGroupBgm);
        _sfxGroup = FindGroup(kMixerGroupSfx);
        _uiGroup  = FindGroup(kMixerGroupUi);

        RouteExistingSources();
        ApplyAllVolumesToMixer();
    }

    public void PlayEvent(string eventId)
    {
        if (_eventTable == null || !_eventTable.TryGet(eventId, out var sfxKey, out var volume, out var jitter))
        {
            TraceEditor(eventId, null);
            return;
        }
        float pitch = jitter > 0f ? 1f + Random.Range(-jitter, jitter) : 1f;
        TraceEditor(eventId, sfxKey);
        PlayEffectAsync(sfxKey, volume, pitch).Forget();
    }

    /// <summary>
    /// UI 조작음을 효과음 표(SoundEventTable)로 낸다(10-12) — 주소 · 볼륨 · 피치 흔들림은 표가, 출력은 UI 채널(<see cref="PlayUiAsync"/>)이 맡는다.
    /// <paramref name="pitchMul"/> · <paramref name="volumeMul"/>은 표 값에 곱한다(등급 · 연속 피치처럼 그 순간에만 다른 몫).
    /// 표에 없는 이벤트면 아무것도 내지 않고 false를 돌려준다 — 호출 측이 폴백을 고른다(<see cref="ShopUIStyle"/>).
    /// </summary>
    public bool PlayUiEvent(string eventId, float pitchMul = 1f, float volumeMul = 1f)
    {
        if (_eventTable == null || !_eventTable.TryGet(eventId, out var sfxKey, out var volume, out var jitter))
        {
            TraceEditor(eventId, null);
            return false;
        }
        float pitch = (jitter > 0f ? 1f + Random.Range(-jitter, jitter) : 1f) * pitchMul;
        TraceEditor(eventId, sfxKey);
        PlayUiAsync(sfxKey, volume * volumeMul, pitch).Forget();
        return true;
    }

    public void Init()
    {
        if (_initialized)
            return;

        _bgmVolume    = PlayerPrefs.GetFloat(kBgmVolKey,    0.25f);
        // 효과음 기본값 0.6 — 전투 타격음이 체감상 과했다. 믹서(Resources/GameAudioMixer)가 연결돼 있으면
        // 이 값은 Master/SFX 그룹 볼륨으로, 못 잡았으면 폴백 곱셈(ChannelScale)으로 걸린다 — 어느 쪽이든 같은 레버다.
        _effectVolume = PlayerPrefs.GetFloat(kEffectVolKey, 0.6f);
        _masterVolume = PlayerPrefs.GetFloat(kMasterVolKey, 1f);
        _uiVolume     = PlayerPrefs.GetFloat(kUiVolKey,     1f);

        var root = GameObject.Find(RootName);
        if (root == null)
            root = new GameObject(RootName);

        Object.DontDestroyOnLoad(root);
        EnsureAudioSource(root.transform, Define.Sound.Bgm, loop: true);
        EnsureAudioSource(root.transform, Define.Sound.Effect, loop: false);
        EnsureEffectPool(root.transform);

        // 믹서는 Resources에서 집는다 — 정본은 Resources/GameAudioMixer 하나다. Addressables에는 올리지 않는다
        // (번들에 한 벌 더 들어가 인스턴스가 둘이 된다). 예전 AppBootstrapper의 Addressables 조회는 늘 null이라
        // 「믹서 없음」 거짓 경보만 찍었다(10-12 지움). 잡았는지는 여기서 한 번 남긴다(빌드 증거용).
        if (_mixer == null)
        {
            SetMixer(Resources.Load<AudioMixer>(kMixerResourcePath));
            if (_mixer != null) Debug.Log($"[SoundManager] 믹서 연결됨 — Resources/{kMixerResourcePath}");
            else                Debug.LogWarning($"[SoundManager] 믹서 없음 — Resources/{kMixerResourcePath} 로드 실패, 폴백 볼륨(곱셈) 사용");
        }

        var bgmSrc = GetAudioSource(Define.Sound.Bgm);
        if (bgmSrc != null) bgmSrc.volume = ChannelScale(Define.Sound.Bgm);

        if (_mixer != null) // 믹서가 Init보다 먼저 주입된 경우: 라우팅 + 프리팹 볼륨 재적용
        {
            RouteExistingSources();
            ApplyAllVolumesToMixer();
        }

        _initialized = true;
    }

    public void Clear()
    {
        _bgmFadeCts?.Cancel();
        _bgmFadeCts?.Dispose();
        _bgmFadeCts = null;
        _bgmRequestVersion++;
        _effectPoolVersion++;
        _currentBgmKey = null;
        _availableEffects.Clear();

        for (int i = 0; i < _audioSources.Length; i++)
        {
            var audioSource = _audioSources[i];
            if (audioSource == null)
                continue;

            audioSource.Stop();
            audioSource.clip = null;
            audioSource.pitch = 1f;
            audioSource.volume = 1f;
        }

        foreach (var pooled in _effectPool)
        {
            ResetPooledSource(pooled);
            _availableEffects.Enqueue(pooled);
        }

        _audioClips.Clear();
    }

    public UniTask PlayBgmAsync(string key, float volume = 1f, float pitch = 1f)
        => PlayAsync(key, Define.Sound.Bgm, volume, pitch);

    public async UniTask FadeOutBgmAsync(float duration = 1.5f, System.Threading.CancellationToken ct = default)
    {
        _bgmRequestVersion++;
        _currentBgmKey = null;
        _bgmFadeCts?.Cancel();
        _bgmFadeCts?.Dispose();
        _bgmFadeCts = new System.Threading.CancellationTokenSource();

        using var linkedCts = ct == default
            ? null
            : System.Threading.CancellationTokenSource.CreateLinkedTokenSource(ct, _bgmFadeCts.Token);
        var linkedCt = linkedCts?.Token ?? _bgmFadeCts.Token;

        try
        {
            var src = GetAudioSource(Define.Sound.Bgm);
            if (src == null || !src.isPlaying) return;

            await FadeBgmSourceAsync(src, 0f, duration, linkedCt);
            src.Stop();
            src.clip = null;
            src.volume = 1f;
        }
        catch (System.OperationCanceledException) { }
    }

    /// <summary>현재 BGM을 fadeOutDuration 초 동안 페이드아웃하면서 동시에 다음 클립을 로드한 뒤
    /// 갭 없이 재생을 이어간다. 중첩 호출 시 이전 페이드를 취소하고 새 전환을 시작한다.</summary>
    public async UniTask CrossfadeBgmAsync(string key, float fadeOutDuration = 1.5f, System.Threading.CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key)) return;
        // 같은 곡이 이미 흐르거나 그 곡으로 넘어가는 중이면 그대로 둔다 — 전투방마다 곡이 처음부터 다시 시작하지 않게(12-03)
        var playing = GetAudioSource(Define.Sound.Bgm);
        if (key == _currentBgmKey && playing != null && playing.isPlaying) return;

        _bgmRequestVersion++;
        _currentBgmKey = key;
        _bgmFadeCts?.Cancel();
        _bgmFadeCts?.Dispose();
        _bgmFadeCts = new System.Threading.CancellationTokenSource();

        using var linkedCts = ct == default
            ? null
            : System.Threading.CancellationTokenSource.CreateLinkedTokenSource(ct, _bgmFadeCts.Token);
        var linkedCt = linkedCts?.Token ?? _bgmFadeCts.Token;

        try
        {
            var loadTask = GetOrAddAudioClipAsync(key);

            var src = GetAudioSource(Define.Sound.Bgm);
            if (src != null && src.isPlaying)
            {
                await FadeBgmSourceAsync(src, 0f, fadeOutDuration, linkedCt);
                src.Stop();
                src.clip = null;
                src.volume = 1f;
            }

            var clip = await loadTask;
            if (clip == null) return;

            linkedCt.ThrowIfCancellationRequested();
            Play(clip, Define.Sound.Bgm);
        }
        catch (System.OperationCanceledException) { }
    }

    public UniTask PlayEffectAsync(string key, float volume = 1f, float pitch = 1f)
        => PlayAsync(key, Define.Sound.Effect, volume, pitch);

    /// <summary>
    /// UI 조작음 전용 재생. 효과음과 같은 풀을 쓰되 출력을 Master/UI 그룹으로 빼고
    /// 음량도 UI 채널(<see cref="UiVolume"/>)로 계산한다.
    ///
    /// <para>이 경로가 없을 땐 UI 클릭음이 전부 <see cref="PlayEffectAsync"/>로 나가 SFX 그룹에
    /// 섞였고, 그래서 UI 볼륨은 믹서에 파라미터만 있고 통과하는 소리가 없는 죽은 노브였다.
    /// <c>Define.Sound</c>에 항목을 늘리지 않은 건 그 enum이 전용 AudioSource 배열의 인덱스라
    /// (BGM처럼) 단일 소스가 필요한 채널에만 해당하기 때문이다 — UI는 풀링 재생이면 충분하다.</para>
    /// </summary>
    public async UniTask PlayUiAsync(string key, float volume = 1f, float pitch = 1f)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        var audioClip = await GetOrAddAudioClipAsync(key);
        if (audioClip == null)
            return;

        PlayPooledEffect(audioClip, null, volume, pitch, 0f, 1f, 500f,
                         AudioRolloffMode.Logarithmic, uiChannel: true);
    }

    public async UniTask PlayEffectAtAsync(
        string key,
        Vector3 position,
        float volume = 1f,
        float pitch = 1f,
        float minDistance = 2f,
        float maxDistance = 25f,
        AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        var audioClip = await GetOrAddAudioClipAsync(key);
        PlayEffectAt(audioClip, position, volume, pitch, minDistance, maxDistance, rolloffMode);
    }

    public async UniTask PlayAsync(string key, Define.Sound type = Define.Sound.Effect, float volume = 1f, float pitch = 1f)
    {
        if (string.IsNullOrWhiteSpace(key))
            return;

        int requestVersion;
        if (type == Define.Sound.Bgm)
        {
            _bgmFadeCts?.Cancel(); // 진행 중인 페이드아웃 중단
            requestVersion = ++_bgmRequestVersion;
            _currentBgmKey = key;
        }
        else
        {
            requestVersion = 0;
        }
        var audioClip = await GetOrAddAudioClipAsync(key);

        if (type == Define.Sound.Bgm && requestVersion != _bgmRequestVersion)
            return;

        Play(audioClip, type, volume, pitch);
    }

    public void Play(AudioClip audioClip, Define.Sound type = Define.Sound.Effect, float volume = 1f, float pitch = 1f)
    {
        if (audioClip == null)
            return;

        Init();

        var audioSource = GetAudioSource(type);
        if (audioSource == null)
            return;

        audioSource.pitch = pitch;
        // 채널 음량은 BGM·효과음 모두에 적용한다. 예전엔 BGM만 곱해서, 공용 효과음 소스만
        // 효과음 볼륨 설정을 무시하고 원본 크기로 나갔다(풀 경로는 정상 적용 중).
        audioSource.volume = volume * ChannelScale(type);

        if (type == Define.Sound.Bgm)
        {
            if (audioSource.clip == audioClip && audioSource.isPlaying)
                return;

            audioSource.Stop();
            audioSource.clip = audioClip;
            audioSource.Play();
            return;
        }

        PlayEffect(audioClip, volume, pitch);
    }

    public AudioSource PlayEffect(AudioClip audioClip, float volume = 1f, float pitch = 1f)
    {
        return PlayPooledEffect(audioClip, null, volume, pitch, 0f, 1f, 500f, AudioRolloffMode.Logarithmic);
    }

    /// <summary>재생 중인 AudioSource를 반환한다 — 연결된 이펙트가 먼저 사라지면 호출 측에서 source.Stop()으로 함께 끊을 수 있다.</summary>
    /// <param name="startTime">클립 앞부분의 무음/예비음을 건너뛰고 싶을 때 재생 시작 지점(초)을 지정한다.</param>
    public AudioSource PlayEffectAt(
        AudioClip audioClip,
        Vector3 position,
        float volume = 1f,
        float pitch = 1f,
        float minDistance = 2f,
        float maxDistance = 25f,
        AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic,
        float startTime = 0f)
    {
        return PlayPooledEffect(audioClip, position, volume, pitch, 1f, minDistance, maxDistance, rolloffMode,
            startTime: startTime);
    }

    public void StopBgm()
    {
        _bgmRequestVersion++;

        var audioSource = GetAudioSource(Define.Sound.Bgm);
        if (audioSource == null)
            return;

        audioSource.Stop();
        audioSource.clip = null;
    }

    private async UniTask FadeBgmSourceAsync(AudioSource source, float targetVolume, float duration, System.Threading.CancellationToken ct)
    {
        float start = source.volume;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            source.volume = Mathf.Lerp(start, targetVolume, Mathf.Clamp01(elapsed / duration));
            await UniTask.Yield(PlayerLoopTiming.Update, ct);
        }
        source.volume = targetVolume;
    }

    private async UniTask<AudioClip> GetOrAddAudioClipAsync(string key)
    {
        if (_audioClips.TryGetValue(key, out var cached) && cached != null)
            return cached;

        var addressables = Managers.AddressableManager;
        if (addressables == null)
            return null;

        var audioClip = await addressables.TryLoadAssetAsync<AudioClip>(key);
        if (audioClip == null)
        {
            Debug.LogWarning($"[SoundManager] AudioClip missing. key={key}");
            return null;
        }

        _audioClips[key] = audioClip;
        return audioClip;
    }

    private AudioSource GetAudioSource(Define.Sound type)
    {
        int index = (int)type;
        if (index < 0 || index >= (int)Define.Sound.MaxCount)
            return null;

        return _audioSources[index];
    }

    // 믹서가 있으면 채널 음량은 믹서가 처리 → 소스엔 per-clip 상대볼륨(1f)만.
    // 믹서가 없으면(폴백 — Resources/GameAudioMixer를 못 잡았을 때) 소스 볼륨에 채널 음량을 곱한다.
    // ⚠️ 마스터도 여기서 곱한다. 예전엔 마스터가 믹서 파라미터로만 나가서, 믹서가 없을 때
    //    마스터 볼륨을 어떻게 움직여도 소리가 그대로였다(설정 화면의 죽은 노브).
    private float ChannelScale(Define.Sound type)
    {
        if (_mixer != null)
            return 1f;
        return _masterVolume * (type == Define.Sound.Bgm ? _bgmVolume : _effectVolume);
    }

    /// <summary>UI 채널 음량. 믹서가 있으면 Master/UI 그룹이 처리하므로 소스엔 1f만 준다.</summary>
    private float UiChannelScale() => _mixer != null ? 1f : _masterVolume * _uiVolume;

    /// <summary>폴백 경로에서 재생 중인 BGM 소스에 현재 채널 음량을 다시 적용한다.</summary>
    private void ApplyFallbackBgmVolume()
    {
        var src = GetAudioSource(Define.Sound.Bgm);
        if (src != null) src.volume = ChannelScale(Define.Sound.Bgm);
    }

    /// <summary>편집기에서만 — 이벤트 요청을 확인 도구에 알린다. 빌드에선 호출째 빠진다.</summary>
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private static void TraceEditor(string eventId, string sfxKey)
    {
#if UNITY_EDITOR
        EditorEventRequested?.Invoke(eventId, sfxKey);
#endif
    }

    private static float LinearToDb(float linear)
        => linear <= 0.0001f ? MinVolumeDb : Mathf.Log10(linear) * 20f;

    private AudioMixerGroup FindGroup(string path)
    {
        var groups = _mixer.FindMatchingGroups(path);
        return groups != null && groups.Length > 0 ? groups[0] : null;
    }

    private void RouteExistingSources()
    {
        var bgmSrc = GetAudioSource(Define.Sound.Bgm);
        if (bgmSrc != null) bgmSrc.outputAudioMixerGroup = _bgmGroup;

        var effectSrc = GetAudioSource(Define.Sound.Effect);
        if (effectSrc != null) effectSrc.outputAudioMixerGroup = _sfxGroup;

        foreach (var pooled in _effectPool)
        {
            if (pooled?.Source != null)
                pooled.Source.outputAudioMixerGroup = _sfxGroup;
        }
    }

    private void ApplyAllVolumesToMixer()
    {
        _mixer.SetFloat(kMixerParamMaster, LinearToDb(_masterVolume));
        _mixer.SetFloat(kMixerParamBgm,    LinearToDb(_bgmVolume));
        _mixer.SetFloat(kMixerParamSfx,    LinearToDb(_effectVolume));
        _mixer.SetFloat(kMixerParamUi,     LinearToDb(_uiVolume));
    }

    private void EnsureAudioSource(Transform root, Define.Sound type, bool loop)
    {
        int index = (int)type;
        if (_audioSources[index] != null)
            return;

        string sourceName = type.ToString();
        var child = root.Find(sourceName);
        GameObject go;

        if (child != null)
        {
            go = child.gameObject;
        }
        else
        {
            go = new GameObject(sourceName);
            go.transform.SetParent(root, false);
        }

        var audioSource = go.GetComponent<AudioSource>();
        if (audioSource == null)
            audioSource = go.AddComponent<AudioSource>();

        audioSource.loop = loop;
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        _audioSources[index] = audioSource;
    }

    private void EnsureEffectPool(Transform root)
    {
        if (_effectPoolRoot == null)
        {
            var child = root.Find(EffectPoolRootName);
            if (child == null)
            {
                var go = new GameObject(EffectPoolRootName);
                go.transform.SetParent(root, false);
                _effectPoolRoot = go.transform;
            }
            else
            {
                _effectPoolRoot = child;
            }
        }

        if (_effectPool.Count == 0)
        {
            var existingSources = _effectPoolRoot.GetComponentsInChildren<AudioSource>(true);
            foreach (var source in existingSources)
            {
                source.Stop();
                source.playOnAwake = false;
                source.loop = false;
                source.gameObject.SetActive(false);

                var pooled = new PooledAudioSource { Source = source };
                _effectPool.Add(pooled);
                _availableEffects.Enqueue(pooled);
            }

            _nextPoolId = Mathf.Max(_nextPoolId, _effectPool.Count);
        }

        while (_effectPool.Count < InitialEffectPoolSize)
            _availableEffects.Enqueue(CreatePooledAudioSource());
    }

    /// <summary>재생 중인 풀링 사운드를 정지한다. source.clip이 expectedClip과 다르면 이미 다른 소리로
    /// 재사용된 소스이므로 건드리지 않는다 — 이펙트 수명에 사운드를 묶을 때 사용.</summary>
    public void StopEffect(AudioSource source, AudioClip expectedClip)
    {
        if (source == null || expectedClip == null) return;
        if (source.clip == expectedClip && source.isPlaying)
            source.Stop();
    }

    /// <summary>여러 개의 짧은 이펙트가 동시에 같은 사운드를 트리거할 때(예: 한 구역에 깔리는 잔불 이펙트들)
    /// 개별 재생 대신 구역 전체를 대표하는 루프 사운드 1개로 묶기 위한 API.
    /// 자동 해제되지 않으므로 반드시 StopLoopingEffect로 직접 정지/반환해야 한다.</summary>
    public AudioSource PlayLoopingEffectAt(
        AudioClip audioClip,
        Vector3 position,
        float volume = 1f,
        float pitch = 1f,
        float minDistance = 2f,
        float maxDistance = 25f,
        AudioRolloffMode rolloffMode = AudioRolloffMode.Logarithmic)
    {
        return PlayPooledEffect(audioClip, position, volume, pitch, 1f, minDistance, maxDistance, rolloffMode,
            loop: true, autoRelease: false);
    }

    /// <summary>PlayLoopingEffectAt으로 받은 소스를 정지하고 풀에 반환한다.</summary>
    public void StopLoopingEffect(AudioSource source)
    {
        if (source == null) return;

        var pooled = _effectPool.Find(p => p.Source == source);
        if (pooled == null)
        {
            source.Stop();
            return;
        }

        pooled.Version++;
        ResetPooledSource(pooled);
        _availableEffects.Enqueue(pooled);
    }

    private AudioSource PlayPooledEffect(
        AudioClip audioClip,
        Vector3? position,
        float volume,
        float pitch,
        float spatialBlend,
        float minDistance,
        float maxDistance,
        AudioRolloffMode rolloffMode,
        bool loop = false,
        bool autoRelease = true,
        float startTime = 0f,
        bool uiChannel = false)
    {
        if (audioClip == null)
            return null;

        Init();

        var pooled = GetPooledAudioSource();
        var source = pooled.Source;
        if (source == null)
            return null;

        source.gameObject.SetActive(true);
        source.transform.position = position ?? Vector3.zero;
        source.clip = audioClip;
        source.volume = volume * (uiChannel ? UiChannelScale() : ChannelScale(Define.Sound.Effect));
        // 믹서 없으면 null = 기본 출력. UI는 Master/UI로 빼서 UI 볼륨 슬라이더가 실제로 걸리게 한다.
        source.outputAudioMixerGroup = uiChannel ? _uiGroup : _sfxGroup;
        source.pitch = pitch;
        source.loop = loop;
        source.playOnAwake = false;
        source.spatialBlend = Mathf.Clamp01(spatialBlend);
        source.rolloffMode = rolloffMode;
        source.minDistance = Mathf.Max(0.01f, minDistance);
        source.maxDistance = Mathf.Max(source.minDistance, maxDistance);
        source.time = Mathf.Clamp(startTime, 0f, Mathf.Max(0f, audioClip.length - 0.01f));
        source.Play();

        if (autoRelease)
        {
            float safePitch = Mathf.Max(0.01f, Mathf.Abs(pitch));
            float remainingLength = Mathf.Max(0f, audioClip.length - source.time);
            float releaseDelay = Mathf.Max(MinReleaseDelay, remainingLength / safePitch);
            ReleaseAfterAsync(pooled, pooled.Version, releaseDelay).Forget();
        }

        return source;
    }

    private PooledAudioSource GetPooledAudioSource()
    {
        if (_availableEffects.Count > 0)
        {
            var pooled = _availableEffects.Dequeue();
            pooled.Version++;
            return pooled;
        }

        var created = CreatePooledAudioSource();
        created.Version++;
        return created;
    }

    private PooledAudioSource CreatePooledAudioSource()
    {
        var go = new GameObject($"EffectSource_{_nextPoolId++:00}");
        if (_effectPoolRoot != null)
            go.transform.SetParent(_effectPoolRoot, false);

        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = false;
        source.spatialBlend = 0f;
        source.outputAudioMixerGroup = _sfxGroup; // 믹서 없으면 null = 기본 출력
        go.SetActive(false);

        var pooled = new PooledAudioSource { Source = source };
        _effectPool.Add(pooled);
        return pooled;
    }

    private async UniTaskVoid ReleaseAfterAsync(PooledAudioSource pooled, int sourceVersion, float delay)
    {
        int poolVersion = _effectPoolVersion;

        await UniTask.Delay(System.TimeSpan.FromSeconds(delay), DelayType.UnscaledDeltaTime);

        if (poolVersion != _effectPoolVersion || pooled == null || pooled.Version != sourceVersion)
            return;

        ResetPooledSource(pooled);
        _availableEffects.Enqueue(pooled);
    }

    private static void ResetPooledSource(PooledAudioSource pooled)
    {
        if (pooled?.Source == null)
            return;

        var source = pooled.Source;
        source.Stop();
        source.clip = null;
        source.volume = 1f;
        source.pitch = 1f;
        source.loop = false;
        source.spatialBlend = 0f;
        source.minDistance = 1f;
        source.maxDistance = 500f;
        source.transform.localPosition = Vector3.zero;
        source.gameObject.SetActive(false);
    }
}
