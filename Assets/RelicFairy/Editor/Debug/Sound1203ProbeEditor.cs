using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;

/// <summary>
/// 12-03 소리 확인 — 「보스 등장 때 소리 설정이 처음 값으로 돌아간다 · 0인데 크게 난다」 · 챕터 곡 전환.
/// 0.25초마다 지금 곡 · BGM 소스 · 믹서 값 · 저장된 볼륨 · 믹서를 거치지 않고 나는 소리를 보고, 바뀐 것만 Temp/sound1203.txt에 적는다.
/// </summary>
public static class Sound1203ProbeEditor
{
    private const string Root = "RelicFairy/Debug/12-03 소리/";
    private const string OutPath = "Temp/sound1203.txt";
    private static readonly string[] MixerParams = { "MasterVolume", "BgmVolume", "SfxVolume", "UiVolume" };
    private static readonly string[] PrefKeys = { "sound_master_vol", "sound_bgm_vol", "sound_effect_vol", "sound_ui_vol" };

    private static bool s_on;
    private static double s_next, s_t0;
    private static string s_last;
    private static readonly StringBuilder s_log = new();

    [MenuItem(Root + "1 켜기 (플레이 중)")]
    private static void On()
    {
        if (!EditorApplication.isPlaying || s_on) return;
        s_on = true; s_t0 = EditorApplication.timeSinceStartup; s_next = 0; s_last = null;
        s_log.Clear().AppendLine("12-03 소리 확인");
        EditorApplication.update += Tick;
        Debug.Log("[Sound1203] 켜짐");
    }

    [MenuItem(Root + "2 볼륨 0으로 (저장 안 함 · 플레이 중)")]
    private static void Mute()
    {
        var s = Managers.Sound;
        if (s == null) return;
        s.SetMasterVolume(0f, save: false);
        s.SetBgmVolume(0f, save: false);
        s.SetEffectVolume(0f, save: false);
        s.SetUiVolume(0f, save: false);
        s_log.AppendLine($"{Now():0.0}  ── 볼륨 0으로(저장 안 함)");
        Debug.Log("[Sound1203] 볼륨 0");
    }

    [MenuItem(Root + "3 끄기 · 기록")]
    private static void Off()
    {
        if (!s_on) return;
        s_on = false;
        EditorApplication.update -= Tick;
        File.WriteAllText(OutPath, s_log.ToString());
        Debug.Log($"[Sound1203] 끝 → {OutPath}");
    }

    private static double Now() => EditorApplication.timeSinceStartup - s_t0;

    private static void Tick()
    {
        if (!EditorApplication.isPlaying) { Off(); return; }
        if (EditorApplication.timeSinceStartup < s_next) return;
        s_next = EditorApplication.timeSinceStartup + 0.25;

        var s = Managers.Sound;
        var sb = new StringBuilder();
        if (s != null)
        {
            sb.Append($"곡 {s.CurrentBgmKey ?? "-"} · 설정 M{s.MasterVolume:0.00} B{s.BgmVolume:0.00} S{s.EffectVolume:0.00} U{s.UiVolume:0.00}");
            var root = GameObject.Find("@Sound");
            var bgm = root != null ? root.transform.Find("Bgm")?.GetComponent<AudioSource>() : null;
            if (bgm != null) sb.Append($" · BGM소스 {(bgm.clip != null ? bgm.clip.name : "-")} v{bgm.volume:0.00} {(bgm.isPlaying ? "재생" : "정지")} 출력 {(bgm.outputAudioMixerGroup != null ? bgm.outputAudioMixerGroup.name : "없음")}");
        }
        AudioMixer mixer = null;
        foreach (var src in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (src.outputAudioMixerGroup != null) { mixer = src.outputAudioMixerGroup.audioMixer; break; }
        if (mixer != null)
        {
            sb.Append($" · 믹서({mixer.GetInstanceID()})");
            foreach (var p in MixerParams) sb.Append(mixer.GetFloat(p, out var db) ? $" {p[0]}{db:0}dB" : $" {p[0]}?");
        }
        sb.Append(" · 저장값");
        foreach (var k in PrefKeys) sb.Append(PlayerPrefs.HasKey(k) ? $" {PlayerPrefs.GetFloat(k):0.00}" : " 없음");
        sb.Append($" · 리스너 {AudioListener.volume:0.00}{(AudioListener.pause ? " 멈춤" : "")}");

        // 믹서를 거치지 않고 소리 나는 소스 — 설정이 0이어도 그대로 들린다
        foreach (var src in Object.FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
            if (src.isPlaying && src.outputAudioMixerGroup == null && src.volume > 0.01f)
                sb.Append($"\n      ⚠ 믹서 없음: {Path(src.transform)} · {(src.clip != null ? src.clip.name : "-")} v{src.volume:0.00}");

        string line = sb.ToString();
        if (line == s_last) return;
        s_last = line;
        s_log.AppendLine($"{Now():0.0}  {line}");
    }

    private static string Path(Transform t)
    {
        string p = t.name;
        for (var c = t.parent; c != null; c = c.parent) p = c.name + "/" + p;
        return p;
    }
}
