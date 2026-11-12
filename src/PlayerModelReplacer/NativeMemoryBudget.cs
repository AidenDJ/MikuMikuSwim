using System;
using System.Runtime.InteropServices;

namespace MikuPlayerReplacer
{
    internal static class NativeMemoryBudget
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatus
        {
            public uint Length,Load;
            public ulong TotalPhysical,AvailablePhysical,TotalPageFile,AvailablePageFile,TotalVirtual,AvailableVirtual,ExtendedVirtual;
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
        public static void Require(long allocationEstimate)
        {
            Check(AvailableCommit(),allocationEstimate);
        }
        public static ulong AvailableCommit()
        {
            if(Environment.OSVersion.Platform!=PlatformID.Win32NT)return ulong.MaxValue;
            var status=new MemoryStatus();status.Length=(uint)Marshal.SizeOf(typeof(MemoryStatus));
            if(!GlobalMemoryStatusEx(ref status))return ulong.MaxValue;
            return status.AvailablePageFile;
        }
        internal static void Check(ulong available,long allocationEstimate)
        {
            const long reserve=128L*1024*1024;
            ulong required=(ulong)(reserve+Math.Max(0,allocationEstimate));
            if(available<required)throw new InvalidOperationException(
                "系统可用提交内存不足，已停止加载模型以避免游戏崩溃。剩余 "+available/(1024*1024)
                +" MB，本阶段至少需要 "+required/(1024*1024)+" MB（含安全余量）。");
        }
    }
}
