namespace BloodborneTrainer.Services;

/// <summary>
/// Verified guest virtual address offsets relative to eboot ELF base (typically 0x800000000)
/// for Bloodborne CUSA03173 v1.09 running in Lantern Engine / bb-probe.exe.
/// </summary>
public static class BloodborneAddresses
{
    // Global Singleton Pointers
    public const ulong GameDataManOffset = 0x0553B130UL;
    public const ulong WorldChrManImpOffset = 0x0553E878UL;
    public const ulong Fd4TimeOffset = 0x054B7E00UL;
    public const ulong GameManOffset = 0x05556678UL;
    public const ulong MenuManOffset = 0x05562878UL;

    // GameMan & MenuMan Save / Return-to-Title Offsets (verified against eboot.elf)
    public const int GameManForceQuitFlag = 0x0008;       // byte: fallback quit to title
    public const int GameManActiveSaveSlot = 0x1490;      // int32: 0..9 active character slot (-1 on menu)
    public const int GameManReqSaveCharacter = 0x1547;    // byte: request save character slot
    public const int GameManReqSaveGeneral = 0x1548;      // byte: request save cycle
    public const int GameManReqSaveProfile = 0x1549;      // byte: request save profile (userdata0010)
    public const int GameManSaveBusyState = 0x1554;       // int32: 0 = idle, non-zero = saving in progress
    public const int GameManCanSaveFlag = 0x1578;         // byte: 1 = saving allowed, 0 = saving suppressed
    public const int MenuManReturnToTitleReq = 0x0250;    // int32: 1 = clean return to title without saving

    // PlayerGameData ([GameDataMan + 0x08]) Field Offsets
    public const int PgdToPlayerGameData = 0x08;
    public const int PgdHp = 0x14;
    public const int PgdMaxHp = 0x18;
    public const int PgdStamina = 0x30;
    public const int PgdMaxStamina = 0x34;
    public const int PgdVitality = 0x40;
    public const int PgdEndurance = 0x48;
    public const int PgdStrength = 0x58;
    public const int PgdSkill = 0x60;
    public const int PgdBloodtinge = 0x68;
    public const int PgdArcane = 0x70;
    public const int PgdInsight = 0x84;
    public const int PgdLevel = 0x90;
    public const int PgdBloodEchoes = 0x94;
    public const int PgdCharacterName = 0xA8;

    // WorldChrManImp ([WorldChrManImp] + 0x60 -> PlayerIns)
    public const int WcmPlayerIns = 0x60;
    public const int PlayerTimeScale = 0x514;
    public const int PlayerModuleRoot = 0x3B0;
    public const int ModuleToChrData = 0x20;
    public const int ModuleToPhysics = 0x68;

    // ChrDataModule Offsets
    public const int CdmHp = 0xF8;
    public const int CdmMaxHp = 0xFC;
    public const int CdmRallyTotal = 0x108;
    public const int CdmRallyBase = 0x10C;
    public const int CdmRallyTimer = 0x118;
    public const int CdmRallyPending = 0x120;
    public const int CdmRallyRatio = 0x148;
    public const int CdmStamina = 0x134;
    public const int CdmMaxStamina = 0x138;
    public const int CdmStatusFlags = 0x200; // bit 0x08 = NoHit (unhittable)

    // Physics Location & Native Teleport Offsets
    public const int PhysicsPosX = 0x1E0;
    public const int PhysicsPrevPosX = 0x1F0;
    public const int PhysicsTeleportFlags = 0x210; // write (ushort)0x0101 on warp
    public const int PhysicsForceSyncFlag = 0x32A; // write (byte)1 on warp

    // WorldChrManDbg Flags (1 byte each, 0 or 1)
    public const ulong DbgPlayerNoDead = 0x0553E888UL;
    public const ulong DbgAllNoStaminaConsume = 0x0553E88AUL;
    public const ulong DbgAllNoArrowConsume = 0x0553E88CUL;
    public const ulong DbgAllNoMagicQtyConsume = 0x0553E88DUL;
    public const ulong DbgPlayerHide = 0x0553E88EUL;
    public const ulong DbgPlayerSilence = 0x0553E88FUL;
    public const ulong DbgAllNoAttack = 0x0553E893UL;
    public const ulong DbgAllNoUpdateAi = 0x0553E895UL;

    // Rally / Regain Decay Static Data Patch (4 bytes only: decay rate 0.25f -> 0.0f)
    public const ulong NoRallyPatch1Offset = 0x05127B0CUL;
    public static readonly byte[] NoRallyOrig1 = { 0x00, 0x00, 0x80, 0x3E };
    public static readonly byte[] NoRallyMod1  = { 0x00, 0x00, 0x00, 0x00 };

