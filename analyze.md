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

在 `0x050D96DC .. 0x050DC000` 之间存在约 `0x2924` 字节的全零对齐填充区。由于它与所有游戏 `.text` 代码段的距离均在 2GB 以内，修改器直接使用 **`CaveBaseOffset = 0x050DB800`（`CaveTotalSize = 0x700`，即 `0x050DB800 .. 0x050DBF00`）** 并通过 `VirtualProtectEx(..., PAGE_EXECUTE_READWRITE)` 赋权，从而无需跨段 `VirtualAllocEx` + 14 字节绝对跳转跳板，所有 Hook 均可使用紧凑的 5 字节 `E9 rel32` 近跳转及 `[rip + rel32]` 访存。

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
  │    │    ├─ +0xF8  : int32 当前 HP
  │    │    ├─ +0xFC  : int32 最大 HP
  │    │    ├─ +0x134 : int32 当前耐力
  │    │    ├─ +0x138 : int32 最大耐力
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
| `0x0553E88E` | `DbgPlayerHide` | **仅玩家** | 隐身模式（屏蔽敌人视觉察觉） |
| `0x0553E88F` | `DbgPlayerSilence` | **仅玩家** | 无声移动（消除奔跑/翻滚脚步声） |
| `0x0553E893` | `DbgAllNoAttack` | **全局 AI** | 敌人可移动/警戒，但不主动发起攻击 |
| `0x0553E895` | `DbgAllNoUpdateAi` | **全局 AI** | 冻结所有敌人 AI 思考更新 |

> 注：`WorldChrManDbg + 0x19`（`0x0553E891`）为全局 `IsNoHit`，若直接置 `1` 会导致玩家也打不中敌人，因此**不能**将其用于玩家无敌模式。

---

## 3. Code Cave 共享内存布局（`0x050DB800 .. 0x050DBF00`）

### 3.1 共享开关与数值槽

| 偏移 | 大小 | 用途 |
| :--- | :--- | :--- |
| `0x050DB800` | `1B` | `SlotFlagInfHealth`（无限生命 / PlayerIsNoDamage 开关） |
| `0x050DB801` | `1B` | `SlotFlagOneHitKill`（一击必杀开关） |
| `0x050DB802` | `1B` | `SlotFlagDamageMult`（伤害倍率开关） |
| `0x050DB803` | `1B` | `SlotFlagInfEchoes`（无限血之回响开关） |
| `0x050DB804` | `1B` | `SlotFlagEchoesMult`（血之回响倍率开关） |
| `0x050DB805` | `1B` | `SlotFlagGodMode`（真·无敌模式开关） |
| `0x050DB808` | `4B` | `SlotValDamageMult`（`float` 伤害倍率） |
| `0x050DB80C` | `4B` | `SlotValEchoesMult`（`float` 血之回响倍率） |
| `0x050DB810` | `4B` | `SlotValGameSpeed`（`float` 全局游戏速度倍率） |
| `0x050DB814` | `4B` | `SlotValPlayerSpeed`（`float` 玩家动作速度倍率） |
| `0x050DB820` | `16B` | `SlotVecMoveSpeed`（16 字节对齐 `vec4`: `[mult, 1.0f, mult, 1.0f]`） |

### 3.2 各功能 Code Cave 分配区间

| 起始偏移 | 名称 | Hook 原地址 | 返回地址 | 补丁长度 / 原逻辑区间 |
| :--- | :--- | :--- | :--- | :--- |
| `0x050DB880` | `CaveDamage` | `0x01A0D474` | `0x01A0D484` | `7B` 补丁（接管 `16B` 原夹值区间） |
| `0x050DB960` | `CaveStamina` | `0x018F78DB` | `0x018F78E1` | `6B` |
| `0x050DB990` | `CaveConsumables` | `0x014D9544` | `0x014D954A` | `6B` |
| `0x050DB9C0` | `CaveBloodEchoes` | `0x01900289` | `0x0190029B` | `6B` 补丁（接管 `18B` 原加减逻辑） |
| `0x050DBA60` | `CaveDropRate` | `0x01576FAA` | `0x01576FB1` | `7B` |
| `0x050DBA90` | `CaveGameSpeed` | `0x020512A0` | `0x020512AA` | `10B` |
| `0x050DBAF0` | `CavePlayerSpeed` | `0x01A38430` | `0x01A3843B` | `11B` |
| `0x050DBB60` | `CaveMoveSpeed` | `0x01A4ACC7` | `0x01A4ACD2` | `11B` |
| `0x050DBBB0` | `CaveGodIsNoHit` | `0x019048A0` | `0x019048A7` | `7B` |
| `0x050DBC00` | `CaveGodCanHit` | `0x01A29C40` | `0x01A29C46` | `6B` |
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
   - **近战武器盒重叠检测**：`0x018B8009` 与 `0x019ED31A` 先调用 `CanAttackHitTarget`（`0x01A29C40`，参数 `rdi = ChrDamageModule*`），若返回 `0` 则直接跳转到跳过分支，连击中火花和武器顿帧都不触发。
   - **直接受击分发接收**：`ChrDamageModule::TakeHit`（`0x01A2A600`，参数 `rdi = ChrDamageModule*`，`[rdi + 8] = Target ChrIns*`）统一调用 `ApplyHit`（`0x01A2A770`）及攻击者回调（`0x01FE9B80`）。
   - **模块无敌查询**：`ChrDataModule::IsNoHit`（`0x01A583F0`，`[rdi + 8] = ChrIns*`）。

