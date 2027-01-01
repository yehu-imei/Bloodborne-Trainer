# Bloodborne (CUSA03173 v1.09) 逆向分析与修改器实现文档

本文档记录 `Bloodborne v1.09 Plus 32 Trainer` 的完整逆向分析结论、内存结构偏移、指令 Hook 点、Code Cave 设计方案与常见踩坑点，供后续研究、移植或二次开发参考。

- **分析目标**：PS4《血源诅咒》（`Bloodborne`）`CUSA03173` / `v1.09` 完整主体代码（本地 `eboot.elf`）
- **运行宿主**：`Lantern Engine`（实测 `0.9.43` / `bb-probe.exe`）
- **基址基准**：文档中所有偏移均相对于 Guest ELF 映射基址 `GuestBase`（通常为 `0x800000000`）

---

## 1. 运行时进程映射与基址定位

### 1.1 Guest ELF 基址查找
在 Windows 宿主进程 `bb-probe.exe` 中，PS4 的 `eboot.elf` 被整体映射到一个可读写的虚拟地址区间。修改器（[`Win32Memory.cs`](src/BloodborneTrainer/Native/Win32Memory.cs)）通过以下方式定位 `GuestBase`：
1. 优先探测默认映射地址 `0x800000000` 处的字节是否匹配 ELF 头起始的动态链接器路径特征 `/libexec/ld-elf`。
2. 若默认地址不匹配，则使用 `VirtualQueryEx` 枚举 `0x400000000 .. 0x2000000000` 区间内 `MEM_COMMIT` 且大小 `>= 0x4000` 的内存页首地址，校验 `/libexec/ld-elf` 特征串。

### 1.2 代码间隙（Code Cave 宿主区间）
分析 `eboot.elf` 的 Program Header 可知：
- `PT_LOAD[0]`（代码段）：文件偏移 `0x4000`，虚拟地址 `0x0`，文件大小 `0x50D96DC`
- `PT_LOAD[1]`（数据段）：起始虚拟地址 `0x50DC000`

在 `0x050D96DC .. 0x050DC000` 之间存在约 `0x2924` 字节的全零对齐填充区。由于它与所有游戏 `.text` 代码段的距离均在 2GB 以内，修改器直接使用 **`CaveBaseOffset = 0x050DB000`（`CaveTotalSize = 0x1000`，即 `0x050DB000 .. 0x050DC000`）** 并通过 `VirtualProtectEx(..., PAGE_EXECUTE_READWRITE)` 赋权，从而无需跨段 `VirtualAllocEx` + 14 字节绝对跳转跳板，所有 Hook 均可使用紧凑的 5 字节 `E9 rel32` 近跳转及 `[rip + rel32]` 访存。

### 1.3 版本与启动器探测
[`RuntimeEnvironmentDetector.cs`](src/BloodborneTrainer/Services/RuntimeEnvironmentDetector.cs) 通过宿主进程路径向上回溯游戏根目录：
- 读取 `CUSA*/sce_sys/param.sfo`（`PSF` 头结构，解析 `TITLE_ID` 与 `APP_VER`）获取游戏版本（如 `v1.09 (CUSA03173)`）；
- 依次读取根目录 `package.json` 的 `version` 字段、`Lantern Engine.exe` 或 `Bloodborne.Launcher.exe` 的文件版本信息获取启动器名称与版本。

---

## 2. 核心数据结构与全局地址汇总

### 2.1 全局单例指针（相对于 `GuestBase`）

| 符号名 | 偏移 | 说明 |
| :--- | :--- | :--- |
| `GameDataManOffset` | `0x0553B130` | 全局存档/角色数据管理器指针 |
| `WorldChrManImpOffset` | `0x0553E878` | 世界角色管理器指针（`[Wcm] + 0x60` 即本地玩家 `PlayerIns`） |
| `Fd4TimeOffset` | `0x054B7E00` | 全局 `FD4Time` 时间管理器（`+0x08` 为内部同步用帧时长，会被每帧覆写） |

### 2.2 `PlayerGameData`（`[GameDataMan] + 0x08`）
主要用于 UI 持久存档数据、界面遥测展示及属性/血之回响/灵视写入：

| 字段偏移 | 类型 | 含义 | 备注 |
| :--- | :--- | :--- | :--- |
| `+0x14` | `int32` | 当前生命值 (`PgdHp`) | 与 `ChrDataModule + 0xF8` 同步 |
| `+0x18` | `int32` | 最大生命值 (`PgdMaxHp`) | — |
| `+0x30` | `int32` | 当前耐力 (`PgdStamina`) | — |
| `+0x34` | `int32` | 最大耐力 (`PgdMaxStamina`) | — |
| `+0x40` | `int32` | 活力 (`Vitality`) | 范围 `1..99` |
| `+0x48` | `int32` | 耐力 (`Endurance`) | 范围 `1..99` |
| `+0x58` | `int32` | 力量 (`Strength`) | 范围 `1..99` |
| `+0x60` | `int32` | 技巧 (`Skill`) | 范围 `1..99` |
| `+0x68` | `int32` | 血质 (`Bloodtinge`) | 范围 `1..99` |
| `+0x70` | `int32` | 秘法 (`Arcane`) | 范围 `1..99` |
| `+0x84` | `int32` | 灵视 (`Insight`) | 上限 `99` |
| `+0x90` | `int32` | 角色等级 (`Level`) | `= Vit + End + Str + Skl + Blt + Arc - 50`（钳制 `[4, 544]`） |
| `+0x94` | `int32` | 血之回响 (`BloodEchoes`) | 钳制 `[0, 999_999_999]` |
| `+0xA8` | `UTF-16` | 角色名称 (`CharacterName`) | 最多 16 个宽字符 |