    public const ulong NoRallyPatch2Offset = 0x05552D74UL;
    public static readonly byte[] NoRallyOrig2 = { 0x00, 0x00 };
    public static readonly byte[] NoRallyMod2  = { 0x01, 0x01 };

    // Keep Blood Echoes on Death (11-byte store [r13 + 0x94], 0)
    public const ulong KeepEchoesHookOffset = 0x013D2BD6UL;
    public static readonly byte[] KeepEchoesOrig = { 0x41, 0xC7, 0x85, 0x94, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
    public static readonly byte[] KeepEchoesNop  = { 0x0F, 0x1F, 0x44, 0x00, 0x00, 0x0F, 0x1F, 0x44, 0x00, 0x00, 0x90 };

    // Code Hook Sites (all verified against eboot.elf)
    public const ulong DamageHookOffset = 0x01A0D474UL;
    public const ulong DamageReturnOffset = 0x01A0D484UL;
    public static readonly byte[] DamageHookOrig = { 0x85, 0xF6, 0x78, 0x0A, 0x8B, 0x47, 0x0C };

    public const ulong ApplyHitDmgHookOffset = 0x01A2BC9FUL;
    public const ulong ApplyHitDmgReturnOffset = 0x01A2BCA9UL;
    public static readonly byte[] ApplyHitDmgHookOrig = { 0xC5, 0xFA, 0x2C, 0xC1, 0x89, 0x81, 0x2C, 0x02, 0x00, 0x00 };

    public const ulong StaminaHookOffset = 0x018F78DBUL;
    public const ulong StaminaReturnOffset = 0x018F78E1UL;
    public static readonly byte[] StaminaHookOrig = { 0x8B, 0x80, 0x34, 0x01, 0x00, 0x00 };

    public const ulong ConsumablesHookOffset = 0x014D9544UL;
    public const ulong ConsumablesReturnOffset = 0x014D954AUL;
    public static readonly byte[] ConsumablesHookOrig = { 0x45, 0x01, 0xF4, 0x41, 0x39, 0xC4 };

    public const ulong BloodEchoesHookOffset = 0x01900289UL;
    public const ulong BloodEchoesReturnOffset = 0x0190029BUL;
    public static readonly byte[] BloodEchoesHookOrig = { 0x01, 0xDE, 0x78, 0x0E, 0x81, 0xFE };

    public const ulong AddSoulHookOffset = 0x014F3170UL;
    public const ulong AddSoulReturnOffset = 0x014F317AUL;
    public const ulong AddSoulOverflowReturnOffset = 0x014F318AUL;
    public static readonly byte[] AddSoulHookOrig = { 0x8B, 0x8F, 0x94, 0x00, 0x00, 0x00, 0x31, 0xC0, 0x01, 0xCE };

    public const ulong KillEchoesHookOffset = 0x018FC60BUL;
    public const ulong KillEchoesReturnOffset = 0x018FC613UL;
    public static readonly byte[] KillEchoesHookOrig = { 0x41, 0x89, 0xF6, 0x48, 0x89, 0xFB, 0x84, 0xC9 };

    public const ulong ItemLot1HookOffset = 0x017CF1C0UL;
    public const ulong ItemLot1ReturnOffset = 0x017CF1CAUL;
    public static readonly byte[] ItemLot1HookOrig = { 0x4A, 0x8D, 0x44, 0xF7, 0x08, 0x42, 0x89, 0x4C, 0xF7, 0x08 };

    public const ulong ItemLot2HookOffset = 0x017D0240UL;
    public const ulong ItemLot2ReturnOffset = 0x017D024AUL;
    public static readonly byte[] ItemLot2HookOrig = { 0x4A, 0x8D, 0x44, 0xF7, 0x08, 0x42, 0x89, 0x4C, 0xF7, 0x08 };

    public const ulong SilentCheckHookOffset = 0x01A552C3UL;
    public const ulong SilentCheckReturnOffset = 0x01A552CDUL;
    public static readonly byte[] SilentCheckHookOrig = { 0x48, 0x8D, 0x05, 0xC5, 0x95, 0xAE, 0x03, 0x80, 0x38, 0x00 };

    public const ulong InsightUiSetHookOffset = 0x0203A75FUL;
    public static readonly byte[] InsightUiSetHookOrig = { 0x89, 0x97, 0x84, 0x00, 0x00, 0x00, 0xC3 };

    public const ulong InsightDrainHookOffset = 0x018FFB85UL;
    public const ulong InsightDrainReturnOffset = 0x018FFB8DUL;
    public static readonly byte[] InsightDrainHookOrig = { 0x8B, 0x90, 0x84, 0x00, 0x00, 0x00, 0x31, 0xC9 };

    public const ulong InsightEventHookOffset = 0x017D3068UL;
    public const ulong InsightEventReturnOffset = 0x017D3070UL;
    public static readonly byte[] InsightEventHookOrig = { 0x8B, 0x88, 0x84, 0x00, 0x00, 0x00, 0x31, 0xD2 };

    public const ulong InsightDelta2HookOffset = 0x018FC565UL;
    public const ulong InsightDelta2ReturnOffset = 0x018FC56EUL;
    public static readonly byte[] InsightDelta2HookOrig = { 0x31, 0xC9, 0x44, 0x03, 0xB8, 0x84, 0x00, 0x00, 0x00 };

    public const ulong InsightDelta3HookOffset = 0x018B64F7UL;
    public const ulong InsightDelta3ReturnOffset = 0x018B64FFUL;
    public static readonly byte[] InsightDelta3HookOrig = { 0x31, 0xC9, 0x03, 0x98, 0x84, 0x00, 0x00, 0x00 };

    public const ulong InsightDelta4HookOffset = 0x018C2DFFUL;
    public const ulong InsightDelta4ReturnOffset = 0x018C2E08UL;
    public static readonly byte[] InsightDelta4HookOrig = { 0x31, 0xC9, 0x44, 0x03, 0xB0, 0x84, 0x00, 0x00, 0x00 };

    public const ulong InsightDelta5HookOffset = 0x01A2637AUL;
    public const ulong InsightDelta5ReturnOffset = 0x01A26382UL;
    public static readonly byte[] InsightDelta5HookOrig = { 0x8B, 0x90, 0x84, 0x00, 0x00, 0x00, 0x31, 0xC9 };

    public const ulong ShopInsHookOffset = 0x01B63C39UL;
    public const ulong ShopInsReturnOffset = 0x01B63C3FUL;
    public static readonly byte[] ShopInsHookOrig = { 0x29, 0x81, 0x84, 0x00, 0x00, 0x00 };

    public const ulong BellInsHookOffset = 0x012F8007UL;
    public const ulong BellInsReturnOffset = 0x012F800FUL;
    public static readonly byte[] BellInsHookOrig = { 0xFF, 0xC9, 0x89, 0x88, 0x84, 0x00, 0x00, 0x00 };

    public const ulong Drain1InsHookOffset = 0x0131D450UL;
    public const ulong Drain1InsReturnOffset = 0x0131D458UL;
    public static readonly byte[] Drain1InsHookOrig = { 0x8B, 0x88, 0x84, 0x00, 0x00, 0x00, 0x29, 0xF1 };

    public const ulong Drain2InsHookOffset = 0x01334E8DUL;
    public const ulong Drain2InsReturnOffset = 0x01334E95UL;
    public static readonly byte[] Drain2InsHookOrig = { 0x8B, 0x88, 0x84, 0x00, 0x00, 0x00, 0x29, 0xF1 };

    public const ulong EchoesUiSetHookOffset = 0x0203A738UL;
    public static readonly byte[] EchoesUiSetHookOrig = { 0x89, 0x87, 0x94, 0x00, 0x00, 0x00, 0xC3 };

    public const ulong ShopEchoHookOffset = 0x01B63BFFUL;
    public const ulong ShopEchoReturnOffset = 0x01B63C09UL;
    public static readonly byte[] ShopEchoHookOrig = { 0x8B, 0xB0, 0x94, 0x00, 0x00, 0x00, 0x31, 0xD2, 0x29, 0xCE };

    public const ulong WorkshopEchoHookOffset = 0x0173CDA6UL;
    public const ulong WorkshopEchoReturnOffset = 0x0173CDB1UL;
    public static readonly byte[] WorkshopEchoHookOrig = { 0x2B, 0x85, 0xA0, 0xFD, 0xFF, 0xFF, 0xB9, 0x00, 0x00, 0x00, 0x00 };

    public const ulong PctEchoHookOffset = 0x02043162UL;
    public const ulong PctEchoReturnOffset = 0x0204316AUL;
    public static readonly byte[] PctEchoHookOrig = { 0x8B, 0x90, 0x94, 0x00, 0x00, 0x00, 0x31, 0xC9 };

    public const ulong Drain1EchoHookOffset = 0x0131D435UL;
    public const ulong Drain1EchoReturnOffset = 0x0131D43CUL;
    public static readonly byte[] Drain1EchoHookOrig = { 0x31, 0xFF, 0x29, 0xD1, 0x0F, 0x48, 0xCF };

    public const ulong Drain2EchoHookOffset = 0x01334E72UL;
    public const ulong Drain2EchoReturnOffset = 0x01334E79UL;
    public static readonly byte[] Drain2EchoHookOrig = { 0x31, 0xFF, 0x29, 0xD1, 0x0F, 0x48, 0xCF };

    // StepInfo.deltaTime root hook (0x020512A0: push rbp; mov rbp,rsp; push r14; push rbx; mov rbx,rsi)
    public const ulong GameSpeedHookOffset = 0x020512A0UL;
    public const ulong GameSpeedReturnOffset = 0x020512AAUL;
    public static readonly byte[] GameSpeedHookOrig =
    {
        0x55, 0x48, 0x89, 0xE5, 0x41, 0x56, 0x53, 0x48, 0x89, 0xF3
    };

    // ChrTimeModModule epilogue hook (0x01A386B7: preserves raw unscaled dt at [rbx+0x1C], scales [rbx+0x18] only)
    public const ulong PlayerSpeedHookOffset = 0x01A386B7UL;
    public static readonly byte[] PlayerSpeedHookOrig =
    {
        0xC5, 0xFA, 0x11, 0x43, 0x18, 0x48, 0x83, 0xC4, 0x10, 0x5B, 0x41, 0x5E, 0x5D, 0xC3
    };

    // Status buildup/decay (ChrResistModule::Update callsite at 0x018BDCDE) raw-dt override for Player
    public const ulong PlayerResistDtHookOffset = 0x018BDCDEUL;
    public const ulong PlayerResistDtReturnOffset = 0x018BDCE6UL;
    public static readonly byte[] PlayerResistDtHookOrig =
    {
        0xC5, 0xFA, 0x10, 0x85, 0x7C, 0xFF, 0xFF, 0xFF
    };

    // Buff/debuff timers (ChrIns::UpdateSpEffTimers @ 0x018BC991 -> sole caller of SpecialEffect::UpdateTimers @ 0x017E1AD0) raw-dt override for Player
    public const ulong PlayerSpEffectDtHookOffset = 0x018BC991UL;
    public const ulong PlayerSpEffectDtReturnOffset = 0x018BC999UL;
    public static readonly byte[] PlayerSpEffectDtHookOrig =
    {
        0xC5, 0xFA, 0x11, 0x45, 0x8C, 0x49, 0x89, 0xFD
    };

    // MoveSpeed cave hook (ChrPhysicsModule)
    public const ulong MoveSpeedHookOffset = 0x01A4ACC7UL;
    public const ulong MoveSpeedReturnOffset = 0x01A4ACD2UL;
    public static readonly byte[] MoveSpeedHookOrig =
    {
        0x49, 0x8B, 0x85, 0x18, 0x02, 0x00, 0x00,
        0x48, 0x8B, 0x40, 0x38
    };

    // GodMode (True No-Hit) Hook Sites (all verified against eboot.elf)
    public const ulong GodIsNoHitHookOffset = 0x019048A0UL; // PlayerIns::IsNoHit (vt+0x4A8)
    public const ulong GodIsNoHitReturnOffset = 0x019048A7UL;
    public static readonly byte[] GodIsNoHitHookOrig = { 0x48, 0x8B, 0x4F, 0x18, 0x8A, 0x51, 0x20 };

    public const ulong GodCanHitHookOffset = 0x01A29C40UL; // CanAttackHitTarget (melee hitbox check)
    public const ulong GodCanHitReturnOffset = 0x01A29C46UL;
    public static readonly byte[] GodCanHitHookOrig = { 0x55, 0x48, 0x89, 0xE5, 0x41, 0x57 };

    public const ulong GodTakeHitHookOffset = 0x01A2A600UL; // ChrDamageModule::TakeHit
    public const ulong GodTakeHitReturnOffset = 0x01A2A606UL;
    public static readonly byte[] GodTakeHitHookOrig = { 0x55, 0x48, 0x89, 0xE5, 0x41, 0x57 };

    public const ulong GodCdmNoHitHookOffset = 0x01A583F0UL; // ChrDataModule::IsNoHit
    public const ulong GodCdmNoHitReturnOffset = 0x01A583F6UL;
    public static readonly byte[] GodCdmNoHitHookOrig = { 0x55, 0x48, 0x89, 0xE5, 0xB0, 0x01 };

    // Infinite Health No-Damage Hook Site (PlayerIns::IsNoDamage vt+0x4B0)
    public const ulong PlayerNoDamageHookOffset = 0x01904930UL;
    public const ulong PlayerNoDamageReturnOffset = 0x01904937UL;
    public static readonly byte[] PlayerNoDamageHookOrig = { 0x48, 0x8B, 0x4F, 0x18, 0x8A, 0x51, 0x20 };

    // Dedicated Cave & Shared State Slots (inside zero-filled ELF gap 0x050DB000..0x050DBFFF)
    public const ulong CaveBaseOffset = 0x050DB000UL;
    public const int CaveTotalSize = 0x1000;

    public const ulong SlotFlagInfHealth = 0x050DB800UL;
    public const ulong SlotFlagOneHitKill = 0x050DB801UL;
    public const ulong SlotFlagDamageMult = 0x050DB802UL;
    public const ulong SlotFlagInfEchoes = 0x050DB803UL;
    public const ulong SlotFlagEchoesMult = 0x050DB804UL;
    public const ulong SlotFlagGodMode = 0x050DB805UL;
    public const ulong SlotFlagMaxDrop = 0x050DB806UL;
    public const ulong SlotFlagFreezeInsight = 0x050DB807UL;
    public const ulong SlotValDamageMult = 0x050DB808UL;
    public const ulong SlotValEchoesMult = 0x050DB80CUL;
    public const ulong SlotValGameSpeed = 0x050DB810UL;
    public const ulong SlotValPlayerSpeed = 0x050DB814UL;
    public const ulong SlotFlagStealth = 0x050DB818UL;
    public const ulong SlotVecMoveSpeed = 0x050DB820UL; // 16-byte aligned [mult, 1.0f, mult, 1.0f]

    public const ulong CaveKillEchoesOffset = 0x050DB000UL;
    public const ulong CaveAddSoulOffset = 0x050DB080UL;
    public const ulong CaveItemLot1Offset = 0x050DB120UL;
    public const ulong CaveItemLot2Offset = 0x050DB180UL;
    public const ulong CaveSilentCheckOffset = 0x050DB200UL;
    public const ulong CaveInsightUiSetOffset = 0x050DB280UL;
    public const ulong CaveInsightDrainOffset = 0x050DB300UL;
    public const ulong CaveInsightEventOffset = 0x050DB380UL;
    public const ulong CaveInsightDelta2Offset = 0x050DB400UL;
    public const ulong CaveInsightDelta3Offset = 0x050DB480UL;
    public const ulong CaveInsightDelta4Offset = 0x050DB500UL;
    public const ulong CaveInsightDelta5Offset = 0x050DB580UL;
    public const ulong CaveApplyHitDmgOffset = 0x050DB5C0UL;
    public const ulong CaveShopEchoOffset = 0x050DB610UL;
    public const ulong CaveShopInsOffset = 0x050DB640UL;
    public const ulong CaveEchoesUiSetOffset = 0x050DB670UL;
    public const ulong CaveWorkshopEchoOffset = 0x050DB6A0UL;
    public const ulong CavePctEchoOffset = 0x050DB6E0UL;
    public const ulong CaveBellInsOffset = 0x050DB710UL;
    public const ulong CaveDrain1EchoOffset = 0x050DB740UL;
    public const ulong CaveDrain1InsOffset = 0x050DB770UL;
    public const ulong CaveDrain2EchoOffset = 0x050DB7A0UL;
    public const ulong CaveDrain2InsOffset = 0x050DB7D0UL;

    public const ulong CaveDamageOffset = 0x050DB880UL;
    public const ulong CaveStaminaOffset = 0x050DB960UL;
    public const ulong CaveConsumablesOffset = 0x050DB990UL;
    public const ulong CaveBloodEchoesOffset = 0x050DB9C0UL;
    public const ulong CaveGameSpeedOffset = 0x050DBA90UL;
    public const ulong CavePlayerSpeedOffset = 0x050DBAF0UL;
    public const ulong CaveMoveSpeedOffset = 0x050DBB60UL;
    public const ulong CaveGodIsNoHitOffset = 0x050DBBB0UL;
    public const ulong CaveGodCanHitOffset = 0x050DBC00UL;
    public const ulong CaveGodTakeHitOffset = 0x050DBC50UL;
    public const ulong CaveGodCdmNoHitOffset = 0x050DBCA0UL;
    public const ulong CavePlayerNoDamageOffset = 0x050DBCF0UL;
    public const ulong CavePlayerResistDtOffset = 0x050DBD60UL;
    public const ulong CavePlayerSpEffectDtOffset = 0x050DBDC0UL;
}