#### 最终方案（严格限定仅作用于 `PlayerIns`）
通过统一辅助生成器 `CodeCaveAssembler.BuildPlayerCheckReturnCave` 生成 4 个独立分支，判断 `SlotFlagGodMode != 0` 且当前对象等于 `[WorldChrManImp] + 0x60`（`PlayerIns`）时直接返回：
- `0x019048A0`（`PlayerIns::IsNoHit`：`48 8B 4F 18 8A 51 20`）：匹配 `rdi == PlayerIns` 时 `mov al, 1; ret`；
- `0x01A29C40`（`CanAttackHitTarget`：`55 48 89 E5 41 57`）：匹配 `[rdi + 8] == PlayerIns` 时 `xor eax, eax; ret`；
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

### 4.3 一击必杀与伤害倍率（与无限生命共用 `SetHp` Cave）

- **Hook 点**：`DamageHookOffset = 0x01A0D474`，位于 `SetHp` 函数体内：
  ```asm
  0x01a0d470: mov r8d, dword ptr [rdi + 8]    ; r8d = 原 HP
  0x01a0d474: test esi, esi                   ; esi = 目标新 HP（原指令起始）
  0x01a0d476: js 0x1a0d482
  0x01a0d478: mov eax, dword ptr [rdi + 0xc]  ; eax = MaxHP
  ...
  0x01a0d484: mov dword ptr [rdi + 8], esi    ; 写回新 HP
  ```
- **洞内逻辑（`CaveDamage @ 0x050DB880`）**：
  1. 先计算常规钳制 `[0, MaxHP]`，再沿 `[WorldChrManImp] -> +0x60 -> +0x3B0 -> +0x20` 找到玩家 `ChrDataModule`，并与 `lea rcx, [rdi - 0xF0]` 比较：
  2. **玩家分支**：若 `SlotFlagInfHealth != 0`，令 `esi = eax`（满血）。
  3. **敌人分支**：先检查 `esi < r8d`（确认是在扣血而非回血）：
     - 若 `SlotFlagOneHitKill != 0`，`xor esi, esi`（直接归零击杀）；
     - 否则若 `SlotFlagDamageMult != 0`，计算 `delta = (r8d - esi) * [SlotValDamageMult]`（期间压栈保存/恢复 `xmm0`），再用 `r8d - delta` 算出新 HP，并用 `jae` 防无符号下溢直接钳制到 `0`。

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
| **虚血不衰减 (`NoRallyDecay`)** | `0x05127B0C` (`16B`)<br>`0x05552D74` (`2B`) | 衰减系数浮点表 & 状态开关 `00 00` | 清零受击虚血（Rally）窗口期内的随时间衰减系数与开关。 |
| **死亡不掉回响 (`KeepEchoesOnDeath`)** | `0x013D2BD6` (`11B`) | `mov dword ptr [r13 + 0x94], 0` | 使用等效 `11B` 多字节 `NOP` 填充覆盖清零指令，死亡时不再清空身上持有的血之回响。 |
| **100% 掉宝率 (`MaxDropRate`)** | `0x01576FAA` (`7B`) | `add eax, 0x64; vcvtsi2ss xmm0, xmm0, eax` | 跳过正常发现力加法，在计算掉落率前直接 `mov eax, 100000; vcvtsi2ss xmm0, xmm0, eax`。 |
| **无限回响 & 回响倍率** | `0x01900289` (`18B`) | `add esi, ebx; js ...; cmp esi, 999999999 ...` | 在 `CaveBloodEchoes`（`0x050DB9C0`）中根据变化量 `ebx` 符号分流：消费（`ebx < 0`）且开无限回响时保持 `ecx = eax`；获取（`ebx >= 0`）且开倍率时将 `ebx` 乘以 `[SlotValEchoesMult]`，安全钳制至 `[0, 999_999_999]`。 |
| **锁定灵视 (`FreezeInsight`)** | 轮询 `PgdInsight` (`+0x84`) | — | 开启时记录当前灵视下限 `_frozenInsightFloor`；每 350ms 检测到减少（消费或被吸脑怪吸走）立即恢复至下限，获得更多灵视时自动更新下限。 |

---

### 4.6 速度控制（游戏速度、玩家动作速度、玩家移动速度）

