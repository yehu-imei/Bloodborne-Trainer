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

    // Rally / Regain Decay Static Data Patches
    public const ulong NoRallyPatch1Offset = 0x05127B0CUL;
    public static readonly byte[] NoRallyOrig1 = { 0x00, 0x00, 0x80, 0x3E, 0x00, 0x00, 0x40, 0x40, 0x00, 0x00, 0x80, 0x3F, 0x9A, 0x99, 0x19, 0x3F };
    public static readonly byte[] NoRallyMod1  = { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x20, 0x41 };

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

    public const ulong StaminaHookOffset = 0x018F78DBUL;
    public const ulong StaminaReturnOffset = 0x018F78E1UL;
    public static readonly byte[] StaminaHookOrig = { 0x8B, 0x80, 0x34, 0x01, 0x00, 0x00 };

    public const ulong ConsumablesHookOffset = 0x014D9544UL;
    public const ulong ConsumablesReturnOffset = 0x014D954AUL;
    public static readonly byte[] ConsumablesHookOrig = { 0x45, 0x01, 0xF4, 0x41, 0x39, 0xC4 };

    public const ulong BloodEchoesHookOffset = 0x01900289UL;
    public const ulong BloodEchoesReturnOffset = 0x0190029BUL;
    public static readonly byte[] BloodEchoesHookOrig = { 0x01, 0xDE, 0x78, 0x0E, 0x81, 0xFE };

    public const ulong DropRateHookOffset = 0x01576FAAUL;
    public const ulong DropRateReturnOffset = 0x01576FB1UL;
    public static readonly byte[] DropRateHookOrig = { 0x83, 0xC0, 0x64, 0xC5, 0xFA, 0x2A, 0xC0 };

    // StepInfo.deltaTime root hook (0x020512A0: push rbp; mov rbp,rsp; push r14; push rbx; mov rbx,rsi)
    public const ulong GameSpeedHookOffset = 0x020512A0UL;
    public const ulong GameSpeedReturnOffset = 0x020512AAUL;
    public static readonly byte[] GameSpeedHookOrig =
    {
        0x55, 0x48, 0x89, 0xE5, 0x41, 0x56, 0x53, 0x48, 0x89, 0xF3
    };

    // ChrTimeModModule dt hook (0x01A38430: push rbp; mov rbp,rsp; push r14; push rbx; sub rsp,0x10)
    public const ulong PlayerSpeedHookOffset = 0x01A38430UL;
    public const ulong PlayerSpeedReturnOffset = 0x01A3843BUL;
    public static readonly byte[] PlayerSpeedHookOrig =
    {
        0x55, 0x48, 0x89, 0xE5, 0x41, 0x56, 0x53, 0x48, 0x83, 0xEC, 0x10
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

    // Dedicated Cave & Shared State Slots (inside zero-filled ELF gap 0x050DB800..0x050DBFFF)
    public const ulong CaveBaseOffset = 0x050DB800UL;
    public const int CaveTotalSize = 0x700;

    public const ulong SlotFlagInfHealth = 0x050DB800UL;
    public const ulong SlotFlagOneHitKill = 0x050DB801UL;
    public const ulong SlotFlagDamageMult = 0x050DB802UL;
    public const ulong SlotFlagInfEchoes = 0x050DB803UL;
    public const ulong SlotFlagEchoesMult = 0x050DB804UL;
    public const ulong SlotFlagGodMode = 0x050DB805UL;
    public const ulong SlotValDamageMult = 0x050DB808UL;
    public const ulong SlotValEchoesMult = 0x050DB80CUL;
    public const ulong SlotValGameSpeed = 0x050DB810UL;
    public const ulong SlotValPlayerSpeed = 0x050DB814UL;
    public const ulong SlotVecMoveSpeed = 0x050DB820UL; // 16-byte aligned [mult, 1.0f, mult, 1.0f]

    public const ulong CaveDamageOffset = 0x050DB880UL;
    public const ulong CaveStaminaOffset = 0x050DB960UL;
    public const ulong CaveConsumablesOffset = 0x050DB990UL;
    public const ulong CaveBloodEchoesOffset = 0x050DB9C0UL;
    public const ulong CaveDropRateOffset = 0x050DBA60UL;
    public const ulong CaveGameSpeedOffset = 0x050DBA90UL;
    public const ulong CavePlayerSpeedOffset = 0x050DBAF0UL;
    public const ulong CaveMoveSpeedOffset = 0x050DBB60UL;
    public const ulong CaveGodIsNoHitOffset = 0x050DBBB0UL;
    public const ulong CaveGodCanHitOffset = 0x050DBC00UL;
    public const ulong CaveGodTakeHitOffset = 0x050DBC50UL;
    public const ulong CaveGodCdmNoHitOffset = 0x050DBCA0UL;
    public const ulong CavePlayerNoDamageOffset = 0x050DBCF0UL;
}