### 2.3 `PlayerIns` 与角色模块链（`[WorldChrManImp] + 0x60`）

```text
PlayerIns = [[GuestBase + 0x0553E878] + 0x60]
  ├─ +0x18   -> ChrActionFlag / 状态描述符（IsNoHit/IsNoDamage 首检）
  ├─ +0x1E1  -> uint32 ChrIns 状态位（含 0x04004000 等无敌帧标记）
  ├─ +0x3B0  -> 模块容器指针 (PlayerModuleRoot)
  │    ├─ +0x08 -> ChrActCtrlModule（+0x1BC 含行为无敌标记）
  │    ├─ +0x20 -> ChrDataModule (CDM)
  │    │    ├─ +0xF0  : ChrIns*（所属角色实例指针）
  │    │    ├─ +0xF8  : int32 当前 HP
  │    │    ├─ +0xFC  : int32 最大 HP
  │    │    ├─ +0x108 : float 虚血总量 (CdmRallyTotal)
  │    │    ├─ +0x10C : float 虚血基准/剩余 (CdmRallyBase)
  │    │    ├─ +0x118 : float 虚血窗口计时器 (CdmRallyTimer)
  │    │    ├─ +0x120 : float 待回复虚血增量 (CdmRallyPending)
  │    │    ├─ +0x134 : int32 当前耐力
  │    │    ├─ +0x138 : int32 最大耐力
  │    │    ├─ +0x148 : float 虚血比例 (CdmRallyRatio)
  │    │    └─ +0x200 : uint16 状态标志位（bit1=0x02 NoDamage, bit3=0x08 NoHit, bit4=0x10 等）
  │    ├─ +0x68 -> ChrPhysicsModule
  │    │    ├─ +0x1E0 : vec4 当前坐标 (X, Y, Z, W)
  │    │    ├─ +0x1F0 : vec4 上一帧坐标 (PrevPos)
  │    │    ├─ +0x210 : uint16 TeleportFlags（传送时需写 0x0101）
  │    │    ├─ +0x218 -> +0x38 -> hkpCharacterProxy（+0x70 为 Havok 物理代理坐标）
  │    │    └─ +0x32A : byte ForceSyncFlag（传送时需写 1）
  │    ├─ +0x90 -> ChrTimeModModule（动作速度控制，`+0x08` 指向所属 `ChrIns*`，`+0x1C` 存储 `dt`）
  │    └─ +0x98 -> ChrDamageModule / PlayerDamageModule（`+0x08` 指向所属 `ChrIns*`）
  └─ +0x514  -> float PlayerTimeScale（会被引擎每帧覆写）
```

> **重要地址关系**：在 `SetHp`（`0x01A0D470`）内部，传入参数 `rdi` 并非 `ChrDataModule` 首地址，而是 `ChrDataModule + 0xF0`（因此 `[rdi + 0x08]` 是 `HP`，`[rdi + 0x0C]` 是 `MaxHp`，而 `[rdi - 0xF0]` 正好还原为 `ChrDataModule*`）。

### 2.4 `WorldChrManDbg` 全局调试标志（单字节 `0` / `1`）

| 偏移 | 名称 | 影响范围 | 说明 |
| :--- | :--- | :--- | :--- |
| `0x0553E888` | `DbgPlayerNoDead` | **仅玩家** | 启用时致死伤害会将玩家 HP 钳制为 `1`（不会直接死亡） |
| `0x0553E88A` | `DbgAllNoStaminaConsume` | **全局** | 不消耗精力（仍需配合耐力恢复 Hook 维持满条） |
| `0x0553E88C` | `DbgAllNoArrowConsume` | **全局** | 水银子弹等弹药类消耗不减 |
| `0x0553E88D` | `DbgAllNoMagicQtyConsume` | **全局** | 秘法道具/猎人工具使用次数不减 |
| `0x0553E88E` | `DbgPlayerHide` | **仅玩家** | 隐身模式（仅屏蔽敌人视觉，因此修改器需联动 `0x01A552C3` 屏蔽 AI 听觉） |
| `0x0553E88F` | `DbgPlayerSilence` | **仅玩家** | 无声移动（仅抑制 `WorldAiSoundMan` AI 声音事件，不静音本地脚步音效） |
| `0x0553E893` | `DbgAllNoAttack` | **全局 AI** | 敌人可移动/警戒，但不主动发起攻击 |
| `0x0553E895` | `DbgAllNoUpdateAi` | **全局 AI** | 冻结所有敌人 AI 思考更新 |

> 注：`WorldChrManDbg + 0x19`（`0x0553E891`）为全局 `IsNoHit`，若直接置 `1` 会导致玩家也打不中敌人，因此**不能**将其用于玩家无敌模式。

---

## 3. Code Cave 共享内存布局（`0x050DB000 .. 0x050DC000`）

### 3.1 共享开关与数值槽

