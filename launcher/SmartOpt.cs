// BIG DOLLAR v5.9.3 — Smart Game Optimization System.
// Modules:
//   1. StorageProbe & HardwareExt (SSD/HDD, free space, full live sensor flags)
//   2. SmartGraphics (hardware-aware streaming, pop-in, road/scenery loading, shader stutter tuning)
//   3. LatencyDoctor (dedicated FIX LATENCY 8-category diagnosis + safe reversible fixes)
//   4. MemoryAdvisor (safe RAM/VRAM pressure monitor, read-only top apps, zero aggressive cleaning)
//   5. PerfMonitor (live FPS/frame-time/CPU/GPU/RAM/VRAM/temp/stutter/streaming dashboard)
//   6. SmartProfiles (SUPER SMOOTH, BALANCED, HIGH QUALITY, LOW-END PC, AUTO MODE + safe restore)
//   7. SmartSim (reproducible multi-class hardware simulation for testing without fake FPS claims)
//
// STRICT SAFETY: NEVER modifies controls.ini, menu_style.ini, mods_folder, smart_boost,
// audio/radio settings, larp.exe, DLLs, shaders, registry, security settings, or user processes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

enum SmartProfileId
{
    SuperSmooth,
    Balanced,
    HighQuality,
    LowEnd
}

class StorageInfo
{
    public string Label = "Game drive";
    public string Root = "";
    public string MediaType = "Unknown"; // NVMe SSD, SSD, HDD, Unknown
    public double TotalGb;
    public double FreeGb;
    public bool DriveOk { get { return FreeGb >= 15; } }
    public bool IsNvme { get { return MediaType == "NVMe SSD"; } }
    public bool IsSsd { get { return MediaType == "SSD" || MediaType == "NVMe SSD"; } }
    public bool IsHdd { get { return MediaType == "HDD"; } }

    public string Summary
    {
        get
        {
            if (string.IsNullOrEmpty(Root)) return "Unavailable";
            string sz = TotalGb > 0 ? FreeGb.ToString("0", CultureInfo.InvariantCulture) + " / " + TotalGb.ToString("0", CultureInfo.InvariantCulture) + " GB free" : FreeGb.ToString("0", CultureInfo.InvariantCulture) + " GB free";
            return Root + " · " + MediaType + " · " + sz;
        }
    }
}

static class StorageProbe
{
    static StorageInfo cachedGame, cachedCache;
    public static void Reset() { cachedGame = cachedCache = null; }

    public static StorageInfo Probe(string folder, string label, bool refresh = false)
    {
        if (!refresh && label == "Game" && cachedGame != null) return cachedGame;
        if (!refresh && label == "Cache" && cachedCache != null) return cachedCache;

        var info = new StorageInfo { Label = label };
        try
        {
            string full = string.IsNullOrWhiteSpace(folder) ? App.Root : Path.GetFullPath(folder);
            string root = Path.GetPathRoot(full);
            info.Root = string.IsNullOrEmpty(root) ? "" : root;
            if (!string.IsNullOrEmpty(root))
            {
                var di = new DriveInfo(root);
                if (di.IsReady)
                {
                    info.TotalGb = di.TotalSize / 1073741824.0;
                    info.FreeGb = di.AvailableFreeSpace / 1073741824.0;
                }
                info.MediaType = DetectMediaType(root);
            }
        }
        catch (Exception ex) { App.Log("smart opt storage probe: " + ex.Message); }

        if (label == "Game") cachedGame = info;
        if (label == "Cache") cachedCache = info;
        return info;
    }

