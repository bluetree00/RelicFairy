using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

/// <summary>
/// 12-03 챕터 곡(바탕화면 「RelicFairy BGM」 → Sound/BGM) — 가져오기 설정을 기존 곡(Ch1_Map)과 같게 맞추고
/// 파일 이름 그대로 Addressables(Default Local Group)에 올린다. 주소는 <see cref="SoundKey.Bgm"/>이 쓴다.
/// </summary>
public static class BgmImport1203Editor
{
    private const string Folder = "Assets/RelicFairy/Sound/BGM";

    [MenuItem("RelicFairy/Sound/12-03 챕터 곡 등록 (가져오기 설정 · Addressables)")]
    private static void Register()
    {
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null) { Debug.LogError("[BGM1203] Addressables 설정 없음"); return; }
        var group = settings.DefaultGroup;

        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { Folder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(path) is AudioImporter imp)
            {
                // 기존 BGM(Ch1_Map)과 같은 값 — 스트리밍 · Vorbis 0.6 · 미리 읽지 않음 · 백그라운드 로드 · 정규화
                var s = imp.defaultSampleSettings;
                s.loadType          = AudioClipLoadType.Streaming;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality           = 0.6f;
                s.preloadAudioData  = false;
                imp.defaultSampleSettings = s;
                imp.loadInBackground = true;
                imp.forceToMono      = false;
                imp.SaveAndReimport();
            }

            var entry = settings.CreateOrMoveEntry(guid, group, false, false);
            entry.address = System.IO.Path.GetFileNameWithoutExtension(path);
            n++;
            Debug.Log($"[BGM1203] {entry.address} ← {path}");
        }

        settings.SetDirty(AddressableAssetSettings.ModificationEvent.EntryMoved, null, true);
        AssetDatabase.SaveAssets();
        Debug.Log($"[BGM1203] 끝 — {n}곡 등록");
    }
}