| 偏移 | 大小 | 用途 |
| :--- | :--- | :--- |
| `0x050DB800` | `1B` | `SlotFlagInfHealth`（无限生命 / PlayerIsNoDamage 开关） |
| `0x050DB801` | `1B` | `SlotFlagOneHitKill`（一击必杀开关） |
| `0x050DB802` | `1B` | `SlotFlagDamageMult`（伤害倍率开关） |
| `0x050DB803` | `1B` | `SlotFlagInfEchoes`（锁定血之回响开关） |
| `0x050DB804` | `1B` | `SlotFlagEchoesMult`（血之回响倍率开关） |
| `0x050DB805` | `1B` | `SlotFlagGodMode`（真·无敌模式开关） |
| `0x050DB806` | `1B` | `SlotFlagMaxDrop`（100% 掉宝率开关） |
| `0x050DB807` | `1B` | `SlotFlagFreezeInsight`（锁定灵视开关） |
| `0x050DB808` | `4B` | `SlotValDamageMult`（`float` 伤害倍率） |
| `0x050DB80C` | `4B` | `SlotValEchoesMult`（`float` 血之回响倍率） |
| `0x050DB810` | `4B` | `SlotValGameSpeed`（`float` 全局游戏速度倍率） |
| `0x050DB814` | `4B` | `SlotValPlayerSpeed`（`float` 玩家动作速度倍率） |
| `0x050DB818` | `1B` | `SlotFlagStealth`（隐身模式联动 AI 静音开关） |
| `0x050DB820` | `16B` | `SlotVecMoveSpeed`（16 字节对齐 `vec4`: `[mult, 1.0f, mult, 1.0f]`） |

### 3.2 各功能 Code Cave 分配区间

| 起始偏移 | 名称 | Hook 原地址 | 返回地址 | 补丁长度 / 说明 |
| :--- | :--- | :--- | :--- | :--- |
| `0x050DB000` | `CaveKillEchoes` | `0x018FC60B` | `0x018FC613` | `8B`（击杀获得血之回响入口，Moon 符文前倍率缩放） |
| `0x050DB080` | `CaveAddSoul` | `0x014F3170` | `0x014F317A` | `10B`（`PlayerGameData::AddSoul` 锁定消费与通用倍率缩放） |
| `0x050DB120` | `CaveItemLot1` | `0x017CF1C0` | `0x017CF1CA` | `10B`（`ItemLotFunc1` 置零空掉落槽权重） |
| `0x050DB180` | `CaveItemLot2` | `0x017D0240` | `0x017D024A` | `10B`（`ItemLotFunc2` 置零空掉落槽权重） |
| `0x050DB200` | `CaveSilentCheck` | `0x01A552C3` | `0x01A552CD` | `10B`（`WorldAiSoundMan` 联合校验 `DbgPlayerSilence \|\| SlotFlagStealth`） |
| `0x050DB280` | `CaveInsightUiSet` | `0x0203A75F` | 原位 `ret` | `7B`（`PlayerGameData::SetInsight` 禁止低于当前值） |
| `0x050DB300` | `CaveInsightDrain` | `0x018FFB85` | `0x018FFB8D` | `8B`（吸灵视/SpEffect 扣减零化 `ebx`） |
| `0x050DB380` | `CaveInsightEvent` | `0x017D3068` | `0x017D3070` | `8B`（事件/商店扣减灵视零化 `r15d`） |
| `0x050DB400` | `CaveInsightDelta2` | `0x018FC565` | `0x018FC56E` | `9B`（负数增量零化 `r15d`） |
| `0x050DB480` | `CaveInsightDelta3` | `0x018B64F7` | `0x018B64FF` | `8B`（负数增量零化 `ebx`） |
| `0x050DB500` | `CaveInsightDelta4` | `0x018C2DFF` | `0x018C2E08` | `9B`（负数增量零化 `r14d`） |
| `0x050DB580` | `CaveInsightDelta5` | `0x01A2637A` | `0x01A26382` | `8B`（内存减数 `[rbp-0x1b4]` 正值零化） |
| `0x050DB5C0` | `CaveApplyHitDmg` | `0x01A2BC9F` | `0x01A2BCA9` | `10B`（`ApplyHit` 命中写 `[rcx+0x22c]` 前缩放伤害并同步伤害显示） |
| `0x050DB610` | `CaveShopEcho` | `0x01B63BFF` | `0x01B63C09` | `10B`（信使商店购入血之回响消费清零 `ecx`） |
| `0x050DB640` | `CaveShopIns` | `0x01B63C39` | `0x01B63C3F` | `6B`（灵视商店购入灵视扣减清零 `eax`） |
| `0x050DB670` | `CaveEchoesUiSet` | `0x0203A738` | 原位 `ret` | `7B`（`PlayerGameData::SetSoul` 禁止低于当前值） |
| `0x050DB6A0` | `CaveWorkshopEcho` | `0x0173CDA6` | `0x0173CDB1` | `11B`（工坊强化/修理等血之回响扣减跳过减法） |
| `0x050DB6E0` | `CavePctEcho` | `0x02043162` | `0x0204316A` | `8B`（按比例扣减血之回响清零 `edi`） |
| `0x050DB710` | `CaveBellIns` | `0x012F8007` | `0x012F800F` | `8B`（摇铃召唤灵视 `dec ecx` 跳过） |
| `0x050DB740` | `CaveDrain1Echo` | `0x0131D435` | `0x0131D43C` | `7B`（特殊扣除血之回响清零 `edx`） |
| `0x050DB770` | `CaveDrain1Ins` | `0x0131D450` | `0x0131D458` | `8B`（特殊扣除灵视清零 `esi`） |
| `0x050DB7A0` | `CaveDrain2Echo` | `0x01334E72` | `0x01334E79` | `7B`（特殊扣除血之回响清零 `edx`） |
| `0x050DB7D0` | `CaveDrain2Ins` | `0x01334E8D` | `0x01334E95` | `8B`（特殊扣除灵视清零 `esi`） |
| `0x050DB880` | `CaveDamage` | `0x01A0D474` | `0x01A0D484` | `7B` 补丁（`SetHp` 无限生命与一击必杀） |
| `0x050DB960` | `CaveStamina` | `0x018F78DB` | `0x018F78E1` | `6B` |
| `0x050DB990` | `CaveConsumables` | `0x014D9544` | `0x014D954A` | `6B` |
| `0x050DB9C0` | `CaveBloodEchoes` | `0x01900289` | `0x0190029B` | `6B` 补丁（SpEffect 血之回响增减路径） |
| `0x050DBA90` | `CaveGameSpeed` | `0x020512A0` | `0x020512AA` | `10B` |
| `0x050DBAF0` | `CavePlayerSpeed` | `0x01A38430` | `0x01A3843B` | `11B` |
| `0x050DBB60` | `CaveMoveSpeed` | `0x01A4ACC7` | `0x01A4ACD2` | `11B` |
| `0x050DBBB0` | `CaveGodIsNoHit` | `0x019048A0` | `0x019048A7` | `7B` |
| `0x050DBC00` | `CaveGodCanHit` | `0x01A29C40` | `0x01A29C46` | `6B`（仅当 `rsi == PlayerIns` 时拒绝受击命中） |
| `0x050DBC50` | `CaveGodTakeHit` | `0x01A2A600` | `0x01A2A606` | `6B` |
| `0x050DBCA0` | `CaveGodCdmNoHit` | `0x01A583F0` | `0x01A583F6` | `6B` |
| `0x050DBCF0` | `CavePlayerNoDamage` | `0x01904930` | `0x01904937` | `7B` |