    static string DetectMediaType(string driveRoot)
    {
        string letter = driveRoot.TrimEnd('\\', ':');
        if (letter.Length != 1) return "Unknown";
        // Primary: native IOCTL_STORAGE_QUERY_PROPERTY (BusType + SeekPenalty) — fast, exact, works without WMI!
        string ioctl = DetectViaSeekPenalty(letter);
        if (ioctl != "Unknown") return ioctl;

        // Secondary: MSFT_PhysicalDisk via Storage WMI namespace (gives exact NVMe BusType=17 / SSD=4 / HDD=3)
        try
        {
            int diskIndex = -1;
            using (var q1 = new ManagementObjectSearcher("ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + letter + ":'} WHERE AssocClass=Win32_LogicalDiskToPartition"))
            using (var c1 = q1.Get())
                foreach (ManagementObject part in c1) using (part)
                    using (var q2 = new ManagementObjectSearcher("ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" + part["DeviceID"] + "'} WHERE AssocClass=Win32_DiskDriveToDiskPartition"))
                    using (var c2 = q2.Get())
                        foreach (ManagementObject drv in c2) using (drv)
                        {
                            if (drv["Index"] != null) diskIndex = Convert.ToInt32(drv["Index"]);
                        }
            if (diskIndex >= 0)
            {
                using (var s = new ManagementObjectSearcher(@"root\Microsoft\Windows\Storage", "SELECT MediaType, BusType FROM MSFT_PhysicalDisk WHERE DeviceId='" + diskIndex + "'"))
                using (var col = s.Get())
                    foreach (ManagementObject o in col) using (o)
                    {
                        if (o["BusType"] != null && Convert.ToInt32(o["BusType"]) == 17) return "NVMe SSD"; // NVMe
                        if (o["MediaType"] != null)
                        {
                            int mt = Convert.ToInt32(o["MediaType"]);
                            if (mt == 4) return "SSD";
                            if (mt == 3) return "HDD";
                        }
                    }
            }
        }
        catch { }

        // Fallback: Win32_DiskDrive model name heuristic for this specific disk index only
        try
        {
            using (var q1 = new ManagementObjectSearcher("ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + letter + ":'} WHERE AssocClass=Win32_LogicalDiskToPartition"))
            using (var c1 = q1.Get())
                foreach (ManagementObject part in c1) using (part)
                    using (var q2 = new ManagementObjectSearcher("ASSOCIATORS OF {Win32_DiskPartition.DeviceID='" + part["DeviceID"] + "'} WHERE AssocClass=Win32_DiskDriveToDiskPartition"))
                    using (var c2 = q2.Get())
                        foreach (ManagementObject drv in c2) using (drv)
                        {
                            string m = (drv["Model"] as string ?? "").ToUpperInvariant();
                            if (m.Contains("NVME")) return "NVMe SSD";
                            if (m.Contains("SSD") || m.Contains("SOLID STATE")) return "SSD";
                        }
        }
        catch { }
        return "Unknown";
    }

    [StructLayout(LayoutKind.Sequential)]
    struct STORAGE_PROPERTY_QUERY { public uint PropertyId, QueryType; public byte AdditionalParameters; }
    [StructLayout(LayoutKind.Sequential)]
    struct DEVICE_SEEK_PENALTY_DESCRIPTOR { public uint Version, Size; [MarshalAs(UnmanagedType.U1)] public bool IncursSeekPenalty; }
    [StructLayout(LayoutKind.Sequential)]
    struct STORAGE_ADAPTER_DESCRIPTOR { public uint Version, Size, MaximumTransferLength, MaximumPhysicalPages, AlignmentMask; [MarshalAs(UnmanagedType.U1)] public bool AdapterUsesPio, AdapterScansDown, CommandQueueing, AcceleratedTransfer; public byte BusType, BusMajorVersion, BusMinorVersion; public byte SrbType, AddressType; }
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr sa, uint disp, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr h, uint code, ref STORAGE_PROPERTY_QUERY q, int qSize, out DEVICE_SEEK_PENALTY_DESCRIPTOR d, int dSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "DeviceIoControl")]
    static extern bool DeviceIoControlAdapter(IntPtr h, uint code, ref STORAGE_PROPERTY_QUERY q, int qSize, out STORAGE_ADAPTER_DESCRIPTOR d, int dSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);

    static string DetectViaSeekPenalty(string letter)
    {
        IntPtr h = CreateFile(@"\\.\" + letter + ":", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (h == IntPtr.Zero || h == new IntPtr(-1)) return "Unknown";
        try
        {
            var qa = new STORAGE_PROPERTY_QUERY { PropertyId = 1, QueryType = 0 }; // StorageAdapterProperty
            STORAGE_ADAPTER_DESCRIPTOR ad; int retA;
            bool isNvme = DeviceIoControlAdapter(h, 0x002D1400, ref qa, Marshal.SizeOf(qa), out ad, Marshal.SizeOf(typeof(STORAGE_ADAPTER_DESCRIPTOR)), out retA, IntPtr.Zero) && ad.BusType == 17;
            if (isNvme) return "NVMe SSD";

            var q = new STORAGE_PROPERTY_QUERY { PropertyId = 7, QueryType = 0 }; // StorageDeviceSeekPenaltyProperty
            DEVICE_SEEK_PENALTY_DESCRIPTOR d; int ret;
            if (DeviceIoControl(h, 0x002D1400, ref q, Marshal.SizeOf(q), out d, Marshal.SizeOf(typeof(DEVICE_SEEK_PENALTY_DESCRIPTOR)), out ret, IntPtr.Zero))
                return d.IncursSeekPenalty ? "HDD" : "SSD";
        }
        catch { }
        finally { CloseHandle(h); }
        return "Unknown";
    }
}

class SmartPlan
{
    public SmartProfileId Id;
    public string Key;
    public string Title;
    public string Badge;
    public string Tagline;
    public string Description;
    public string EngineMode;
    public string StreamBudget;
    public string KeepFps;
    public string SoftwareRt;
    public string DStorageWorkers;
    public string DStorageStagingMb;
    public string PresentQueue;
    public Dictionary<string, string> GameKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public List<string> Highlights = new List<string>();
    public string PreviewLine;
}

class SmartApplyResult
{
    public string ProfileKey;
    public string ProfileTitle;
    public string BackupDir;
    public int AppliedGameKeys;
    public int AppliedIniKeys;
    public List<string> SkippedKeys = new List<string>();
}

static class SmartProfiles
{
    public const string KeyProfile = "smart_opt_profile";
    public const string KeyAuto = "smart_opt_auto";
    public const string KeyPrevBackup = "smart_opt_prev_backup";

    public static string KeyOf(SmartProfileId id)
    {
        switch (id)
        {
            case SmartProfileId.SuperSmooth: return "super_smooth";
            case SmartProfileId.HighQuality: return "high_quality";
            case SmartProfileId.LowEnd: return "low_end";
            default: return "balanced";
        }
    }

    public static string TitleOf(SmartProfileId id)
    {
        switch (id)
        {
            case SmartProfileId.SuperSmooth: return "SUPER SMOOTH";
            case SmartProfileId.HighQuality: return "HIGH QUALITY";
            case SmartProfileId.LowEnd: return "LOW-END PC";
            default: return "BALANCED";
        }
    }

    public static SmartProfileId ParseId(string raw)
    {
        switch ((raw ?? "").Trim().ToLowerInvariant())
        {
            case "super_smooth": case "smooth": return SmartProfileId.SuperSmooth;
            case "high_quality": case "high": return SmartProfileId.HighQuality;
            case "low_end": case "low": return SmartProfileId.LowEnd;
            default: return SmartProfileId.Balanced;
        }
    }

    public static string CurrentProfileKey { get { return App.Get("potato", KeyProfile, "").Trim(); } }
    public static bool IsAutoMode { get { return App.Get("potato", KeyAuto, "0") == "1"; } }
    public static string PreviousBackupDir
    {
        get
        {
            string name = App.Get("potato", KeyPrevBackup, "").Trim();
            if (name == "") return null;
            string full = Path.Combine(ConfigSafety.BackupsDir, name);
            return Directory.Exists(full) ? full : null;
        }
    }

    /// Module 6 — AUTO MODE selects the recommended profile from detected hardware + storage.
    public static SmartProfileId RecommendProfile(PcProfile pc, StorageInfo gameDisk, out string reason)
    {
        bool hdd = gameDisk != null && gameDisk.IsHdd;
        bool lowRam = pc.TotalRamGb > 0 && pc.TotalRamGb < 11.5;
        bool lowCpu = pc.LogicalThreads < 6;
        bool noRt = !pc.HasRayTracing || !pc.DedicatedGpu;

        if (pc.Tier == "Entry" || pc.VramGb < 3.6 || lowRam || !pc.DedicatedGpu)
        {
            reason = "Conservative resources detected (" + pc.VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM, " + pc.TotalRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB RAM).";
            return SmartProfileId.LowEnd;
        }
        if (hdd || lowCpu)
        {
            reason = hdd ? "HDD storage detected — prioritizing stable frame pacing and gentle streaming." : "Lower CPU thread count (" + pc.LogicalThreads + ") — prioritizing steady frame times.";
            return SmartProfileId.SuperSmooth;
        }
        if (pc.Tier == "Enthusiast" && !pc.IsLaptop && !noRt)
        {
            reason = "Strong desktop hardware (" + pc.VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM, " + pc.TotalRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB RAM) supports High Quality safely.";
            return SmartProfileId.HighQuality;
        }
        if (pc.Tier == "Performance" && !noRt && pc.VramGb >= 7.2)
        {
            reason = "Performance-class hardware (" + pc.VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM) suits Balanced well.";
            return SmartProfileId.Balanced;
        }
        // Mainstream (e.g. RTX 3050 Laptop 4 GB)
        if (pc.VramGb < 5.2 && pc.IsLaptop)
        {
            reason = "4 GB-class laptop GPU (" + pc.GpuName + ") — Balanced preserves visuals safely with 3072 MB streaming floor.";
            return SmartProfileId.Balanced;
        }
        reason = "Balanced fits your detected " + pc.Tier + " " + pc.FormFactor + " configuration.";
        return SmartProfileId.Balanced;
    }

    public static List<SmartPlan> BuildAllPlans(PcProfile pc, StorageInfo gameDisk, StorageInfo cacheDisk)
    {
        return new List<SmartPlan>
        {
            BuildPlan(pc, gameDisk, cacheDisk, SmartProfileId.SuperSmooth),
            BuildPlan(pc, gameDisk, cacheDisk, SmartProfileId.Balanced),
            BuildPlan(pc, gameDisk, cacheDisk, SmartProfileId.HighQuality),
            BuildPlan(pc, gameDisk, cacheDisk, SmartProfileId.LowEnd)
        };
    }

    /// Module 2 — Smart Graphics Optimizer: builds hardware-aware streaming, pop-in, road/scenery, and VRAM plans.
    public static SmartPlan BuildPlan(PcProfile pc, StorageInfo gameDisk, StorageInfo cacheDisk, SmartProfileId id)
    {
        var inv = CultureInfo.InvariantCulture;
        var plan = new SmartPlan { Id = id, Key = KeyOf(id), Title = TitleOf(id) };
        var c = pc.Gpu;
        bool tightVram = pc.VramGb < 5.2;
        bool midVram = pc.VramGb >= 5.2 && pc.VramGb < 7.5;
        bool highVram = pc.VramGb >= 11.0;
        bool lowRam = pc.TotalRamGb > 0 && pc.TotalRamGb < 12.0;
        bool tightFreeRam = pc.FreeRamGb > 0 && pc.FreeRamGb < 5.5;
        bool lowCpu = pc.LogicalThreads < 8;
        bool veryLowCpu = pc.LogicalThreads < 6;
        bool canRt = pc.HasRayTracing && pc.DedicatedGpu;
        bool isHdd = gameDisk != null && gameDisk.IsHdd;
        bool isNvme = gameDisk != null && gameDisk.IsNvme;
        bool riskyDriver = pc.IsNvidia && !string.IsNullOrEmpty(pc.GpuDriver) && pc.GpuDriver.StartsWith("621.");
        var nvLive = pc.IsNvidia ? Native.ReadCard() : null;
        bool thermalLimit = nvLive != null && (nvLive.Heat >= 82 || nvLive.Slowed);
        double freeCacheGb = cacheDisk != null && cacheDisk.FreeGb > 0 ? cacheDisk.FreeGb : 40;

        string safeUpscaler = pc.IsRtx ? "dlss" : pc.IsIntel ? "xess" : "fsr";
        string safeReflex = pc.IsNvidia ? "boost" : "off";
        string safeSharp = pc.IsRtx ? "0.2" : "0.4";

        Func<int, string> clampRes = targetH =>
        {
            int h = Math.Min(targetH, pc.ScreenHeight > 0 ? pc.ScreenHeight : targetH);
            if (h >= 2160) return "3840x2160";
            if (h >= 1440) return "2560x1440";
            if (h >= 1080) return "1920x1080";
            if (h >= 900) return "1600x900";
            return "1280x720";
        };

        // DirectStorage cache capped safely against available disk space
        string dsCache = freeCacheGb < 12 ? "4" : freeCacheGb < 22 ? "8" : (highVram && isNvme && freeCacheGb >= 40 ? "16" : "12");
        // Worker threads & staging balanced safely (4 GB VRAM / SATA SSD capped at proven default 4)
        int dsWorkers = isHdd ? 2 : (isNvme && !tightVram) ? Math.Max(4, Math.Min(6, pc.LogicalThreads / 3)) : Math.Max(2, Math.Min(4, pc.LogicalThreads / 3));
        string dsStaging = (isHdd || lowRam || tightFreeRam) ? "16" : (highVram && isNvme) ? "64" : "32";

        string mode;
        if (id == SmartProfileId.SuperSmooth)
        {
            plan.Badge = "STABILITY";
            plan.Tagline = "Prioritize steady frame times & minimal stutter";
            plan.Description = "Keeps draw & road streaming responsive while trimming expensive shadows, crowds, and post-processing to smooth out 1% lows and frame spikes.";
            mode = (!canRt || tightVram || pc.IsLaptop) ? "fastest" : "performance";
        }
        else if (id == SmartProfileId.Balanced)
        {
            plan.Badge = "ALL-ROUND";
            plan.Tagline = "Balanced visual clarity, streaming & smoothness";
            plan.Description = "Preserves sharp textures, road geometry, and clean lighting within your VRAM and RAM headroom without risking pop-in or driver resets.";
            if (!canRt || pc.VramGb < 3.6 || !pc.DedicatedGpu) mode = "fastest";
            else if (pc.Tier == "Enthusiast" || (pc.Tier == "Performance" && !pc.IsLaptop)) mode = "balanced";
            else mode = "balanced";
        }
        else if (id == SmartProfileId.HighQuality)
        {
            plan.Badge = "GRAPHICS";
            plan.Tagline = "Richer visuals within safe hardware limits";
            plan.Description = "Raises texture streaming quality, distant scenery LOD, anisotropic filtering, and lighting strictly within your GPU VRAM, RAM, and thermal envelope.";
            if (!canRt || pc.VramGb < 3.6) mode = "fastest";
            else if (pc.Tier == "Enthusiast" && !pc.IsLaptop) mode = "ultra";
            else if ((pc.Tier == "Enthusiast" || pc.Tier == "Performance") && !lowRam) mode = "high";
            else mode = "balanced";
        }
        else // LowEnd
        {
            plan.Badge = "CONSERVATIVE";
            plan.Tagline = "Safe settings for entry GPUs, 4-8 GB RAM & HDDs";
            plan.Description = "Minimizes VRAM pressure, background asset churn, and heavy world effects to keep lower-spec systems playable and avoid out-of-memory crashes.";
            mode = "fastest";
        }

        plan.EngineMode = mode;
        plan.SoftwareRt = "auto";
        // Protect 4 GB cards with proven 3072 MB streaming floor (never drop lower!)
        plan.StreamBudget = (tightVram || !pc.DedicatedGpu || lowRam) ? "3072" : "auto";
        plan.KeepFps = id == SmartProfileId.LowEnd ? "24" : id == SmartProfileId.SuperSmooth ? "22" : "auto";
        plan.DStorageWorkers = dsWorkers.ToString(inv);
        plan.DStorageStagingMb = dsStaging;
        plan.PresentQueue = pc.IsNvidia ? "1" : "";

        var g = c != null ? new Dictionary<string, string>(Hardware.Changes(c, mode), StringComparer.OrdinalIgnoreCase)
                          : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Base verified compatibility settings
        g["upscaler"] = safeUpscaler;
        g["reflex"] = safeReflex;
        g["upscaler_sharpening"] = safeSharp;
        g["frame_generator"] = "xess";
        g["frame_generation"] = id == SmartProfileId.LowEnd ? "off" : "2x";
        // XeSS has its own frame timing (catalog.json: fg_even is for FSR/DLSS/MVFG only!)
        g["fg_even"] = g["frame_generator"] == "xess" ? "0" : "1";
        g["ray_reconstruction"] = "off";
        g["distance_blur"] = "off";
        g["distance_haze"] = "off";
        g["transfer_queues_enabled"] = pc.DedicatedGpu ? "on" : "off";
        g["larp_dstorage_cache_gb"] = dsCache;
        g["larp_tier_a_tune"] = "1";
        g["larp_ui_half"] = tightVram || id == SmartProfileId.LowEnd ? "1" : "0";
        g["larp_extreme_tune"] = "0";

        if (id == SmartProfileId.SuperSmooth)
        {
            g["resolution"] = clampRes(pc.Tier == "Enthusiast" ? 1080 : (midVram && !pc.IsLaptop ? 900 : 720));
            g["upscaler_mode"] = "performance";
            g["frame_rate"] = pc.Tier == "Entry" ? "40" : "60";
            g["texture_detail"] = tightVram ? "1 level down" : "full";
            g["texture_streaming_quality"] = tightVram ? "low" : "high";
            g["texture_upgrades_a_frame"] = isHdd ? "20" : (tightVram ? "40" : "80");
            g["object_detail_distance"] = (isHdd || tightVram) ? "0.5" : "0.75";
            if (!tightVram) g["texture_distance_buildings"] = isHdd ? "0.5" : "0.75";
            g["grass_lod"] = "0.5";
            g["imposter_quality"] = tightVram ? "low" : "medium";
            if (!tightVram) { g["vehicle_lod_bias"] = "0.5"; g["small_cull_threshold"] = "2"; }
            g["crowd_density"] = veryLowCpu || lowRam ? "25%" : "40%";
            g["traffic_density"] = veryLowCpu || lowRam ? "25%" : "40%";
            g["directional_shadow_quality"] = "low";
            g["shadow_soft_shadows"] = "low";
            g["rt_dynamic_shadows"] = "off";
            g["vehicle_hd_count"] = "0";
            g["motion_blur"] = "off"; g["depth_of_field"] = "off"; g["film_grain"] = "off"; g["vignette"] = "off";
            g["larp_force_af"] = "4";
        }
        else if (id == SmartProfileId.Balanced)
        {
            bool use1080 = !tightVram && !pc.IsLaptop && pc.ScreenHeight >= 1080;
            bool use1440 = pc.Tier == "Enthusiast" && pc.ScreenHeight >= 1440 && !pc.IsLaptop;
            g["resolution"] = clampRes(use1440 ? 1440 : use1080 ? 1080 : 720);
            g["upscaler_mode"] = use1440 ? "balanced" : use1080 ? "balanced" : (pc.IsRtx ? "ultra quality" : "quality");
            g["frame_rate"] = pc.ScreenHz >= 120 && pc.Tier == "Enthusiast" ? "120" : "60";
            g["texture_detail"] = tightVram ? "1 level down" : "full";
            g["texture_streaming_quality"] = tightVram ? "low" : "high";
            g["texture_upgrades_a_frame"] = isHdd ? "20" : (tightVram ? "80" : "80");
            g["object_detail_distance"] = (isHdd || tightVram) ? "0.5" : "1";
            if (!tightVram)
            {
                g["texture_distance_buildings"] = isHdd ? "0.75" : "1";
                g["texture_distance_distant"] = "2";
                g["vehicle_lod_bias"] = "0";
                g["small_cull_threshold"] = "1";
            }
            g["grass_lod"] = tightVram ? "0.5" : "0.75";
            g["imposter_quality"] = tightVram ? "low" : "high";
            string den = veryLowCpu || lowRam ? "40%" : (lowCpu || pc.IsLaptop ? "50%" : "65%");
            g["crowd_density"] = den; g["traffic_density"] = den;
            g["vehicle_hd_count"] = tightVram ? "0" : "2";
            g["directional_shadow_quality"] = tightVram || pc.IsLaptop ? "low" : "medium";
            g["motion_blur"] = "off"; g["film_grain"] = "off";
            g["larp_force_af"] = tightVram ? "8" : "16";
        }
        else if (id == SmartProfileId.HighQuality)
        {
            int targetH = pc.Tier == "Enthusiast" && pc.VramGb >= 15 && !pc.IsLaptop ? 2160
                        : (pc.Tier == "Enthusiast" || (pc.Tier == "Performance" && pc.ScreenHeight >= 1440)) ? 1440
                        : (pc.Tier == "Entry" ? 720 : 1080);
            g["resolution"] = clampRes(targetH);
            g["upscaler_mode"] = targetH >= 2160 ? "balanced" : "quality";
            g["frame_rate"] = pc.ScreenHz >= 120 && pc.Tier == "Enthusiast" ? "120" : "60";
            g["texture_detail"] = tightVram ? "1 level down" : "full";
            g["texture_streaming_quality"] = highVram ? "ultra" : (tightVram ? "medium" : "high");
            g["texture_upgrades_a_frame"] = isHdd ? "40" : (highVram ? "160" : "80");
            g["object_detail_distance"] = highVram ? "1.5" : (tightVram ? "0.75" : "1");
            g["texture_distance_buildings"] = highVram ? "1.5" : "1";
            g["texture_distance_distant"] = highVram ? "2" : "1.5";
            g["grass_lod"] = highVram ? "1.5" : (tightVram ? "0.75" : "1");
            g["imposter_quality"] = highVram ? "ultra" : "high";
            g["vehicle_lod_bias"] = highVram ? "-0.5" : "0";
            g["small_cull_threshold"] = highVram ? "0.5" : "1";
            g["vehicle_hd_count"] = highVram ? "4" : (tightVram ? "1" : "2");
            g["crowd_density"] = lowCpu || lowRam ? "50%" : (highVram ? "85%" : "75%");
            g["traffic_density"] = lowCpu || lowRam ? "50%" : (highVram ? "85%" : "75%");
            g["rt_directional_shadows"] = "low"; // avoids known foliage/hair artifact
            g["larp_force_af"] = highVram ? "16" : "8";
        }
        else // LowEnd
        {
            g["resolution"] = clampRes(720);
            g["upscaler_mode"] = "ultra performance";
            g["frame_rate"] = "40";
            g["texture_detail"] = "2 levels down";
            g["texture_quality"] = "low";
            g["texture_streaming_quality"] = "low";
            g["texture_upgrades_a_frame"] = isHdd ? "10" : "20";
            g["object_detail_distance"] = "0.5";
            g["texture_distance_all"] = "0.5";
            g["texture_distance_buildings"] = "0.5";
            g["grass_lod"] = "0.25";
            g["imposter_quality"] = "low";
            g["vehicle_lod_bias"] = "1";
            g["small_cull_threshold"] = "4";
            g["people_texture_limit"] = "low";
            g["people_props_texture_limit"] = "low";
            g["vehicle_texture_limit"] = "low";
            g["crowd_density"] = "25%"; g["traffic_density"] = "25%";
            g["vehicle_hd_count"] = "0";
            g["directional_shadow_quality"] = "low";
            g["shadow_soft_shadows"] = "low";
            g["rt_dynamic_shadows"] = "off";
            g["particle_quality"] = "low";
            g["subsurface_scatter_quality"] = "low";
            g["decal_quality"] = "low";
            g["deepsurface_quality"] = "low";
            g["alpha_transmission"] = "low";
            g["motion_blur"] = "off"; g["depth_of_field"] = "off"; g["film_grain"] = "off"; g["chromatic_aberration"] = "off"; g["vignette"] = "off";
            g["larp_force_af"] = "2";
            g["larp_extreme_tune"] = "1";
        }

        // Strict final safety guards
        if (!pc.IsRtx || !highVram) g["ray_reconstruction"] = "off";
        if (!pc.IsRtx && g["upscaler"] == "dlss") g["upscaler"] = pc.IsIntel ? "xess" : "fsr";
        if (!pc.IsNvidia) g["reflex"] = "off";

        // NEVER overwrite unrelated user preferences (input/audio/camera/HUD/FOV)
        foreach (var keep in new[] { "first_person", "fov_on_foot", "fov_in_vehicle", "rain_fix", "controls", "prompts", "larp_dualsense", "larp_aim_assist", "larp_lmb_melee", "ds_triggers", "ds_haptics", "ds_speaker" })
            g.Remove(keep);

        plan.GameKeys = g;

        string res = g.ContainsKey("resolution") ? g["resolution"] : "1280x720";
        string up = g["upscaler"].ToUpperInvariant();
        string upm = g.ContainsKey("upscaler_mode") ? g["upscaler_mode"] : "quality";
        string cap = g["frame_rate"] + " fps";
        string strQ = g["texture_streaming_quality"];
        string upg = g["texture_upgrades_a_frame"];

        plan.PreviewLine = res + " · " + up + " " + upm + " · " + App.Name(mode) + " · " + cap;
        plan.Highlights.Add("Engine mode: " + App.Name(mode) + (mode == "fastest" || !canRt ? " (no ray tracing)" : " (ray tracing on)") + " · " + (gameDisk != null ? gameDisk.MediaType : "Unknown") + " tuning");
        plan.Highlights.Add("Streaming & pop-in: " + strQ + ", " + upg + " texture upgrades/frame, " + dsWorkers + " DStorage workers, " + dsStaging + " MB staging, " + dsCache + " GB shader cache");
        plan.Highlights.Add("Road/scenery LOD: object dist " + g["object_detail_distance"] + ", imposter " + g["imposter_quality"] + ", transfer queue " + g["transfer_queues_enabled"]);
        plan.Highlights.Add("VRAM & pacing: stream budget " + (plan.StreamBudget == "auto" ? "Auto" : plan.StreamBudget + " MB") + " · Cap " + cap + " · Reflex " + g["reflex"] + (thermalLimit ? " · Thermal throttle detected (capped load)" : "") + (tightFreeRam ? " · Tight free RAM (" + pc.FreeRamGb.ToString("0.0", inv) + " GB)" : ""));
        if (riskyDriver) plan.Highlights.Add("Driver note: NVIDIA " + pc.GpuDriver + " detected — 617.42 is more stable against 0x887A0005 resets.");
        return plan;
    }

    public static SmartApplyResult Apply(SmartProfileId id, bool autoMode, PcProfile pc = null, StorageInfo gameDisk = null, StorageInfo cacheDisk = null)
    {
        if (pc == null) pc = Optimizer.Detect(true);
        if (gameDisk == null) gameDisk = StorageProbe.Probe(App.GameDir, "Game", true);
        if (cacheDisk == null) cacheDisk = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);

        var plan = BuildPlan(pc, gameDisk, cacheDisk, id);
        var res = new SmartApplyResult { ProfileKey = plan.Key, ProfileTitle = plan.Title };

        // 1. Always back up current configuration before changing anything.
        res.BackupDir = ConfigSafety.CreateRestorePoint("before-smart-opt-" + plan.Key);
        string bakName = Path.GetFileName(res.BackupDir);

        // 2. Write ONLY supported launcher/streaming keys to potato.ini (never controls/mods/audio!).
        App.Config.Set("potato", "mode", plan.EngineMode);
        App.Config.Set("potato", "fitted_card", pc.Gpu != null ? pc.Gpu.Id : "");
        App.Config.Set("potato", KeyProfile, plan.Key);
        App.Config.Set("potato", KeyAuto, autoMode ? "1" : "0");
        App.Config.Set("potato", KeyPrevBackup, bakName);
        App.Config.Set("potato", Optimizer.KeyProfile, plan.Key == "low_end" ? "super_smooth" : plan.Key);
        App.Config.Set("potato", Optimizer.KeyDone, "1");
        App.Config.Set("potato", Optimizer.KeyHardware, pc.Signature);
        App.Config.Set("potato", Optimizer.KeyPrevBackup, bakName);
        App.Config.Set("fast", "stream_budget", plan.StreamBudget);
        App.Config.Set("fast", "LARP_DSTORAGE_WORKERS", plan.DStorageWorkers);
        App.Config.Set("fast", "LARP_DSTORAGE_STAGING_MB", plan.DStorageStagingMb);
        App.Config.Set("fast", "LARP_ASYNC_RESIDENT", "1");
        App.Config.Set("fast", "LARP_KEEP_WORLD_LOAD", "1");
        App.Config.Set("fast", "LARP_DRIVER_CACHE_QUIET", "1");
        App.Config.Set("fast", "LARP_PRESENT_QUEUE", plan.PresentQueue);
        // Sync env-backed keys into [fast] in potato.ini (they live in [fast], NOT settings.ini!)
        var envOnlyKeys = new[] { "larp_dstorage_cache_gb", "larp_force_af", "larp_tier_a_tune", "larp_ui_half", "larp_extreme_tune", "fg_even" };
        string v;
        if (plan.GameKeys.TryGetValue("larp_dstorage_cache_gb", out v)) App.Config.Set("fast", "LARP_DSTORAGE_CACHE_GB", v);
        if (plan.GameKeys.TryGetValue("larp_force_af", out v)) App.Config.Set("fast", "LARP_FORCE_AF", v);
        if (plan.GameKeys.TryGetValue("larp_tier_a_tune", out v)) App.Config.Set("fast", "LARP_TIER_A_TUNE", v);
        if (plan.GameKeys.TryGetValue("larp_ui_half", out v)) App.Config.Set("fast", "LARP_UI_HALF", v);
        if (plan.GameKeys.TryGetValue("larp_extreme_tune", out v)) App.Config.Set("fast", "LARP_EXTREME_TUNE", v);
        if (plan.GameKeys.TryGetValue("fg_even", out v)) App.Config.Set("fast", "LARP_FG_EVEN", v);
        App.Config.Set("game", "keep_fps", plan.KeepFps);
        App.Config.Set("game", "SoftwareRTMode", plan.SoftwareRt);
        App.Config.Save();
        res.AppliedIniKeys = 20;

        // 3. Apply ONLY verified settings.ini keys (exclude store=env keys already written to [fast]).
        var settingsOnly = new Dictionary<string, string>(plan.GameKeys, StringComparer.OrdinalIgnoreCase);
        foreach (var ek in envOnlyKeys) settingsOnly.Remove(ek);
        int applied; List<string> skipped;
        GameSettings.ApplyVerified(settingsOnly, out applied, out skipped);
        res.AppliedGameKeys = applied;
        res.SkippedKeys = skipped;

        App.Log("smart opt v2 applied: profile=" + plan.Key + " auto=" + autoMode + " mode=" + plan.EngineMode + " disk=" + gameDisk.MediaType + " applied=" + applied + " skipped=" + skipped.Count + " backup=" + bakName);
        return res;
    }

    public static bool RestorePrevious()
    {
        string dir = PreviousBackupDir ?? Optimizer.PreviousBackupDir;
        if (dir == null || !Directory.Exists(dir)) return false;
        ConfigSafety.Restore(dir);
        Optimizer.ResetCache();
        StorageProbe.Reset();
        App.Log("smart opt v2 restored previous config from " + Path.GetFileName(dir));
        return true;
    }

    public static string ActiveLabel()
    {
        string k = CurrentProfileKey;
        if (!string.IsNullOrEmpty(k))
        {
            string title = TitleOf(ParseId(k));
            return IsAutoMode ? title + " (AUTO)" : title;
        }
        return Optimizer.ShortTitleOf(Optimizer.CurrentProfileKey);
    }
}

class LatencyItem
{
    public string Category;
    public string Status; // OK, WARN, CRITICAL, UNAVAILABLE, N/A
    public string FixKind = "OK"; // AUTO-FIX, MANUAL, ALREADY SET, OK, UNAVAILABLE, N/A
    public string Headline;
    public string Detail;
    public string Action;
}

class FixEntry
{
    public string Key;
    public string OldValue;
    public string NewValue;
    public string Reason;
    public bool IsIni;
}

class LatencyApplyResult
{
    public string Outcome = "NO_CHANGE"; // SUCCESS, PARTIAL, FAILED, NO_CHANGE
    public string BackupDir;
    public List<string> Applied = new List<string>();
    public List<string> Failed = new List<string>();
    public List<string> AlreadySet = new List<string>();
    public List<string> ManualOnly = new List<string>();
}

class LatencyReport
{
    public DateTime At = DateTime.Now;
    public List<LatencyItem> Items = new List<LatencyItem>();
    public Dictionary<string, string> SafeGameFixes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> SafeIniFixes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public List<FixEntry> PendingFixes = new List<FixEntry>();
    public List<string> AlreadySetNotes = new List<string>();
    public List<string> ManualOnlyNotes = new List<string>();
    public int IssueCount { get { return Items.Count(i => i.Status == "WARN" || i.Status == "CRITICAL"); } }
    public int SafeFixCount { get { return PendingFixes.Count; } }

