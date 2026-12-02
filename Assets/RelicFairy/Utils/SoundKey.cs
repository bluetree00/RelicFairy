public static class SoundKey
{
    public static class Bgm
    {
        public const string Logo     = "bgm_logo";
        public const string Lobby    = "bgm_lobby";
        public const string InGame   = "bgm_ingame";
        public const string Boss     = "bgm_boss";
        public const string Result   = "bgm_result";

        // 12-03 챕터 곡(바탕화면 「RelicFairy BGM」 · Sound/BGM) — 주소 BGM_Ch{n}_{자리}
        public const string Refinery = "BGM_Refinery";   // 정제소 화면
        public const string Ending   = "BGM_Ending";     // 4챕터 보스 처치 뒤
        /// <summary>전투방.</summary>
        public static string Field(int chapter)    => $"BGM_Ch{Ch(chapter)}_Field";
        /// <summary>전투 없는 방(쉼터 · 대장간 · 상점 · 정제소 방 등).</summary>
        public static string Rest(int chapter)     => $"BGM_Ch{Ch(chapter)}_Rest";
        /// <summary>정예 보스 방 — 1챕터는 곡이 없어 전투방 곡.</summary>
        public static string MidBoss(int chapter)  => Ch(chapter) == 1 ? Field(1) : $"BGM_Ch{Ch(chapter)}_MidBoss";
        /// <summary>보스 앞 · 보스 처치 뒤 다음 챕터로 넘어가기 전까지.</summary>
        public static string BossRoad(int chapter) => $"BGM_Ch{Ch(chapter)}_BossRoad";
        /// <summary>보스전.</summary>
        public static string BossFight(int chapter) => $"BGM_Ch{Ch(chapter)}_Boss";

        private static int Ch(int chapter) => chapter < 1 ? 1 : chapter > 4 ? 4 : chapter;
    }

    public static class Sfx
    {
        // Player
        public const string PlayerAttack = "sfx_player_attack";
        public const string PlayerHit    = "sfx_player_hit";
        public const string PlayerHitMedium = "sfx_player_hit_medium";   // 피격 중(기존 3단계 중 가운데) — 인트로 피격 · 놀이 실패(10-12)
        public const string PlayerDie    = "sfx_player_die";
        public const string PlayerDash   = "sfx_player_dash";
        public const string PlayerJump   = "sfx_player_jump";

        // Monster
        public const string MonsterHit    = "sfx_monster_hit";
        public const string MonsterHit1   = "sfx_monster_hit1";
        public const string MonsterHit2   = "sfx_monster_hit2";
        public const string MonsterHit3   = "sfx_monster_hit3";
        public const string MonsterDie    = "sfx_monster_die";
        public const string MonsterAttack = "sfx_monster_attack";

        // Room
        public const string RoomClear = "sfx_room_clear";
        public const string DoorOpen  = "sfx_door_open";

        // Cinematic
        public const string OpenDoor = "OpenDoor";

        // Item / Economy
        public const string ItemPickup = "sfx_item_pickup";
        public const string GoldPickup = "sfx_gold_pickup";

        // UI
        public const string UiClick  = "sfx_ui_click";
        public const string UiHover  = "sfx_ui_hover";
        public const string UiButton = "Button";
    }
}
