using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using BloodborneTrainer.Native;

namespace BloodborneTrainer.Services;

public enum QuickSaveLoadOutcome
{
    SuccessSaved,
    SuccessLoadedAtTitle,
    SuccessLoadedReturnedToTitle,
    SuccessUndoAtTitle,
    SuccessUndoReturnedToTitle,
    Busy,
    SaveDirNotFound,
    SaveNotAllowedNow,
    SaveTimedOut,
    NoQuickSaveFound,
    NoUndoSaveFound,
    ReturnToTitleTimedOut,
    IoFailed
}

public sealed record PlayerTelemetry(
    bool IsAttached,
    int ProcessId,
    string ProcessName,
    bool InGame,
    string CharacterName,
    int Level,
    int Hp,
    int MaxHp,
    int Stamina,
    int MaxStamina,
    int BloodEchoes,
    int Insight,
    float PosX,
    float PosY,
    float PosZ,
    bool HasSavedPosition,
    bool HasUndoPosition);

public sealed class BloodborneTrainerService : IDisposable
{
    private const uint CdmNoHitBit = 0x08;

    private readonly Win32Memory _mem = new();
    private readonly Dictionary<ulong, byte[]> _activeOriginalBytes = new();
    private bool _caveInitialized;

    private (float X, float Y, float Z)? _savedPosition;
    private (float X, float Y, float Z)? _undoPosition;
    private int _saveLoadBusy;
    private ulong _suppressedCanSaveGameMan;

    public bool InfiniteHealth { get; private set; }
    public bool GodModeNoHit { get; private set; }
    public bool InfStamina { get; private set; }
    public bool InfBullets { get; private set; }
    public bool InfItems { get; private set; }
    public bool NoRallyDecay { get; private set; }
    public bool KeepEchoesOnDeath { get; private set; }
    public bool MaxDropRate { get; private set; }
    public bool InfBloodEchoes { get; private set; }
    public bool OneHitKill { get; private set; }
    public bool DamageMultiplierEnabled { get; private set; }
    public float DamageMultiplier { get; private set; } = 2.0f;
    public bool EchoesMultiplierEnabled { get; private set; }
    public float EchoesMultiplier { get; private set; } = 2.0f;
    public bool PlayerSpeedEnabled { get; private set; }
    public float PlayerSpeedMultiplier { get; private set; } = 1.5f;
    public bool MoveSpeedEnabled { get; private set; }
    public float MoveSpeedMultiplier { get; private set; } = 1.5f;
    public bool GameSpeedEnabled { get; private set; }
    public float GameSpeedMultiplier { get; private set; } = 2.0f;
    public bool Stealth { get; private set; }
    public bool Silent { get; private set; }
    public bool NoEnemyAttack { get; private set; }
    public bool FreezeEnemyAi { get; private set; }
    public bool FreezeInsight { get; private set; }

    public string CurrentProcessPath => _mem.ProcessPath;
    public string LastStatusMessage { get; private set; } = string.Empty;

    public bool EnsureAttached()
    {
        bool wasAttached = _mem.IsAttached;
        if (_mem.TryAttach("bb-probe"))
        {
            if (!wasAttached)
            {
                _caveInitialized = false;
                _activeOriginalBytes.Clear();
                ReapplyEnabledToggles();
            }
            return true;
        }

        if (wasAttached)
        {
            _caveInitialized = false;
            _activeOriginalBytes.Clear();
        }
        return false;
    }

    private void ReapplyEnabledToggles()
    {
        if (!_mem.IsAttached)
            return;

        if (InfiniteHealth) ApplyInfiniteHealth(true);
        if (GodModeNoHit) ApplyGodModeNoHit(true);
        if (InfStamina) ApplyInfStamina(true);
        if (InfBullets) ApplyInfBullets(true);
        if (InfItems) ApplyInfItems(true);
        if (NoRallyDecay) ApplyNoRally(true);
        if (KeepEchoesOnDeath) ApplyKeepEchoes(true);
        if (MaxDropRate) ApplyDropRate(true);
        if (InfBloodEchoes || EchoesMultiplierEnabled) ApplyBloodEchoesState();
        if (OneHitKill || DamageMultiplierEnabled) ApplyDamageState();
        if (PlayerSpeedEnabled) ApplyPlayerSpeed(true);
        if (MoveSpeedEnabled) ApplyMoveSpeed(true);
        if (GameSpeedEnabled) ApplyGameSpeed(true);
        if (Stealth) ApplyStealth(true);
        if (Silent) ApplySilent(true);
        if (NoEnemyAttack) WriteDebugFlag(BloodborneAddresses.DbgAllNoAttack, true);
        if (FreezeEnemyAi) WriteDebugFlag(BloodborneAddresses.DbgAllNoUpdateAi, true);
        if (FreezeInsight) ApplyFreezeInsight(true);
    }

