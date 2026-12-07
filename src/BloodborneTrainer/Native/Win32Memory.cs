using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace BloodborneTrainer.Native;

public sealed class Win32Memory : IDisposable
{
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint PAGE_EXECUTE_READWRITE = 0x40;
    private const uint MEM_COMMIT = 0x1000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(
        IntPtr hProcess,
        ulong lpBaseAddress,
        [Out] byte[] lpBuffer,
        int dwSize,
        out IntPtr lpNumberOfBytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(
        IntPtr hProcess,
        ulong lpBaseAddress,
        byte[] lpBuffer,
        int nSize,
        out IntPtr lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualProtectEx(
        IntPtr hProcess,
        ulong lpAddress,
        UIntPtr dwSize,
        uint flNewProtect,
        out uint lpflOldProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushInstructionCache(IntPtr hProcess, ulong lpBaseAddress, UIntPtr dwSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr VirtualQueryEx(
        IntPtr hProcess,
        ulong lpAddress,
        out MEMORY_BASIC_INFORMATION lpBuffer,
        UIntPtr dwLength);

    private static readonly byte[] ExpectedGuestHeader = Encoding.ASCII.GetBytes("/libexec/ld-elf");

    private IntPtr _handle = IntPtr.Zero;

    public int ProcessId { get; private set; }
    public string ProcessName { get; private set; } = string.Empty;
    public string ProcessPath { get; private set; } = string.Empty;
    public ulong GuestBase { get; private set; }
    public bool IsAttached => _handle != IntPtr.Zero && IsProcessAlive();

    public bool TryAttach(string targetName = "bb-probe")
    {
        if (IsAttached && ProcessId > 0)
        {
            if (GuestBase != 0 && VerifyGuestHeader(GuestBase))
                return true;
        }

        Detach();

        Process[] procs = Process.GetProcessesByName(targetName);
        if (procs.Length == 0)
            return false;

        Process proc = procs[0];
        IntPtr h = OpenProcess(
            PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE | PROCESS_QUERY_INFORMATION,
            false,
            proc.Id);

        if (h == IntPtr.Zero)
            return false;

        _handle = h;
        ProcessId = proc.Id;
        ProcessName = proc.ProcessName + ".exe";
        try
        {
            ProcessPath = proc.MainModule?.FileName ?? string.Empty;
        }
        catch
        {
            ProcessPath = string.Empty;
        }

        ulong baseAddr = FindGuestBase();
        if (baseAddr == 0)
        {
            Detach();
            return false;
        }

        GuestBase = baseAddr;
        return true;
    }

    public void Detach()
    {
        if (_handle != IntPtr.Zero)
        {
            CloseHandle(_handle);
            _handle = IntPtr.Zero;
        }
        ProcessId = 0;
        ProcessName = string.Empty;
        ProcessPath = string.Empty;
        GuestBase = 0;
    }

    public bool IsProcessAlive()
    {
        if (_handle == IntPtr.Zero)
            return false;
        return GetExitCodeProcess(_handle, out uint code) && code == 259; // STILL_ACTIVE
    }

    private ulong FindGuestBase()
    {
        const ulong DefaultBase = 0x800000000UL;
        if (VerifyGuestHeader(DefaultBase))
            return DefaultBase;

        // Fallback scan across 0x700000000 .. 0x1000000000 for guest ELF mapping
        ulong addr = 0x400000000UL;
        ulong maxAddr = 0x2000000000UL;
        UIntPtr mbiSize = (UIntPtr)Marshal.SizeOf<MEMORY_BASIC_INFORMATION>();
        while (addr < maxAddr)
        {
            if (VirtualQueryEx(_handle, addr, out var mbi, mbiSize) == UIntPtr.Zero)
                break;

            ulong regionSize = (ulong)mbi.RegionSize;
            if (regionSize == 0)
                break;

            if (mbi.State == MEM_COMMIT && regionSize >= 0x4000 && VerifyGuestHeader((ulong)mbi.BaseAddress))
                return (ulong)mbi.BaseAddress;

            addr = (ulong)mbi.BaseAddress + regionSize;
        }
        return 0;
    }

    private bool VerifyGuestHeader(ulong baseAddr)
    {
        byte[]? buf = ReadBytes(baseAddr, ExpectedGuestHeader.Length);
        if (buf == null)
            return false;
        return buf.AsSpan().SequenceEqual(ExpectedGuestHeader);
    }

    public byte[]? ReadBytes(ulong address, int length)
    {
        if (_handle == IntPtr.Zero || address < 0x10000)
            return null;
        byte[] buf = new byte[length];
        if (!ReadProcessMemory(_handle, address, buf, length, out IntPtr read) || read.ToInt64() != length)
            return null;
        return buf;
    }

    public bool WriteBytes(ulong address, byte[] data)
    {
        if (_handle == IntPtr.Zero || address < 0x10000)
            return false;
        return WriteProcessMemory(_handle, address, data, data.Length, out IntPtr written)
               && written.ToInt64() == data.Length;
    }

    public bool WriteCodeBytes(ulong address, byte[] data)
    {
        if (_handle == IntPtr.Zero || address < 0x10000)
            return false;

        bool changedProtect = VirtualProtectEx(_handle, address, (UIntPtr)data.Length, PAGE_EXECUTE_READWRITE, out uint oldProtect);
        bool ok = WriteBytes(address, data);
        if (changedProtect)
        {
            VirtualProtectEx(_handle, address, (UIntPtr)data.Length, oldProtect, out _);
        }
        FlushInstructionCache(_handle, address, (UIntPtr)data.Length);
        return ok;
    }

    public bool MakeRegionExecutableRW(ulong address, int size)
    {
        if (_handle == IntPtr.Zero)
            return false;
        return VirtualProtectEx(_handle, address, (UIntPtr)size, PAGE_EXECUTE_READWRITE, out _);
    }

    public ulong ReadUInt64(ulong address)
    {
        byte[]? b = ReadBytes(address, 8);
        return b == null ? 0 : BitConverter.ToUInt64(b, 0);
    }

    public int? ReadInt32(ulong address)
    {
        byte[]? b = ReadBytes(address, 4);
        return b == null ? null : BitConverter.ToInt32(b, 0);
    }

    public float? ReadFloat(ulong address)
    {
        byte[]? b = ReadBytes(address, 4);
        return b == null ? null : BitConverter.ToSingle(b, 0);
    }

    public byte? ReadByte(ulong address)
    {
        byte[]? b = ReadBytes(address, 1);
        return b == null ? null : b[0];
    }

    public string ReadUtf16String(ulong address, int maxChars = 32)
    {
        byte[]? b = ReadBytes(address, maxChars * 2);
        if (b == null)
            return string.Empty;
        int len = 0;
        for (int i = 0; i + 1 < b.Length; i += 2)
        {
            if (b[i] == 0 && b[i + 1] == 0)
                break;
            len += 2;
        }
        return len == 0 ? string.Empty : Encoding.Unicode.GetString(b, 0, len);
    }

    public bool WriteInt32(ulong address, int value) => WriteBytes(address, BitConverter.GetBytes(value));
    public bool WriteFloat(ulong address, float value) => WriteBytes(address, BitConverter.GetBytes(value));
    public bool WriteByte(ulong address, byte value) => WriteBytes(address, new[] { value });

    public ulong ResolvePointerChain(ulong baseAddress, params int[] offsets)
    {
        ulong current = ReadUInt64(baseAddress);
        if (current < 0x10000)
            return 0;
        for (int i = 0; i < offsets.Length; i++)
        {
            current = ReadUInt64((ulong)((long)current + offsets[i]));
            if (current < 0x10000)
                return 0;
        }
        return current;
    }

    public void Dispose()
    {
        Detach();
    }
}
