using System;
using System.Collections.Generic;
using System.IO;

namespace BloodborneTrainer.Services;

/// <summary>
/// Builds verified x86-64 relocatable detour routines relative to the live ELF guest base.
/// </summary>
public static class CodeCaveAssembler
{
    public static byte[] BuildNearJumpPatch(ulong fromAddress, ulong targetAddress, int totalPatchLength)
    {
        byte[] patch = new byte[totalPatchLength];
        int rel = checked((int)((long)targetAddress - (long)(fromAddress + 5)));
        patch[0] = 0xE9;
        BitConverter.GetBytes(rel).CopyTo(patch, 1);
        for (int i = 5; i < totalPatchLength; i++)
            patch[i] = 0x90;
        return patch;
    }

    public static byte[] BuildDamageCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveDamageOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong slotInfHp = guestBase + BloodborneAddresses.SlotFlagInfHealth;
        ulong slotOhk = guestBase + BloodborneAddresses.SlotFlagOneHitKill;
        ulong returnVa = guestBase + BloodborneAddresses.DamageReturnOffset;

        var buf = new CaveBuffer(caveVa);

        // mov eax, [rdi + 0x0C] ; MaxHP
        buf.Emit(0x8B, 0x47, 0x0C);
        // test esi, esi ; jns +4 ; xor esi, esi ; jmp +5 ; cmp eax, esi ; cmovle esi, eax
        buf.Emit(0x85, 0xF6, 0x79, 0x04, 0x31, 0xF6, 0xEB, 0x05, 0x39, 0xF0, 0x0F, 0x4E, 0xF0);