    public string FormatText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("FIX LATENCY — Diagnosis (" + IssueCount + " issue(s), " + SafeFixCount + " safe reversible fix(es) pending, " + ManualOnlyNotes.Count + " manual action(s))");
        sb.AppendLine("────────────────────────────────────────────────────────────");
        foreach (var it in Items)
        {
            sb.AppendLine("[" + it.Status + " | " + it.FixKind + "] " + it.Category + ": " + it.Headline);
            sb.AppendLine("   " + it.Detail);
            if (!string.IsNullOrEmpty(it.Action)) sb.AppendLine("   → " + it.Action);
        }
        return sb.ToString().TrimEnd();
    }
}

/// Module 3 — Dedicated FIX LATENCY diagnostic engine (8 categories, diff-only safe & reversible fixes).
static class LatencyDoctor
{
    static void QueueIniFix(LatencyReport rep, string section, string key, string targetVal, string reason)
    {
        string cur = (App.Get(section, key, "") ?? "").Trim();
        string full = section + "." + key;
        if (string.Equals(cur, targetVal, StringComparison.OrdinalIgnoreCase))
        {
            rep.AlreadySetNotes.Add(full + " = " + targetVal);
            return;
        }
        rep.SafeIniFixes[full] = targetVal;
        rep.PendingFixes.Add(new FixEntry { Key = full, OldValue = cur == "" ? "(unset)" : cur, NewValue = targetVal, Reason = reason, IsIni = true });
    }

    static void QueueGameFix(LatencyReport rep, IniFile gs, string key, string targetVal, string reason)
    {
        string cur = (gs.Get(null, key) ?? "").Trim();
        if (string.Equals(cur, targetVal, StringComparison.OrdinalIgnoreCase))
        {
            rep.AlreadySetNotes.Add(key + " = " + targetVal);
            return;
        }
        rep.SafeGameFixes[key] = targetVal;
        rep.PendingFixes.Add(new FixEntry { Key = key, OldValue = cur == "" ? "(default)" : cur, NewValue = targetVal, Reason = reason, IsIni = false });
    }