---

## 4. 各功能逆向原理与详细分析

### 4.1 无敌模式（真·无受击判定，敌人攻击直接穿透）

#### 踩坑与根本原因
早期仅依赖轮询设置 `ChrDataModule + 0x200 |= 0x08`（`NoHit` 位）会出现“仍然频繁受击”的现象，逆向 `eboot.elf` 后确认有两层原因：
1. **引擎每帧清空标志位**：`0x019244ED .. 0x01924510` 会在每一帧行为/无敌帧状态同步中执行：
   ```asm
   and edx, 0xfff7
   or  edx, eax
   xor edx, 8
   mov word ptr [rcx + 0x200], dx
   ```
   每帧把 `0x08` 位清零，导致外部 350ms 轮询几乎 99% 的时间处于失效状态。
2. **命中检测并不只看 `cdm + 0x200`**：血源的受击判定链路在进入 `ApplyHit` 之前分布在多个关键入口：
   - **远程投射物/子弹命中**：`0x0159ED88` 直接调用虚函数 `[ChrIns + 0x4A8]`（对玩家即为 `PlayerIns::IsNoHit` @ `0x019048A0`），返回 `1` 时直接 `xor eax, eax` 让子弹穿透。
   - **抓取/投技命中**：`0x01A60A28`、`0x013D51DD`、`0x01A35BCA` 同样调用 `[ChrIns + 0x4A8]`。
   - **近战武器盒重叠检测**：`0x018B8009` 与 `0x019ED31A` 先调用 `CanAttackHitTarget`（`0x01A29C40`，第 1 参数 `rdi` 为**攻击者** `ChrDamageModule*`，第 2 参数 `rsi` 为**受击目标** `ChrIns*`），若返回 `0` 则直接跳过命中，连击中火花和武器顿帧都不触发。注意：若误判断 `[rdi + 8] == PlayerIns` 会把玩家对敌人的主动攻击全部拦截，必须检查 **`rsi == PlayerIns`**！
   - **直接受击分发接收**：`ChrDamageModule::TakeHit`（`0x01A2A600`，参数 `rdi = 受击者 ChrDamageModule*`，`[rdi + 8] = Target ChrIns*`）统一调用 `ApplyHit`（`0x01A2A770`）及攻击者回调（`0x01FE9B80`）。
   - **模块无敌查询**：`ChrDataModule::IsNoHit`（`0x01A583F0`，`[rdi + 8] = ChrIns*`）。

