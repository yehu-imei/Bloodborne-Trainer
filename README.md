# Bloodborne v1.09 Plus 32 Trainer

Windows WPF single-EXE memory trainer for **PS4 Bloodborne v1.09 (`CUSA03173` / `CUSA03023` GOTY, official PS4 patches `v1.00`–`v1.09`)** running via **Lantern Engine (`0.9.43`, `bb-probe.exe`)**.

- **Author**: `yehu_imei`
- **Build**: `Build.2026.12.07` (`v1.09`)
- **Supported Languages**: 简体中文 / 繁體中文 / English

## Features & Hotkeys (32 Options)

### Left Column
| Hotkey | Option | Description |
| :--- | :--- | :--- |
| `Num 1` | 无敌模式 / God Mode | 不会受到攻击判定，敌人攻击直接穿透玩家 |
| `Num 2` | 无限生命 / Infinite Health | 生命值保持满值，依然会被击中 |
| `Num 3` | 无限耐力 / Infinite Stamina | 精力保持满值，攻击、闪避、奔跑均不消耗耐力 |
| `Num 4` | 无限子弹 / Infinite Bullets | 消耗水银子弹与秘法道具时不会减少使用次数 |
| `Num 5` | 物品不减 / Infinite Items | 防止使用血瓶、纸张等消耗品时数量减少 |
| `Num 6` | 虚血不衰减 / No Rally Decay | 受击后出现的橙色可回复虚血槽不会随时间消退 |
| `Num 7` | 死亡不掉回响 / Keep Echoes on Death | 角色死亡时不会清空身上当前持有的血之回响 |
| `Num 8` | 锁定血之回响 / Lock Blood Echoes | 消耗血之回响时，数量不会减少 |
| `Num 9` | 100% 掉宝率 / 100% Drop Rate | 去除掉落表空选项权重，必出可用道具或装备 |
| `Num 0` | 一击必杀 / One-Hit Kill | 每次有效攻击直接清空目标生命值 |
| `Num .` | 锁定灵视 / Freeze Insight | 消费或被吸灵视不会减少 |
| `Num +` | 伤害倍率 / Damage Multiplier | 按设置倍率放大玩家对敌人造成的伤害 |
| `Num -` | 血之回响倍率 / Echoes Multiplier | 按设置倍率放大击杀敌人或使用道具获得的血之回响 |
| `PageUp` | 玩家动作速度 / Player Action Speed | 独立调整玩家的各种动作速率 |
| `End` | 玩家移动速度 / Player Move Speed | 独立调整玩家的移动速率 |
| `PageDown` | 设置游戏速度 / Game Speed | 调整整个游戏的全局时间流逝倍率 |
| `F1` | 保存位置 / Save Location | 保存玩家当前所处世界的三维坐标位置 |
| `F2` | 瞬间转移 / Teleport | 传送到上一次保存的位置，并记录传送前坐标 |
| `F3` | 撤销瞬移 / Undo Teleport | 返回上一次瞬间转移之前的世界坐标位置 |

### Right Column
| Hotkey | Option | Description |
| :--- | :--- | :--- |
| `Ctrl + Num 1` | 增加 5 活力 / +5 Vitality | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 2` | 增加 5 耐力 / +5 Endurance | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 3` | 增加 5 力量 / +5 Strength | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 4` | 增加 5 技巧 / +5 Skill | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 5` | 增加 5 血质 / +5 Bloodtinge | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 6` | 增加 5 秘法 / +5 Arcane | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 7` | 增加灵视 / Add Insight | 增加输入框中指定数量的灵视（上限99） |
| `Ctrl + Num 8` | 增加血之回响 / Add Blood Echoes | 立即按右侧输入框指定的数量增加血之回响 |
| `Ctrl + Num 9` | 恢复满状态 / Full Heal | 立即将玩家当前生命值与耐力值回满，并清除未回复虚血 |
| `Alt + Num 1` | 隐身模式 / Stealth Mode | 同时屏蔽敌人的视觉与AI听觉察觉，避免触发警戒 |
| `Alt + Num 2` | 无声移动 / Silent Movement | 消除敌人对奔跑、翻滚等动作脚步声的AI感知（本地音效仍保留） |
| `Alt + Num 3` | 敌人不攻击 / Enemies Don't Attack | 敌人可以移动或警戒，但不会主动发起攻击 |
| `Alt + Num 4` | 冻结敌人 AI / Freeze Enemy AI | 冻结全部敌人的 AI 思考，使其保持原地静止 |

> `Ctrl + Shift + Home`: Toggle all global hotkeys on/off.

## Build from Source

Requires **.NET 10 SDK** on Windows x64:

```powershell
dotnet publish src/BloodborneTrainer/BloodborneTrainer.csproj -c Release
```