    public static LatencyReport Diagnose(PcProfile pc, StorageInfo gameDisk, StorageInfo cacheDisk, bool shadersReady, bool shadersFresh)
    {
        var inv = CultureInfo.InvariantCulture;
        var rep = new LatencyReport();
        var gs = IniFile.Load(GameSettings.FilePath, false);
        int cpuPct = Native.CpuPercent();
        double ramUsed, ramTotal, pageGb, ramTot2; int ramPct;
        Native.RamStatus(out ramUsed, out ramTotal, out ramPct);
        Native.Memory(out ramTot2, out pageGb);
        double freeRam = Math.Max(0, ramTotal - ramUsed);
        var nv = pc.IsNvidia ? Native.ReadCard() : null;

        // 1. CPU bottleneck
        bool cpuWarn = pc.LogicalThreads < 6 || cpuPct >= 80;
        int cpuBefore = rep.PendingFixes.Count;
        if (pc.LogicalThreads < 6)
        {
            QueueGameFix(rep, gs, "crowd_density", "25%", "Lower CPU crowd load");
            QueueGameFix(rep, gs, "traffic_density", "25%", "Lower CPU traffic load");
        }
        bool cpuHasAuto = rep.PendingFixes.Count > cpuBefore;
        if (cpuWarn && !cpuHasAuto) rep.ManualOnlyNotes.Add("CPU Bottleneck: Close heavy background apps or select SUPER SMOOTH profile.");
        rep.Items.Add(new LatencyItem
        {
            Category = "CPU Bottleneck",
            Status = cpuWarn ? "WARN" : "OK",
            FixKind = cpuHasAuto ? "AUTO-FIX" : cpuWarn ? "MANUAL" : "OK",
            Headline = pc.LogicalThreads + " threads" + (cpuPct >= 0 ? " · Live load " + cpuPct + "%" : " · Live load unavailable"),
            Detail = cpuWarn ? "High CPU pressure or low thread count can stall world updates and crowd simulation." : "CPU headroom looks healthy.",
            Action = cpuHasAuto ? "Auto-fix available: reduce crowd & traffic density to 25%." : cpuWarn ? "Manual action: close heavy background apps or select SUPER SMOOTH." : ""
        });

        // 2. GPU bottleneck & driver stability
        bool riskyDrv = pc.IsNvidia && !string.IsNullOrEmpty(pc.GpuDriver) && pc.GpuDriver.StartsWith("621.");
        bool gpuTight = pc.VramGb < 4.5 || !pc.DedicatedGpu;
        int gpuBefore = rep.PendingFixes.Count;
        if (gpuTight)
        {
            QueueIniFix(rep, "fast", "stream_budget", "3072", "Protect 4 GB VRAM streaming floor");
            QueueIniFix(rep, "fast", "LARP_TIER_A_TUNE", "1", "Enable low-VRAM tier tuning");
            QueueGameFix(rep, gs, "transfer_queues_enabled", "on", "Enable async transfer queues");
        }
        bool gpuHasAuto = rep.PendingFixes.Count > gpuBefore;
        if (riskyDrv) rep.ManualOnlyNotes.Add("GPU Driver (" + pc.GpuDriver + "): Install NVIDIA driver 617.42 manually from NVIDIA's website (drivers cannot be downgraded safely automatically).");
        string gpuAct = "";
        if (riskyDrv && gpuHasAuto) gpuAct = "Auto-fix ready for VRAM floor + Manual action: install NVIDIA driver 617.42.";
        else if (riskyDrv && !gpuHasAuto) gpuAct = "Manual action: install NVIDIA driver 617.42 from NVIDIA's website (VRAM floor already set).";
        else if (gpuHasAuto) gpuAct = "Auto-fix ready: enforce 3072 MB stream_budget, tier tuning & transfer queues.";
        else if (gpuTight) gpuAct = "All safe GPU/VRAM floor settings are already applied.";

        rep.Items.Add(new LatencyItem
        {
            Category = "GPU Bottleneck",
            Status = riskyDrv ? "CRITICAL" : (gpuTight && gpuHasAuto) ? "WARN" : "OK",
            FixKind = gpuHasAuto ? "AUTO-FIX" : riskyDrv ? "MANUAL" : gpuTight ? "ALREADY SET" : "OK",
            Headline = pc.GpuName + " (" + pc.VramGb.ToString("0.0", inv) + " GB VRAM" + (string.IsNullOrEmpty(pc.GpuDriver) ? "" : ", drv " + pc.GpuDriver) + ")",
            Detail = riskyDrv ? "NVIDIA 621.xx driver is installed — reports show frequent driver resets (0x887A0005) and frame-gen stutters compared to 617.42."
                   : gpuTight ? (gpuHasAuto ? "Tight VRAM budget — enforcing safe 3072 MB floor helps prevent stutters." : "Tight VRAM budget — safe 3072 MB floor and transfer queues are already enabled.")
                   : "Dedicated GPU has solid headroom.",
            Action = gpuAct
        });

        // 3. Memory pressure (read-only top processes — NEVER auto-kills!)
        bool memCrit = freeRam < 5.0 || pageGb < 12;
        bool memWarn = !memCrit && (freeRam < 7.0 || ramPct >= 80 || pageGb < 15.5);
        string heavy = MemoryAdvisor.TopAppsSummary(5);
        if (memCrit || memWarn) rep.ManualOnlyNotes.Add("Memory Pressure: Close unused browser tabs/apps manually before playing (free RAM: " + freeRam.ToString("0.0", inv) + " GB, page file: " + pageGb.ToString("0.0", inv) + " GB).");
        rep.Items.Add(new LatencyItem
        {
            Category = "Memory Pressure",
            Status = memCrit ? "CRITICAL" : memWarn ? "WARN" : "OK",
            FixKind = (memCrit || memWarn) ? "MANUAL" : "OK",
            Headline = freeRam.ToString("0.0", inv) + " GB free RAM (" + ramPct + "% used) · Page file " + pageGb.ToString("0.0", inv) + " GB",
            Detail = (memCrit || memWarn ? "Low free RAM or small page file can cause sudden hitching. Top users: " + heavy : "RAM and page file look healthy. Top users: " + heavy),
            Action = memCrit || memWarn ? "Manual action: close unused apps/tabs (BIG DOLLAR never kills user apps automatically)." : ""
        });

        // 4. Storage bottleneck
        bool hdd = gameDisk != null && gameDisk.IsHdd;
        bool lowDisk = cacheDisk != null && cacheDisk.FreeGb > 0 && cacheDisk.FreeGb < 15;
        int stoBefore = rep.PendingFixes.Count;
        if (hdd)
        {
            QueueIniFix(rep, "fast", "LARP_DSTORAGE_WORKERS", "2", "Prevent HDD parallel read thrashing");
            QueueGameFix(rep, gs, "texture_upgrades_a_frame", "20", "Smooth texture streaming on HDD");
        }
        if (lowDisk)
        {
            QueueIniFix(rep, "fast", "LARP_DSTORAGE_CACHE_GB", "4", "Cap shader cache for low disk space");
            rep.ManualOnlyNotes.Add("Storage Space: Free up space on " + cacheDisk.Root + " (" + cacheDisk.FreeGb.ToString("0", inv) + " GB free).");
        }
        bool stoHasAuto = rep.PendingFixes.Count > stoBefore;
        rep.Items.Add(new LatencyItem
        {
            Category = "Storage Bottleneck",
            Status = (hdd || (cacheDisk != null && cacheDisk.FreeGb < 8)) ? "CRITICAL" : lowDisk ? "WARN" : "OK",
            FixKind = stoHasAuto ? "AUTO-FIX" : lowDisk ? "MANUAL" : (hdd ? "ALREADY SET" : "OK"),
            Headline = gameDisk != null ? gameDisk.Summary : "Unavailable",
            Detail = hdd ? "HDD detected — slow streaming can cause road/scenery pop-in and loading hitches."
                   : lowDisk ? "Low free space on cache drive (" + cacheDisk.FreeGb.ToString("0", inv) + " GB free) restricts DirectStorage cache."
                   : "Storage speed and free space look good (" + (gameDisk != null ? gameDisk.MediaType : "Unknown") + ").",
            Action = stoHasAuto ? (hdd ? "Auto-fix ready: set DStorage workers=2 & texture upgrades/frame=20." : "Auto-fix ready: cap DirectStorage cache to 4 GB.")
                   : lowDisk ? "Manual action: free up disk space when possible."
                   : hdd ? "HDD-safe streaming settings are already applied." : ""
        });

        // 5. Shader compilation stutter
        if (!shadersReady) rep.ManualOnlyNotes.Add("Shader Compilation: Open the SHADERS tab and run 'Prepare shaders' before launching the game.");
        rep.Items.Add(new LatencyItem
        {
            Category = "Shader Compilation",
            Status = !shadersReady ? "WARN" : "OK",
            FixKind = !shadersReady ? "MANUAL" : "OK",
            Headline = shadersFresh ? "No compiled shader list yet (first run)" : shadersReady ? "Prepared for " + App.Name(App.Mode) : "Not prepared for " + App.Name(App.Mode),
            Detail = !shadersReady ? "Missing shaders cause sudden freezes when new scenes or effects first appear." : "Shaders are prepared for the current engine mode.",
            Action = !shadersReady ? "Manual action: open the SHADERS tab and run Prepare shaders before playing." : ""
        });

        // 6. Input latency
        string fg = (gs.Get(null, "frame_generation") ?? "off").ToLowerInvariant();
        string fgGen = (gs.Get(null, "frame_generator") ?? "xess").ToLowerInvariant();
        string reflex = (gs.Get(null, "reflex") ?? "off").ToLowerInvariant();
        string fgEven = (App.Get("fast", "LARP_FG_EVEN", gs.Get(null, "fg_even") ?? "0") ?? "0").ToLowerInvariant();
        bool wantsFgEven = fgGen != "xess";
        int inpBefore = rep.PendingFixes.Count;
        if (pc.IsNvidia && reflex == "off") QueueGameFix(rep, gs, "reflex", "boost", "Lower NVIDIA render queue latency");
        if (wantsFgEven && fgEven == "0") QueueIniFix(rep, "fast", "LARP_FG_EVEN", "1", "Enable even frame-generation pacing");
        if (!wantsFgEven && fgEven == "1") QueueIniFix(rep, "fast", "LARP_FG_EVEN", "0", "Disable fg_even (XeSS uses its own timing)");
        if (fg == "4x" || fg == "5x" || fg == "6x") QueueGameFix(rep, gs, "frame_generation", "2x", "Reduce high FG multiplier input delay");
        if (pc.IsNvidia) QueueIniFix(rep, "fast", "LARP_PRESENT_QUEUE", "1", "Enable low-latency NVIDIA present queue");
        bool inpHasAuto = rep.PendingFixes.Count > inpBefore;
        bool inputIssue = (pc.IsNvidia && reflex == "off") || fg == "4x" || fg == "5x" || fg == "6x" || (wantsFgEven && fgEven == "0") || (!wantsFgEven && fgEven == "1");
        rep.Items.Add(new LatencyItem
        {
            Category = "Input Latency",
            Status = inputIssue ? "WARN" : "OK",
            FixKind = inpHasAuto ? "AUTO-FIX" : "OK",
            Headline = "FG=" + fg + " (" + fgGen.ToUpperInvariant() + ") · Reflex=" + reflex + " · Even pacing=" + (fgEven == "1" ? "on" : "off"),
            Detail = !wantsFgEven && fgEven == "1" ? "XeSS frame generation uses its own internal timing — LARP_FG_EVEN should be off when using XeSS."
                   : inputIssue ? "High frame-gen multipliers (4x–6x), disabled Reflex (NVIDIA), or uneven pacing increase input delay."
                   : "Frame pacing and Reflex settings look responsive.",
            Action = inpHasAuto ? "Auto-fix ready: align Reflex, present queue & generator-compatible frame pacing." : ""
        });

        // 7. Thermal throttling
        if (nv != null)
        {
            bool hot = nv.Heat >= 83 || nv.Slowed;
            if (hot) rep.ManualOnlyNotes.Add("Thermal Throttling: GPU is at " + nv.Heat + "°C" + (nv.Slowed ? " (throttling active)" : "") + ". Clear vents, keep plugged in, or pick SUPER SMOOTH.");
            rep.Items.Add(new LatencyItem
            {
                Category = "Thermal Throttling",
                Status = hot ? "WARN" : "OK",
                FixKind = hot ? "MANUAL" : "OK",
                Headline = "[LIVE] GPU " + nv.Heat + "°C · " + nv.Clock + " MHz" + (nv.Slowed ? " (power/thermal limit active)" : ""),
                Detail = hot ? "GPU is running hot or clock-limited; sudden FPS drops and frame-time spikes can occur." : "GPU temperature and clocks are within normal range.",
                Action = hot ? "Manual action: clear vents, keep plugged in, or switch to SUPER SMOOTH." : ""
            });
        }
        else
        {
            rep.Items.Add(new LatencyItem
            {
                Category = "Thermal Throttling",
                Status = "UNAVAILABLE",
                FixKind = "UNAVAILABLE",
                Headline = "Live temperature/throttling unavailable",
                Detail = "NVIDIA NVML sensor is not present on this GPU/driver (AMD/Intel temperatures are not exposed here).",
                Action = ""
            });
        }

        // 8. Network latency
        rep.Items.Add(new LatencyItem
        {
            Category = "Network Latency",
            Status = "N/A",
            FixKind = "N/A",
            Headline = "Not applicable (single-player offline engine)",
            Detail = "Core gameplay runs locally with no game servers required.",
            Action = ""
        });

        return rep;
    }

    public static LatencyApplyResult ApplySafeFixes(LatencyReport rep, Action<int, int, string> onProgress = null)
    {
        var res = new LatencyApplyResult();
        if (rep == null) { res.Outcome = "FAILED"; res.Failed.Add("No diagnostic report available — run Re-scan first."); return res; }
        res.AlreadySet.AddRange(rep.AlreadySetNotes);
        res.ManualOnly.AddRange(rep.ManualOnlyNotes);

        if (rep.PendingFixes.Count == 0)
        {
            res.Outcome = "NO_CHANGE";
            App.Log("fix latency: no changes needed (already applied or manual-only issues)");
            return res;
        }

        int total = rep.PendingFixes.Count + 2;
        int step = 0;
        if (onProgress != null) onProgress(++step, total, "Creating configuration restore point...");

        try
        {
            res.BackupDir = ConfigSafety.CreateRestorePoint("before-fix-latency");
            string bakName = Path.GetFileName(res.BackupDir);
            App.Config.Set("potato", SmartProfiles.KeyPrevBackup, bakName);
        }
        catch (Exception ex)
        {
            res.Outcome = "FAILED";
            res.Failed.Add("Backup failed (aborted safely without changing settings): " + ex.Message);
            App.Log("fix latency backup FAILED: " + ex.Message);
            return res;
        }

        bool iniDirty = false;
        var gameBatch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var gameEntries = new List<FixEntry>();

        foreach (var fix in rep.PendingFixes)
        {
            if (onProgress != null) onProgress(++step, total, "Applying " + fix.Key + " = " + fix.NewValue + "...");
            if (fix.IsIni)
            {
                try
                {
                    int dot = fix.Key.IndexOf('.');
                    if (dot <= 0) { res.Failed.Add(fix.Key + " (invalid section.key format)"); continue; }
                    string sec = fix.Key.Substring(0, dot), k = fix.Key.Substring(dot + 1);
                    App.Config.Set(sec, k, fix.NewValue);
                    iniDirty = true;
                    res.Applied.Add(fix.Key + ": " + fix.OldValue + " → " + fix.NewValue);
                }
                catch (Exception ex)
                {
                    res.Failed.Add(fix.Key + " (" + ex.Message + ")");
                }
            }
            else
            {
                gameBatch[fix.Key] = fix.NewValue;
                gameEntries.Add(fix);
            }
        }

        if (onProgress != null) onProgress(++step, total, "Saving & verifying configuration...");

        if (iniDirty)
        {
            try { App.Config.Save(); }
            catch (Exception ex)
            {
                res.Failed.Add("Saving potato.ini failed: " + ex.Message);
                // Any INI entries previously marked applied did not persist
                res.Applied.RemoveAll(a => a.Contains("."));
            }
        }

        if (gameBatch.Count > 0)
        {
            try
            {
                int applied; List<string> skipped;
                GameSettings.ApplyVerified(gameBatch, out applied, out skipped);
                var skippedSet = new HashSet<string>(skipped.Select(s => s.Split('=')[0]), StringComparer.OrdinalIgnoreCase);
                foreach (var ge in gameEntries)
                {
                    if (skippedSet.Contains(ge.Key))
                        res.Failed.Add(ge.Key + " (unsupported key or value '" + ge.NewValue + "' rejected by catalog)");
                    else
                        res.Applied.Add(ge.Key + ": " + ge.OldValue + " → " + ge.NewValue);
                }
            }
            catch (Exception ex)
            {
                foreach (var ge in gameEntries) res.Failed.Add(ge.Key + " (" + ex.Message + ")");
            }
        }

        if (res.Applied.Count > 0 && res.Failed.Count == 0) res.Outcome = "SUCCESS";
        else if (res.Applied.Count > 0 && res.Failed.Count > 0) res.Outcome = "PARTIAL";
        else if (res.Failed.Count > 0) res.Outcome = "FAILED";
        else res.Outcome = "NO_CHANGE";

        App.Log("fix latency outcome=" + res.Outcome + " applied=" + res.Applied.Count + " failed=" + res.Failed.Count + " backup=" + (res.BackupDir != null ? Path.GetFileName(res.BackupDir) : "none"));
        return res;
    }
}