#### 最终方案（严格限定仅作用于 `PlayerIns`）
通过统一辅助生成器 `CodeCaveAssembler.BuildPlayerCheckReturnCave` 生成 4 个独立分支，判断 `SlotFlagGodMode != 0` 且受击对象等于 `[WorldChrManImp] + 0x60`（`PlayerIns`）时直接返回：
- `0x019048A0`（`PlayerIns::IsNoHit`：`48 8B 4F 18 8A 51 20`）：匹配 `rdi == PlayerIns` 时 `mov al, 1; ret`；
- `0x01A29C40`（`CanAttackHitTarget`：`55 48 89 E5 41 57`）：匹配 **`rsi == PlayerIns`**（`matchRsi: true`）时 `xor eax, eax; ret`，仅拒绝敌人攻击命中玩家，完全保留玩家自身对敌人的攻击判定；
- `0x01A2A600`（`ChrDamageModule::TakeHit`：`55 48 89 E5 41 57`）：匹配 `[rdi + 8] == PlayerIns` 时 `xor eax, eax; ret`；
- `0x01A583F0`（`ChrDataModule::IsNoHit`：`55 48 89 E5 B0 01`）：匹配 `[rdi + 8] == PlayerIns` 时 `mov al, 1; ret`；
- 同时保留 `EnsurePlayerNoHitFlag` 对 `cdm + 0x200` 位 `0x08` 做兜底同步（卸载时清零）。

---

### 4.2 无限生命（保持满生命值，但依然会被击中）

#### 踩坑与根本原因
只 Hook `SetHp`（`0x01A0D474`）+ `DbgPlayerNoDead` 存在两个缺陷：
1. 若玩家开启功能前处于残血，在未触发下次 `SetHp` 前血量不会自动补满。
2. 游戏中多条扣血路径（异常状态 DoT `0x01A2FD70`、特殊效果/血子弹 `0x01A31850`、跌落伤害 `0x01A35E70`、以及 `ApplyHit` 内部的 `0x01A2BF24`）在扣血前都会先检查虚函数 `[ChrIns + 0x4B0]`（`PlayerIns::IsNoDamage` @ `0x01904930`）；如果绕过 `SetHp` 直接减 `[cdm + 0xF8]` 或触发 `DbgPlayerNoDead`，会把 HP 锁在 `1` 或残血状态。

#### 最终方案
1. **保留受击动作并免除一切扣血**：Hook `PlayerIns::IsNoDamage`（`0x01904930`，原字节 `48 8B 4F 18 8A 51 20`），当 `SlotFlagInfHealth != 0` 且 `rdi == PlayerIns` 时返回 `al = 1`。在 `ApplyHit`（`0x01A2BF24 -> 0x01A2BF3F -> 0x01A2BFAB`）中，返回 `1` 会跳过减血，但随后仍会进入 `0x01A2C196` 正常执行受击硬直与击中反应（即“依然会被击中”）。
2. **锁定 `SetHp` 写入值**：保留 `DamageHook`（`0x01A0D474`）在目标为玩家时将 `esi`（新 HP）强制覆盖为 `eax`（`MaxHp`）。
3. **开启即时回满 + 轮询兜底**：开启时调用 `RefillPlayerHealthIfNeeded(force: true)` 立即写满 `CdmHp` 与 `PgdHp`，并在 `PollTelemetry` 中检查若 `hp < maxHp` 自动补满（应对加体力、换加血符文等场景）。
4. **防死亡锁死保底**：同步写入 `DbgPlayerNoDead = 1`（`0x0553E888`）。

---

### 4.3 一击必杀与伤害倍率（`ApplyHit` + `SetHp` 协同）

- **伤害显示同步原理**：在 `ChrDamageModule::ApplyHit` 内，伤害整数先由 `0x01A2BC9F: vcvttss2si eax, xmm1` 计算并写入 `[rcx + 0x22c]`，随后再用于 `0x01A2BF4E: sub ebx, r12d` 扣血**以及** UI 浮空跳字显示；若仅在 `SetHp`（`0x01A0D474`）修改新 HP，UI 仍会读取未放大的 `[rcx + 0x22c]`。
- **`CaveApplyHitDmg @ 0x050DB5C0`（`0x01A2BC9F`，`10B`）**：
  1. 执行 `vcvttss2si eax, xmm1` 后，若 `SlotFlagDamageMult != 0 && eax > 0` 且受击目标 `[r14 + 8] != PlayerIns`（且非 `PlayerIns` 自身），使用 `xmm0` 将 `eax` 乘以 `[SlotValDamageMult]`（保留 `xmm1` 用于韧性硬直判断）；
  2. 将放大后的伤害直接写回 `[rcx + 0x22c]`，使**实际扣血与界面跳字完全一致**。
- **`CaveDamage @ 0x050DB880`（`0x01A0D474`，`7B`）**：
  1. 使用 `r9`/`r10` 保护 `SetHp` 参数寄存器 `ecx`/`edx`，负责**玩家满血钳制**（`SlotFlagInfHealth`）与**敌人一击必杀**（`SlotFlagOneHitKill` -> `xor esi, esi`），不再重复乘算伤害倍率，避免双重倍率。

---

### 4.4 无限耐力（`InfStamina`）

- **组合实现**：
  1. 置位全局 `DbgAllNoStaminaConsume = 1`（`0x0553E88A`）；
  2. Hook `0x018F78DB`（原指令 `mov eax, dword ptr [rax + 0x134]`，`rax` 为玩家 `ChrDataModule`）：在 `CaveStamina`（`0x050DB960`）中读取 `[rax + 0x138]`（`MaxStamina`）并写回 `[rax + 0x134]`（`Stamina`），保证攻击/翻滚/冲刺后耐力永远保持满值。

---

### 4.5 消耗品、子弹、掉落率、虚血、回响与灵视

