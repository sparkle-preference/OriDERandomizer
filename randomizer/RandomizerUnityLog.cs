using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEngine;

// Unity empties its own log at every launch, so what it reports is copied into randomizer.log as it happens.
public static class RandomizerUnityLog {
    private const string Running = "randomizer.running";
    private const int MaxKinds = 100;
    private const int MaxLength = 600;
    private const int Every = 10000;

    // MB of free address space, each reported once on the way down: an out-of-memory death can leave nothing else behind
    private static readonly int[] Marks = { 512, 256, 128 };

    private static readonly object gate = new object();
    private static readonly Dictionary<string, int> seen = new Dictionary<string, int>();
    private static readonly Regex Offset = new Regex(@"\s*\[0x[0-9a-fA-F]+\] in <filename unknown>:0");
    private static readonly Regex Space = new Regex(@"user address space \[(\d+) MB free\]");
    private static bool started;
    private static bool full;
    private static int mark;

    public static bool UnderWine { get; private set; }

    public static void Initialize() {
        if (started) {
            return;
        }

        started = true;
        LastSession();
        Wine();
        Application.logMessageReceivedThreaded += Mirror;
        new Thread(Watch) { IsBackground = true }.Start();
    }

    public static void OnApplicationQuit() {
        try {
            File.Delete(Running);
        } catch (Exception) {
        }
    }

    // off the main thread: the walk takes a frame's worth of time
    private static void Watch() {
        while (mark < Marks.Length) {
            Thread.Sleep(Every);
            try {
                var free = FreeAddressSpaceMb();
                var crossed = false;
                while (mark < Marks.Length && free < Marks[mark]) {
                    mark++;
                    crossed = true;
                }

                if (crossed) {
                    Randomizer.log("memory: " + free + " MB of address space left");
                    Randomizer.FlushLog();
                }
            } catch (Exception) {
                // nothing may escape a background thread
            }
        }
    }

    // the marker outlives only a session that never reached OnApplicationQuit
    private static void LastSession() {
        try {
            if (File.Exists(Running)) {
                Randomizer.log("last session (" + File.ReadAllText(Running).Trim() + ") ended without quitting; " + CrashFolder(File.GetLastWriteTime(Running)));
            }

            File.WriteAllText(Running, DateTime.Now + ", v" + Randomizer.VERSION);
        } catch (Exception e) {
            Randomizer.log("unity log: " + e.Message);
        }
    }

    // Unity names a crash folder for its launch and fills it at the crash
    private static string CrashFolder(DateTime since) {
        string newest = null;
        foreach (var dir in Directory.GetDirectories(".", "20??-??-??_??????")) {
            var at = Directory.GetLastWriteTime(dir);
            if (at >= since && File.Exists(Path.Combine(dir, "error.log"))) {
                newest = dir;
                since = at;
            }
        }

        if (newest == null) {
            return "no crash folder";
        }

        var what = "";
        foreach (var line in File.ReadAllLines(Path.Combine(newest, "error.log"))) {
            var space = Space.Match(line);
            if (what == "" && line.Contains(" caused ")) {
                what = line.Trim();
            } else if (space.Success) {
                what += ", " + space.Groups[1].Value + " MB of address space left";
                break;
            }
        }

        return "crash folder " + Path.GetFileName(newest) + ": " + what;
    }

    // errors only; a repeat is written again at its 10th, 100th, 1000th...
    private static void Mirror(string condition, string stackTrace, LogType type) {
        if (type == LogType.Log || type == LogType.Warning) {
            return;
        }

        try {
            var what = FirstLine(condition);
            var key = what + "|" + FirstLine(stackTrace);
            int count;
            lock (gate) {
                if (!seen.TryGetValue(key, out count) && seen.Count >= MaxKinds) {
                    if (full) {
                        return;
                    }

                    full = true;
                    what = "more kinds of error than this log keeps";
                    count = -1;
                } else {
                    seen[key] = ++count;
                }
            }

            if (count == 1) {
                Randomizer.log("unity: " + Flat(condition + "\n" + stackTrace));
            } else if (count == -1 || PowerOfTen(count)) {
                Randomizer.log("unity: " + (count > 0 ? "x" + count + " " : "") + what);
            } else {
                return;
            }

            // written now: the process may not live to the next flush
            Randomizer.FlushLog();
        } catch (Exception) {
        }
    }

    private static string FirstLine(string text) {
        if (text == null) {
            return "";
        }

        text = text.Trim();
        var end = text.IndexOf('\n');
        return Offset.Replace(end < 0 ? text : text.Substring(0, end), "").Trim();
    }

    private static string Flat(string text) {
        var flat = new StringBuilder();
        foreach (var line in Offset.Replace(text, "").Split('\n')) {
            var part = line.Trim();
            if (part == "") {
                continue;
            }

            if (flat.Length > 0) {
                flat.Append(" / ");
            }

            flat.Append(part);
            if (flat.Length >= MaxLength) {
                return flat.ToString(0, MaxLength) + "...";
            }
        }

        return flat.ToString();
    }

    private static bool PowerOfTen(int count) {
        while (count >= 10 && count % 10 == 0) {
            count /= 10;
        }

        return count == 1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemInfo {
        public UIntPtr BaseAddress;
        public UIntPtr AllocationBase;
        public uint AllocationProtect;
        public UIntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")]
    private static extern UIntPtr VirtualQuery(UIntPtr address, out MemInfo info, UIntPtr length);

    // the free regions added up: Wine's GlobalMemoryStatusEx calls the whole address space available
    private static long FreeAddressSpaceMb() {
        try {
            long free = 0;
            ulong at = 0x10000;
            MemInfo info;
            var size = new UIntPtr((uint)Marshal.SizeOf(typeof(MemInfo)));
            while (at < 0xFFFF0000UL && VirtualQuery(new UIntPtr((uint)at), out info, size) != UIntPtr.Zero) {
                var region = (long)info.RegionSize.ToUInt32();
                if (region == 0) {
                    break;
                }

                if (info.State == 0x10000) {
                    free += region;
                }

                at = info.BaseAddress.ToUInt32() + (ulong)region;
            }

            return free >> 20;
        } catch (Exception) {
            return long.MaxValue;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "GetModuleHandleA")]
    private static extern IntPtr GetModuleHandle(string name);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
    private static extern IntPtr GetProcAddress(IntPtr module, string name);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr VersionFn();

    // only Wine's ntdll exports its version
    private static void Wine() {
        try {
            var fn = GetProcAddress(GetModuleHandle("ntdll.dll"), "wine_get_version");
            if (fn == IntPtr.Zero) {
                return;
            }

            UnderWine = true;
            var version = (VersionFn)Marshal.GetDelegateForFunctionPointer(fn, typeof(VersionFn));
            Randomizer.log("wine: running under Wine " + Marshal.PtrToStringAnsi(version()));
        } catch (Exception e) {
            Randomizer.log("wine: " + e.Message);
        }
    }
}