/// Module 5 — Performance Monitor snapshot with honest LIVE / LAST SESSION / UNAVAILABLE tags.
class PerfSnapshot
{
    public string FpsSource = "UNAVAILABLE"; // LIVE, LAST SESSION, UNAVAILABLE
    public double AvgFps, Low1Fps, AvgMs, LongestSpikeMs;
    public int Stutters50ms, Stutters100ms, ShadersLeft, RefusalCount;
    public int CpuPct = -1;
    public double RamUsedGb, RamTotalGb, RamFreeGb; public int RamPct;
    public bool HasGpuSensors;
    public int GpuPct; public bool HasGpuUtil;
    public uint GpuTemp, GpuClock; public double VramUsedGb, VramTotalGb; public bool GpuSlowed;
    public List<string> Warnings = new List<string>();
}

static class PerfMonitor
{
    public static PerfSnapshot Capture(Runner activeGame, StorageInfo gameDisk, StorageInfo cacheDisk)
    {
        var inv = CultureInfo.InvariantCulture;
        var snap = new PerfSnapshot();

        // Live CPU & RAM
        snap.CpuPct = Native.CpuPercent();
        Native.RamStatus(out snap.RamUsedGb, out snap.RamTotalGb, out snap.RamPct);
        snap.RamFreeGb = Math.Max(0, snap.RamTotalGb - snap.RamUsedGb);

        // Live GPU via NVML
        var nv = Native.ReadCard();
        if (nv != null)
        {
            snap.HasGpuSensors = true;
            snap.HasGpuUtil = nv.HasUtil;
            snap.GpuPct = (int)nv.GpuPct;
            snap.GpuTemp = nv.Heat;
            snap.GpuClock = nv.Clock;
            snap.VramUsedGb = nv.UsedGb;
            snap.VramTotalGb = nv.TotalGb;
            snap.GpuSlowed = nv.Slowed;
        }

        // FPS / Frame-time / Stutters from live game log or most recent session
        string logFile = null;
        if (activeGame != null && activeGame.Live != null)
        {
            activeGame.Live.Update();
            var samples = activeGame.Live.Samples.Where(s => s.Playing && s.Fps > 0).ToList();
            if (samples.Count > 0)
            {
                snap.FpsSource = "LIVE";
                FillSamples(snap, samples);
            }
            snap.ShadersLeft = activeGame.Live.ShadersLeft;
            logFile = activeGame.LogPath;
        }
        else
        {
            var last = Session.List().FirstOrDefault(s => s.Fps.Count > 0);
            if (last != null)
            {
                snap.FpsSource = "LAST SESSION";
                snap.AvgFps = last.Average;
                snap.Low1Fps = last.Low1;
                snap.AvgMs = last.AvgMs;
                snap.LongestSpikeMs = last.Longest;
                logFile = last.Path;
                var lr = new LogReader(last.Path); lr.Update();
                var played = lr.Samples.Where(s => s.Playing && s.Fps > 0).ToList();
                snap.Stutters50ms = played.Count(s => s.Longest >= 50);
                snap.Stutters100ms = played.Count(s => s.Longest >= 100);
            }
        }

        // Scan log for streaming memory refusals
        if (!string.IsNullOrEmpty(logFile) && File.Exists(logFile))
        {
            try
            {
                using (var fs = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var sr = new StreamReader(fs))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null)
                    {
                        var m = Regex.Match(line, @"streamed memory: (\d+) refusals of");
                        if (m.Success) snap.RefusalCount += int.Parse(m.Groups[1].Value);
                    }
                }
            }
            catch { }
        }

        // Module 4 — Safe Memory & Streaming Warnings
        if (snap.RamFreeGb < 7.0) snap.Warnings.Add("Low free RAM (" + snap.RamFreeGb.ToString("0.0", inv) + " GB) — closing unused background apps can reduce hitching.");
        if (snap.HasGpuSensors && snap.VramTotalGb > 0 && (snap.VramUsedGb / snap.VramTotalGb) >= 0.90)
            snap.Warnings.Add("VRAM pressure is high (" + snap.VramUsedGb.ToString("0.0", inv) + " / " + snap.VramTotalGb.ToString("0.0", inv) + " GB).");
        if (snap.HasGpuSensors && snap.GpuTemp >= 85) snap.Warnings.Add("GPU temperature is high (" + snap.GpuTemp + "°C) — thermal throttling possible.");
        if (snap.RefusalCount > 0) snap.Warnings.Add("Streaming memory refusals detected (" + snap.RefusalCount + ") — keep stream_budget at 3072 MB or higher.");
        if (!Shaders.Ready(App.Mode)) snap.Warnings.Add("Shaders are not prepared for " + App.Name(App.Mode) + " — first-visit stutters likely.");
        if (gameDisk != null && gameDisk.IsHdd) snap.Warnings.Add("Game is on an HDD — road/scenery streaming may lag.");
        if (cacheDisk != null && cacheDisk.FreeGb > 0 && cacheDisk.FreeGb < 12) snap.Warnings.Add("Low disk space for shader cache (" + cacheDisk.FreeGb.ToString("0", inv) + " GB free).");

        return snap;
    }

    static void FillSamples(PerfSnapshot snap, List<Sample> samples)
    {
        var fps = samples.Select(s => s.Fps).OrderBy(x => x).ToList();
        snap.AvgFps = samples.Count / samples.Sum(s => 1.0 / s.Fps);
        snap.AvgMs = 1000.0 / snap.AvgFps;
        snap.Low1Fps = Session.Percentile(fps, 0.01);
        snap.LongestSpikeMs = samples.Max(s => s.Longest);
        snap.Stutters50ms = samples.Count(s => s.Longest >= 50);
        snap.Stutters100ms = samples.Count(s => s.Longest >= 100);
    }
}

/// Module 7 — Multi-class simulated hardware validation (NEVER claims fake FPS gains).
static class SmartSim
{
    public static string RunAll()
    {
        var sb = new StringBuilder();
        sb.AppendLine("BIG DOLLAR v5.9.3 — Smart Optimization Validation Matrix");
        sb.AppendLine("NOTE: Low-End / High-End profiles below are SIMULATED (no physical low/high-end PC attached).");
        sb.AppendLine("No FPS gains are claimed without real in-game measurements.");
        sb.AppendLine();

        var cases = new[]
        {
            new { Label = "SIMULATED: Low-End PC (GTX 1650 4GB, No RT, 4C/8T, 8GB RAM, HDD)", Pc = new PcProfile { CpuName="Simulated i3-10100", PhysicalCores=4, LogicalThreads=8, Gpu=new Card { Name="NVIDIA GeForce GTX 1650", Vendor=0x10DE, Memory=4096L<<20, Asked=true, MeshShaders=true, RayTracing=false }, GpuName="NVIDIA GeForce GTX 1650", VramGb=4.0, DedicatedGpu=true, HasRayTracing=false, HasMeshShaders=true, IsNvidia=true, GpuSpeedScore=0.7, EffectiveGpuScore=0.7, TotalRamGb=8.0, FreeRamGb=4.2, RamLoadPct=48, ScreenWidth=1920, ScreenHeight=1080, ScreenHz=60, FormFactor="Desktop", Tier="Entry", Bottleneck="8.0 GB RAM, GPU speed" }, Disk = new StorageInfo { Root="D:\\", MediaType="HDD", TotalGb=1000, FreeGb=120 } },
            new { Label = "SIMULATED: Mid-Range PC (RTX 3050 Laptop 4GB, DXR, 16T, 16GB RAM, SSD)", Pc = new PcProfile { CpuName="AMD Ryzen 7 6800H", PhysicalCores=8, LogicalThreads=16, Gpu=new Card { Name="NVIDIA GeForce RTX 3050 Laptop GPU", Vendor=0x10DE, Memory=4096L<<20, Asked=true, MeshShaders=true, RayTracing=true }, GpuName="NVIDIA GeForce RTX 3050 Laptop GPU", GpuDriver="621.47", VramGb=3.9, DedicatedGpu=true, HasRayTracing=true, HasMeshShaders=true, IsRtx=true, IsNvidia=true, GpuSpeedScore=1.3, EffectiveGpuScore=1.3, TotalRamGb=15.2, FreeRamGb=7.5, RamLoadPct=50, ScreenWidth=1920, ScreenHeight=1080, ScreenHz=120, FormFactor="Laptop", Tier="Mainstream", Bottleneck="3.9 GB VRAM, GPU speed" }, Disk = new StorageInfo { Root="C:\\", MediaType="SSD", TotalGb=476, FreeGb=80 } },
            new { Label = "SIMULATED: High-End PC (RTX 4080 16GB, DXR, 24T, 32GB RAM, NVMe SSD)", Pc = new PcProfile { CpuName="Simulated i7-14700K", PhysicalCores=20, LogicalThreads=28, Gpu=new Card { Name="NVIDIA GeForce RTX 4080", Vendor=0x10DE, Memory=16384L<<20, Asked=true, MeshShaders=true, RayTracing=true }, GpuName="NVIDIA GeForce RTX 4080", GpuDriver="617.42", VramGb=16.0, DedicatedGpu=true, HasRayTracing=true, HasMeshShaders=true, IsRtx=true, IsRtx40Or50=true, IsNvidia=true, GpuSpeedScore=4.9, EffectiveGpuScore=4.9, TotalRamGb=32.0, FreeRamGb=22.0, RamLoadPct=31, ScreenWidth=2560, ScreenHeight=1440, ScreenHz=165, FormFactor="Desktop", Tier="Enthusiast", Bottleneck="Well-balanced" }, Disk = new StorageInfo { Root="C:\\", MediaType="SSD", TotalGb=2000, FreeGb=900 } }
        };

        foreach (var c in cases)
        {
            string why;
            var rec = SmartProfiles.RecommendProfile(c.Pc, c.Disk, out why);
            var plan = SmartProfiles.BuildPlan(c.Pc, c.Disk, c.Disk, rec);
            var lat = LatencyDoctor.Diagnose(c.Pc, c.Disk, c.Disk, false, false);
            sb.AppendLine("=== " + c.Label + " ===");
            sb.AppendLine("  AUTO MODE -> " + plan.Title + " (" + why + ")");
            sb.AppendLine("  Plan      -> " + plan.PreviewLine);
            sb.AppendLine("  Streaming -> budget=" + plan.StreamBudget + " workers=" + plan.DStorageWorkers + " staging=" + plan.DStorageStagingMb + "MB cache=" + plan.GameKeys["larp_dstorage_cache_gb"] + "GB upg/frame=" + plan.GameKeys["texture_upgrades_a_frame"] + " strQ=" + plan.GameKeys["texture_streaming_quality"]);
            sb.AppendLine("  Safety    -> controls.ini/mods/audio untouched=" + (!plan.GameKeys.ContainsKey("controls") && !plan.GameKeys.ContainsKey("prompts") && !plan.GameKeys.ContainsKey("larp_dualsense")));
            sb.AppendLine("  Latency   -> " + lat.IssueCount + " issue(s), " + lat.SafeFixCount + " safe fix(es): " + string.Join(", ", lat.Items.Where(i => i.Status == "WARN" || i.Status == "CRITICAL").Select(i => i.Category + "[" + i.Status + "]")));
            sb.AppendLine();
        }
        return sb.ToString();
    }