| 功能 | Hook/补丁地址 | 原指令 / 原数据 | 实现机理 |
| :--- | :--- | :--- | :--- |
| **无限子弹 (`InfBullets`)** | `0x0553E88C`、`0x0553E88D` | `0` / `0` | 分别开启不消耗弹药与不消耗秘法数量调试标志，同时覆盖火枪与猎人工具。 |
| **物品不减 (`InfItems`)** | `0x014D9544` (`6B`) | `add r12d, r14d; cmp r12d, eax` | 当变化量 `r14d < 0`（消耗物品，触发 `test r14d, r14d; js`）时跳过加法，保留原数量。 |
| **虚血不衰减 & 回满清除 (`NoRallyDecay` & `HealNow`)** | `0x05127B0C` (**仅 `4B`**)<br>`0x05552D74` (`2B`) | 衰减系数 `0.25f` (`00 00 80 3E`) & 状态开关 `00 00` | 仅将 `0x05127B0C` 的 `0.25f` 改为 `0.0f`；**不能**连带覆写邻近常量 `0x05127B10 (3.0f)`、`0x05127B14 (1.0f)`、`0x05127B18 (0.6f)`，否则 `0x01505C5A`（`1.0f - [0x05127B14]`）算错会导致虚血溢出。`RestoreHealthAndStamina` 会同步清零 `cdm + 0x108/0x10C/0x118/0x120/0x148` 五个虚血字段。 |
| **死亡不掉回响 (`KeepEchoesOnDeath`)** | `0x013D2BD6` (`11B`) | `mov dword ptr [r13 + 0x94], 0` | 使用等效 `11B` 多字节 `NOP` 填充覆盖清零指令，死亡时不再清空身上持有的血之回响。 |
| **100% 掉宝率 (`MaxDropRate`)** | `0x017CF1C0` (`10B`)<br>`0x017D0240` (`10B`) | `lea rax, [rdi+r14*8+8]; mov [rdi+r14*8+8], ecx` | 旧 `0x01576FAA` 实际位于角色属性/抗性函数 `0x01576DF0`。真实 `ItemLotParam` 抽奖表构造位于 `ItemLotFunc1` 与 `ItemLotFunc2`；当槽位条目为“无掉落”（`category ebx < 0` 或 `itemId esi <= 0`）时将权重 `ecx` 置 `0`，在保留事件旗标条件逻辑下确保 100% 从有效道具中选择。 |
| **锁定回响 & 回响倍率 (`InfBloodEchoes` & `EchoesMult`)** | `0x01900289`、`0x014F3170`、`0x018FC60B`、`0x01B63BFF`、`0x0203A738`、`0x0173CDA6`、`0x02043162`、`0x0131D435`、`0x01334E72` | `SpEffect` / `PGD::AddSoul` / `KillEchoes` / 商店 / 工坊 / `PGD::SetSoul` 等 | 在 `AddSoul` 基础上补全内联了 `[PGD+0x94]` 扣减宏的**信使商店购买（`0x01B63BFF`）**、**工坊消费（`0x0173CDA6`）**、`PGD::SetSoul`（`0x0203A738`）及扣除点；消费清零减量，获取沿 `AddSoul`/`KillEchoes`/`SpEffect` 三路倍率放大并钳制防溢出。 |
| **锁定灵视 (`FreezeInsight`)** | `0x0203A75F`、`0x018FFB85`、`0x017D3068`、`0x018FC565`、`0x018B64F7`、`0x018C2DFF`、`0x01A2637A`、`0x01B63C39`、`0x012F8007`、`0x0131D450`、`0x01334E8D` | 11 处 `[PGD + 0x84]` 设值与增减点 | 废弃 350ms 轮询补回，补全**灵视信使商店直减指令（`0x01B63C39: sub [rcx+0x84], eax`）**与**摇铃消耗（`0x012F8007: dec ecx`）**等全部 11 处 `[PGD+0x84]` 扣减点，消费时原子不减少、不闪烁。 |

---

### 4.6 速度控制（游戏速度、玩家动作速度、玩家移动速度）

> **设计教训**：直接修改内存中的 `PlayerIns + 0x514` 或 `FD4Time + 0x08` 都会在同一帧或下一帧被内部时间同步函数重写，导致完全不生效或严重抖动。必须 Hook 到实际消费时间步长（`deltaTime`）或物理速度矢量的函数入口。

1. **设置游戏速度 (`GameSpeed`)**：
   - **Hook 点**：`0x020512A0`（`StepInfo.deltaTime` 更新根入口，`10B` 原指令 `push rbp; mov rbp, rsp; push r14; push rbx; mov rbx, rsi`）。
   - **原理**：入口时 `rsi` 为 `StepInfo*`，`[rsi + 8]` 为本帧时间步长 `deltaTime`。Cave（`0x050DBA90`）直接用 `[SlotValGameSpeed]` 乘以 `[rsi + 8]` 并写回，全局影响敌人、物理、世界与计时流逝速率。