> **设计教训**：直接修改内存中的 `PlayerIns + 0x514` 或 `FD4Time + 0x08` 都会在同一帧或下一帧被内部时间同步函数重写，导致完全不生效或严重抖动。必须 Hook 到实际消费时间步长（`deltaTime`）或物理速度矢量的函数入口。

1. **设置游戏速度 (`GameSpeed`)**：
   - **Hook 点**：`0x020512A0`（`StepInfo.deltaTime` 更新根入口，`10B` 原指令 `push rbp; mov rbp, rsp; push r14; push rbx; mov rbx, rsi`）。
   - **原理**：入口时 `rsi` 为 `StepInfo*`，`[rsi + 8]` 为本帧时间步长 `deltaTime`。Cave（`0x050DBA90`）直接用 `[SlotValGameSpeed]` 乘以 `[rsi + 8]` 并写回，全局影响敌人、物理、世界与计时流逝速率。

2. **玩家动作速度 (`PlayerSpeed`)**：
   - **Hook 点**：`0x01A38430`（`ChrTimeModModule::Update`，`11B` 原指令 `push rbp; mov rbp, rsp; push r14; push rbx; sub rsp, 0x10`）。
   - **原理**：入口 `rdi` 为 `ChrTimeModModule`（`m90`），`[rdi + 8]` 指向所属 `ChrIns*`，`xmm0` 为传入的帧时长 `dt`。Cave（`0x050DBAF0`）比对 `[rdi + 8] == PlayerIns`，仅当对象为玩家时将 `xmm0 *= [SlotValPlayerSpeed]`，实现只加速/减速玩家自身攻击、闪避、喝血动作而不影响敌人。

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
- **完整传送链（[`WriteTeleportPosition`](src/BloodborneTrainer/Services/BloodborneTrainerService.cs#L875-L891)）**：
  1. 构造 16 字节对齐 `vec4`（`X, Y, Z, 1.0f`）；
  2. 解析 `[[phys + 0x218] + 0x38]` 得到 `hkpCharacterProxy*`，若有效则先行写入其 `+0x70` 物理坐标；
  3. 同步写入 `phys + 0x1E0`（当前坐标 `PhysicsPosX`）和 `phys + 0x1F0`（上一帧坐标 `PhysicsPrevPosX`，防止插值回弹）；
  4. 写入 `phys + 0x210 = { 1, 1 }`（`PhysicsTeleportFlags` 原生瞬移同步标志）以及 `phys + 0x32A = 1`（`PhysicsForceSyncFlag` 强制物理位置同步标志）。

- **保存与撤销逻辑**：
  - `SavePosition`（`F1`）读取当前 `PhysicsPosX` 三维坐标缓存在 `_savedPosition`；
  - `TeleportToSaved`（`F2`）先将当前所在坐标存入 `_undoPosition`，再传送到 `_savedPosition`；
  - `UndoTeleport`（`F3`）写回 `_undoPosition`。

---

## 5. 安全卸载与并发防崩溃流程

当修改器关闭或调用 [`RestoreAllAndReset`](src/BloodborneTrainer/Services/BloodborneTrainerService.cs#L893-L919) 时，为防止游戏工作线程正好位于 Code Cave 内执行或正使用旧指令时卸载发生崩溃，采用固定安全顺序：
1. 若处于游戏中且开启了 `GodModeNoHit`，先清除 `ChrDataModule + 0x200` 的 `0x08` 位；
2. 将 `SlotFlagInfHealth`、`SlotFlagGodMode` 置 `0`，并将 `SlotValGameSpeed`、`SlotValPlayerSpeed`、`SlotVecMoveSpeed` 的 X/Z 系数恢复为 `1.0f`；
3. 调用 `Thread.Sleep(20)` 等待游戏各线程在途执行流自然退出 Cave（关闭速度功能本身也会先等 `20ms` 再还原跳转）；
4. 遍历 `_activeOriginalBytes`，逐一通过 `WriteCodeBytes`（`PAGE_EXECUTE_READWRITE` 临时保护 + 恢复原权限 + `FlushInstructionCache`）还原所有已安装的原代码字节并清空记录。

---

## 6. UI 快捷键映射与多语言架构

- 快捷键注册与全局开关（`Ctrl + Shift + Home` 启用/禁用全部快捷键）：[`GlobalHotkeyManager.cs`](src/BloodborneTrainer/Native/GlobalHotkeyManager.cs) & [`MainViewModel.cs`](src/BloodborneTrainer/ViewModels/MainViewModel.cs)
- 简中 / 繁中 / 英文实时切换词条表与悬浮 `!` 说明文本：[`TrainerStrings.cs`](src/BloodborneTrainer/Localization/TrainerStrings.cs)
- GitHub Release 在线检查更新（`yehu-imei/Bloodborne-Trainer`）：[`UpdateCheckerService.cs`](src/BloodborneTrainer/Services/UpdateCheckerService.cs)