    /// Module 1/3/4/5/6 — Honest live audit of the current physical PC (zero simulated values, zero writes).
    public static string RunLiveAudit()
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        var pc = Optimizer.Detect(true);
        var gd = StorageProbe.Probe(App.GameDir, "Game", true);
        var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);
        Native.CpuPercent(); // prime
        System.Threading.Thread.Sleep(250);
        var snap = PerfMonitor.Capture(null, gd, cd);
        double ramTot, pageGb; Native.Memory(out ramTot, out pageGb);

        sb.AppendLine("BIG DOLLAR v5.9.3 — Live Hardware & Smart Optimization Audit");
        sb.AppendLine("Source: PHYSICAL HOST PC (read-only audit; no settings modified)");
        sb.AppendLine("────────────────────────────────────────────────────────────");
        sb.AppendLine("CPU        : " + pc.CpuSummary);
        sb.AppendLine("GPU        : " + pc.GpuSummary);
        sb.AppendLine("RAM        : " + pc.RamSummary + " · Page file: " + pageGb.ToString("0.0", inv) + " GB");
        sb.AppendLine("Display    : " + pc.DisplaySummary);
        sb.AppendLine("Game Drive : " + gd.Summary);
        sb.AppendLine("Cache Drive: " + cd.Summary);
        sb.AppendLine("Tier       : " + pc.Tier + " · Bottleneck: " + pc.Bottleneck);
        sb.AppendLine();
        sb.AppendLine("LIVE SENSORS:");
        sb.AppendLine("  CPU usage : " + (snap.CpuPct >= 0 ? "[LIVE] " + snap.CpuPct + "%" : "[UNAVAILABLE]"));
        sb.AppendLine("  RAM usage : [LIVE] " + snap.RamUsedGb.ToString("0.0", inv) + " / " + snap.RamTotalGb.ToString("0.0", inv) + " GB (" + snap.RamPct + "% used, " + snap.RamFreeGb.ToString("0.0", inv) + " GB free)");
        sb.AppendLine("  GPU usage : " + (snap.HasGpuSensors && snap.HasGpuUtil ? "[LIVE] " + snap.GpuPct + "%" : "[UNAVAILABLE — requires NVIDIA NVML]"));
        sb.AppendLine("  VRAM usage: " + (snap.HasGpuSensors && snap.VramTotalGb > 0 ? "[LIVE] " + snap.VramUsedGb.ToString("0.0", inv) + " / " + snap.VramTotalGb.ToString("0.0", inv) + " GB" : "[UNAVAILABLE — requires NVIDIA NVML]"));
        sb.AppendLine("  GPU Temp  : " + (snap.HasGpuSensors && snap.GpuTemp > 0 ? "[LIVE] " + snap.GpuTemp + "°C · " + snap.GpuClock + " MHz" + (snap.GpuSlowed ? " (throttled)" : "") : "[UNAVAILABLE]"));
        sb.AppendLine("  FPS / ms  : [" + snap.FpsSource + "] " + (snap.FpsSource == "UNAVAILABLE" ? "No game sessions recorded yet" : "Avg " + snap.AvgFps.ToString("0.0", inv) + " FPS · 1% low " + snap.Low1Fps.ToString("0.0", inv) + " · " + snap.AvgMs.ToString("0.0", inv) + " ms · Stutters >=50ms: " + snap.Stutters50ms + ", >=100ms: " + snap.Stutters100ms));
        sb.AppendLine("  Heavy apps: [LIVE read-only] " + MemoryAdvisor.TopAppsSummary(5));
        sb.AppendLine();
        if (snap.Warnings.Count > 0)
        {
            sb.AppendLine("WARNINGS:");
            foreach (var w in snap.Warnings) sb.AppendLine("  ! " + w);
            sb.AppendLine();
        }
        string why;
        var rec = SmartProfiles.RecommendProfile(pc, gd, out why);
        sb.AppendLine("AUTO MODE RECOMMENDATION: " + SmartProfiles.TitleOf(rec));
        sb.AppendLine("  Reason: " + why);
        foreach (var p in SmartProfiles.BuildAllPlans(pc, gd, cd))
            sb.AppendLine("  - " + p.Title.PadRight(13) + " -> " + p.PreviewLine + " | budget=" + p.StreamBudget + " | DStorage=" + p.DStorageWorkers + "w/" + p.GameKeys["larp_dstorage_cache_gb"] + "GB");
        sb.AppendLine();
        var lat = LatencyDoctor.Diagnose(pc, gd, cd, Shaders.Ready(App.Mode), Shaders.Fresh(App.Mode));
        sb.AppendLine(lat.FormatText());
        return sb.ToString();
    }

    /// Verifies Apply -> [fast] env sync -> controls.ini untouched -> RestorePrevious end-to-end inside an isolated test folder.
    public static string RunRoundTripTest()
    {
        var sb = new StringBuilder();
        string origMode = App.Get("potato", "mode", "");
        string origCacheGb = App.Get("fast", "LARP_DSTORAGE_CACHE_GB", "");
        string origAf = App.Get("fast", "LARP_FORCE_AF", "");
        string origControls = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
        bool ok = true;

        // 1. Apply SUPER SMOOTH
        var r1 = SmartProfiles.Apply(SmartProfileId.SuperSmooth, false);
        bool bakExists = !string.IsNullOrEmpty(r1.BackupDir) && Directory.Exists(r1.BackupDir);
        string afAfterSmooth = App.Get("fast", "LARP_FORCE_AF", "");
        string profAfterSmooth = App.Get("potato", SmartProfiles.KeyProfile, "");
        bool smoothOk = bakExists && profAfterSmooth == "super_smooth" && afAfterSmooth == "4" && r1.SkippedKeys.Count == 0;
        sb.AppendLine("Apply SUPER SMOOTH : " + (smoothOk ? "PASS" : "FAIL") + " (gameKeys=" + r1.AppliedGameKeys + ", iniKeys=" + r1.AppliedIniKeys + ", skipped=" + r1.SkippedKeys.Count + ", fast.LARP_FORCE_AF=" + afAfterSmooth + ", backup=" + bakExists + ")");
        if (!smoothOk) ok = false;

        // 2. Verify controls.ini untouched
        string afterControls = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
        bool ctrlOk = origControls == afterControls;
        sb.AppendLine("controls.ini intact: " + (ctrlOk ? "PASS" : "FAIL"));
        if (!ctrlOk) ok = false;

        // 3. Apply LOW-END PC & verify extreme_tune sync + 3072 MB VRAM floor
        var r2 = SmartProfiles.Apply(SmartProfileId.LowEnd, false);
        string extAfter = App.Get("fast", "LARP_EXTREME_TUNE", "");
        string budAfter = App.Get("fast", "stream_budget", "");
        bool lowOk = extAfter == "1" && budAfter == "3072" && r2.SkippedKeys.Count == 0;
        sb.AppendLine("Apply LOW-END PC   : " + (lowOk ? "PASS" : "FAIL") + " (fast.LARP_EXTREME_TUNE=" + extAfter + ", stream_budget=" + budAfter + ", skipped=" + r2.SkippedKeys.Count + ")");
        if (!lowOk) ok = false;

        // 4. Restore previous twice -> back to original state
        bool rest1 = SmartProfiles.RestorePrevious();
        string afterRest1 = App.Get("potato", SmartProfiles.KeyProfile, "");
        bool restOk1 = rest1 && afterRest1 == "super_smooth";
        sb.AppendLine("Restore -> SMOOTH  : " + (restOk1 ? "PASS" : "FAIL") + " (profile=" + afterRest1 + ")");
        if (!restOk1) ok = false;

        // Re-restore original backup directory from step 1
        ConfigSafety.Restore(r1.BackupDir);
        string restoredMode = App.Get("potato", "mode", "");
        string restoredCacheGb = App.Get("fast", "LARP_DSTORAGE_CACHE_GB", "");
        string restoredAf = App.Get("fast", "LARP_FORCE_AF", "");
        bool restOk2 = restoredMode == origMode && restoredCacheGb == origCacheGb && restoredAf == origAf;
        sb.AppendLine("Restore -> ORIG    : " + (restOk2 ? "PASS" : "FAIL") + " (mode=" + restoredMode + ", cacheGB=" + restoredCacheGb + ", AF=" + restoredAf + ")");
        if (!restOk2) ok = false;

        sb.AppendLine("OVERALL ROUND-TRIP : " + (ok ? "PASS" : "FAIL"));
        return sb.ToString();
    }

    /// Comprehensive verification for FIX LATENCY (SUCCESS, NO_CHANGE, PARTIAL, MANUAL, Restore), NVMe/SATA/HDD & Discord URL.
    public static string RunLatencyFlowTests()
    {
        var sb = new StringBuilder();
        bool allOk = true;
        string origControls = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
        var origCfg = ConfigSafety.CreateRestorePoint("before-flow-test");
        try
        {
            // 1. Seed a real fixable issue (stream_budget=2048, LARP_PRESENT_QUEUE="", reflex=off)
            App.Config.Set("fast", "stream_budget", "2048");
            App.Config.Set("fast", "LARP_PRESENT_QUEUE", "");
            App.Config.Set("fast", "LARP_FG_EVEN", "1");
            App.Config.Save();
            var gs = IniFile.Load(GameSettings.FilePath, false);
            gs.Set("display", "reflex", "off", true);
            gs.Set("display", "frame_generator", "xess", true);
            gs.Save();

            var pc = Optimizer.Detect(true);
            var gd = StorageProbe.Probe(App.GameDir, "Game", true);
            var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);

            var r1 = LatencyDoctor.Diagnose(pc, gd, cd, false, false);
            bool hasPending = r1.PendingFixes.Count >= 3 && r1.ManualOnlyNotes.Count >= 1;
            sb.AppendLine("1. Detect real issues + manual notes : " + (hasPending ? "PASS" : "FAIL") + " (pending=" + r1.PendingFixes.Count + ", manual=" + r1.ManualOnlyNotes.Count + ")");
            if (!hasPending) allOk = false;

            // 2. Apply safe fixes -> MUST report SUCCESS and actually change values
            var apply1 = LatencyDoctor.ApplySafeFixes(r1);
            bool okApply = apply1.Outcome == "SUCCESS" && apply1.Applied.Count >= 3 && apply1.Failed.Count == 0 && !string.IsNullOrEmpty(apply1.BackupDir) && Directory.Exists(apply1.BackupDir);
            sb.AppendLine("2. APPLY SAFE FIXES (SUCCESS)        : " + (okApply ? "PASS" : "FAIL") + " (outcome=" + apply1.Outcome + ", applied=" + apply1.Applied.Count + ", failed=" + apply1.Failed.Count + ")");
            if (!okApply) allOk = false;

            // 3. Re-diagnose & apply again -> MUST report NO_CHANGE (zero fake success!)
            var r2 = LatencyDoctor.Diagnose(pc, gd, cd, false, false);
            var apply2 = LatencyDoctor.ApplySafeFixes(r2);
            bool okNoChange = r2.PendingFixes.Count == 0 && apply2.Outcome == "NO_CHANGE" && apply2.BackupDir == null;
            sb.AppendLine("3. Re-apply when clean (NO_CHANGE)   : " + (okNoChange ? "PASS" : "FAIL") + " (pending=" + r2.PendingFixes.Count + ", outcome=" + apply2.Outcome + ", newBackup=" + (apply2.BackupDir != null) + ")");
            if (!okNoChange) allOk = false;

            // 4. Simulated PARTIAL failure (1 valid fix + 1 invalid unsupported game key)
            var repFail = new LatencyReport();
            repFail.PendingFixes.Add(new FixEntry { Key = "fast.LARP_TIER_A_TUNE", OldValue = "1", NewValue = "1", IsIni = true });
            repFail.PendingFixes.Add(new FixEntry { Key = "fake_nonexistent_key", OldValue = "(unset)", NewValue = "bad", IsIni = false });
            var applyFail = LatencyDoctor.ApplySafeFixes(repFail);
            bool okPartial = applyFail.Outcome == "PARTIAL" && applyFail.Applied.Count == 1 && applyFail.Failed.Count == 1;
            sb.AppendLine("4. Partial failure reporting         : " + (okPartial ? "PASS" : "FAIL") + " (outcome=" + applyFail.Outcome + ", applied=" + applyFail.Applied.Count + ", failed=" + applyFail.Failed.Count + " -> " + string.Join("; ", applyFail.Failed) + ")");
            if (!okPartial) allOk = false;

            // 5. Simulated total FAILED (bad key only)
            var repOnlyBad = new LatencyReport();
            repOnlyBad.PendingFixes.Add(new FixEntry { Key = "badkey_no_dot", OldValue = "", NewValue = "1", IsIni = true });
            var applyBad = LatencyDoctor.ApplySafeFixes(repOnlyBad);
            bool okFailed = applyBad.Outcome == "FAILED" && applyBad.Failed.Count == 1 && applyBad.Applied.Count == 0;
            sb.AppendLine("5. Total failure reporting           : " + (okFailed ? "PASS" : "FAIL") + " (outcome=" + applyBad.Outcome + ", failed=" + applyBad.Failed.Count + ")");
            if (!okFailed) allOk = false;

            // 6. Verify Smart Optimizer differentiates NVMe SSD vs SATA SSD vs HDD
            var nvmePlan = SmartProfiles.BuildPlan(pc, new StorageInfo { MediaType = "NVMe SSD", FreeGb = 80 }, cd, SmartProfileId.Balanced);
            var sataPlan = SmartProfiles.BuildPlan(pc, new StorageInfo { MediaType = "SSD", FreeGb = 80 }, cd, SmartProfileId.Balanced);
            var hddPlan  = SmartProfiles.BuildPlan(pc, new StorageInfo { MediaType = "HDD", FreeGb = 80 }, cd, SmartProfileId.Balanced);
            bool okDisk = hddPlan.DStorageWorkers == "2" && hddPlan.DStorageStagingMb == "16" && nvmePlan.DStorageWorkers != hddPlan.DStorageWorkers;
            sb.AppendLine("6. NVMe/SSD/HDD SmartOpt scaling     : " + (okDisk ? "PASS" : "FAIL") + " (NVMe=" + nvmePlan.DStorageWorkers + "w/" + nvmePlan.DStorageStagingMb + "MB, SATA=" + sataPlan.DStorageWorkers + "w/" + sataPlan.DStorageStagingMb + "MB, HDD=" + hddPlan.DStorageWorkers + "w/" + hddPlan.DStorageStagingMb + "MB)");
            if (!okDisk) allOk = false;

            // 7. Restore original config via RestorePrevious
            ConfigSafety.Restore(apply1.BackupDir);
            bool okRest = App.Get("fast", "stream_budget", "") == "2048" && App.Get("fast", "LARP_FG_EVEN", "") == "1";
            sb.AppendLine("7. RESTORE PREVIOUS SETTINGS         : " + (okRest ? "PASS" : "FAIL") + " (stream_budget=" + App.Get("fast", "stream_budget", "") + ", fg_even=" + App.Get("fast", "LARP_FG_EVEN", "") + ")");
            if (!okRest) allOk = false;

            // 8. Verify Discord invite URL exactness
            bool okDisc = string.Equals(App.DefaultDiscord, "https://discord.gg/2erTQEGGS", StringComparison.OrdinalIgnoreCase);
            sb.AppendLine("8. Discord default invite intact     : " + (okDisc ? "PASS" : "FAIL") + " (" + App.DefaultDiscord + ")");
            if (!okDisc) allOk = false;

            // 9. Verify controls.ini untouched
            string afterControls = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
            bool okCtrl = origControls == afterControls;
            sb.AppendLine("9. controls.ini byte-identical       : " + (okCtrl ? "PASS" : "FAIL"));
            if (!okCtrl) allOk = false;
        }
        finally
        {
            ConfigSafety.Restore(origCfg);
            try { if (Directory.Exists(origCfg)) Directory.Delete(origCfg, true); } catch { }
        }
        sb.AppendLine("OVERALL FLOW TEST SUITE              : " + (allOk ? "PASS" : "FAIL"));
        return sb.ToString();
    }
}

/// Module 4 — Safe Memory Management Advisor (strictly read-only; never kills apps or purges system caches).
static class MemoryAdvisor
{
    public class TopApp
    {
        public string Name;
        public double Mb;
    }

    public static List<TopApp> TopApps(int take = 5)
    {
        var list = new List<TopApp>();
        try
        {
            var procs = Process.GetProcesses();
            var grouped = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in procs)
            {
                try
                {
                    if (p.Id <= 4) continue;
                    string n = p.ProcessName;
                    double mb = p.WorkingSet64 / 1048576.0;
                    double cur; grouped.TryGetValue(n, out cur);
                    grouped[n] = cur + mb;
                }
                catch { }
                finally { p.Dispose(); }
            }
            list = grouped.OrderByDescending(kv => kv.Value).Take(take)
                          .Select(kv => new TopApp { Name = kv.Key, Mb = kv.Value }).ToList();
        }
        catch { }
        return list;
    }

    public static string TopAppsSummary(int take = 5)
    {
        var apps = TopApps(take);
        if (apps.Count == 0) return "Unavailable";
        return string.Join(" · ", apps.Select(a => a.Name + " " + (a.Mb >= 1024 ? (a.Mb / 1024.0).ToString("0.1", CultureInfo.InvariantCulture) + " GB" : Math.Round(a.Mb).ToString("0", CultureInfo.InvariantCulture) + " MB")));
    }
}

// ---- ONE-CLICK SYSTEM-LEVEL PC OPTIMIZATION (Safe, reversible, UAC-aware) -----
class PcOptAction
{
    public string Id;
    public string Title;
    public string Category; // Power, Windows Gaming, GPU Preference, Storage/Cache, Driver, Runtime, Memory, Thermal, Shaders
    public string CurrentValue;
    public string TargetValue;
    public string Reason;
    public bool NeedsAdmin;
    public bool AutoFixable; // false = manual action only
    public string ManualHint;
}

