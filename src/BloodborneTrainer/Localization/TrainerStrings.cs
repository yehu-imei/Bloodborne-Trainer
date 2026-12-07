using System.Collections.Generic;

namespace BloodborneTrainer.Localization;

public enum TrainerLanguage
{
    Simplified,
    Traditional,
    English
}

public static class TrainerStrings
{
    private static readonly Dictionary<string, (string zhHans, string zhHant, string en)> Map = new()
    {
        ["Title"] = ("《血源诅咒》", "《血源詛咒》", "Bloodborne"),
        ["Subtitle"] = ("v1.09 三十二项修改器", "v1.09 三十二項修改器", "v1.09 Plus 32 Trainer"),
        ["ProcessLabel"] = ("游戏进程名:", "遊戲進程名:", "Process:"),
        ["PidLabel"] = ("进程 ID:", "進程 ID:", "Process ID:"),
        ["GameVerLabel"] = ("游戏版本:", "遊戲版本:", "Game Version:"),
        ["LauncherLabel"] = ("启动器版本:", "啟動器版本:", "Launcher:"),
        ["TargetVersionLabel"] = ("适用版本:", "適用版本:", "Supported:"),
        ["TargetVersionValue"] = ("v1.09 (PS4 v1.00~1.09)", "v1.09 (PS4 v1.00~1.09)", "v1.09 (PS4 v1.00-1.09)"),
        ["AuthorLine"] = ("作者: yehu_imei", "作者: yehu_imei", "Author: yehu_imei"),
        ["TrainerVersionLine"] = ("修改器版本: Build.2026.12.07", "修改器版本: Build.2026.12.07", "Version: Build.2026.12.07"),
        ["CheckUpdateBtn"] = ("检查修改器版本 (√)", "檢查修改器版本 (√)", "Check for Updates (√)"),
        ["UpdateChecking"] = ("正在检查 GitHub 更新...", "正在檢查 GitHub 更新...", "Checking GitHub releases..."),
        ["UpdateLatest"] = ("已是最新版本 ({0})", "已是最新版本 ({0})", "Up to date ({0})"),
        ["UpdateAvailable"] = ("发现新版本 {0}，点击前往下载", "發現新版本 {0}，點擊前往下載", "New release {0} available"),
        ["UpdateNoRelease"] = ("仓库已连接，暂未发布新版本", "倉庫已連接，暫未發布新版本", "No newer release published"),
        ["UpdateFailed"] = ("检查失败，点击打开 Releases 页面", "檢查失敗，點擊打開 Releases 頁面", "Check failed, click to open Releases"),
        ["StatusAttached"] = ("已连接游戏", "已連接遊戲", "Attached"),
        ["StatusWaiting"] = ("等待游戏启动...", "等待遊戲啟動...", "Waiting for game..."),
        ["StatusInGame"] = ("已进入游戏", "已進入遊戲", "In-Game"),
        ["StatusMenu"] = ("请在主菜单读取存档", "請在主菜單讀取存檔", "Load save to read stats"),
        ["TelemetryHeader"] = ("角色实时状态", "角色實時狀態", "Hunter Stats"),
        ["CharName"] = ("角色", "角色", "Name"),
        ["Level"] = ("等级", "等級", "Level"),
        ["Hp"] = ("生命", "生命", "HP"),
        ["Stamina"] = ("耐力", "耐力", "Stamina"),
        ["Echoes"] = ("血之回响", "血之迴響", "Echoes"),
        ["Insight"] = ("灵视", "靈視", "Insight"),
        ["HeaderHotkey"] = ("快捷键", "快捷鍵", "Hotkeys"),
        ["HeaderFeature"] = ("功能列表", "功能列表", "Options"),
        ["FooterNote"] = (
            "其他说明：Ctrl + Shift + Home 禁用/启用全部快捷键",
            "其他說明：Ctrl + Shift + Home 禁用/啟用全部快捷鍵",
            "Note: Ctrl + Shift + Home toggles all hotkeys"
        ),
        ["HotkeysOn"] = ("快捷键: 已启用", "快捷鍵: 已啟用", "Hotkeys: ON"),
        ["HotkeysOff"] = ("快捷键: 已禁用", "快捷鍵: 已禁用", "Hotkeys: OFF"),

        // Hotkeys
        ["HK_Num1"] = ("数字键 1", "數字鍵 1", "Num 1"),
        ["HK_Num2"] = ("数字键 2", "數字鍵 2", "Num 2"),
        ["HK_Num3"] = ("数字键 3", "數字鍵 3", "Num 3"),
        ["HK_Num4"] = ("数字键 4", "數字鍵 4", "Num 4"),
        ["HK_Num5"] = ("数字键 5", "數字鍵 5", "Num 5"),
        ["HK_Num6"] = ("数字键 6", "數字鍵 6", "Num 6"),
        ["HK_Num7"] = ("数字键 7", "數字鍵 7", "Num 7"),
        ["HK_Num8"] = ("数字键 8", "數字鍵 8", "Num 8"),
        ["HK_Num9"] = ("数字键 9", "數字鍵 9", "Num 9"),
        ["HK_Num0"] = ("数字键 0", "數字鍵 0", "Num 0"),
        ["HK_NumDot"] = ("数字键 .", "數字鍵 .", "Num ."),
        ["HK_NumPlus"] = ("数字键 +", "數字鍵 +", "Num +"),
        ["HK_NumMinus"] = ("数字键 -", "數字鍵 -", "Num -"),
        ["HK_PageUp"] = ("PageUp", "PageUp", "PageUp"),
        ["HK_End"] = ("End", "End", "End"),
        ["HK_PageDown"] = ("PageDown", "PageDown", "PageDown"),
        ["HK_F1"] = ("F1", "F1", "F1"),
        ["HK_F2"] = ("F2", "F2", "F2"),
        ["HK_F3"] = ("F3", "F3", "F3"),
        ["HK_Alt1"] = ("Alt+数字键 1", "Alt+數字鍵 1", "Alt+Num 1"),
        ["HK_Alt2"] = ("Alt+数字键 2", "Alt+數字鍵 2", "Alt+Num 2"),
        ["HK_Alt3"] = ("Alt+数字键 3", "Alt+數字鍵 3", "Alt+Num 3"),
        ["HK_Alt4"] = ("Alt+数字键 4", "Alt+數字鍵 4", "Alt+Num 4"),
        ["HK_Ctrl1"] = ("Ctrl+数字键 1", "Ctrl+數字鍵 1", "Ctrl+Num 1"),
        ["HK_Ctrl2"] = ("Ctrl+数字键 2", "Ctrl+數字鍵 2", "Ctrl+Num 2"),
        ["HK_Ctrl3"] = ("Ctrl+数字键 3", "Ctrl+數字鍵 3", "Ctrl+Num 3"),
        ["HK_Ctrl4"] = ("Ctrl+数字键 4", "Ctrl+數字鍵 4", "Ctrl+Num 4"),
        ["HK_Ctrl5"] = ("Ctrl+数字键 5", "Ctrl+數字鍵 5", "Ctrl+Num 5"),
        ["HK_Ctrl6"] = ("Ctrl+数字键 6", "Ctrl+數字鍵 6", "Ctrl+Num 6"),
        ["HK_Ctrl7"] = ("Ctrl+数字键 7", "Ctrl+數字鍵 7", "Ctrl+Num 7"),
        ["HK_Ctrl8"] = ("Ctrl+数字键 8", "Ctrl+數字鍵 8", "Ctrl+Num 8"),
        ["HK_Ctrl9"] = ("Ctrl+数字键 9", "Ctrl+數字鍵 9", "Ctrl+Num 9"),

        // Clean Option Names
        ["F_GodMode"] = ("无敌模式", "無敵模式", "God Mode"),
        ["F_InfHealth"] = ("无限生命", "無限生命", "Infinite Health"),
        ["F_InfStamina"] = ("无限耐力", "無限耐力", "Infinite Stamina"),
        ["F_InfBullets"] = ("无限子弹", "無限子彈", "Infinite Bullets"),
        ["F_InfItems"] = ("物品不减", "物品不減", "Infinite Items"),
        ["F_NoRally"] = ("虚血不衰减", "虛血不衰減", "No Rally Decay"),
        ["F_KeepEchoes"] = ("死亡不掉回响", "死亡不掉迴響", "Keep Echoes on Death"),
        ["F_MaxDrop"] = ("100% 掉宝率", "100% 掉寶率", "100% Drop Rate"),
        ["F_InfEchoes"] = ("无限血之回响", "無限血之迴響", "Infinite Blood Echoes"),
        ["F_OneHitKill"] = ("一击必杀", "一擊必殺", "One-Hit Kill"),
        ["F_AddEchoes"] = ("增加血之回响", "增加血之迴響", "Add Blood Echoes"),
        ["F_DmgMult"] = ("伤害倍率", "傷害倍率", "Damage Multiplier"),
        ["F_EchoesMult"] = ("血之回响倍率", "血之迴響倍率", "Echoes Multiplier"),
        ["F_PlayerSpeed"] = ("玩家动作速度", "玩家動作速度", "Player Action Speed"),
        ["F_MoveSpeed"] = ("玩家移动速度", "玩家移動速度", "Player Move Speed"),
        ["F_GameSpeed"] = ("设置游戏速度", "設置遊戲速度", "Game Speed"),
        ["F_SavePos"] = ("保存位置", "保存位置", "Save Location"),
        ["F_Teleport"] = ("瞬间转移", "瞬間轉移", "Teleport"),
        ["F_UndoTp"] = ("撤销瞬移", "撤銷瞬移", "Undo Teleport"),
        ["F_Stealth"] = ("隐身模式", "隱身模式", "Stealth Mode"),
        ["F_Silent"] = ("无声移动", "無聲移動", "Silent Movement"),
        ["F_NoAttack"] = ("敌人不攻击", "敵人不攻擊", "Enemies Don't Attack"),
        ["F_FreezeAi"] = ("冻结敌人 AI", "凍結敵人 AI", "Freeze Enemy AI"),
        ["F_AddVit"] = ("增加 5 活力", "增加 5 活力", "+5 Vitality"),
        ["F_AddEnd"] = ("增加 5 耐力", "增加 5 耐力", "+5 Endurance"),
        ["F_AddStr"] = ("增加 5 力量", "增加 5 力量", "+5 Strength"),
        ["F_AddSkl"] = ("增加 5 技巧", "增加 5 技巧", "+5 Skill"),
        ["F_AddBlt"] = ("增加 5 血质", "增加 5 血質", "+5 Bloodtinge"),
        ["F_AddArc"] = ("增加 5 秘法", "增加 5 秘法", "+5 Arcane"),
        ["F_AddInsight"] = ("增加 10 灵视", "增加 10 靈視", "+10 Insight"),
        ["F_FreezeInsight"] = ("锁定灵视", "鎖定靈視", "Freeze Insight"),
        ["F_HealNow"] = ("恢复满状态", "恢復滿狀態", "Full Heal"),

        // Detailed Hover Tooltips (no trailing period)
        ["Tip_InfHealth"] = ("生命值不会减少，依然会被击中", "生命值不會減少，依然會被擊中", "HP never decreases, though you can still be hit"),
        ["Tip_GodMode"] = ("不会受到攻击判定，敌人攻击直接穿透玩家", "不會受到攻擊判定，敵人攻擊直接穿透玩家", "Attacks pass straight through the player with zero hit detection"),
        ["Tip_InfStamina"] = ("精力保持满值，攻击、闪避、奔跑均不消耗耐力", "精力保持滿值，攻擊、閃避、奔跑均不消耗耐力", "Stamina stays full during attacks, dodges, and sprinting"),
        ["Tip_InfBullets"] = ("消耗水银子弹与秘法道具时不会减少使用次数", "消耗水銀子彈與秘法道具時不會減少使用次數", "Firing guns or casting Hunter Tools will not consume bullets"),
        ["Tip_InfItems"] = ("防止使用血瓶、纸张等消耗品时数量减少", "防止使用血瓶、紙張等消耗品時數量減少", "Prevents blood vials, papers, and consumables from decreasing on use"),
        ["Tip_NoRally"] = ("受击后出现的橙色可回复虚血槽不会随时间消退", "受擊後出現的橙色可回復虛血槽不會隨時間消退", "Rally (HP regain) window will not decay over time"),
        ["Tip_KeepEchoes"] = ("角色死亡时不会清空身上当前持有的血之回响", "角色死亡時不會清空身上當前持有的血之迴響", "Blood Echoes are preserved when you die instead of dropping to zero"),
        ["Tip_MaxDrop"] = ("在掉落判定中注入极高物品发现力倍率", "在掉落判定中注入極高物品發現力倍率", "Forces an ultra-high Item Discovery multiplier during enemy loot rolls"),
        ["Tip_InfEchoes"] = ("消耗血之回响时，数量不会减少", "消耗血之迴響時，數量不會減少", "Spending Blood Echoes will not reduce your current total"),
        ["Tip_AddEchoes"] = ("立即按右侧输入框指定的数量增加血之回响", "立即按右側輸入框指定的數量增加血之迴響", "Immediately adds the specified amount of Blood Echoes"),
        ["Tip_SavePos"] = ("保存玩家当前所处世界的三维坐标位置", "保存玩家當前所處世界的三維座標位置", "Saves your current world coordinates"),
        ["Tip_Teleport"] = ("传送到上一次保存的位置，并记录传送前坐标", "傳送到上一次保存的位置，並記錄傳送前座標", "Teleports to the saved location and records your previous position"),
        ["Tip_UndoTp"] = ("返回上一次瞬间转移之前的世界坐标位置", "返回上一次瞬間轉移之前的世界座標位置", "Returns to your position prior to the last teleport"),
        ["Tip_PlayerSpeed"] = ("独立调整玩家的各种动作速率", "獨立調整玩家的各種動作速率", "Independently scales the player's action speed"),
        ["Tip_MoveSpeed"] = ("独立调整玩家的移动速率", "獨立調整玩家的移動速率", "Independently scales the player's movement speed"),
        ["Tip_GameSpeed"] = ("调整整个游戏的全局时间流逝倍率", "調整整個遊戲的全局時間流逝倍率", "Scales the global simulation speed across the entire game"),
        ["Tip_Stealth"] = ("敌人视觉无法察觉玩家存在，靠近也不易触发仇恨", "敵人視覺無法察覺玩家存在，靠近也不易觸發仇恨", "Makes you invisible to enemy sight detection"),
        ["Tip_Silent"] = ("消除奔跑、翻滚等动作产生的脚步声", "消除奔跑、翻滾等動作產生的腳步聲", "Eliminates footstep sounds from sprinting and rolling"),
        ["Tip_NoAttack"] = ("敌人可以移动或警戒，但不会主动发起攻击", "敵人可以移動或警戒，但不會主動發起攻擊", "Enemies can patrol or look around but will not attack"),
        ["Tip_FreezeAi"] = ("冻结全部敌人的 AI 思考，使其保持原地静止", "凍結全部敵人的 AI 思考，使其保持原地靜止", "Freezes enemy AI updates completely"),
        ["Tip_Stat"] = ("增加对应基础属性 5 点，并自动同步人物等级", "增加對應基礎屬性 5 點，並自動同步人物等級", "Adds 5 points to this attribute and automatically syncs Blood Level"),
        ["Tip_AddInsight"] = ("立即增加 10 点灵视（安全上限锁定为 99）", "立即增加 10 點靈視（安全上限鎖定為 99）", "Immediately adds 10 Insight (capped safely at 99)"),
        ["Tip_FreezeInsight"] = ("消费或被吸灵视不会减少", "消費或被吸靈視不會減少", "Insight will not decrease when spent or drained"),
        ["Tip_HealNow"] = ("立即将玩家当前生命值与耐力值回满", "立即將玩家當前生命值與耐力值回滿", "Instantly refills HP and Stamina to maximum"),
        ["Tip_OneHitKill"] = ("每次有效攻击直接清空目标生命值", "每次有效攻擊直接清空目標生命值", "Empties target HP on any valid attack"),
        ["Tip_DmgMult"] = ("按设置倍率放大玩家对敌人造成的伤害", "按設置倍率放大玩家對敵人造成的傷害", "Multiplies player damage dealt to enemies by the configured factor"),
        ["Tip_EchoesMult"] = ("按设置倍率放大击杀敌人或使用道具获得的血之回响", "按設置倍率放大擊殺敵人或使用道具獲得的血之迴響", "Multiplies Blood Echoes gained from enemies and items")
    };

    public static string Get(string key, TrainerLanguage lang)
    {
        if (!Map.TryGetValue(key, out var entry))
            return key;
        return lang switch
        {
            TrainerLanguage.Traditional => entry.zhHant,
            TrainerLanguage.English => entry.en,
            _ => entry.zhHans
        };
    }
}