        // Load Player ChrDataModule -> r9: [WcmImp] -> +0x60 -> +0x3B0 -> +0x20 (preserves rcx/rdx arguments)
        buf.Emit(0x4C, 0x8B, 0x0D);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x4D, 0x85, 0xC9, 0x74, 0x19);
        buf.Emit(0x4D, 0x8B, 0x49, 0x60, 0x4D, 0x85, 0xC9, 0x74, 0x10);
        buf.Emit(0x4D, 0x8B, 0x89, 0xB0, 0x03, 0x00, 0x00, 0x4D, 0x85, 0xC9, 0x74, 0x04);
        buf.Emit(0x4D, 0x8B, 0x49, 0x20);

        // lea r10, [rdi - 0xF0] ; cmp r10, r9
        buf.Emit(0x4C, 0x8D, 0x97, 0x10, 0xFF, 0xFF, 0xFF);
        buf.Emit(0x4D, 0x39, 0xCA);
        int jEnemy = buf.EmitShortBranchPlaceholder(0x75); // jne enemy

        // Player branch: if Infinite Health active, lock HP to MaxHP (eax)
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotInfHp, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jDone1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x89, 0xC6); // mov esi, eax
        int jDone2 = buf.EmitShortBranchPlaceholder(0xEB);

        // Enemy branch: only modify when target is taking damage (esi < r8d)
        buf.PatchShortBranchHere(jEnemy);
        buf.Emit(0x44, 0x39, 0xC6); // cmp esi, r8d
        int jDone3 = buf.EmitShortBranchPlaceholder(0x7D); // jge done

        // Check One-Hit Kill (Damage Multiplier runs pre-0x22C at ApplyHitDmgHookOffset so popup UI also scales)
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotOhk, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jDone4 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x31, 0xF6); // xor esi, esi

        // Done
        buf.PatchShortBranchHere(jDone1);
        buf.PatchShortBranchHere(jDone2);
        buf.PatchShortBranchHere(jDone3);
        buf.PatchShortBranchHere(jDone4);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildApplyHitDmgCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveApplyHitDmgOffset;
        ulong returnVa = guestBase + BloodborneAddresses.ApplyHitDmgReturnOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong slotDmgFlag = guestBase + BloodborneAddresses.SlotFlagDamageMult;
        ulong slotDmgVal = guestBase + BloodborneAddresses.SlotValDamageMult;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0xC5, 0xFA, 0x2C, 0xC1); // vcvttss2si eax, xmm1

        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotDmgFlag, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jStore1 = buf.EmitShortBranchPlaceholder(0x74);

        buf.Emit(0x85, 0xC0); // test eax, eax
        int jStore2 = buf.EmitShortBranchPlaceholder(0x7E);

        // Skip if target ([r14 + 8]) == PlayerIns (rdx scratch is dead until 0x01A2BE17)
        buf.Emit(0x4D, 0x85, 0xF6); // test r14, r14
        int jScale1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x15);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xD2);
        int jScale2 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x52, 0x60); // mov rdx, [rdx + 0x60] (PlayerIns)
        buf.Emit(0x49, 0x39, 0x56, 0x08); // cmp [r14 + 8], rdx
        int jStore3 = buf.EmitShortBranchPlaceholder(0x74);

        buf.PatchShortBranchHere(jScale1);
        buf.PatchShortBranchHere(jScale2);
        // xmm0 is immediately overwritten at 0x01A2BCA9; xmm1 must stay intact
        buf.Emit(0xF3, 0x0F, 0x2A, 0xC0); // cvtsi2ss xmm0, eax
        buf.Emit(0xF3, 0x0F, 0x59, 0x05);
        buf.EmitRel32(slotDmgVal);       // mulss xmm0, [SlotValDamageMult]
        buf.Emit(0xF3, 0x0F, 0x2C, 0xC0); // cvttss2si eax, xmm0
        buf.Emit(0x85, 0xC0);             // test eax, eax (overflow sentinel guard)
        int jStore4 = buf.EmitShortBranchPlaceholder(0x79);
        buf.Emit(0xB8, 0xFF, 0xC9, 0x9A, 0x3B); // mov eax, 999999999

        buf.PatchShortBranchHere(jStore1);
        buf.PatchShortBranchHere(jStore2);
        buf.PatchShortBranchHere(jStore3);
        buf.PatchShortBranchHere(jStore4);
        buf.Emit(0x89, 0x81, 0x2C, 0x02, 0x00, 0x00); // mov [rcx + 0x22c], eax
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildStaminaCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveStaminaOffset;
        ulong returnVa = guestBase + BloodborneAddresses.StaminaReturnOffset;
        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x8B, 0x88, 0x38, 0x01, 0x00, 0x00); // mov ecx, [rax+0x138]
        buf.Emit(0x89, 0x88, 0x34, 0x01, 0x00, 0x00); // mov [rax+0x134], ecx
        buf.Emit(0x89, 0xC8);                         // mov eax, ecx
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildConsumablesCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveConsumablesOffset;
        ulong returnVa = guestBase + BloodborneAddresses.ConsumablesReturnOffset;
        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x45, 0x85, 0xF6);       // test r14d, r14d
        buf.Emit(0x78, 0x03);             // js +3 (skip subtraction when consuming)
        buf.Emit(0x45, 0x01, 0xF4);       // add r12d, r14d
        buf.Emit(0x41, 0x39, 0xC4);       // cmp r12d, eax
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildBloodEchoesCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveBloodEchoesOffset;
        ulong slotInf = guestBase + BloodborneAddresses.SlotFlagInfEchoes;
        ulong slotMultFlag = guestBase + BloodborneAddresses.SlotFlagEchoesMult;
        ulong slotMultVal = guestBase + BloodborneAddresses.SlotValEchoesMult;
        ulong returnVa = guestBase + BloodborneAddresses.BloodEchoesReturnOffset;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x85, 0xDB); // test ebx, ebx
        int jGain = buf.EmitShortBranchPlaceholder(0x7D); // jge gain

        // Spend path (ebx < 0)
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotInf, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jSpendNorm = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x89, 0xC1); // mov ecx, eax (preserve old echoes)
        int jRet1 = buf.EmitShortBranchPlaceholder(0xEB);

        buf.PatchShortBranchHere(jSpendNorm);
        buf.Emit(0x01, 0xDE); // add esi, ebx
        int jClampZero = buf.EmitShortBranchPlaceholder(0x78); // js ret (ecx is 0)
        int jClampMax = buf.EmitShortBranchPlaceholder(0xEB);

        // Gain path (ebx >= 0)
        buf.PatchShortBranchHere(jGain);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotMultFlag, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jAddGain = buf.EmitShortBranchPlaceholder(0x74);

        // Multiply ebx by [slotMultVal]
        buf.Emit(0x48, 0x83, 0xEC, 0x10, 0xF3, 0x0F, 0x7F, 0x04, 0x24);
        buf.Emit(0xF3, 0x0F, 0x2A, 0xC3); // cvtsi2ss xmm0, ebx
        buf.Emit(0xF3, 0x0F, 0x59, 0x05);
        buf.EmitRel32(slotMultVal);
        buf.Emit(0xF3, 0x0F, 0x2C, 0xD8); // cvttss2si ebx, xmm0
        buf.Emit(0xF3, 0x0F, 0x6F, 0x04, 0x24, 0x48, 0x83, 0xC4, 0x10);

        buf.PatchShortBranchHere(jAddGain);
        buf.Emit(0x01, 0xDE); // add esi, ebx
        int jOverflow = buf.EmitShortBranchPlaceholder(0x78); // js overflow

        buf.PatchShortBranchHere(jClampMax);
        buf.Emit(0x81, 0xFE, 0xFF, 0xC9, 0x9A, 0x3B); // cmp esi, 999999999
        buf.Emit(0xB9, 0xFF, 0xC9, 0x9A, 0x3B);       // mov ecx, 999999999
        buf.Emit(0x0F, 0x4E, 0xCE);                   // cmovle ecx, esi
        int jRet2 = buf.EmitShortBranchPlaceholder(0xEB);

        buf.PatchShortBranchHere(jOverflow);
        buf.Emit(0xB9, 0xFF, 0xC9, 0x9A, 0x3B); // mov ecx, 999999999

        buf.PatchShortBranchHere(jRet1);
        buf.PatchShortBranchHere(jClampZero);
        buf.PatchShortBranchHere(jRet2);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildAddSoulCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveAddSoulOffset;
        ulong returnVa = guestBase + BloodborneAddresses.AddSoulReturnOffset;
        ulong slotInf = guestBase + BloodborneAddresses.SlotFlagInfEchoes;
        ulong slotMultFlag = guestBase + BloodborneAddresses.SlotFlagEchoesMult;
        ulong slotMultVal = guestBase + BloodborneAddresses.SlotValEchoesMult;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x85, 0xF6); // test esi, esi
        int jGain = buf.EmitShortBranchPlaceholder(0x7D); // jge gain

        // Spend path (esi < 0)
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotInf, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jRunOrig1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x31, 0xF6); // xor esi, esi (lock blood echoes)
        int jRunOrig2 = buf.EmitShortBranchPlaceholder(0xEB);

        // Gain path (esi >= 0)
        buf.PatchShortBranchHere(jGain);
        buf.Emit(0x85, 0xF6); // test esi, esi
        int jRunOrig3 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotMultFlag, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jRunOrig4 = buf.EmitShortBranchPlaceholder(0x74);

        buf.Emit(0x48, 0x83, 0xEC, 0x10, 0xF3, 0x0F, 0x7F, 0x04, 0x24); // save xmm0
        buf.Emit(0xF3, 0x0F, 0x2A, 0xC6);                               // cvtsi2ss xmm0, esi
        buf.Emit(0xF3, 0x0F, 0x59, 0x05);
        buf.EmitRel32(slotMultVal);                                     // mulss xmm0, [slotMultVal]
        buf.Emit(0xF3, 0x0F, 0x2C, 0xF0);                               // cvttss2si esi, xmm0
        buf.Emit(0xF3, 0x0F, 0x6F, 0x04, 0x24, 0x48, 0x83, 0xC4, 0x10); // restore xmm0

        // Clamp scaled gain to [0..999,999,999] so esi + [rdi+0x94] never sign-overflows
        buf.Emit(0x85, 0xF6); // test esi, esi
        int jClampPositive = buf.EmitShortBranchPlaceholder(0x79);
        buf.Emit(0xBE, 0xFF, 0xC9, 0x9A, 0x3B); // mov esi, 999999999
        buf.PatchShortBranchHere(jClampPositive);
        buf.Emit(0x81, 0xFE, 0xFF, 0xC9, 0x9A, 0x3B); // cmp esi, 999999999
        buf.Emit(0xB8, 0xFF, 0xC9, 0x9A, 0x3B);       // mov eax, 999999999
        buf.Emit(0x0F, 0x4F, 0xF0);                   // cmovg esi, eax

        buf.PatchShortBranchHere(jRunOrig1);
        buf.PatchShortBranchHere(jRunOrig2);
        buf.PatchShortBranchHere(jRunOrig3);
        buf.PatchShortBranchHere(jRunOrig4);
        buf.Emit(BloodborneAddresses.AddSoulHookOrig);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildKillEchoesCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveKillEchoesOffset;
        ulong returnVa = guestBase + BloodborneAddresses.KillEchoesReturnOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong slotMultFlag = guestBase + BloodborneAddresses.SlotFlagEchoesMult;
        ulong slotMultVal = guestBase + BloodborneAddresses.SlotValEchoesMult;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x85, 0xF6); // test esi, esi
        int jDone1 = buf.EmitShortBranchPlaceholder(0x7E);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotMultFlag, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jDone2 = buf.EmitShortBranchPlaceholder(0x74);

        // Verify rdi == PlayerIns using rax only (cl must stay intact)
        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jDone3 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60]
        buf.Emit(0x48, 0x39, 0xC7);       // cmp rdi, rax
        int jDone4 = buf.EmitShortBranchPlaceholder(0x75);

        buf.Emit(0x48, 0x83, 0xEC, 0x10, 0xF3, 0x0F, 0x7F, 0x04, 0x24); // save xmm0
        buf.Emit(0xF3, 0x0F, 0x2A, 0xC6);                               // cvtsi2ss xmm0, esi
        buf.Emit(0xF3, 0x0F, 0x59, 0x05);
        buf.EmitRel32(slotMultVal);                                     // mulss xmm0, [slotMultVal]
        buf.Emit(0xF3, 0x0F, 0x2C, 0xF0);                               // cvttss2si esi, xmm0
        buf.Emit(0xF3, 0x0F, 0x6F, 0x04, 0x24, 0x48, 0x83, 0xC4, 0x10); // restore xmm0

        // Clamp <= 500,000,000 so Moon Rune multiplier + existing echoes never overflows int32
        buf.Emit(0x85, 0xF6);
        int jClampPos = buf.EmitShortBranchPlaceholder(0x79);
        buf.Emit(0xBE, 0x00, 0x65, 0xCD, 0x1D); // mov esi, 500000000
        buf.PatchShortBranchHere(jClampPos);
        buf.Emit(0x81, 0xFE, 0x00, 0x65, 0xCD, 0x1D); // cmp esi, 500000000
        buf.Emit(0xB8, 0x00, 0x65, 0xCD, 0x1D);       // mov eax, 500000000
        buf.Emit(0x0F, 0x4F, 0xF0);                   // cmovg esi, eax

        buf.PatchShortBranchHere(jDone1);
        buf.PatchShortBranchHere(jDone2);
        buf.PatchShortBranchHere(jDone3);
        buf.PatchShortBranchHere(jDone4);
        buf.Emit(BloodborneAddresses.KillEchoesHookOrig); // sets RFLAGS from test cl, cl
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildItemLotDropCave(ulong guestBase, ulong caveOffset, ulong returnOffset, byte[] origBytes)
    {
        ulong caveVa = guestBase + caveOffset;
        ulong returnVa = guestBase + returnOffset;
        ulong slotMaxDrop = guestBase + BloodborneAddresses.SlotFlagMaxDrop;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotMaxDrop, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jOrig = buf.EmitShortBranchPlaceholder(0x74);

        // Zero weight (ecx) when ItemLot entry is "Nothing" (category ebx < 0 or itemId esi <= 0)
        buf.Emit(0x85, 0xDB); // test ebx, ebx
        int jZero1 = buf.EmitShortBranchPlaceholder(0x78); // js zero
        buf.Emit(0x85, 0xF6); // test esi, esi
        int jOrig2 = buf.EmitShortBranchPlaceholder(0x7F); // jg orig

        buf.PatchShortBranchHere(jZero1);
        buf.Emit(0x31, 0xC9); // xor ecx, ecx

        buf.PatchShortBranchHere(jOrig);
        buf.PatchShortBranchHere(jOrig2);
        buf.Emit(origBytes);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildSilentCheckCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveSilentCheckOffset;
        ulong returnVa = guestBase + BloodborneAddresses.SilentCheckReturnOffset;
        ulong dbgSilenceVa = guestBase + BloodborneAddresses.DbgPlayerSilence;
        ulong slotStealthVa = guestBase + BloodborneAddresses.SlotFlagStealth;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x48, 0x8D, 0x05);
        buf.EmitRel32(dbgSilenceVa); // lea rax, [DbgPlayerSilence]
        buf.Emit(0x80, 0x38, 0x00); // cmp byte ptr [rax], 0
        int jDone = buf.EmitShortBranchPlaceholder(0x75); // jne done (keeps ZF=0)
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotStealthVa, extraBytesAfterDisp: 1);
        buf.Emit(0x00); // cmp byte ptr [SlotFlagStealth], 0

        buf.PatchShortBranchHere(jDone);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildUiSetFloorCave(
        ulong guestBase,
        ulong caveOffset,
        ulong slotFlagOffset,
        int fieldOffset,
        bool valueRegIsEdx)
    {
        ulong caveVa = guestBase + caveOffset;
        ulong slotFlagVa = guestBase + slotFlagOffset;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotFlagVa, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jOrig = buf.EmitShortBranchPlaceholder(0x74);
        byte cmpModRm = valueRegIsEdx ? (byte)0x97 : (byte)0x87; // cmp edx/[eax], [rdi + disp32]
        buf.Emit(0x3B, cmpModRm);
        buf.Emit(BitConverter.GetBytes(fieldOffset));
        int jSkipWrite = buf.EmitShortBranchPlaceholder(0x7C); // jl skip_write

        buf.PatchShortBranchHere(jOrig);
        buf.Emit(0x89, cmpModRm); // mov [rdi + disp32], edx/eax
        buf.Emit(BitConverter.GetBytes(fieldOffset));
        buf.PatchShortBranchHere(jSkipWrite);
        buf.Emit(0xC3); // ret
        return buf.ToArray();
    }

    public enum DeltaClampOp
    {
        SubPositiveEax,
        SubPositiveEbx,
        SubPositiveEcx,
        SubPositiveEdx,
        SubPositiveEsi,
        SubPositiveEdi,
        SubPositiveR15d,
        AddNegativeR15d,
        AddNegativeEbx,
        AddNegativeR14d,
        SubPositiveRbp1B4,
        SkipDecEcxBell,
        SkipSubWorkshopRbp260
    }

    public static byte[] BuildDeltaClampCave(
        ulong guestBase,
        ulong caveOffset,
        ulong returnOffset,
        byte[] origBytes,
        ulong slotFlagOffset,
        DeltaClampOp op)
    {
        ulong caveVa = guestBase + caveOffset;
        ulong returnVa = guestBase + returnOffset;
        ulong slotFlagVa = guestBase + slotFlagOffset;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotFlagVa, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jOrig = buf.EmitShortBranchPlaceholder(0x74);

        int jSkipZero = -1;
        switch (op)
        {
            case DeltaClampOp.SubPositiveEax:
                buf.Emit(0x85, 0xC0); // test eax, eax
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xC0); // xor eax, eax
                break;
            case DeltaClampOp.SubPositiveEbx:
                buf.Emit(0x85, 0xDB); // test ebx, ebx
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xDB); // xor ebx, ebx
                break;
            case DeltaClampOp.SubPositiveEcx:
                buf.Emit(0x85, 0xC9); // test ecx, ecx
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xC9); // xor ecx, ecx
                break;
            case DeltaClampOp.SubPositiveEdx:
                buf.Emit(0x85, 0xD2); // test edx, edx
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xD2); // xor edx, edx
                break;
            case DeltaClampOp.SubPositiveEsi:
                buf.Emit(0x85, 0xF6); // test esi, esi
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xF6); // xor esi, esi
                break;
            case DeltaClampOp.SubPositiveEdi:
                buf.Emit(0x85, 0xFF); // test edi, edi
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x31, 0xFF); // xor edi, edi
                break;
            case DeltaClampOp.SubPositiveR15d:
                buf.Emit(0x45, 0x85, 0xFF); // test r15d, r15d
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x45, 0x31, 0xFF); // xor r15d, r15d
                break;
            case DeltaClampOp.AddNegativeR15d:
                buf.Emit(0x45, 0x85, 0xFF); // test r15d, r15d
                jSkipZero = buf.EmitShortBranchPlaceholder(0x79);
                buf.Emit(0x45, 0x31, 0xFF); // xor r15d, r15d
                break;
            case DeltaClampOp.AddNegativeEbx:
                buf.Emit(0x85, 0xDB); // test ebx, ebx
                jSkipZero = buf.EmitShortBranchPlaceholder(0x79);
                buf.Emit(0x31, 0xDB); // xor ebx, ebx
                break;
            case DeltaClampOp.AddNegativeR14d:
                buf.Emit(0x45, 0x85, 0xF6); // test r14d, r14d
                jSkipZero = buf.EmitShortBranchPlaceholder(0x79);
                buf.Emit(0x45, 0x31, 0xF6); // xor r14d, r14d
                break;
            case DeltaClampOp.SubPositiveRbp1B4:
                buf.Emit(0x83, 0xBD, 0x4C, 0xFE, 0xFF, 0xFF, 0x00); // cmp dword ptr [rbp - 0x1b4], 0
                jSkipZero = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0xC7, 0x85, 0x4C, 0xFE, 0xFF, 0xFF, 0x00, 0x00, 0x00, 0x00);
                break;
            case DeltaClampOp.SkipDecEcxBell:
            {
                // origBytes = { FF C9 (dec ecx), 89 88 84 00 00 00 (mov [rax+0x84], ecx) }
                int jSkipDec = buf.EmitShortBranchPlaceholder(0xEB);
                buf.PatchShortBranchHere(jOrig);
                buf.Emit(0xFF, 0xC9); // dec ecx
                buf.PatchShortBranchHere(jSkipDec);
                buf.Emit(0x89, 0x88, 0x84, 0x00, 0x00, 0x00);
                buf.Emit(0xE9);
                buf.EmitRel32(returnVa);
                return buf.ToArray();
            }
            case DeltaClampOp.SkipSubWorkshopRbp260:
            {
                buf.Emit(0x83, 0xBD, 0xA0, 0xFD, 0xFF, 0xFF, 0x00); // cmp dword ptr [rbp - 0x260], 0
                int jCostNonPos = buf.EmitShortBranchPlaceholder(0x7E);
                buf.Emit(0x85, 0xC0);                   // test eax, eax (keep SF for js)
                buf.Emit(0xB9, 0x00, 0x00, 0x00, 0x00); // mov ecx, 0
                int jDone = buf.EmitShortBranchPlaceholder(0xEB);
                buf.PatchShortBranchHere(jOrig);
                buf.PatchShortBranchHere(jCostNonPos);
                buf.Emit(origBytes);
                buf.PatchShortBranchHere(jDone);
                buf.Emit(0xE9);
                buf.EmitRel32(returnVa);
                return buf.ToArray();
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(op));
        }

        buf.PatchShortBranchHere(jOrig);
        if (jSkipZero >= 0)
            buf.PatchShortBranchHere(jSkipZero);
        buf.Emit(origBytes);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildGameSpeedCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveGameSpeedOffset;
        ulong slotSpeed = guestBase + BloodborneAddresses.SlotValGameSpeed;
        ulong returnVa = guestBase + BloodborneAddresses.GameSpeedReturnOffset;

        var buf = new CaveBuffer(caveVa);
        // Hook at 0x020512A0: rsi = StepInfo*, [rsi + 8] = frame deltaTime
        buf.Emit(0xC5, 0xFA, 0x10, 0x46, 0x08); // vmovss xmm0, dword ptr [rsi + 8]
        buf.Emit(0xC5, 0xFA, 0x59, 0x05);       // vmulss xmm0, xmm0, dword ptr [slotSpeed]
        buf.EmitRel32(slotSpeed);
        buf.Emit(0xC5, 0xFA, 0x11, 0x46, 0x08); // vmovss dword ptr [rsi + 8], xmm0
        buf.Emit(BloodborneAddresses.GameSpeedHookOrig);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildPlayerSpeedCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CavePlayerSpeedOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong slotSpeed = guestBase + BloodborneAddresses.SlotValPlayerSpeed;

        var buf = new CaveBuffer(caveVa);
        // Hook at 0x01A386B7 epilogue: rbx = ChrTimeModModule (m90), [rbx + 8] = ChrIns*, [rbx + 0x1C] = raw dt, xmm0 = scaled dt
        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jSkip1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60] (PlayerIns)
        buf.Emit(0x48, 0x39, 0x43, 0x08); // cmp [rbx + 8], rax
        int jSkip2 = buf.EmitShortBranchPlaceholder(0x75);
        buf.Emit(0xC5, 0xFA, 0x59, 0x05); // vmulss xmm0, xmm0, dword ptr [slotSpeed]
        buf.EmitRel32(slotSpeed);

        buf.PatchShortBranchHere(jSkip1);
        buf.PatchShortBranchHere(jSkip2);
        buf.Emit(BloodborneAddresses.PlayerSpeedHookOrig); // vmovss [rbx+0x18], xmm0; add rsp, 0x10; pop rbx; pop r14; pop rbp; ret
        return buf.ToArray();
    }

    /// <summary>
    /// Feeds unscaled raw frame dt ([ChrTimeModModule + 0x1C]) into ChrResistModule::Update (0x018BDCDE)
    /// for PlayerIns so accelerating player action speed does not accelerate Beasthood/Poison/Frenzy bar decay.
    /// </summary>
    public static byte[] BuildPlayerResistRawDtCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CavePlayerResistDtOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong returnVa = guestBase + BloodborneAddresses.PlayerResistDtReturnOffset;

        var buf = new CaveBuffer(caveVa);
        buf.Emit(BloodborneAddresses.PlayerResistDtHookOrig); // vmovss xmm0, [rbp - 0x84]

        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jDone1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60] (PlayerIns)
        buf.Emit(0x48, 0x39, 0xC3);       // cmp rbx, rax
        int jDone2 = buf.EmitShortBranchPlaceholder(0x75);

        buf.Emit(0x48, 0x8B, 0x83, 0xB0, 0x03, 0x00, 0x00); // mov rax, [rbx + 0x3B0]
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jDone3 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x80, 0x90, 0x00, 0x00, 0x00); // mov rax, [rax + 0x90] (ChrTimeModModule)
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jDone4 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0xC5, 0xFA, 0x10, 0x40, 0x1C); // vmovss xmm0, dword ptr [rax + 0x1C] (raw unscaled dt)

        buf.PatchShortBranchHere(jDone1);
        buf.PatchShortBranchHere(jDone2);
        buf.PatchShortBranchHere(jDone3);
        buf.PatchShortBranchHere(jDone4);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    /// <summary>
    /// Feeds unscaled raw frame dt ([ChrTimeModModule + 0x1C]) into ChrIns::UpdateSpEffTimers (0x018BC991)
    /// — the sole caller of SpecialEffect::UpdateTimers (0x017E1AD0) — for PlayerIns when dt != 0,
    /// so Beast Blood Pellet, Fire/Bolt Paper, Poison DoT, and all SpecialEffect timers run at 1.0x.
    /// </summary>
    public static byte[] BuildPlayerSpEffectRawDtCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CavePlayerSpEffectDtOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong returnVa = guestBase + BloodborneAddresses.PlayerSpEffectDtReturnOffset;

        var buf = new CaveBuffer(caveVa);
        // Preserve dt == 0.0f for spawn/init callers (0x018BC502, 0x019007BE)
        buf.Emit(0xC5, 0xF9, 0x7E, 0xC0);                   // vmovd eax, xmm0
        buf.Emit(0xA9, 0xFF, 0xFF, 0xFF, 0x7F);             // test eax, 0x7FFFFFFF
        int jOrig0 = buf.EmitShortBranchPlaceholder(0x74);  // je run_orig

        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jOrig1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60] (PlayerIns)
        buf.Emit(0x48, 0x39, 0xC7);       // cmp rdi, rax
        int jOrig2 = buf.EmitShortBranchPlaceholder(0x75);

        buf.Emit(0x48, 0x8B, 0x87, 0xB0, 0x03, 0x00, 0x00); // mov rax, [rdi + 0x3B0]
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jOrig3 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x80, 0x90, 0x00, 0x00, 0x00); // mov rax, [rax + 0x90] (ChrTimeModModule)
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jOrig4 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0xC5, 0xFA, 0x10, 0x40, 0x1C); // vmovss xmm0, dword ptr [rax + 0x1C] (raw unscaled dt)

        buf.PatchShortBranchHere(jOrig0);
        buf.PatchShortBranchHere(jOrig1);
        buf.PatchShortBranchHere(jOrig2);
        buf.PatchShortBranchHere(jOrig3);
        buf.PatchShortBranchHere(jOrig4);
        buf.Emit(BloodborneAddresses.PlayerSpEffectDtHookOrig); // vmovss [rbp - 0x74], xmm0; mov r13, rdi
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    public static byte[] BuildMoveSpeedCave(ulong guestBase)
    {
        ulong caveVa = guestBase + BloodborneAddresses.CaveMoveSpeedOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong slotVec = guestBase + BloodborneAddresses.SlotVecMoveSpeed;
        ulong returnVa = guestBase + BloodborneAddresses.MoveSpeedReturnOffset;

        var buf = new CaveBuffer(caveVa);
        // Hook at 0x01A4ACC7: r13 = ChrPhysicsModule, [r13 + 8] = ChrIns*, xmm0 = velocity (vx, vy, vz, vw)
        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jDone1 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60]
        buf.Emit(0x49, 0x39, 0x45, 0x08); // cmp [r13 + 8], rax
        int jDone2 = buf.EmitShortBranchPlaceholder(0x75);

        // vmulps xmm0, xmm0, xmmword ptr [slotVec] ; [mult, 1.0f, mult, 1.0f]
        buf.Emit(0xC5, 0xF8, 0x59, 0x05);
        buf.EmitRel32(slotVec);

        buf.PatchShortBranchHere(jDone1);
        buf.PatchShortBranchHere(jDone2);
        buf.Emit(BloodborneAddresses.MoveSpeedHookOrig);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    /// <summary>
    /// Builds a shared player-isolated early-return cave hook for NoHit / CanHit / TakeHit / NoDamage.
    /// When the slot flag is non-zero and rdi, [rdi + 8], or rsi matches PlayerIns, returns returnByte immediately.
    /// </summary>
    public static byte[] BuildPlayerCheckReturnCave(
        ulong guestBase,
        ulong caveOffset,
        ulong slotFlagOffset,
        bool directChrIns,
        byte returnByte,
        byte[] origBytes,
        ulong returnOffset,
        bool matchRsi = false)
    {
        ulong caveVa = guestBase + caveOffset;
        ulong slotFlagVa = guestBase + slotFlagOffset;
        ulong wcmVa = guestBase + BloodborneAddresses.WorldChrManImpOffset;
        ulong returnVa = guestBase + returnOffset;

        var buf = new CaveBuffer(caveVa);
        // cmp byte ptr [rip + slotFlagVa], 0
        buf.Emit(0x80, 0x3D);
        buf.EmitRel32(slotFlagVa, extraBytesAfterDisp: 1);
        buf.Emit(0x00);
        int jOrig1 = buf.EmitShortBranchPlaceholder(0x74);

        int jOrig2 = -1;
        if (!directChrIns && !matchRsi)
        {
            buf.Emit(0x48, 0x85, 0xFF); // test rdi, rdi
            jOrig2 = buf.EmitShortBranchPlaceholder(0x74);
        }

        // mov rax, qword ptr [rip + wcmVa]
        buf.Emit(0x48, 0x8B, 0x05);
        buf.EmitRel32(wcmVa);
        buf.Emit(0x48, 0x85, 0xC0); // test rax, rax
        int jOrig3 = buf.EmitShortBranchPlaceholder(0x74);
        buf.Emit(0x48, 0x8B, 0x40, 0x60); // mov rax, [rax + 0x60] (PlayerIns)

        if (matchRsi)
            buf.Emit(0x48, 0x39, 0xC6); // cmp rsi, rax
        else if (directChrIns)
            buf.Emit(0x48, 0x39, 0xC7); // cmp rdi, rax
        else
            buf.Emit(0x48, 0x39, 0x47, 0x08); // cmp [rdi + 8], rax
        int jOrig4 = buf.EmitShortBranchPlaceholder(0x75);

        if (returnByte == 0)
            buf.Emit(0x31, 0xC0); // xor eax, eax
        else
            buf.Emit(0xB0, returnByte); // mov al, returnByte
        buf.Emit(0xC3); // ret

        buf.PatchShortBranchHere(jOrig1);
        if (jOrig2 >= 0)
            buf.PatchShortBranchHere(jOrig2);
        buf.PatchShortBranchHere(jOrig3);
        buf.PatchShortBranchHere(jOrig4);
        buf.Emit(origBytes);
        buf.Emit(0xE9);
        buf.EmitRel32(returnVa);
        return buf.ToArray();
    }

    private sealed class CaveBuffer
    {
        private readonly ulong _baseVa;
        private readonly List<byte> _bytes = new();

        public CaveBuffer(ulong baseVa) => _baseVa = baseVa;

        public void Emit(params byte[] data) => _bytes.AddRange(data);

        public void EmitRel32(ulong targetVa, int extraBytesAfterDisp = 0)
        {
            ulong ripNext = _baseVa + (ulong)_bytes.Count + 4 + (ulong)extraBytesAfterDisp;
            int rel = checked((int)((long)targetVa - (long)ripNext));
            _bytes.AddRange(BitConverter.GetBytes(rel));
        }

        public int EmitShortBranchPlaceholder(byte opcode)
        {
            int pos = _bytes.Count;
            _bytes.Add(opcode);
            _bytes.Add(0x00);
            return pos;
        }

        public void PatchShortBranchHere(int placeholderPos)
        {
            int rel = _bytes.Count - (placeholderPos + 2);
            if (rel < sbyte.MinValue || rel > sbyte.MaxValue)
                throw new InvalidOperationException($"Short branch overflow: {rel}");
            _bytes[placeholderPos + 1] = unchecked((byte)(sbyte)rel);
        }

        public byte[] ToArray() => _bytes.ToArray();
    }
}