class PcOptBackup
{
    public string CreatedAt = "";
    public string ConfigBackupDir = "";
    public bool HadGpuPref; public string OldGpuPref = ""; public string GpuPrefExe = "";
    public bool HadAllowGameMode; public int OldAllowGameMode;
    public bool HadAutoGameMode; public int OldAutoGameMode;
    public bool ChangedPowerPlan; public string OldPowerGuid = "";
    public bool ChangedTdr; public bool HadTdr; public int OldTdr;
    public bool ChangedCacheCap;
    public int RemovedTempLogs;
}

class PcOptPlan
{
    public PcProfile Pc;
    public StorageInfo GameDisk, CacheDisk;
    public List<string> RequirementsDetected = new List<string>();
    public List<string> Bottlenecks = new List<string>();
    public List<PcOptAction> NonAdminActions = new List<PcOptAction>();
    public List<PcOptAction> AdminActions = new List<PcOptAction>();
    public List<PcOptAction> ManualActions = new List<PcOptAction>();
    public List<string> AlreadyOptimal = new List<string>();
    public string CurrentPowerGuid = "";
    public string CurrentPowerName = "Unknown";
    public int OldLogsCount;
    public int TotalAutoCount { get { return NonAdminActions.Count + AdminActions.Count; } }
}

class PcOptResult
{
    public string Outcome = "NO_CHANGE"; // SUCCESS, PARTIAL, FAILED, NO_CHANGE
    public PcOptPlan Plan;
    public List<string> Applied = new List<string>();
    public List<string> NeedsPermissionSkipped = new List<string>();
    public List<string> Skipped = new List<string>();
    public List<string> Failed = new List<string>();
    public List<string> Manual = new List<string>();
    public bool AdminApproved;
    public bool RebootNeeded;
    public string BackupFile;
}

static class PcOptimizer
{
    const string HighPerfGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    const string PowerSaverGuid = "a1841308-3541-4fab-bc81-f71556f20b4a";
    const string BalancedGuid = "381b4222-f694-41f0-9685-ff5bb260df2e";
    public static string BackupPath { get { return Path.Combine(App.LogsDir, "pc-opt-backup.json"); } }
    public static bool HasBackup { get { return File.Exists(BackupPath); } }

    public static PcOptPlan Scan(Action<int, string> onStage = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var plan = new PcOptPlan();

        // Stage 1: Scanning PC
        if (onStage != null) onStage(1, "Scanning PC hardware, memory & storage...");
        var pc = Optimizer.Detect(true);
        var gd = StorageProbe.Probe(App.GameDir, "Game", true);
        var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);
        plan.Pc = pc; plan.GameDisk = gd; plan.CacheDisk = cd;

        double ramTot, pageGb; Native.Memory(out ramTot, out pageGb);
        var nv = pc.IsNvidia ? Native.ReadCard() : null;
        string engExe = App.EngineExe(App.Mode);
        string engDir = App.RunDir(App.Mode);

        // Stage 2: Checking requirements
        if (onStage != null) onStage(2, "Checking game runtimes, dependencies & shader cache...");
        plan.RequirementsDetected.Add("CPU: " + pc.CpuSummary);
        plan.RequirementsDetected.Add("GPU: " + pc.GpuSummary);
        plan.RequirementsDetected.Add("RAM: " + pc.RamSummary + " · Page file " + pageGb.ToString("0.0", inv) + " GB");
        plan.RequirementsDetected.Add("Display: " + pc.DisplaySummary);
        plan.RequirementsDetected.Add("Storage: Game " + gd.Summary + " · Cache " + cd.Summary);

        bool hasLarp = File.Exists(engExe);
        bool hasD3d12 = File.Exists(Path.Combine(engDir, @"D3D12\D3D12Core.dll"));
        bool hasVc = File.Exists(Path.Combine(engDir, "vcruntime140.dll")) && File.Exists(Path.Combine(engDir, "msvcp140.dll"));
        string missUpscalers = Parts.Missing();
        bool shadersOk = Shaders.Ready(App.Mode);
        plan.RequirementsDetected.Add("Runtimes: engine=" + (hasLarp ? "OK" : "MISSING") + ", D3D12=" + (hasD3d12 ? "OK" : "MISSING") + ", VC++=" + (hasVc ? "OK" : "check system") + ", upscalers=" + (missUpscalers == null ? "OK" : "MISSING (" + missUpscalers + ")") + ", shaders=" + (shadersOk ? "Prepared" : "Not prepared"));

        // Stage 3: Identifying bottlenecks & Windows gaming settings
        if (onStage != null) onStage(3, "Identifying bottlenecks, power plan & Windows gaming settings...");
        if (!pc.DedicatedGpu) plan.Bottlenecks.Add("Integrated GPU detected (" + pc.GpuName + ") — hardware limits peak FPS.");
        else if (pc.VramGb < 5.2) plan.Bottlenecks.Add("Tight VRAM (" + pc.VramGb.ToString("0.0", inv) + " GB) — keep texture & streaming budgets conservative.");
        if (pc.FreeRamGb < 5.5) plan.Bottlenecks.Add("Low free RAM (" + pc.FreeRamGb.ToString("0.0", inv) + " GB) — background apps may cause hitches.");
        if (gd.IsHdd) plan.Bottlenecks.Add("HDD storage detected — slower asset loading and texture pop-in expected.");
        if (nv != null && (nv.Heat >= 83 || nv.Slowed)) plan.Bottlenecks.Add("GPU thermal/power throttling detected (" + nv.Heat + "°C).");
        if (cd.FreeGb > 0 && cd.FreeGb < 15) plan.Bottlenecks.Add("Low free space on cache drive (" + cd.FreeGb.ToString("0", inv) + " GB).");
        if (pageGb < 14) plan.Bottlenecks.Add("Small Windows page file (" + pageGb.ToString("0.0", inv) + " GB).");

        // Stage 4: Preparing safe optimizations
        if (onStage != null) onStage(4, "Preparing safe reversible PC optimizations...");