2. **玩家动作速度 (`PlayerSpeed`)**：
   - **主 Hook 点**：`0x01A386B7`（`ChrTimeModModule::Update` 尾声，`14B` 原指令 `vmovss [rbx + 0x18], xmm0; add rsp, 0x10; pop rbx; pop r14; pop rbp; ret`）。
   - **原理与防异常值加速衰减分离**：
     - 此前在函数入口 `0x01A38430` 直接缩放 `xmm0` 会把未缩放原始帧步长 `[m90 + 0x1C]` 与缩放步长 `[m90 + 0x18]`（进而写入 `[ChrIns + 0xE0]`）一并放大，导致玩家身上的异常槽（慢毒/剧毒/狂暴/**兽槽**）及增益倒计时（怪兽血丸/火纸/雷纸等）也按倍率加速衰减。
     - 现改为在函数尾声 `0x01A386B7` 仅当 `[rbx + 8] == PlayerIns` 时对写入 `[rbx + 0x18]` 的 `xmm0` 乘以 `[SlotValPlayerSpeed]`，完整保留 `[m90 + 0x1C]` 中的 1.0× 原始帧步长；
     - 同时联动挂载两处玩家专属原始步长还原 Hook（共享 `BuildPlayerRawDtCave`）：
       - `0x018BDCDE`（`ChrResistModule::Update @ 0x01A5C440` 唯一调用点，Cave `0x050DBD60`）：当 `rbx == PlayerIns` 时改从 `[[rbx + 0x3B0] + 0x90] + 0x1C` 读取未缩放原始 `dt`，保证慢毒、剧毒、狂暴、兽槽（`+0x20`）等 5 项异常值严格保持 1.0× 正常速率衰减；
       - `0x018BC991`（`ChrIns::UpdateSpEffTimers` 入口，`SpecialEffect::UpdateTimers @ 0x017E1AD0` 的全游戏唯一调用者，Cave `0x050DBDC0`）：当 `rdi == PlayerIns` 且 `dt != 0` 时同样改用原始 `dt`，保证怪兽血丸、火纸/雷纸、灵药、毒/剧毒等所有状态持续时间不受玩家动作加速影响。

3. **玩家移动速度 (`MoveSpeed`)**：
   - **Hook 点**：`0x01A4ACC7`（`ChrPhysicsModule` 写入 `[hkpCharacterProxy + 0xA0]` 速度向量前，`11B` 原指令 `mov rax, qword ptr [r13 + 0x218]; mov rax, qword ptr [rax + 0x38]`）。
   - **原理**：此时 `r13` 为 `ChrPhysicsModule`，`[r13 + 8]` 为 `ChrIns*`，`xmm0` 携带 4 分量速度向量 `(vx, vy, vz, vw)`。Cave（`0x050DBB60`）仅当 `[r13 + 8] == PlayerIns` 时执行打包乘法：
     ```asm
     vmulps xmm0, xmm0, xmmword ptr [SlotVecMoveSpeed] ; [mult, 1.0f, mult, 1.0f]
     ```
     **刻意将第 2 分量（Y 垂直轴）保持为 `1.0f`**，避免倍率放大跳跃重力或导致穿地摔死，只缩放水平移动 XZ 速率。

---

### 4.7 坐标保存、瞬间转移与撤销瞬移

- **踩坑说明**：仅向 `ChrPhysicsModule + 0x1E0`（`PhysicsPosX`）写入新坐标无法瞬间传送，角色会被 Havok 物理代理（`hkpCharacterProxy`）拉回上一帧位置。
- **完整传送链（[`WriteTeleportPosition`](src/BloodborneTrainer/Services/BloodborneTrainerService.cs)）**：
  1. 构造 16 字节对齐 `vec4`（`X, Y, Z, 1.0f`）；
  2. 解析 `[[phys + 0x218] + 0x38]` 得到 `hkpCharacterProxy*`，若有效则先行写入其 `+0x70` 物理坐标；
  3. 同步写入 `phys + 0x1E0`（当前坐标 `PhysicsPosX`）和 `phys + 0x1F0`（上一帧坐标 `PhysicsPrevPosX`，防止插值回弹）；
  4. 写入 `phys + 0x210 = { 1, 1 }`（`PhysicsTeleportFlags` 原生瞬移同步标志）以及 `phys + 0x32A = 1`（`PhysicsForceSyncFlag` 强制物理位置同步标志）。

- **保存与撤销逻辑**：
  - `SavePosition`（`F1`）读取当前 `PhysicsPosX` 三维坐标缓存在 `_savedPosition`；
  - `TeleportToSaved`（`F2`）先将当前所在坐标存入 `_undoPosition`，再传送到 `_savedPosition`；
  - `UndoTeleport`（`F3`）写回 `_undoPosition`。

---

### 4.8 隐身模式（`Stealth`）与无声移动（`Silent`）

- **底层机制分离**：
  - `DbgPlayerHide`（`0x0553E88E`）在 `AiSearch_12A52B0`（`0x012A5A11`）中仅屏蔽敌人的**视觉**感知；敌人依然会通过 `WorldAiSoundMan`（声音传播系统）听见玩家的奔跑、翻滚等脚步噪音并转向/警戒。
  - `DbgPlayerSilence`（`0x0553E88F`）在 `0x01A552C3`（`lea rax, [DbgPlayerSilence]; cmp byte ptr [rax], 0`）中仅门控 `WorldAiSoundMan` 的 AI 听觉事件派发；玩家客户端自身的脚步声效由动作/Havok TAE 音频事件独立播放，因此开启无声移动时“自己仍能听见脚步声，但敌人完全听不见”。
- **联动 Hook（`CaveSilentCheck @ 0x050DB200`）**：Hook `0x01A552C3`（`10B`）联合判断 `DbgPlayerSilence != 0 || SlotFlagStealth != 0` 并精确保留 `ZF` 供下游 `0x01A552D7: jne 0x1a5536f` 使用，确保开启隐身模式时同时免疫敌人视觉与听觉察觉。

---

### 4.9 一键存档（`F4`）、一键读档（`F5`）与撤销读档（`F6`）

- **全局单例与关键偏移（实测自 `eboot.elf`）**：
  - `GameMan`（`[GuestBase + 0x05556678]`）：
    - `+0x0008` (`byte`)：`ForceQuitFlag`（备用强制返回标题标志）
    - `+0x1490` (`int32`)：当前激活的角色存档槽位 `0..9`（主菜单为 `-1`）
    - `+0x1547` / `+0x1548` / `+0x1549` (`byte`)：原生存档请求位（见 `SaveRequest @ 0x01336DA0` 与 `InGameStep` 存档轮询 `0x0193FA2D`）
    - `+0x1554` (`int32`)：存档任务忙碌状态（`0` 为空闲，非零表示正在落盘）
    - `+0x1578` (`byte`)：允许存档开关（`GameMan` 构造于 `0x01566708` 初始化为 `1`；置 `0` 可阻断退出/定时自动保存）
  - `MenuMan`（`[GuestBase + 0x05562878]`）：
    - `+0x0250` (`int32`)：`ReturnToTitleRequest`（`InGameStep @ 0x0194058C` 读取并转入 `0x01940DD1` 无存盘安全退回标题分支，自动清零）
- **一键存档（`QuickSaveAsync`）**：
  1. 在游戏中检查 `[GameMan + 0x1578] != 0` 后，向 `+0x1547 / +0x1548 / +0x1549` 写 `1` 触发原生落盘；
  2. 轮询等待 `+0x1554 == 0` 且磁盘 `SPRJ0005\userdata000X` 修改时间刷新；
  3. 通过临时目录 `.tmp` 原子替换将 `SPRJ0005` 内全部 `userdata*` / `backup*` 备份至同级目录 `SPRJ0005.trainer_quicksave`。
- **一键读档（`QuickLoadAsync`）与撤销读档（`UndoQuickLoadAsync`）**：
  1. 执行 `F5` 一键读档前，先自动保存/原子备份当前 `SPRJ0005` 至同级撤销槽 `SPRJ0005.trainer_undoload`（若在游戏中且允许存档，先触发一次原生落盘再备份，确保保留读档前最新进度）；
  2. 若当前已处于标题界面，直接将目标备份目录覆盖回 `SPRJ0005`；
  3. 若当前处于游戏中，先将 `[GameMan + 0x1578]` 置 `0` 屏蔽退出自动保存，再写 `[MenuMan + 0x0250] = 1` 触发干净退回标题；等待游戏卸载完毕回到标题界面后再写回目标备份存档，并在 `finally` 与 `RestoreAllAndReset` 中恢复 `[GameMan + 0x1578] = 1`；
  4. `F6` 撤销读档复用同一无损退回与写回流程，将 `SPRJ0005.trainer_undoload` 还原回 `SPRJ0005`。

---

## 5. 安全卸载与并发防崩溃流程

当修改器关闭或调用 [`RestoreAllAndReset`](src/BloodborneTrainer/Services/BloodborneTrainerService.cs) 时，为防止游戏工作线程正好位于 Code Cave 内执行或正使用旧指令时卸载发生崩溃，采用固定安全顺序：
1. 若处于游戏中且开启了 `GodModeNoHit`，先清除 `ChrDataModule + 0x200` 的 `0x08` 位；
2. 将所有共享开关槽（`SlotFlagInfHealth`、`SlotFlagOneHitKill`、`SlotFlagDamageMult`、`SlotFlagInfEchoes`、`SlotFlagEchoesMult`、`SlotFlagGodMode`、`SlotFlagMaxDrop`、`SlotFlagFreezeInsight`、`SlotFlagStealth`）置 `0`，并将各倍率恢复为 `1.0f`；
3. 调用 `Thread.Sleep(20)` 等待游戏各线程在途执行流自然退出 Cave（关闭速度功能本身也会先等 `20ms` 再还原跳转）；
4. 遍历 `_activeOriginalBytes`，逐一通过 `WriteCodeBytes`（`PAGE_EXECUTE_READWRITE` 临时保护 + 恢复原权限 + `FlushInstructionCache`）还原所有已安装的原代码字节并清空记录。

---

## 6. UI 快捷键映射与多语言架构

- 快捷键注册与全局开关（`Ctrl + Shift + Home` 启用/禁用全部快捷键）：[`GlobalHotkeyManager.cs`](src/BloodborneTrainer/Native/GlobalHotkeyManager.cs) & [`MainViewModel.cs`](src/BloodborneTrainer/ViewModels/MainViewModel.cs)
- 简中 / 繁中 / 英文实时切换词条表与悬浮 `!` 说明文本：[`TrainerStrings.cs`](src/BloodborneTrainer/Localization/TrainerStrings.cs)
- GitHub Release 在线检查更新（`yehu-imei/Bloodborne-Trainer`）：[`UpdateCheckerService.cs`](src/BloodborneTrainer/Services/UpdateCheckerService.cs)
