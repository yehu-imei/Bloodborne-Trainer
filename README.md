<div align="center">

<img src="Resources/TrainerIcon.png" alt="Bloodborne Trainer Icon" width="88" />

# Bloodborne v1.09 Plus 35 Trainer

**《血源诅咒》PC（Lantern Engine）v1.09 三十五项内存修改器**

[![Release](https://img.shields.io/github/v/release/yehu-imei/Bloodborne-Trainer?label=Release&color=d4a84f&style=flat-square)](https://github.com/yehu-imei/Bloodborne-Trainer/releases/latest)
[![Game](https://img.shields.io/badge/Bloodborne-v1.09%20(CUSA03173%20%2F%20CUSA03023)-8b2635?style=flat-square)](https://github.com/yehu-imei/Bloodborne-Trainer/releases)
[![Launcher](https://img.shields.io/badge/Lantern%20Engine-0.9.43-4a6fa5?style=flat-square)](#兼容环境)
[![Platform](https://img.shields.io/badge/Windows-x64%20%7C%20.NET%2010%20Single--EXE-2b6cb0?style=flat-square)](#从源码构建)
[![Languages](https://img.shields.io/badge/UI-简体中文%20%2F%20繁體中文%20%2F%20English-2e7d32?style=flat-square)](#界面预览)
[![Author](https://img.shields.io/badge/Author-yehu--imei-6b46c1?style=flat-square)](https://github.com/yehu-imei)

[界面预览](#界面预览) · [发行版下载](https://github.com/yehu-imei/Bloodborne-Trainer/releases/tag/v1.0.9) · [功能列表](#三十五项功能与快捷键) · [使用说明](#快速上手) · [逆向原理](analyze.md) · [从源码构建](#从源码构建)

</div>

---

## 界面预览

<div align="center">
  <img src="docs/screenshot.png" alt="Bloodborne v1.09 Plus 35 Trainer 界面截图" width="820" />
</div>

### 主要特性

- **单文件绿色运行**：基于 .NET 10 WPF 打包为独立单文件 EXE（无需额外安装运行时），即下即用。
- **三语即时切换**：支持 **简体中文 / 繁體中文 / English** 标题栏一键无缝切换。
- **实时状态监控**：自动识别 `bb-probe.exe` 进程，实时显示游戏进入状态、进程 PID、角色名称、等级、生命、耐力、血之回响与灵视数值。
- **全局快捷键控制**：支持标准风灵月影风格快捷键布局，可通过 `Ctrl + Shift + Home` 一键禁用或恢复全部快捷键。
- **内置版本检查**：底部内置 GitHub Release 版本检查与作者主页直达链接。

---

## 兼容环境

| 项目 | 说明 |
| :--- | :--- |
| **适用游戏** | 《血源诅咒》（Bloodborne）PS4 `v1.09`（`CUSA03173` / `CUSA03023` GOTY，兼容 PS4 官方补丁 `v1.00`–`v1.09`） |
| **启动器 / 模拟器** | Lantern Engine `0.9.43` |
| **目标进程名** | `bb-probe.exe` |
| **运行平台** | Windows 10 / 11 (x64) |
| **修改器版本** | `Build.2026.12.07` (`v1.0.9`) |

---

## 快速上手

1. 前往 [**Releases 发行版页面**](https://github.com/yehu-imei/Bloodborne-Trainer/releases/tag/v1.0.9) 下载单文件可执行程序 `Bloodborne.v1.09.Plus.35.Trainer.exe`。
2. 通过 **Lantern Engine** 启动《血源诅咒》（确保游戏进程 `bb-probe.exe` 已运行并加载存档进入游戏）。
3. **以管理员身份运行**修改器（Windows 跨进程内存读写及汇编注入需要管理员权限）。
4. 等待左侧状态栏显示 **已进入游戏** 与角色实时属性后，即可点击开关或按下对应快捷键使用各项功能。

> [!TIP]
> - 全局快捷键开关：`Ctrl + Shift + Home` 可随时一键禁用/启用全部快捷键，避免与游戏或输入法冲突。
> - 修改器默认集成自包含运行时，单文件约 63 MB，无需安装 `.NET Desktop Runtime`。
> - 进行角色等级、基础属性或大幅数值调整前，建议备份游戏存档。

---

## 三十五项功能与快捷键

### 左侧功能栏（生存 / 资源 / 倍率 / 速度 / 传送）

| 快捷键 | 功能名称 | 功能说明 |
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

### 右侧功能栏（属性编辑 / 资源添加 / AI 控制 / 存读档）

| 快捷键 | 功能名称 | 功能说明 |
| :--- | :--- | :--- |
| `Ctrl + Num 1` | 增加 5 活力 / +5 Vitality | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 2` | 增加 5 耐力 / +5 Endurance | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 3` | 增加 5 力量 / +5 Strength | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 4` | 增加 5 技巧 / +5 Skill | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 5` | 增加 5 血质 / +5 Bloodtinge | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 6` | 增加 5 秘法 / +5 Arcane | 增加对应基础属性 5 点，并自动同步人物等级 |
| `Ctrl + Num 7` | 增加灵视 / Add Insight | 增加输入框中指定数量的灵视（上限99） |
| `Ctrl + Num 8` | 增加血之回响 / Add Blood Echoes | 立即按右侧输入框指定的数量增加血之回响 |
| `Ctrl + Num 9` | 恢复满状态 / Full Heal | 立即将玩家当前生命值与耐力值回满 |
| `Alt + Num 1` | 隐身模式 / Stealth Mode | 同时屏蔽敌人的视觉与AI听觉察觉，避免触发警戒 |
| `Alt + Num 2` | 无声移动 / Silent Movement | 消除敌人对奔跑、翻滚等动作脚步声的AI感知 |
| `Alt + Num 3` | 敌人不攻击 / Enemies Don't Attack | 敌人可以移动或警戒，但不会主动发起攻击 |
| `Alt + Num 4` | 冻结敌人 AI / Freeze Enemy AI | 冻结全部敌人的 AI 思考，使其保持原地静止 |
| `F4` | 一键存档 / Quick Save | 在游戏内触发实时存档并备份到快速存档槽 |
| `F5` | 一键读档 / Quick Load | 自动返回标题界面并读取存档 |
| `F6` | 撤销读档 / Undo Quick Load | 回到上次读取存档前的游戏存档 |

---

## 逆向分析与技术参考

修改器各功能的特征码定位、指针链路与注入 Hook 原理整理在 [**analyze.md**](analyze.md)，可供学习与二次开发参考。

---

## 从源码构建

构建环境要求：**Windows x64** 与 **.NET 10 SDK**：

```powershell
git clone https://github.com/yehu-imei/Bloodborne-Trainer.git
cd Bloodborne-Trainer
dotnet publish src/BloodborneTrainer/BloodborneTrainer.csproj -c Release
```

发布完成后，单文件可执行程序将生成在 `src\BloodborneTrainer\bin\Release\net10.0-windows7.0\win-x64\publish\` 目录下。

---

<div align="center">

Made by [**yehu-imei**](https://github.com/yehu-imei)

</div>