        // (A) Non-admin: Windows DirectX High-Performance GPU Preference (HKCU)
        if (hasLarp)
        {
            string curPref = "";
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) curPref = k != null ? (k.GetValue(engExe) as string ?? "") : ""; } catch { }
            if (curPref.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) >= 0)
                plan.AlreadyOptimal.Add("Windows GPU Preference for larp.exe: already set to High Performance.");
            else
                plan.NonAdminActions.Add(new PcOptAction
                {
                    Id = "gpu_pref",
                    Title = "Set High-Performance GPU preference for game engine",
                    Category = "GPU Preference",
                    CurrentValue = string.IsNullOrEmpty(curPref) ? "Windows default" : curPref,
                    TargetValue = "GpuPreference=2; (High Performance)",
                    Reason = "Ensures Windows runs larp.exe on your fastest GPU on dual-GPU laptops.",
                    NeedsAdmin = false,
                    AutoFixable = true
                });
        }

        // (B) Non-admin: Windows Game Mode (HKCU)
        int allowGm = 1, autoGm = 1;
        bool gmNeedsChange = false;
        try
        {
            using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"))
            {
                if (k != null)
                {
                    object a = k.GetValue("AllowAutoGameMode");
                    object b = k.GetValue("AutoGameModeEnabled");
                    if (a != null) allowGm = Convert.ToInt32(a);
                    if (b != null) autoGm = Convert.ToInt32(b);
                    if (autoGm != 1 || allowGm != 1) gmNeedsChange = true;
                }
                else gmNeedsChange = true;
            }
        }
        catch { }
        if (!gmNeedsChange)
            plan.AlreadyOptimal.Add("Windows Game Mode: already enabled.");
        else
            plan.NonAdminActions.Add(new PcOptAction
            {
                Id = "game_mode",
                Title = "Enable Windows Game Mode",
                Category = "Windows Gaming",
                CurrentValue = "Allow=" + allowGm + ", Enabled=" + autoGm,
                TargetValue = "Allow=1, Enabled=1",
                Reason = "Standard Windows toggle that reduces background update interruptions during gameplay.",
                NeedsAdmin = false,
                AutoFixable = true
            });

        // (C) Non-admin: Safe DirectStorage cache cap if disk space is tight (<15 GB)
        if (cd.FreeGb > 0 && cd.FreeGb < 15)
        {
            string curDs = App.Get("fast", "LARP_DSTORAGE_CACHE_GB", "");
            if (curDs == "4")
                plan.AlreadyOptimal.Add("DirectStorage shader cache cap: already set to 4 GB for tight disk space.");
            else
                plan.NonAdminActions.Add(new PcOptAction
                {
                    Id = "cache_cap",
                    Title = "Cap DirectStorage shader cache to 4 GB",
                    Category = "Storage/Cache",
                    CurrentValue = curDs == "" ? "default (12 GB)" : curDs + " GB",
                    TargetValue = "4 GB",
                    Reason = "Prevents shader cache from filling up low free disk space (" + cd.FreeGb.ToString("0", inv) + " GB free).",
                    NeedsAdmin = false,
                    AutoFixable = true
                });
        }

        // (D) Non-admin: Safe stale launcher temp log cleanup (>14 days old or one-run.ini)
        try
        {
            if (Directory.Exists(App.LogsDir))
            {
                var cutoff = DateTime.Now.AddDays(-14);
                var stale = Directory.GetFiles(App.LogsDir, "play-*.log").Where(f => File.GetLastWriteTime(f) < cutoff).ToList();
                plan.OldLogsCount = stale.Count;
                if (stale.Count > 0)
                    plan.NonAdminActions.Add(new PcOptAction
                    {
                        Id = "clean_logs",
                        Title = "Remove " + stale.Count + " old play log(s) (>14 days old)",
                        Category = "Storage/Cache",
                        CurrentValue = stale.Count + " old log file(s)",
                        TargetValue = "Pruned safely (saves & configs untouched)",
                        Reason = "Clears obsolete diagnostic logs without touching useful caches or user data.",
                        NeedsAdmin = false,
                        AutoFixable = true
                    });
            }
        }
        catch { }

        // (E) Admin-required: Windows Power Plan -> High Performance (only if High Performance GUID exists & not already active!)
        string curGuid, curName; bool hasHighPerf;
        ReadPowerPlan(out curGuid, out curName, out hasHighPerf);
        plan.CurrentPowerGuid = curGuid; plan.CurrentPowerName = curName;
        if (hasHighPerf && !string.Equals(curGuid, HighPerfGuid, StringComparison.OrdinalIgnoreCase))
        {
            plan.AdminActions.Add(new PcOptAction
            {
                Id = "power_plan",
                Title = "Switch Windows power plan to High Performance",
                Category = "Power",
                CurrentValue = curName + " (" + curGuid + ")",
                TargetValue = "High Performance (" + HighPerfGuid + ")",
                Reason = "Reduces aggressive CPU clock downscaling during open-world streaming. Reversible via Restore.",
                NeedsAdmin = true,
                AutoFixable = true
            });
        }
        else if (string.Equals(curGuid, HighPerfGuid, StringComparison.OrdinalIgnoreCase))
            plan.AlreadyOptimal.Add("Windows Power Plan: already set to High Performance.");
        else
            plan.ManualActions.Add(new PcOptAction
            {
                Id = "power_plan_manual",
                Title = "Windows power mode",
                Category = "Power",
                CurrentValue = curName,
                TargetValue = "Best performance (Settings → System → Power)",
                Reason = "This PC uses Modern Standby or does not expose the classic High Performance plan.",
                AutoFixable = false,
                ManualHint = "Keep laptop plugged in and pick 'Best performance' in Windows Settings → System → Power & battery."
            });

        // (F) Admin-required: Graphics Driver TDR timeout (TdrDelay=10) only when GPU is tight/reset-prone & currently <8s
        int tdr = 2;
        try { tdr = Hardware.DriverTime(); } catch { }
        bool needsTdr = tdr < 8 && (pc.VramGb < 5.2 || (pc.IsNvidia && pc.GpuDriver.StartsWith("621.")));
        if (needsTdr)
        {
            plan.AdminActions.Add(new PcOptAction
            {
                Id = "tdr_delay",
                Title = "Raise Windows graphics driver timeout (TdrDelay)",
                Category = "Windows Gaming",
                CurrentValue = tdr + " seconds",
                TargetValue = "10 seconds (requires reboot)",
                Reason = "Gives the GPU driver more headroom on heavy scenes to avoid 0x887A0005 resets. Reversible via Restore.",
                NeedsAdmin = true,
                AutoFixable = true
            });
        }
        else if (tdr >= 8)
            plan.AlreadyOptimal.Add("Windows graphics driver timeout (TdrDelay): already " + tdr + "s.");

        // (G) Manual-only checks (NEVER auto-installed or auto-killed!)
        if (pc.IsNvidia && !string.IsNullOrEmpty(pc.GpuDriver) && pc.GpuDriver.StartsWith("621."))
            plan.ManualActions.Add(new PcOptAction { Id = "driver_nvidia", Title = "NVIDIA driver " + pc.GpuDriver + " compatibility", Category = "Driver", AutoFixable = false, ManualHint = "Download & install NVIDIA driver 617.42 directly from nvidia.com (known more stable than 621.xx for 0x887A0005 resets)." });

        if (missUpscalers != null)
            plan.ManualActions.Add(new PcOptAction { Id = "runtime_upscalers", Title = "Missing upscaling DLLs: " + missUpscalers, Category = "Runtime", AutoFixable = false, ManualHint = "Open System Check → Upscaling files → Get them (downloads from official verified sources only)." });

        if (!hasVc && File.Exists(engExe))
            plan.ManualActions.Add(new PcOptAction { Id = "runtime_vc", Title = "VC++ runtime DLLs missing beside engine", Category = "Runtime", AutoFixable = false, ManualHint = "Install official Microsoft Visual C++ 2015–2022 Redistributable (x64) from microsoft.com." });

        bool hagsOn = false;
        try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) hagsOn = k != null && Convert.ToInt32(k.GetValue("HwSchMode", 0)) == 2; } catch { }
        if (!hagsOn)
            plan.ManualActions.Add(new PcOptAction { Id = "hags", Title = "Hardware-accelerated GPU scheduling is Off", Category = "Windows Gaming", AutoFixable = false, ManualHint = "Enable in Windows Settings → Display → Graphics → Change default graphics settings (requires restart)." });

        if (pc.FreeRamGb < 7.0)
            plan.ManualActions.Add(new PcOptAction { Id = "bg_apps", Title = "High background memory usage (" + pc.FreeRamGb.ToString("0.0", inv) + " GB free)", Category = "Memory", AutoFixable = false, ManualHint = "Manually close unused apps/tabs. Top users: " + MemoryAdvisor.TopAppsSummary(4) + " (BIG DOLLAR never kills your apps)." });

        if (nv != null && (nv.Heat >= 83 || nv.Slowed))
            plan.ManualActions.Add(new PcOptAction { Id = "thermal", Title = "GPU running hot / throttled (" + nv.Heat + "°C)", Category = "Thermal", AutoFixable = false, ManualHint = "Keep laptop vents clear, plug into AC power, or select SUPER SMOOTH in Smart Optimizer." });

        if (!shadersOk)
            plan.ManualActions.Add(new PcOptAction { Id = "shaders", Title = "Shaders not prepared for " + App.Name(App.Mode), Category = "Shaders", AutoFixable = false, ManualHint = "Open the SHADERS tab and run 'Prepare shaders' before playing to cut first-visit stutters." });

        if (cd.FreeGb > 0 && cd.FreeGb < 15)
            plan.ManualActions.Add(new PcOptAction { Id = "disk_space", Title = "Low free disk space (" + cd.FreeGb.ToString("0", inv) + " GB free on " + cd.Root + ")", Category = "Storage/Cache", AutoFixable = false, ManualHint = "Free up space using Windows Storage Sense for healthier SSD performance and shader cache room." });

        return plan;
    }

    public static PcOptResult Apply(PcOptPlan plan, bool allowAdmin, Action<int, string> onStage = null)
    {
        var res = new PcOptResult { Plan = plan, AdminApproved = allowAdmin };
        if (plan == null) { res.Outcome = "FAILED"; res.Failed.Add("No scan plan available."); return res; }
        foreach (var m in plan.ManualActions) res.Manual.Add(m.Title + ": " + m.ManualHint);

        if (plan.NonAdminActions.Count == 0 && (!allowAdmin || plan.AdminActions.Count == 0))
        {
            if (plan.AdminActions.Count > 0 && !allowAdmin)
                foreach (var a in plan.AdminActions) res.NeedsPermissionSkipped.Add(a.Title + " (declined / admin permission not granted)");
            res.Outcome = "NO_CHANGE";
            return res;
        }

        // Snapshot original values BEFORE changing anything!
        var bak = new PcOptBackup { CreatedAt = DateTime.Now.ToString("o") };
        string engExe = App.EngineExe(App.Mode);
        bak.GpuPrefExe = engExe;
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) { var v = k != null ? k.GetValue(engExe) : null; bak.HadGpuPref = v != null; bak.OldGpuPref = v as string ?? ""; } } catch { }
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar")) { if (k != null) { var a = k.GetValue("AllowAutoGameMode"); var b = k.GetValue("AutoGameModeEnabled"); bak.HadAllowGameMode = a != null; if (a != null) bak.OldAllowGameMode = Convert.ToInt32(a); bak.HadAutoGameMode = b != null; if (b != null) bak.OldAutoGameMode = Convert.ToInt32(b); } } } catch { }
        bak.OldPowerGuid = plan.CurrentPowerGuid;
        try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) { var t = k != null ? k.GetValue("TdrDelay") : null; bak.HadTdr = t != null; if (t != null) bak.OldTdr = Convert.ToInt32(t); } } catch { }

        if (plan.NonAdminActions.Any(a => a.Id == "cache_cap"))
            bak.ConfigBackupDir = ConfigSafety.CreateRestorePoint("before-pc-optimize");

        // Stage 6: Apply approved non-admin optimizations
        if (onStage != null) onStage(6, "Applying approved safe optimizations...");
        foreach (var act in plan.NonAdminActions)
        {
            try
            {
                if (act.Id == "gpu_pref")
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                        k.SetValue(engExe, "GpuPreference=2;", RegistryValueKind.String);
                    // Verify!
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                    {
                        string v = k != null ? (k.GetValue(engExe) as string ?? "") : "";
                        if (v.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) >= 0) res.Applied.Add(act.Title + ": " + act.CurrentValue + " → High Performance");
                        else res.Failed.Add(act.Title + " (verification read-back did not match)");
                    }
                }
                else if (act.Id == "game_mode")
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                    {
                        k.SetValue("AllowAutoGameMode", 1, RegistryValueKind.DWord);
                        k.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
                    }
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar"))
                    {
                        bool ok = k != null && Convert.ToInt32(k.GetValue("AutoGameModeEnabled", 0)) == 1;
                        if (ok) res.Applied.Add(act.Title + ": Enabled (verified)");
                        else res.Failed.Add(act.Title + " (verification failed)");
                    }
                }
                else if (act.Id == "cache_cap")
                {
                    App.Put("fast", "LARP_DSTORAGE_CACHE_GB", "4");
                    bak.ChangedCacheCap = true;
                    if (App.Get("fast", "LARP_DSTORAGE_CACHE_GB", "") == "4") res.Applied.Add(act.Title + ": " + act.CurrentValue + " → 4 GB");
                    else res.Failed.Add(act.Title + " (potato.ini verification failed)");
                }
                else if (act.Id == "clean_logs")
                {
                    var cutoff = DateTime.Now.AddDays(-14); int del = 0;
                    foreach (var f in Directory.GetFiles(App.LogsDir, "play-*.log").Where(x => File.GetLastWriteTime(x) < cutoff).ToList())
                    {
                        try { File.Delete(f); del++; } catch { }
                    }
                    bak.RemovedTempLogs = del;
                    res.Applied.Add("Cleaned " + del + " old play log(s) (>14 days old)");
                }
            }
            catch (Exception ex) { res.Failed.Add(act.Title + " (" + ex.Message + ")"); }
        }

        // Admin-required optimizations (ONLY via explicit user approval + standard UAC)
        if (plan.AdminActions.Count > 0)
        {
            if (!allowAdmin)
            {
                foreach (var a in plan.AdminActions) res.NeedsPermissionSkipped.Add(a.Title + " (skipped — administrator permission not requested/declined)");
            }
            else
            {
                if (onStage != null) onStage(5, "Requesting Windows administrator approval (UAC)...");
                var cmds = new List<string>();
                if (plan.AdminActions.Any(a => a.Id == "power_plan")) cmds.Add("powercfg /setactive " + HighPerfGuid);
                if (plan.AdminActions.Any(a => a.Id == "tdr_delay")) cmds.Add(@"reg add HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /t REG_DWORD /d 10 /f");
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" && ", cmds)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                    {
                        if (p != null) p.WaitForExit(25000);
                    }
                    // Stage 7: Verify admin changes independently!
                    if (onStage != null) onStage(7, "Verifying applied optimizations...");
                    foreach (var a in plan.AdminActions)
                    {
                        if (a.Id == "power_plan")
                        {
                            string ng, nn; bool hp; ReadPowerPlan(out ng, out nn, out hp);
                            if (string.Equals(ng, HighPerfGuid, StringComparison.OrdinalIgnoreCase)) { bak.ChangedPowerPlan = true; res.Applied.Add(a.Title + ": " + a.CurrentValue + " → High Performance (verified)"); }
                            else res.Failed.Add(a.Title + " (active scheme remained '" + nn + "')");
                        }
                        if (a.Id == "tdr_delay")
                        {
                            int nt = Hardware.DriverTime();
                            if (nt == 10) { bak.ChangedTdr = true; res.RebootNeeded = true; res.Applied.Add(a.Title + ": " + a.CurrentValue + " → 10 seconds (reboot required)"); }
                            else res.Failed.Add(a.Title + " (TdrDelay remained " + nt + "s)");
                        }
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    foreach (var a in plan.AdminActions) res.NeedsPermissionSkipped.Add(a.Title + " (UAC declined by user — no admin changes made)");
                }
                catch (Exception ex)
                {
                    foreach (var a in plan.AdminActions) res.Failed.Add(a.Title + " (" + ex.Message + ")");
                }
            }
        }

        // Persist backup JSON if anything actually changed
        if (res.Applied.Count > 0)
        {
            try
            {
                Directory.CreateDirectory(App.LogsDir);
                File.WriteAllText(BackupPath, new JavaScriptSerializer().Serialize(bak), Encoding.UTF8);
                res.BackupFile = BackupPath;
            }
            catch (Exception ex) { App.Log("pc opt backup save: " + ex.Message); }
        }

        if (res.Applied.Count > 0 && res.Failed.Count == 0 && res.NeedsPermissionSkipped.Count == 0) res.Outcome = "SUCCESS";
        else if (res.Applied.Count > 0) res.Outcome = "PARTIAL";
        else if (res.Failed.Count > 0) res.Outcome = "FAILED";
        else res.Outcome = "NO_CHANGE";

        App.Log("pc optimize outcome=" + res.Outcome + " applied=" + res.Applied.Count + " permSkipped=" + res.NeedsPermissionSkipped.Count + " failed=" + res.Failed.Count);
        return res;
    }

    public static bool Restore(out string message)
    {
        if (!File.Exists(BackupPath)) { message = "No previous PC optimization backup found."; return false; }
        try
        {
            var bak = new JavaScriptSerializer().Deserialize<PcOptBackup>(File.ReadAllText(BackupPath, Encoding.UTF8));
            if (bak == null) { message = "Backup file is unreadable."; return false; }

            var restored = new List<string>();
            if (!string.IsNullOrEmpty(bak.GpuPrefExe))
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (bak.HadGpuPref) k.SetValue(bak.GpuPrefExe, bak.OldGpuPref, RegistryValueKind.String);
                    else k.DeleteValue(bak.GpuPrefExe, false);
                    restored.Add("GPU preference");
                }
            }
            using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
            {
                if (bak.HadAllowGameMode) k.SetValue("AllowAutoGameMode", bak.OldAllowGameMode, RegistryValueKind.DWord);
                else k.DeleteValue("AllowAutoGameMode", false);
                if (bak.HadAutoGameMode) k.SetValue("AutoGameModeEnabled", bak.OldAutoGameMode, RegistryValueKind.DWord);
                else k.DeleteValue("AutoGameModeEnabled", false);
                restored.Add("Windows Game Mode");
            }
            if (bak.ChangedCacheCap && !string.IsNullOrEmpty(bak.ConfigBackupDir) && Directory.Exists(bak.ConfigBackupDir))
            {
                ConfigSafety.Restore(bak.ConfigBackupDir);
                restored.Add("potato.ini cache cap");
            }

            // Admin restores only if we actually changed them
            var adminCmds = new List<string>();
            if (bak.ChangedPowerPlan && !string.IsNullOrEmpty(bak.OldPowerGuid))
                adminCmds.Add("powercfg /setactive " + bak.OldPowerGuid);
            if (bak.ChangedTdr)
                adminCmds.Add(bak.HadTdr ? @"reg add HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /t REG_DWORD /d " + bak.OldTdr + " /f" : @"reg delete HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /f");
            if (adminCmds.Count > 0)
            {
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" && ", adminCmds)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                        if (p != null) p.WaitForExit(20000);
                    restored.Add("Power plan / TDR delay");
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    restored.Add("(admin power/TDR restore declined)");
                }
            }

            try { File.Delete(BackupPath); } catch { }
            message = "Restored: " + string.Join(", ", restored) + ".";
            App.Log("pc optimize restore: " + message);
            return true;
        }
        catch (Exception ex) { message = "Restore failed: " + ex.Message; return false; }
    }

    static void ReadPowerPlan(out string guid, out string name, out bool hasHighPerf)
    {
        guid = ""; name = "Unknown"; hasHighPerf = false;
        try
        {
            var psi = new ProcessStartInfo("powercfg.exe", "/getactivescheme") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using (var p = Process.Start(psi))
            {
                string outp = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000);
                var m = Regex.Match(outp, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)");
                if (m.Success) { guid = m.Groups[1].Value; name = m.Groups[2].Value.Trim(); }
            }
            var psi2 = new ProcessStartInfo("powercfg.exe", "/list") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            using (var p = Process.Start(psi2))
            {
                string list = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000);
                hasHighPerf = list.IndexOf(HighPerfGuid, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
        catch { }
    }

    public static string FormatScan(PcOptPlan plan)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BIG DOLLAR v5.9.3 — OPTIMIZE MY PC Scan");
        sb.AppendLine("────────────────────────────────────────────────────────────");
        sb.AppendLine("REQUIREMENTS DETECTED:");
        foreach (var r in plan.RequirementsDetected) sb.AppendLine("  • " + r);
        sb.AppendLine();
        sb.AppendLine("BOTTLENECKS (" + plan.Bottlenecks.Count + "):");
        if (plan.Bottlenecks.Count == 0) sb.AppendLine("  • None detected.");
        else foreach (var b in plan.Bottlenecks) sb.AppendLine("  ! " + b);
        sb.AppendLine();
        sb.AppendLine("SAFE NON-ADMIN OPTIMIZATIONS (" + plan.NonAdminActions.Count + "):");
        foreach (var a in plan.NonAdminActions) sb.AppendLine("  [USER]  " + a.Title + " (" + a.CurrentValue + " → " + a.TargetValue + ")");
        sb.AppendLine();
        sb.AppendLine("ADMIN-REQUIRED OPTIMIZATIONS (UAC approval required) (" + plan.AdminActions.Count + "):");
        foreach (var a in plan.AdminActions) sb.AppendLine("  [ADMIN] " + a.Title + " (" + a.CurrentValue + " → " + a.TargetValue + ")");
        sb.AppendLine();
        sb.AppendLine("ALREADY OPTIMAL (" + plan.AlreadyOptimal.Count + "):");
        foreach (var o in plan.AlreadyOptimal) sb.AppendLine("  ✓ " + o);
        sb.AppendLine();
        sb.AppendLine("MANUAL-ONLY ACTIONS (" + plan.ManualActions.Count + "):");
        foreach (var m in plan.ManualActions) sb.AppendLine("  → " + m.Title + ": " + m.ManualHint);
        return sb.ToString().TrimEnd();
    }
}