    public PlayerTelemetry PollTelemetry()
    {
        if (!EnsureAttached())
        {
            return new PlayerTelemetry(false, 0, "bb-probe.exe", false, "-", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                _savedPosition.HasValue, _undoPosition.HasValue);
        }

        ulong gBase = _mem.GuestBase;
        ulong pgd = _mem.ResolvePointerChain(gBase + BloodborneAddresses.GameDataManOffset, BloodborneAddresses.PgdToPlayerGameData);
        ulong pins = _mem.ResolvePointerChain(gBase + BloodborneAddresses.WorldChrManImpOffset, BloodborneAddresses.WcmPlayerIns);
        ulong cdm = GetPlayerCdm();
        ulong phys = GetPlayerPhysics();

        bool inGame = pgd > 0x10000 && cdm > 0x10000 && pins > 0x10000;
        if (!inGame)
        {
            return new PlayerTelemetry(true, _mem.ProcessId, _mem.ProcessName, false, "-", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
                _savedPosition.HasValue, _undoPosition.HasValue);
        }

        // Maintain per-instance PlayerIns flags across loads & respawns
        if (GodModeNoHit)
            EnsurePlayerNoHitFlag(cdm, true);
        if (InfiniteHealth)
            RefillPlayerHealthIfNeeded(force: false, cdm: cdm);

        string name = _mem.ReadUtf16String(pgd + (ulong)BloodborneAddresses.PgdCharacterName, 16);
        int level = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdLevel) ?? 0;
        int echoes = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdBloodEchoes) ?? 0;
        int insight = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdInsight) ?? 0;

        int hp = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmHp) ?? 0;
        int maxHp = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmMaxHp) ?? 0;
        int stam = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmStamina) ?? 0;
        int maxStam = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmMaxStamina) ?? 0;

        float px = 0, py = 0, pz = 0;
        if (phys > 0x10000)
        {
            px = _mem.ReadFloat(phys + (ulong)BloodborneAddresses.PhysicsPosX) ?? 0f;
            py = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 4)) ?? 0f;
            pz = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 8)) ?? 0f;
        }

        return new PlayerTelemetry(
            true, _mem.ProcessId, _mem.ProcessName, true,
            string.IsNullOrWhiteSpace(name) ? "Hunter" : name,
            level, hp, maxHp, stam, maxStam, echoes, insight,
            px, py, pz, _savedPosition.HasValue, _undoPosition.HasValue);
    }

    private bool EnsureCaveMemory()
    {
        if (!_mem.IsAttached)
            return false;
        if (_caveInitialized)
            return true;

        ulong caveVa = _mem.GuestBase + BloodborneAddresses.CaveBaseOffset;
        if (!_mem.MakeRegionExecutableRW(caveVa, BloodborneAddresses.CaveTotalSize))
            return false;

        _caveInitialized = true;
        return true;
    }

    private bool WriteDebugFlag(ulong offset, bool enable)
    {
        if (!_mem.IsAttached)
            return false;
        ulong addr = _mem.GuestBase + offset;
        if (!_activeOriginalBytes.ContainsKey(addr))
        {
            if (!_mem.ReadByte(addr).HasValue)
                return false;
            // Debug flags in stock Bloodborne default to 0; always restore to 0 even if left dirty.
            _activeOriginalBytes[addr] = new byte[] { 0 };
        }
        bool ok = _mem.WriteByte(addr, enable ? (byte)1 : (byte)0);
        if (!enable && _activeOriginalBytes.ContainsKey(addr))
            _activeOriginalBytes.Remove(addr);
        return ok;
    }

    private bool ApplyCodePatch(ulong patchOffset, byte[] expectedOrig, byte[] moddedBytes, bool enable)
    {
        if (!_mem.IsAttached)
            return false;

        ulong addr = _mem.GuestBase + patchOffset;
        if (enable)
        {
            byte[]? current = _mem.ReadBytes(addr, expectedOrig.Length);
            if (current == null)
                return false;

            if (current.AsSpan().SequenceEqual(expectedOrig))
            {
                _activeOriginalBytes[addr] = (byte[])expectedOrig.Clone();
                return _mem.WriteCodeBytes(addr, moddedBytes);
            }

            if (current.AsSpan().SequenceEqual(moddedBytes))
            {
                if (!_activeOriginalBytes.ContainsKey(addr))
                    _activeOriginalBytes[addr] = (byte[])expectedOrig.Clone();
                return true;
            }

            LastStatusMessage = $"Patch byte mismatch at 0x{addr:X}";
            return false;
        }
        else
        {
            if (_activeOriginalBytes.TryGetValue(addr, out byte[]? orig))
            {
                bool ok = _mem.WriteCodeBytes(addr, orig);
                if (ok) _activeOriginalBytes.Remove(addr);
                return ok;
            }

            byte[]? current = _mem.ReadBytes(addr, expectedOrig.Length);
            if (current != null && current.AsSpan().SequenceEqual(moddedBytes))
                return _mem.WriteCodeBytes(addr, expectedOrig);
            return true;
        }
    }

    // ---------------- Feature Setters ----------------

    public bool SetInfiniteHealth(bool enabled)
    {
        InfiniteHealth = enabled;
        return !_mem.IsAttached || ApplyInfiniteHealth(enabled);
    }

    private bool ApplyInfiniteHealth(bool enabled)
    {
        bool okFlag = WriteDebugFlag(BloodborneAddresses.DbgPlayerNoDead, enabled);
        bool okHook = ApplyDamageState();
        bool okNoDmg = ApplyPlayerCheckHook(
            BloodborneAddresses.PlayerNoDamageHookOffset,
            BloodborneAddresses.PlayerNoDamageReturnOffset,
            BloodborneAddresses.PlayerNoDamageHookOrig,
            BloodborneAddresses.CavePlayerNoDamageOffset,
            BloodborneAddresses.SlotFlagInfHealth,
            directChrIns: true,
            returnByte: 1,
            enable: enabled);
        if (enabled)
            RefillPlayerHealthIfNeeded(force: true);
        return okFlag && okHook && okNoDmg;
    }

    private void RefillPlayerHealthIfNeeded(bool force, ulong cdm = 0)
    {
        if (!_mem.IsAttached)
            return;

        if (cdm == 0)
            cdm = GetPlayerCdm();
        if (cdm == 0)
            return;

        int? maxHp = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmMaxHp);
        if (!maxHp.HasValue || maxHp.Value <= 0)
            return;

        int? curHp = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmHp);
        if (force || !curHp.HasValue || curHp.Value < maxHp.Value)
            _mem.WriteInt32(cdm + (ulong)BloodborneAddresses.CdmHp, maxHp.Value);

        ulong pgd = GetPgd();
        if (pgd > 0x10000)
        {
            int? pgdMaxHp = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdMaxHp);
            int targetHp = pgdMaxHp.HasValue && pgdMaxHp.Value > 0 ? pgdMaxHp.Value : maxHp.Value;
            int? pgdHp = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdHp);
            if (force || !pgdHp.HasValue || pgdHp.Value < targetHp)
                _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdHp, targetHp);
        }
    }

    public bool SetGodModeNoHit(bool enabled)
    {
        GodModeNoHit = enabled;
        return !_mem.IsAttached || ApplyGodModeNoHit(enabled);
    }

    private bool ApplyGodModeNoHit(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (!_mem.WriteByte(gBase + BloodborneAddresses.SlotFlagGodMode, enabled ? (byte)1 : (byte)0))
            return false;

        bool ok = true;
        ok &= ApplyPlayerCheckHook(
            BloodborneAddresses.GodIsNoHitHookOffset,
            BloodborneAddresses.GodIsNoHitReturnOffset,
            BloodborneAddresses.GodIsNoHitHookOrig,
            BloodborneAddresses.CaveGodIsNoHitOffset,
            BloodborneAddresses.SlotFlagGodMode,
            directChrIns: true,
            returnByte: 1,
            enable: enabled);
        ok &= ApplyPlayerCheckHook(
            BloodborneAddresses.GodCanHitHookOffset,
            BloodborneAddresses.GodCanHitReturnOffset,
            BloodborneAddresses.GodCanHitHookOrig,
            BloodborneAddresses.CaveGodCanHitOffset,
            BloodborneAddresses.SlotFlagGodMode,
            directChrIns: false,
            returnByte: 0,
            enable: enabled,
            matchRsi: true);
        ok &= ApplyPlayerCheckHook(
            BloodborneAddresses.GodTakeHitHookOffset,
            BloodborneAddresses.GodTakeHitReturnOffset,
            BloodborneAddresses.GodTakeHitHookOrig,
            BloodborneAddresses.CaveGodTakeHitOffset,
            BloodborneAddresses.SlotFlagGodMode,
            directChrIns: false,
            returnByte: 0,
            enable: enabled);
        ok &= ApplyPlayerCheckHook(
            BloodborneAddresses.GodCdmNoHitHookOffset,
            BloodborneAddresses.GodCdmNoHitReturnOffset,
            BloodborneAddresses.GodCdmNoHitHookOrig,
            BloodborneAddresses.CaveGodCdmNoHitOffset,
            BloodborneAddresses.SlotFlagGodMode,
            directChrIns: false,
            returnByte: 1,
            enable: enabled);

        ulong cdm = GetPlayerCdm();
        if (cdm != 0)
            EnsurePlayerNoHitFlag(cdm, enabled);

        return ok;
    }

    private bool ApplyPlayerCheckHook(
        ulong hookOffset,
        ulong returnOffset,
        byte[] origBytes,
        ulong caveOffset,
        ulong slotFlagOffset,
        bool directChrIns,
        byte returnByte,
        bool enable,
        bool matchRsi = false)
    {
        return ApplyCaveHook(
            hookOffset,
            origBytes,
            caveOffset,
            enable,
            gBase => CodeCaveAssembler.BuildPlayerCheckReturnCave(
                gBase, caveOffset, slotFlagOffset, directChrIns, returnByte, origBytes, returnOffset, matchRsi));
    }

    private bool ApplyCaveHook(
        ulong hookOffset,
        byte[] origBytes,
        ulong caveOffset,
        bool enable,
        Func<ulong, byte[]> buildCave)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (enable)
        {
            byte[] cave = buildCave(gBase);
            if (!_mem.WriteCodeBytes(gBase + caveOffset, cave))
                return false;
        }

        byte[] jump = CodeCaveAssembler.BuildNearJumpPatch(
            gBase + hookOffset, gBase + caveOffset, origBytes.Length);
        return ApplyCodePatch(hookOffset, origBytes, jump, enable);
    }

    private bool EnsurePlayerNoHitFlag(ulong cdm, bool enable)
    {
        ulong addr = cdm + (ulong)BloodborneAddresses.CdmStatusFlags;
        int? flags = _mem.ReadInt32(addr);
        if (!flags.HasValue)
            return false;
        uint current = unchecked((uint)flags.Value);
        uint desired = enable ? (current | CdmNoHitBit) : (current & ~CdmNoHitBit);
        if (current == desired)
            return true;
        return _mem.WriteInt32(addr, unchecked((int)desired));
    }

    public bool SetOneHitKill(bool enabled)
    {
        OneHitKill = enabled;
        return !_mem.IsAttached || ApplyDamageState();
    }

    public bool SetDamageMultiplier(bool enabled, float mult)
    {
        DamageMultiplierEnabled = enabled;
        DamageMultiplier = Math.Clamp(mult, 0.1f, 1000f);
        return !_mem.IsAttached || ApplyDamageState();
    }

    private bool ApplyDamageState()
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagInfHealth, InfiniteHealth ? (byte)1 : (byte)0);
        _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagOneHitKill, OneHitKill ? (byte)1 : (byte)0);
        _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagDamageMult, DamageMultiplierEnabled ? (byte)1 : (byte)0);
        _mem.WriteFloat(gBase + BloodborneAddresses.SlotValDamageMult, DamageMultiplier);

        bool needSetHpHook = InfiniteHealth || OneHitKill;
        bool okSetHp = ApplyCaveHook(
            BloodborneAddresses.DamageHookOffset,
            BloodborneAddresses.DamageHookOrig,
            BloodborneAddresses.CaveDamageOffset,
            needSetHpHook,
            CodeCaveAssembler.BuildDamageCave);

        bool okApplyHitDmg = ApplyCaveHook(
            BloodborneAddresses.ApplyHitDmgHookOffset,
            BloodborneAddresses.ApplyHitDmgHookOrig,
            BloodborneAddresses.CaveApplyHitDmgOffset,
            DamageMultiplierEnabled,
            CodeCaveAssembler.BuildApplyHitDmgCave);

        return okSetHp && okApplyHitDmg;
    }

    public bool SetInfStamina(bool enabled)
    {
        InfStamina = enabled;
        return !_mem.IsAttached || ApplyInfStamina(enabled);
    }

    private bool ApplyInfStamina(bool enabled)
    {
        bool okFlag = WriteDebugFlag(BloodborneAddresses.DbgAllNoStaminaConsume, enabled);
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (enabled)
        {
            byte[] cave = CodeCaveAssembler.BuildStaminaCave(gBase);
            if (!_mem.WriteCodeBytes(gBase + BloodborneAddresses.CaveStaminaOffset, cave))
                return false;
        }

        byte[] jump = CodeCaveAssembler.BuildNearJumpPatch(
            gBase + BloodborneAddresses.StaminaHookOffset,
            gBase + BloodborneAddresses.CaveStaminaOffset,
            BloodborneAddresses.StaminaHookOrig.Length);

        return okFlag && ApplyCodePatch(BloodborneAddresses.StaminaHookOffset, BloodborneAddresses.StaminaHookOrig, jump, enabled);
    }

    public bool SetInfBullets(bool enabled)
    {
        InfBullets = enabled;
        return !_mem.IsAttached || ApplyInfBullets(enabled);
    }

    private bool ApplyInfBullets(bool enabled)
    {
        bool a = WriteDebugFlag(BloodborneAddresses.DbgAllNoArrowConsume, enabled);
        bool b = WriteDebugFlag(BloodborneAddresses.DbgAllNoMagicQtyConsume, enabled);
        return a && b;
    }

    public bool SetInfItems(bool enabled)
    {
        InfItems = enabled;
        return !_mem.IsAttached || ApplyInfItems(enabled);
    }

    private bool ApplyInfItems(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (enabled)
        {
            byte[] cave = CodeCaveAssembler.BuildConsumablesCave(gBase);
            if (!_mem.WriteCodeBytes(gBase + BloodborneAddresses.CaveConsumablesOffset, cave))
                return false;
        }

        byte[] jump = CodeCaveAssembler.BuildNearJumpPatch(
            gBase + BloodborneAddresses.ConsumablesHookOffset,
            gBase + BloodborneAddresses.CaveConsumablesOffset,
            BloodborneAddresses.ConsumablesHookOrig.Length);

        return ApplyCodePatch(BloodborneAddresses.ConsumablesHookOffset, BloodborneAddresses.ConsumablesHookOrig, jump, enabled);
    }

    public bool SetNoRallyDecay(bool enabled)
    {
        NoRallyDecay = enabled;
        return !_mem.IsAttached || ApplyNoRally(enabled);
    }

    private bool ApplyNoRally(bool enabled)
    {
        bool p1 = ApplyCodePatch(BloodborneAddresses.NoRallyPatch1Offset, BloodborneAddresses.NoRallyOrig1, BloodborneAddresses.NoRallyMod1, enabled);
        bool p2 = ApplyCodePatch(BloodborneAddresses.NoRallyPatch2Offset, BloodborneAddresses.NoRallyOrig2, BloodborneAddresses.NoRallyMod2, enabled);
        return p1 && p2;
    }

    public bool SetKeepEchoesOnDeath(bool enabled)
    {
        KeepEchoesOnDeath = enabled;
        return !_mem.IsAttached || ApplyKeepEchoes(enabled);
    }

    private bool ApplyKeepEchoes(bool enabled)
    {
        return ApplyCodePatch(BloodborneAddresses.KeepEchoesHookOffset, BloodborneAddresses.KeepEchoesOrig, BloodborneAddresses.KeepEchoesNop, enabled);
    }

    public bool SetMaxDropRate(bool enabled)
    {
        MaxDropRate = enabled;
        return !_mem.IsAttached || ApplyDropRate(enabled);
    }

    private bool ApplyDropRate(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (!_mem.WriteByte(gBase + BloodborneAddresses.SlotFlagMaxDrop, enabled ? (byte)1 : (byte)0))
            return false;

        bool ok1 = ApplyCaveHook(
            BloodborneAddresses.ItemLot1HookOffset,
            BloodborneAddresses.ItemLot1HookOrig,
            BloodborneAddresses.CaveItemLot1Offset,
            enabled,
            b => CodeCaveAssembler.BuildItemLotDropCave(
                b, BloodborneAddresses.CaveItemLot1Offset, BloodborneAddresses.ItemLot1ReturnOffset, BloodborneAddresses.ItemLot1HookOrig));

        bool ok2 = ApplyCaveHook(
            BloodborneAddresses.ItemLot2HookOffset,
            BloodborneAddresses.ItemLot2HookOrig,
            BloodborneAddresses.CaveItemLot2Offset,
            enabled,
            b => CodeCaveAssembler.BuildItemLotDropCave(
                b, BloodborneAddresses.CaveItemLot2Offset, BloodborneAddresses.ItemLot2ReturnOffset, BloodborneAddresses.ItemLot2HookOrig));

        return ok1 && ok2;
    }

    public bool SetInfBloodEchoes(bool enabled)
    {
        InfBloodEchoes = enabled;
        return !_mem.IsAttached || ApplyBloodEchoesState();
    }

    public bool SetEchoesMultiplier(bool enabled, float mult)
    {
        EchoesMultiplierEnabled = enabled;
        EchoesMultiplier = Math.Clamp(mult, 0.1f, 1000f);
        return !_mem.IsAttached || ApplyBloodEchoesState();
    }

    private static readonly (ulong Hook, ulong Ret, byte[] Orig, ulong Cave, CodeCaveAssembler.DeltaClampOp Op)[] EchoesSpendSpecs =
    {
        (BloodborneAddresses.ShopEchoHookOffset,     BloodborneAddresses.ShopEchoReturnOffset,     BloodborneAddresses.ShopEchoHookOrig,     BloodborneAddresses.CaveShopEchoOffset,     CodeCaveAssembler.DeltaClampOp.SubPositiveEcx),
        (BloodborneAddresses.WorkshopEchoHookOffset, BloodborneAddresses.WorkshopEchoReturnOffset, BloodborneAddresses.WorkshopEchoHookOrig, BloodborneAddresses.CaveWorkshopEchoOffset, CodeCaveAssembler.DeltaClampOp.SkipSubWorkshopRbp260),
        (BloodborneAddresses.PctEchoHookOffset,      BloodborneAddresses.PctEchoReturnOffset,      BloodborneAddresses.PctEchoHookOrig,      BloodborneAddresses.CavePctEchoOffset,      CodeCaveAssembler.DeltaClampOp.SubPositiveEdi),
        (BloodborneAddresses.Drain1EchoHookOffset,   BloodborneAddresses.Drain1EchoReturnOffset,   BloodborneAddresses.Drain1EchoHookOrig,   BloodborneAddresses.CaveDrain1EchoOffset,   CodeCaveAssembler.DeltaClampOp.SubPositiveEdx),
        (BloodborneAddresses.Drain2EchoHookOffset,   BloodborneAddresses.Drain2EchoReturnOffset,   BloodborneAddresses.Drain2EchoHookOrig,   BloodborneAddresses.CaveDrain2EchoOffset,   CodeCaveAssembler.DeltaClampOp.SubPositiveEdx),
    };

    private static readonly (ulong Hook, ulong Ret, byte[] Orig, ulong Cave, CodeCaveAssembler.DeltaClampOp Op)[] InsightSpendSpecs =
    {
        (BloodborneAddresses.InsightDrainHookOffset,  BloodborneAddresses.InsightDrainReturnOffset,  BloodborneAddresses.InsightDrainHookOrig,  BloodborneAddresses.CaveInsightDrainOffset,  CodeCaveAssembler.DeltaClampOp.SubPositiveEbx),
        (BloodborneAddresses.InsightEventHookOffset,  BloodborneAddresses.InsightEventReturnOffset,  BloodborneAddresses.InsightEventHookOrig,  BloodborneAddresses.CaveInsightEventOffset,  CodeCaveAssembler.DeltaClampOp.SubPositiveR15d),
        (BloodborneAddresses.InsightDelta2HookOffset, BloodborneAddresses.InsightDelta2ReturnOffset, BloodborneAddresses.InsightDelta2HookOrig, BloodborneAddresses.CaveInsightDelta2Offset, CodeCaveAssembler.DeltaClampOp.AddNegativeR15d),
        (BloodborneAddresses.InsightDelta3HookOffset, BloodborneAddresses.InsightDelta3ReturnOffset, BloodborneAddresses.InsightDelta3HookOrig, BloodborneAddresses.CaveInsightDelta3Offset, CodeCaveAssembler.DeltaClampOp.AddNegativeEbx),
        (BloodborneAddresses.InsightDelta4HookOffset, BloodborneAddresses.InsightDelta4ReturnOffset, BloodborneAddresses.InsightDelta4HookOrig, BloodborneAddresses.CaveInsightDelta4Offset, CodeCaveAssembler.DeltaClampOp.AddNegativeR14d),
        (BloodborneAddresses.InsightDelta5HookOffset, BloodborneAddresses.InsightDelta5ReturnOffset, BloodborneAddresses.InsightDelta5HookOrig, BloodborneAddresses.CaveInsightDelta5Offset, CodeCaveAssembler.DeltaClampOp.SubPositiveRbp1B4),
        (BloodborneAddresses.ShopInsHookOffset,       BloodborneAddresses.ShopInsReturnOffset,       BloodborneAddresses.ShopInsHookOrig,       BloodborneAddresses.CaveShopInsOffset,       CodeCaveAssembler.DeltaClampOp.SubPositiveEax),
        (BloodborneAddresses.BellInsHookOffset,       BloodborneAddresses.BellInsReturnOffset,       BloodborneAddresses.BellInsHookOrig,       BloodborneAddresses.CaveBellInsOffset,       CodeCaveAssembler.DeltaClampOp.SkipDecEcxBell),
        (BloodborneAddresses.Drain1InsHookOffset,     BloodborneAddresses.Drain1InsReturnOffset,     BloodborneAddresses.Drain1InsHookOrig,     BloodborneAddresses.CaveDrain1InsOffset,     CodeCaveAssembler.DeltaClampOp.SubPositiveEsi),
        (BloodborneAddresses.Drain2InsHookOffset,     BloodborneAddresses.Drain2InsReturnOffset,     BloodborneAddresses.Drain2InsHookOrig,     BloodborneAddresses.CaveDrain2InsOffset,     CodeCaveAssembler.DeltaClampOp.SubPositiveEsi),
    };

    private bool ApplyBloodEchoesState()
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagInfEchoes, InfBloodEchoes ? (byte)1 : (byte)0);
        _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagEchoesMult, EchoesMultiplierEnabled ? (byte)1 : (byte)0);
        _mem.WriteFloat(gBase + BloodborneAddresses.SlotValEchoesMult, EchoesMultiplier);

        bool needEchoHooks = InfBloodEchoes || EchoesMultiplierEnabled;
        bool ok = ApplyCaveHook(
            BloodborneAddresses.BloodEchoesHookOffset,
            BloodborneAddresses.BloodEchoesHookOrig,
            BloodborneAddresses.CaveBloodEchoesOffset,
            needEchoHooks,
            CodeCaveAssembler.BuildBloodEchoesCave);

        ok &= ApplyCaveHook(
            BloodborneAddresses.AddSoulHookOffset,
            BloodborneAddresses.AddSoulHookOrig,
            BloodborneAddresses.CaveAddSoulOffset,
            needEchoHooks,
            CodeCaveAssembler.BuildAddSoulCave);

        ok &= ApplyCaveHook(
            BloodborneAddresses.KillEchoesHookOffset,
            BloodborneAddresses.KillEchoesHookOrig,
            BloodborneAddresses.CaveKillEchoesOffset,
            EchoesMultiplierEnabled,
            CodeCaveAssembler.BuildKillEchoesCave);

        ok &= ApplyCaveHook(
            BloodborneAddresses.EchoesUiSetHookOffset,
            BloodborneAddresses.EchoesUiSetHookOrig,
            BloodborneAddresses.CaveEchoesUiSetOffset,
            InfBloodEchoes,
            b => CodeCaveAssembler.BuildUiSetFloorCave(
                b, BloodborneAddresses.CaveEchoesUiSetOffset, BloodborneAddresses.SlotFlagInfEchoes, BloodborneAddresses.PgdBloodEchoes, valueRegIsEdx: false));

        ok &= ApplyDeltaClampHooks(EchoesSpendSpecs, BloodborneAddresses.SlotFlagInfEchoes, InfBloodEchoes);
        return ok;
    }

    public bool SetPlayerSpeed(bool enabled, float mult)
    {
        PlayerSpeedEnabled = enabled;
        PlayerSpeedMultiplier = Math.Clamp(mult, 0.1f, 20f);
        return !_mem.IsAttached || ApplyPlayerSpeed(enabled);
    }

    public bool SetMoveSpeed(bool enabled, float mult)
    {
        MoveSpeedEnabled = enabled;
        MoveSpeedMultiplier = Math.Clamp(mult, 0.1f, 20f);
        return !_mem.IsAttached || ApplyMoveSpeed(enabled);
    }

    private bool ApplyMoveSpeed(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        float mult = enabled ? MoveSpeedMultiplier : 1.0f;
        ulong vecAddr = gBase + BloodborneAddresses.SlotVecMoveSpeed;
        bool okVec = _mem.WriteFloat(vecAddr, mult)
                  && _mem.WriteFloat(vecAddr + 4, 1.0f)
                  && _mem.WriteFloat(vecAddr + 8, mult)
                  && _mem.WriteFloat(vecAddr + 12, 1.0f);
        if (!okVec)
            return false;

        if (enabled)
        {
            byte[] cave = CodeCaveAssembler.BuildMoveSpeedCave(gBase);
            if (!_mem.WriteCodeBytes(gBase + BloodborneAddresses.CaveMoveSpeedOffset, cave))
                return false;
        }
        else
        {
            System.Threading.Thread.Sleep(20);
        }

        byte[] jump = CodeCaveAssembler.BuildNearJumpPatch(
            gBase + BloodborneAddresses.MoveSpeedHookOffset,
            gBase + BloodborneAddresses.CaveMoveSpeedOffset,
            BloodborneAddresses.MoveSpeedHookOrig.Length);

        return ApplyCodePatch(BloodborneAddresses.MoveSpeedHookOffset, BloodborneAddresses.MoveSpeedHookOrig, jump, enabled);
    }

    private bool ApplyPlayerSpeed(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        float mult = enabled ? PlayerSpeedMultiplier : 1.0f;
        if (!_mem.WriteFloat(gBase + BloodborneAddresses.SlotValPlayerSpeed, mult))
            return false;

        if (!enabled)
            System.Threading.Thread.Sleep(20);

        bool okSpeed = ApplyCaveHook(
            BloodborneAddresses.PlayerSpeedHookOffset,
            BloodborneAddresses.PlayerSpeedHookOrig,
            BloodborneAddresses.CavePlayerSpeedOffset,
            enabled,
            CodeCaveAssembler.BuildPlayerSpeedCave);

        bool okResist = ApplyCaveHook(
            BloodborneAddresses.PlayerResistDtHookOffset,
            BloodborneAddresses.PlayerResistDtHookOrig,
            BloodborneAddresses.CavePlayerResistDtOffset,
            enabled,
            CodeCaveAssembler.BuildPlayerResistRawDtCave);

        bool okSpEffect = ApplyCaveHook(
            BloodborneAddresses.PlayerSpEffectDtHookOffset,
            BloodborneAddresses.PlayerSpEffectDtHookOrig,
            BloodborneAddresses.CavePlayerSpEffectDtOffset,
            enabled,
            CodeCaveAssembler.BuildPlayerSpEffectRawDtCave);

        return okSpeed && okResist && okSpEffect;
    }

    public bool SetGameSpeed(bool enabled, float mult)
    {
        GameSpeedEnabled = enabled;
        GameSpeedMultiplier = Math.Clamp(mult, 0.1f, 20f);
        return !_mem.IsAttached || ApplyGameSpeed(enabled);
    }

    private bool ApplyGameSpeed(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        ulong gBase = _mem.GuestBase;
        if (!_mem.WriteFloat(gBase + BloodborneAddresses.SlotValGameSpeed, enabled ? GameSpeedMultiplier : 1.0f))
            return false;

        if (enabled)
        {
            byte[] cave = CodeCaveAssembler.BuildGameSpeedCave(gBase);
            if (!_mem.WriteCodeBytes(gBase + BloodborneAddresses.CaveGameSpeedOffset, cave))
                return false;
        }
        else
        {
            System.Threading.Thread.Sleep(20);
        }

        byte[] jump = CodeCaveAssembler.BuildNearJumpPatch(
            gBase + BloodborneAddresses.GameSpeedHookOffset,
            gBase + BloodborneAddresses.CaveGameSpeedOffset,
            BloodborneAddresses.GameSpeedHookOrig.Length);

        return ApplyCodePatch(BloodborneAddresses.GameSpeedHookOffset, BloodborneAddresses.GameSpeedHookOrig, jump, enabled);
    }

    public bool SetStealth(bool enabled)
    {
        Stealth = enabled;
        return !_mem.IsAttached || ApplyStealth(enabled);
    }

    private bool ApplyStealth(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        bool okHide = WriteDebugFlag(BloodborneAddresses.DbgPlayerHide, enabled);
        bool okSlot = _mem.WriteByte(_mem.GuestBase + BloodborneAddresses.SlotFlagStealth, enabled ? (byte)1 : (byte)0);
        bool okSilentHook = ApplySilentPerceptionHook();
        return okHide && okSlot && okSilentHook;
    }

    public bool SetSilent(bool enabled)
    {
        Silent = enabled;
        return !_mem.IsAttached || ApplySilent(enabled);
    }

    private bool ApplySilent(bool enabled)
    {
        bool okFlag = WriteDebugFlag(BloodborneAddresses.DbgPlayerSilence, enabled);
        bool okHook = ApplySilentPerceptionHook();
        return okFlag && okHook;
    }

    private bool ApplySilentPerceptionHook()
    {
        return ApplyCaveHook(
            BloodborneAddresses.SilentCheckHookOffset,
            BloodborneAddresses.SilentCheckHookOrig,
            BloodborneAddresses.CaveSilentCheckOffset,
            Stealth || Silent,
            CodeCaveAssembler.BuildSilentCheckCave);
    }

    public bool SetNoEnemyAttack(bool enabled) { NoEnemyAttack = enabled; return !_mem.IsAttached || WriteDebugFlag(BloodborneAddresses.DbgAllNoAttack, enabled); }
    public bool SetFreezeEnemyAi(bool enabled) { FreezeEnemyAi = enabled; return !_mem.IsAttached || WriteDebugFlag(BloodborneAddresses.DbgAllNoUpdateAi, enabled); }

    public bool SetFreezeInsight(bool enabled)
    {
        FreezeInsight = enabled;
        return !_mem.IsAttached || ApplyFreezeInsight(enabled);
    }

    private bool ApplyFreezeInsight(bool enabled)
    {
        if (!EnsureCaveMemory())
            return false;

        if (!_mem.WriteByte(_mem.GuestBase + BloodborneAddresses.SlotFlagFreezeInsight, enabled ? (byte)1 : (byte)0))
            return false;

        bool ok = ApplyCaveHook(
            BloodborneAddresses.InsightUiSetHookOffset,
            BloodborneAddresses.InsightUiSetHookOrig,
            BloodborneAddresses.CaveInsightUiSetOffset,
            enabled,
            b => CodeCaveAssembler.BuildUiSetFloorCave(
                b, BloodborneAddresses.CaveInsightUiSetOffset, BloodborneAddresses.SlotFlagFreezeInsight, BloodborneAddresses.PgdInsight, valueRegIsEdx: true));

        ok &= ApplyDeltaClampHooks(InsightSpendSpecs, BloodborneAddresses.SlotFlagFreezeInsight, enabled);
        return ok;
    }

    private bool ApplyDeltaClampHooks(
        (ulong Hook, ulong Ret, byte[] Orig, ulong Cave, CodeCaveAssembler.DeltaClampOp Op)[] specs,
        ulong slotFlagOffset,
        bool enable)
    {
        bool ok = true;
        foreach (var (hook, ret, orig, cave, op) in specs)
        {
            ok &= ApplyCaveHook(
                hook,
                orig,
                cave,
                enable,
                b => CodeCaveAssembler.BuildDeltaClampCave(b, cave, ret, orig, slotFlagOffset, op));
        }
        return ok;
    }

    // ---------------- One-Shot Actions ----------------

    private ulong GetPgd() =>
        _mem.IsAttached
            ? _mem.ResolvePointerChain(_mem.GuestBase + BloodborneAddresses.GameDataManOffset, BloodborneAddresses.PgdToPlayerGameData)
            : 0;

    private ulong GetPlayerIns() =>
        _mem.IsAttached
            ? _mem.ResolvePointerChain(_mem.GuestBase + BloodborneAddresses.WorldChrManImpOffset, BloodborneAddresses.WcmPlayerIns)
            : 0;

    private ulong GetPlayerPhysics() =>
        _mem.IsAttached
            ? _mem.ResolvePointerChain(
                _mem.GuestBase + BloodborneAddresses.WorldChrManImpOffset,
                BloodborneAddresses.WcmPlayerIns,
                BloodborneAddresses.PlayerModuleRoot,
                BloodborneAddresses.ModuleToPhysics)
            : 0;

    private ulong GetPlayerCdm() =>
        _mem.IsAttached
            ? _mem.ResolvePointerChain(
                _mem.GuestBase + BloodborneAddresses.WorldChrManImpOffset,
                BloodborneAddresses.WcmPlayerIns,
                BloodborneAddresses.PlayerModuleRoot,
                BloodborneAddresses.ModuleToChrData)
            : 0;

    public bool AddBloodEchoes(int delta)
    {
        ulong pgd = GetPgd();
        if (pgd == 0) return false;
        int? cur = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdBloodEchoes);
        if (!cur.HasValue) return false;
        long next = Math.Clamp((long)cur.Value + delta, 0, 999_999_999);
        return _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdBloodEchoes, (int)next);
    }

    public bool AddInsight(int delta)
    {
        ulong pgd = GetPgd();
        if (pgd == 0) return false;
        int? cur = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdInsight);
        if (!cur.HasValue) return false;
        int next = Math.Clamp(cur.Value + delta, 0, 99);
        return _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdInsight, next);
    }

    public bool AddAttribute(int statOffset, int delta)
    {
        ulong pgd = GetPgd();
        if (pgd == 0) return false;
        int? cur = _mem.ReadInt32(pgd + (ulong)statOffset);
        if (!cur.HasValue) return false;
        int next = Math.Clamp(cur.Value + delta, 1, 99);
        if (!_mem.WriteInt32(pgd + (ulong)statOffset, next))
            return false;

        // Always sync Blood Level with the 6 core attributes
        SyncLevelFromStats(pgd);
        return true;
    }

    private void SyncLevelFromStats(ulong pgd)
    {
        int vit = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdVitality) ?? 0;
        int end = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdEndurance) ?? 0;
        int str = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdStrength) ?? 0;
        int skl = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdSkill) ?? 0;
        int blt = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdBloodtinge) ?? 0;
        int arc = _mem.ReadInt32(pgd + (ulong)BloodborneAddresses.PgdArcane) ?? 0;
        int computedLevel = Math.Clamp(vit + end + str + skl + blt + arc - 50, 4, 544);
        _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdLevel, computedLevel);
    }

    public bool RestoreHealthAndStamina()
    {
        ulong cdm = GetPlayerCdm();
        ulong pgd = GetPgd();
        if (cdm == 0) return false;

        int maxHp = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmMaxHp) ?? 0;
        int maxStam = _mem.ReadInt32(cdm + (ulong)BloodborneAddresses.CdmMaxStamina) ?? 0;
        bool ok = true;
        if (maxHp > 0)
        {
            ok &= _mem.WriteInt32(cdm + (ulong)BloodborneAddresses.CdmHp, maxHp);
            if (pgd > 0x10000) _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdHp, maxHp);
        }
        if (maxStam > 0)
        {
            ok &= _mem.WriteInt32(cdm + (ulong)BloodborneAddresses.CdmStamina, maxStam);
            if (pgd > 0x10000) _mem.WriteInt32(pgd + (ulong)BloodborneAddresses.PgdStamina, maxStam);
        }

        // Clear any pending Rally (orange regain health) to prevent lingering or overflow
        ok &= _mem.WriteFloat(cdm + (ulong)BloodborneAddresses.CdmRallyTotal, 0.0f);
        ok &= _mem.WriteFloat(cdm + (ulong)BloodborneAddresses.CdmRallyBase, 0.0f);
        ok &= _mem.WriteFloat(cdm + (ulong)BloodborneAddresses.CdmRallyTimer, 0.0f);
        ok &= _mem.WriteFloat(cdm + (ulong)BloodborneAddresses.CdmRallyPending, 0.0f);
        ok &= _mem.WriteFloat(cdm + (ulong)BloodborneAddresses.CdmRallyRatio, 0.0f);
        return ok;
    }

    public bool SavePosition()
    {
        ulong phys = GetPlayerPhysics();
        if (phys == 0) return false;
        float? x = _mem.ReadFloat(phys + (ulong)BloodborneAddresses.PhysicsPosX);
        float? y = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 4));
        float? z = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 8));
        if (!x.HasValue || !y.HasValue || !z.HasValue) return false;
        _savedPosition = (x.Value, y.Value, z.Value);
        return true;
    }

    public bool TeleportToSaved()
    {
        if (!_savedPosition.HasValue) return false;
        ulong phys = GetPlayerPhysics();
        if (phys == 0) return false;
        float? cx = _mem.ReadFloat(phys + (ulong)BloodborneAddresses.PhysicsPosX);
        float? cy = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 4));
        float? cz = _mem.ReadFloat(phys + (ulong)(BloodborneAddresses.PhysicsPosX + 8));
        if (cx.HasValue && cy.HasValue && cz.HasValue)
            _undoPosition = (cx.Value, cy.Value, cz.Value);

        var (tx, ty, tz) = _savedPosition.Value;
        return WriteTeleportPosition(phys, tx, ty, tz);
    }

    public bool UndoTeleport()
    {
        if (!_undoPosition.HasValue) return false;
        ulong phys = GetPlayerPhysics();
        if (phys == 0) return false;
        var (ux, uy, uz) = _undoPosition.Value;
        return WriteTeleportPosition(phys, ux, uy, uz);
    }

    private bool WriteTeleportPosition(ulong phys, float x, float y, float z)
    {
        byte[] vec16 = new byte[16];
        Buffer.BlockCopy(BitConverter.GetBytes(x), 0, vec16, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(y), 0, vec16, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(z), 0, vec16, 8, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, vec16, 12, 4);

        ulong hkpProxy = _mem.ResolvePointerChain(phys + 0x218, 0x38);
        if (hkpProxy > 0x10000)
            _mem.WriteBytes(hkpProxy + 0x70, vec16);

        return _mem.WriteBytes(phys + (ulong)BloodborneAddresses.PhysicsPosX, vec16)
            && _mem.WriteBytes(phys + (ulong)BloodborneAddresses.PhysicsPrevPosX, vec16)
            && _mem.WriteBytes(phys + (ulong)BloodborneAddresses.PhysicsTeleportFlags, new byte[] { 1, 1 })
            && _mem.WriteByte(phys + (ulong)BloodborneAddresses.PhysicsForceSyncFlag, 1);
    }

    private static readonly (ulong HookOffset, byte[] OrigBytes)[] KnownCaveHookSites = BuildKnownCaveHookSites();

    private static (ulong HookOffset, byte[] OrigBytes)[] BuildKnownCaveHookSites()
    {
        var list = new List<(ulong, byte[])>
        {
            (BloodborneAddresses.DamageHookOffset, BloodborneAddresses.DamageHookOrig),
            (BloodborneAddresses.ApplyHitDmgHookOffset, BloodborneAddresses.ApplyHitDmgHookOrig),
            (BloodborneAddresses.StaminaHookOffset, BloodborneAddresses.StaminaHookOrig),
            (BloodborneAddresses.ConsumablesHookOffset, BloodborneAddresses.ConsumablesHookOrig),
            (BloodborneAddresses.BloodEchoesHookOffset, BloodborneAddresses.BloodEchoesHookOrig),
            (BloodborneAddresses.AddSoulHookOffset, BloodborneAddresses.AddSoulHookOrig),
            (BloodborneAddresses.KillEchoesHookOffset, BloodborneAddresses.KillEchoesHookOrig),
            (BloodborneAddresses.ItemLot1HookOffset, BloodborneAddresses.ItemLot1HookOrig),
            (BloodborneAddresses.ItemLot2HookOffset, BloodborneAddresses.ItemLot2HookOrig),
            (BloodborneAddresses.SilentCheckHookOffset, BloodborneAddresses.SilentCheckHookOrig),
            (BloodborneAddresses.InsightUiSetHookOffset, BloodborneAddresses.InsightUiSetHookOrig),
            (BloodborneAddresses.EchoesUiSetHookOffset, BloodborneAddresses.EchoesUiSetHookOrig),
            (BloodborneAddresses.GameSpeedHookOffset, BloodborneAddresses.GameSpeedHookOrig),
            (BloodborneAddresses.PlayerSpeedHookOffset, BloodborneAddresses.PlayerSpeedHookOrig),
            (BloodborneAddresses.PlayerResistDtHookOffset, BloodborneAddresses.PlayerResistDtHookOrig),
            (BloodborneAddresses.PlayerSpEffectDtHookOffset, BloodborneAddresses.PlayerSpEffectDtHookOrig),
            (BloodborneAddresses.MoveSpeedHookOffset, BloodborneAddresses.MoveSpeedHookOrig),
            (BloodborneAddresses.GodIsNoHitHookOffset, BloodborneAddresses.GodIsNoHitHookOrig),
            (BloodborneAddresses.GodCanHitHookOffset, BloodborneAddresses.GodCanHitHookOrig),
            (BloodborneAddresses.GodTakeHitHookOffset, BloodborneAddresses.GodTakeHitHookOrig),
            (BloodborneAddresses.GodCdmNoHitHookOffset, BloodborneAddresses.GodCdmNoHitHookOrig),
            (BloodborneAddresses.PlayerNoDamageHookOffset, BloodborneAddresses.PlayerNoDamageHookOrig),
        };
        foreach (var spec in EchoesSpendSpecs)
            list.Add((spec.Hook, spec.Orig));
        foreach (var spec in InsightSpendSpecs)
            list.Add((spec.Hook, spec.Orig));
        return list.ToArray();
    }

    private bool HasAnyActiveToggle() =>
        InfiniteHealth || GodModeNoHit || InfStamina || InfBullets || InfItems ||
        NoRallyDecay || KeepEchoesOnDeath || MaxDropRate || InfBloodEchoes || OneHitKill ||
        DamageMultiplierEnabled || EchoesMultiplierEnabled || PlayerSpeedEnabled ||
        MoveSpeedEnabled || GameSpeedEnabled || Stealth || Silent ||
        NoEnemyAttack || FreezeEnemyAi || FreezeInsight || _activeOriginalBytes.Count > 0;

    private void ClearToggleStates()
    {
        InfiniteHealth = false;
        GodModeNoHit = false;
        InfStamina = false;
        InfBullets = false;
        InfItems = false;
        NoRallyDecay = false;
        KeepEchoesOnDeath = false;
        MaxDropRate = false;
        InfBloodEchoes = false;
        OneHitKill = false;
        DamageMultiplierEnabled = false;
        EchoesMultiplierEnabled = false;
        PlayerSpeedEnabled = false;
        MoveSpeedEnabled = false;
        GameSpeedEnabled = false;
        Stealth = false;
        Silent = false;
        NoEnemyAttack = false;
        FreezeEnemyAi = false;
        FreezeInsight = false;
    }

    private void RestoreAnyOrphanedTrainerHooks(ulong gBase)
    {
        ulong caveStart = gBase + BloodborneAddresses.CaveBaseOffset;
        ulong caveEnd = caveStart + (ulong)BloodborneAddresses.CaveTotalSize;

        foreach (var (hookOffset, origBytes) in KnownCaveHookSites)
        {
            try
            {
                ulong hookVa = gBase + hookOffset;
                byte[]? live = _mem.ReadBytes(hookVa, Math.Min(5, origBytes.Length));
                if (live != null && live.Length == 5 && live[0] == 0xE9)
                {
                    int rel = BitConverter.ToInt32(live, 1);
                    ulong target = unchecked((ulong)((long)hookVa + 5 + rel));
                    if (target >= caveStart && target < caveEnd)
                        _mem.WriteCodeBytes(hookVa, origBytes);
                }
            }
            catch
            {
                // Continue restoring remaining hooks on error
            }
        }

        try
        {
            ulong keepVa = gBase + BloodborneAddresses.KeepEchoesHookOffset;
            byte[]? liveKeep = _mem.ReadBytes(keepVa, BloodborneAddresses.KeepEchoesNop.Length);
            if (liveKeep != null && liveKeep.AsSpan().SequenceEqual(BloodborneAddresses.KeepEchoesNop))
                _mem.WriteCodeBytes(keepVa, BloodborneAddresses.KeepEchoesOrig);

            ulong rally1Va = gBase + BloodborneAddresses.NoRallyPatch1Offset;
            byte[]? liveRally1 = _mem.ReadBytes(rally1Va, BloodborneAddresses.NoRallyMod1.Length);
            if (liveRally1 != null && liveRally1.AsSpan().SequenceEqual(BloodborneAddresses.NoRallyMod1))
                _mem.WriteCodeBytes(rally1Va, BloodborneAddresses.NoRallyOrig1);

            ulong rally2Va = gBase + BloodborneAddresses.NoRallyPatch2Offset;
            byte[]? liveRally2 = _mem.ReadBytes(rally2Va, BloodborneAddresses.NoRallyMod2.Length);
            if (liveRally2 != null && liveRally2.AsSpan().SequenceEqual(BloodborneAddresses.NoRallyMod2))
                _mem.WriteCodeBytes(rally2Va, BloodborneAddresses.NoRallyOrig2);
        }
        catch
        {
            // Ignore errors during defensive cleanup
        }
    }

    private static string GetQuickSaveBackupDirectory(string saveDir)
    {
        DirectoryInfo? parent = Directory.GetParent(saveDir);
        string baseDir = parent != null ? parent.FullName : saveDir;
        return Path.Combine(baseDir, "SPRJ0005.trainer_quicksave");
    }

    private static string GetUndoLoadBackupDirectory(string saveDir)
    {
        DirectoryInfo? parent = Directory.GetParent(saveDir);
        string baseDir = parent != null ? parent.FullName : saveDir;
        return Path.Combine(baseDir, "SPRJ0005.trainer_undoload");
    }

    private static Task<bool> AtomicBackupDirectoryAsync(string sourceDir, string targetBackupDir)
    {
        string tempDir = targetBackupDir + ".tmp";
        return Task.Run(() =>
        {
            try
            {
                if (Directory.Exists(tempDir))
                    Directory.Delete(tempDir, recursive: true);

                if (!CopySaveFilesWithRetry(sourceDir, tempDir, requireNonEmptyUserdata0: true))
                    return false;

                if (Directory.Exists(targetBackupDir))
                    Directory.Delete(targetBackupDir, recursive: true);

                Directory.Move(tempDir, targetBackupDir);
                return true;
            }
            catch
            {
                try
                {
                    if (Directory.Exists(tempDir))
                        Directory.Delete(tempDir, recursive: true);
                }
                catch { }
                return false;
            }
        });
    }

    private async Task<bool> TriggerInGameNativeSaveAsync(string saveDir, ulong gm)
    {
        byte? canSave = _mem.ReadByte(gm + (ulong)BloodborneAddresses.GameManCanSaveFlag);
        if (canSave == 0)
            return false;

        for (int w = 0; w < 40; w++)
        {
            if ((_mem.ReadInt32(gm + (ulong)BloodborneAddresses.GameManSaveBusyState) ?? 0) == 0)
                break;
            await Task.Delay(50).ConfigureAwait(false);
        }

        int activeSlot = _mem.ReadInt32(gm + (ulong)BloodborneAddresses.GameManActiveSaveSlot) ?? 0;
        if (activeSlot < 0 || activeSlot > 9)
            activeSlot = 0;

        DateTime beforeWrite = GetLatestSaveWriteUtc(saveDir, activeSlot);

        _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveCharacter, 1);
        _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveGeneral, 1);
        _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveProfile, 1);

        int idleAfterTriggerMs = 0;
        for (int elapsed = 0; elapsed < 4000; elapsed += 40)
        {
            await Task.Delay(40).ConfigureAwait(false);
            if (!_mem.IsAttached)
                return false;

            int busy = _mem.ReadInt32(gm + (ulong)BloodborneAddresses.GameManSaveBusyState) ?? 0;
            byte reqChr = _mem.ReadByte(gm + (ulong)BloodborneAddresses.GameManReqSaveCharacter) ?? 0;
            byte reqGen = _mem.ReadByte(gm + (ulong)BloodborneAddresses.GameManReqSaveGeneral) ?? 0;
            DateTime afterWrite = GetLatestSaveWriteUtc(saveDir, activeSlot);

            if (busy == 0 && reqChr == 0 && reqGen == 0)
            {
                if (afterWrite > beforeWrite)
                {
                    await Task.Delay(120).ConfigureAwait(false);
                    return true;
                }
                idleAfterTriggerMs += 40;
                if (idleAfterTriggerMs >= 600)
                {
                    await Task.Delay(120).ConfigureAwait(false);
                    return true;
                }
            }
            else
            {
                idleAfterTriggerMs = 0;
            }
        }

        return false;
    }

    public bool IsCurrentlyInGame()
    {
        if (!_mem.IsAttached)
            return false;
        ulong pgd = GetPgd();
        ulong pins = GetPlayerIns();
        ulong cdm = GetPlayerCdm();
        return pgd > 0x10000 && pins > 0x10000 && cdm > 0x10000;
    }

    private ulong GetGameMan() =>
        _mem.IsAttached ? _mem.ReadUInt64(_mem.GuestBase + BloodborneAddresses.GameManOffset) : 0;

    private ulong GetMenuMan() =>
        _mem.IsAttached ? _mem.ReadUInt64(_mem.GuestBase + BloodborneAddresses.MenuManOffset) : 0;

    private static DateTime GetLatestSaveWriteUtc(string saveDir, int activeSlot)
    {
        DateTime latest = DateTime.MinValue;
        string slotFile = Path.Combine(saveDir, $"userdata{Math.Clamp(activeSlot, 0, 9):D4}");
        string profileFile = Path.Combine(saveDir, "userdata0010");
        if (File.Exists(slotFile))
        {
            DateTime t = File.GetLastWriteTimeUtc(slotFile);
            if (t > latest) latest = t;
        }
        if (File.Exists(profileFile))
        {
            DateTime t = File.GetLastWriteTimeUtc(profileFile);
            if (t > latest) latest = t;
        }
        return latest;
    }

    private static bool CopySaveFilesWithRetry(string sourceDir, string targetDir, bool requireNonEmptyUserdata0)
    {
        Directory.CreateDirectory(targetDir);
        var files = new List<string>();
        foreach (string pattern in new[] { "userdata*", "backup*" })
        {
            if (Directory.Exists(sourceDir))
                files.AddRange(Directory.EnumerateFiles(sourceDir, pattern, SearchOption.TopDirectoryOnly));
        }

        if (files.Count == 0)
            return false;

        foreach (string src in files)
        {
            string dst = Path.Combine(targetDir, Path.GetFileName(src));
            bool copied = false;
            for (int attempt = 0; attempt < 12; attempt++)
            {
                try
                {
                    using var srcStream = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var dstStream = new FileStream(dst, FileMode.Create, FileAccess.Write, FileShare.None);
                    srcStream.CopyTo(dstStream);
                    dstStream.Flush(true);
                    copied = true;
                    break;
                }
                catch (IOException)
                {
                    Thread.Sleep(50);
                }
            }
            if (!copied)
                return false;
        }

        if (requireNonEmptyUserdata0 && !HasValidSaveSlotFiles(targetDir))
            return false;

        return true;
    }

    private static bool HasValidSaveSlotFiles(string dir)
    {
        if (!Directory.Exists(dir))
            return false;

        foreach (string f in Directory.EnumerateFiles(dir, "userdata*", SearchOption.TopDirectoryOnly))
        {
            if (new FileInfo(f).Length > 0)
                return true;
        }
        return false;
    }

    public async Task<QuickSaveLoadOutcome> QuickSaveAsync()
    {
        if (Interlocked.CompareExchange(ref _saveLoadBusy, 1, 0) != 0)
            return QuickSaveLoadOutcome.Busy;

        try
        {
            EnsureAttached();
            string? saveDir = RuntimeEnvironmentDetector.ResolveSaveDirectory(_mem.ProcessPath);
            if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
                return QuickSaveLoadOutcome.SaveDirNotFound;

            if (_mem.IsAttached && IsCurrentlyInGame())
            {
                ulong gm = GetGameMan();
                if (gm > 0x10000)
                {
                    byte? canSave = _mem.ReadByte(gm + (ulong)BloodborneAddresses.GameManCanSaveFlag);
                    if (canSave == 0)
                        return QuickSaveLoadOutcome.SaveNotAllowedNow;

                    if (!await TriggerInGameNativeSaveAsync(saveDir, gm).ConfigureAwait(false))
                        return QuickSaveLoadOutcome.SaveTimedOut;
                }
            }

            string backupDir = GetQuickSaveBackupDirectory(saveDir);
            bool ioOk = await AtomicBackupDirectoryAsync(saveDir, backupDir).ConfigureAwait(false);
            return ioOk ? QuickSaveLoadOutcome.SuccessSaved : QuickSaveLoadOutcome.IoFailed;
        }
        finally
        {
            Interlocked.Exchange(ref _saveLoadBusy, 0);
        }
    }

    public Task<QuickSaveLoadOutcome> QuickLoadAsync(Action? onReturningToTitle = null) =>
        RestoreFromBackupInternalAsync(isUndo: false, onReturningToTitle);

    public Task<QuickSaveLoadOutcome> UndoQuickLoadAsync(Action? onReturningToTitle = null) =>
        RestoreFromBackupInternalAsync(isUndo: true, onReturningToTitle);

    private async Task<QuickSaveLoadOutcome> RestoreFromBackupInternalAsync(bool isUndo, Action? onReturningToTitle)
    {
        if (Interlocked.CompareExchange(ref _saveLoadBusy, 1, 0) != 0)
            return QuickSaveLoadOutcome.Busy;

        try
        {
            EnsureAttached();
            string? saveDir = RuntimeEnvironmentDetector.ResolveSaveDirectory(_mem.ProcessPath);
            if (string.IsNullOrEmpty(saveDir) || !Directory.Exists(saveDir))
                return QuickSaveLoadOutcome.SaveDirNotFound;

            string sourceBackupDir = isUndo
                ? GetUndoLoadBackupDirectory(saveDir)
                : GetQuickSaveBackupDirectory(saveDir);
            if (!HasValidSaveSlotFiles(sourceBackupDir))
                return isUndo ? QuickSaveLoadOutcome.NoUndoSaveFound : QuickSaveLoadOutcome.NoQuickSaveFound;

            string undoBackupDir = GetUndoLoadBackupDirectory(saveDir);

            if (!_mem.IsAttached || !IsCurrentlyInGame())
            {
                if (!isUndo)
                    await AtomicBackupDirectoryAsync(saveDir, undoBackupDir).ConfigureAwait(false);

                bool restoredAtTitle = await Task.Run(() =>
                    CopySaveFilesWithRetry(sourceBackupDir, saveDir, requireNonEmptyUserdata0: true)).ConfigureAwait(false);
                if (!restoredAtTitle)
                    return QuickSaveLoadOutcome.IoFailed;
                return isUndo ? QuickSaveLoadOutcome.SuccessUndoAtTitle : QuickSaveLoadOutcome.SuccessLoadedAtTitle;
            }

            onReturningToTitle?.Invoke();

            ulong gm = GetGameMan();
            ulong mm = GetMenuMan();

            try
            {
                // Snapshot the pre-load game state into the undo slot before suppressing saves
                if (!isUndo)
                {
                    if (gm > 0x10000 && (_mem.ReadByte(gm + (ulong)BloodborneAddresses.GameManCanSaveFlag) ?? 0) != 0)
                        await TriggerInGameNativeSaveAsync(saveDir, gm).ConfigureAwait(false);

                    await AtomicBackupDirectoryAsync(saveDir, undoBackupDir).ConfigureAwait(false);
                }

                // Let any in-flight save finish cleanly before blocking further saves
                if (gm > 0x10000)
                {
                    for (int w = 0; w < 30; w++)
                    {
                        if ((_mem.ReadInt32(gm + (ulong)BloodborneAddresses.GameManSaveBusyState) ?? 0) == 0)
                            break;
                        await Task.Delay(50).ConfigureAwait(false);
                    }

                    // Suppress automatic saving during quit-to-title so current state won't overwrite restored save
                    _suppressedCanSaveGameMan = gm;
                    _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManCanSaveFlag, 0);
                    _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveCharacter, 0);
                    _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveGeneral, 0);
                    _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManReqSaveProfile, 0);
                }

                // Trigger clean native Return-to-Title without saving (MenuMan+0x250 = 1)
                if (mm > 0x10000)
                    _mem.WriteInt32(mm + (ulong)BloodborneAddresses.MenuManReturnToTitleReq, 1);
                else if (gm > 0x10000)
                    _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManForceQuitFlag, 1);

                bool returnedToTitle = false;
                bool fallbackTriggered = false;
                for (int elapsed = 0; elapsed < 15000; elapsed += 80)
                {
                    await Task.Delay(80).ConfigureAwait(false);

                    if (!_mem.IsAttached)
                    {
                        returnedToTitle = true;
                        break;
                    }

                    if (gm > 0x10000)
                        _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManCanSaveFlag, 0);

                    bool inGameNow = IsCurrentlyInGame();
                    int busyNow = gm > 0x10000
                        ? (_mem.ReadInt32(gm + (ulong)BloodborneAddresses.GameManSaveBusyState) ?? 0)
                        : 0;

                    if (!inGameNow && busyNow == 0)
                    {
                        returnedToTitle = true;
                        break;
                    }

                    if (!fallbackTriggered && elapsed >= 1600 && gm > 0x10000)
                    {
                        fallbackTriggered = true;
                        _mem.WriteByte(gm + (ulong)BloodborneAddresses.GameManForceQuitFlag, 1);
                    }
                }

                if (!returnedToTitle)
                    return QuickSaveLoadOutcome.ReturnToTitleTimedOut;

                // Wait briefly for TitleStep to settle and close any save container handles
                await Task.Delay(300).ConfigureAwait(false);

                bool restored = await Task.Run(() =>
                    CopySaveFilesWithRetry(sourceBackupDir, saveDir, requireNonEmptyUserdata0: true)).ConfigureAwait(false);

                if (!restored)
                    return QuickSaveLoadOutcome.IoFailed;
                return isUndo ? QuickSaveLoadOutcome.SuccessUndoReturnedToTitle : QuickSaveLoadOutcome.SuccessLoadedReturnedToTitle;
            }
            finally
            {
                if (_mem.IsAttached && _suppressedCanSaveGameMan > 0x10000)
                    _mem.WriteByte(_suppressedCanSaveGameMan + (ulong)BloodborneAddresses.GameManCanSaveFlag, 1);
                _suppressedCanSaveGameMan = 0;
            }
        }
        finally
        {
            Interlocked.Exchange(ref _saveLoadBusy, 0);
        }
    }

    public void RestoreAllAndReset()
    {
        bool hadGodMode = GodModeNoHit;
        bool shouldTryAttach = HasAnyActiveToggle() || _suppressedCanSaveGameMan > 0x10000;
        ClearToggleStates();

        if (!_mem.IsAttached && shouldTryAttach)
            _mem.TryAttach("bb-probe");

        if (_mem.IsAttached)
        {
            ulong gBase = _mem.GuestBase;

            if (_suppressedCanSaveGameMan > 0x10000)
            {
                _mem.WriteByte(_suppressedCanSaveGameMan + (ulong)BloodborneAddresses.GameManCanSaveFlag, 1);
                _suppressedCanSaveGameMan = 0;
            }

            if (hadGodMode)
            {
                ulong cdmBefore = GetPlayerCdm();
                if (cdmBefore != 0)
                    EnsurePlayerNoHitFlag(cdmBefore, false);
            }

            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagInfHealth, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagOneHitKill, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagDamageMult, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagInfEchoes, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagEchoesMult, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagGodMode, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagMaxDrop, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagFreezeInsight, 0);
            _mem.WriteByte(gBase + BloodborneAddresses.SlotFlagStealth, 0);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotValDamageMult, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotValEchoesMult, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotValGameSpeed, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotValPlayerSpeed, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotVecMoveSpeed, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotVecMoveSpeed + 4, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotVecMoveSpeed + 8, 1.0f);
            _mem.WriteFloat(gBase + BloodborneAddresses.SlotVecMoveSpeed + 12, 1.0f);

            // Allow in-flight game threads inside code caves to finish before restoring entry jumps
            System.Threading.Thread.Sleep(25);

            foreach (var kvp in new List<KeyValuePair<ulong, byte[]>>(_activeOriginalBytes))
            {
                try
                {
                    if (kvp.Value.Length == 1)
                        _mem.WriteByte(kvp.Key, kvp.Value[0]);
                    else
                        _mem.WriteCodeBytes(kvp.Key, kvp.Value);
                }
                catch
                {
                    // Continue restoring remaining patches
                }
            }

            RestoreAnyOrphanedTrainerHooks(gBase);

            if (hadGodMode)
            {
                ulong cdmAfter = GetPlayerCdm();
                if (cdmAfter != 0)
                    EnsurePlayerNoHitFlag(cdmAfter, false);
            }
        }
        _activeOriginalBytes.Clear();
    }

    public void Dispose()
    {
        RestoreAllAndReset();
        _mem.Dispose();
    }
}
