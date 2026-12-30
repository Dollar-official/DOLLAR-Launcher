// BIG DOLLAR - Smart PC Optimization & Real Hardware-Aware Game Settings Engine.
// Detects CPU (model/cores/threads/clock), GPU (model/VRAM/vendor/D3D12 DXR & mesh shaders/driver),
// RAM (total/free/pressure), Display (resolution/refresh rate), and Form Factor (Laptop vs Desktop),
// calculates per-component bottleneck scores, and dynamically computes four distinct profiles using
// ONLY verified, supported keys from catalog.json and potato.ini.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

enum OptProfileId
{
    Optimized,
    HighQuality,
    Balanced,
    SuperSmooth
}

class PcProfile
{
    public string CpuName = "Unknown CPU";
    public int PhysicalCores;
    public int LogicalThreads = Environment.ProcessorCount;
    public int CpuMaxMhz;
    public Card Gpu;
    public string GpuName = "Unknown GPU";
    public string GpuDriver = "";
    public double VramGb;
    public bool DedicatedGpu;
    public bool HasRayTracing;
    public bool HasMeshShaders;
    public bool IsRtx;
    public bool IsRtx40Or50;
    public bool IsNvidia;
    public bool IsAmd;
    public bool IsIntel;
    public double TotalRamGb;
    public double FreeRamGb;
    public int RamLoadPct;
    public int ScreenWidth = 1920;
    public int ScreenHeight = 1080;
    public int ScreenHz = 60;
    public string FormFactor = "Unknown"; // Laptop, Desktop, Unknown
    public bool IsLaptop { get { return FormFactor == "Laptop"; } }
    public double GpuSpeedScore = 1.0;
    public double EffectiveGpuScore = 1.0;
    public string Tier = "Mainstream"; // Entry, Mainstream, Performance, Enthusiast
    public string Bottleneck = "None detected";
    public bool HardwareIncomplete;
    public List<string> Notes = new List<string>();

    /// Stable fingerprint for detecting meaningful hardware changes (ignores fluctuating free RAM).
    public string Signature
    {
        get
        {
            string gpuId = Gpu != null ? Gpu.Id : "NoGPU";
            int ramBucket = (int)Math.Round(TotalRamGb);
            return gpuId + "|RAM" + ramBucket + "|T" + LogicalThreads + "|" + ScreenWidth + "x" + ScreenHeight + "|" + FormFactor;
        }
    }

    public static bool IsValidSignature(string sig)
    {
        return !string.IsNullOrWhiteSpace(sig) && sig.Split('|').Length >= 4;
    }

    public string GpuSummary
    {
        get
        {
            if (Gpu == null) return "No compatible GPU detected";
            string kind = DedicatedGpu ? "Dedicated" : "Integrated";
            string feat = HasRayTracing ? "DXR" : "No RT";
            string drv = string.IsNullOrEmpty(GpuDriver) ? "" : " · Drv " + GpuDriver;
            return Gpu.Name + " · " + VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM · " + kind + " · " + feat + drv;
        }
    }

    public string CpuSummary
    {
        get
        {
            string cores = PhysicalCores > 0 ? PhysicalCores + "C/" + LogicalThreads + "T" : LogicalThreads + " Threads";
            string clk = CpuMaxMhz > 0 ? " · " + (CpuMaxMhz / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + " GHz" : "";
            return CpuName + " · " + cores + clk;
        }
    }

    public string RamSummary
    {
        get
        {
            return TotalRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB total · "
                 + FreeRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB free";
        }
    }

    public string DisplaySummary
    {
        get
        {
            return ScreenWidth + "×" + ScreenHeight + " @ " + ScreenHz + " Hz · " + FormFactor;
        }
    }
}

class OptPlan
{
    public OptProfileId Id;
    public string Key;
    public string Title;
    public string Badge;
    public string ShortTag;
    public string Description;
    public string EngineMode;
    public string StreamBudget;
    public string KeepFps;
    public string SoftwareRt;
    public Dictionary<string, string> GameKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public List<string> Highlights = new List<string>();
    public string PreviewLine;
}

class OptApplyResult
{
    public string ProfileKey;
    public string ProfileTitle;
    public string BackupDir;
    public int AppliedCount;
    public List<string> SkippedKeys = new List<string>();
}

static class Optimizer
{
    public const string KeyProfile = "opt_profile";
    public const string KeyDone = "opt_done";
    public const string KeyHardware = "opt_hardware";
    public const string KeyPrevBackup = "opt_prev_backup";

    static readonly HashSet<string> ValidProfileKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "optimized", "high_quality", "balanced", "super_smooth"
    };

    [StructLayout(LayoutKind.Sequential)]
    struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public uint BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    static PcProfile cached;
    public static void ResetCache() { cached = null; }

    public static bool IsValidProfileKey(string raw)
    {
        return !string.IsNullOrWhiteSpace(raw) && ValidProfileKeys.Contains(raw.Trim());
    }

    public static OptProfileId ParseId(string raw)
    {
        switch ((raw ?? "").Trim().ToLowerInvariant())
        {
            case "high_quality": case "high": return OptProfileId.HighQuality;
            case "balanced": case "balanced_performance": return OptProfileId.Balanced;
            case "super_smooth": case "smooth": return OptProfileId.SuperSmooth;
            default: return OptProfileId.Optimized;
        }
    }

    public static string KeyOf(OptProfileId id)
    {
        switch (id)
        {
            case OptProfileId.HighQuality: return "high_quality";
            case OptProfileId.Balanced: return "balanced";
            case OptProfileId.SuperSmooth: return "super_smooth";
            default: return "optimized";
        }
    }

    public static string TitleOf(OptProfileId id)
    {
        switch (id)
        {
            case OptProfileId.HighQuality: return "HIGH QUALITY";
            case OptProfileId.Balanced: return "BALANCED PERFORMANCE";
            case OptProfileId.SuperSmooth: return "SUPER SMOOTH";
            default: return "OPTIMIZED";
        }
    }

    public static string ShortTitleOf(string key)
    {
        switch ((key ?? "").Trim().ToLowerInvariant())
        {
            case "high_quality": return "High Quality";
            case "balanced": return "Balanced";
            case "super_smooth": return "Super Smooth";
            case "optimized": return "Optimized";
            default: return "Not set";
        }
    }

    public static string CurrentProfileKey { get { return App.Get("potato", KeyProfile, "").Trim(); } }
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

    /// True if this is an existing launcher installation (already has saved settings/game folder before Smart Opt was added).
    public static bool IsExistingInstall
    {
        get
        {
            if (App.Get("potato", KeyDone, "") == "1") return true;
            // Note: do NOT check File.Exists(GameSettings.FilePath) because GameSettings.Load() always creates it on fresh start.
            return !string.IsNullOrWhiteSpace(App.Get("potato", "fitted_card", ""))
                || !string.IsNullOrWhiteSpace(App.Get("potato", "game_folder", ""));
        }
    }

    /// Reliable first-launch / corruption / hardware-change detection. Returns reason string or null if no popup needed.
    public static string PopupReason(PcProfile pc = null)
    {
        string done = App.Get("potato", KeyDone, "").Trim();
        string prof = CurrentProfileKey;
        string savedSig = App.Get("potato", KeyHardware, "").Trim();

        // Never completed Smart PC Optimization setup (new install or first time using this feature).
        if (done != "1")
            return IsExistingInstall ? "first_feature_use" : "fresh_install";

        // Corrupted saved profile key (non-empty value that isn't a valid profile).
        if (prof != "" && !IsValidProfileKey(prof))
            return "corrupted_profile";

        // Missing or corrupted saved hardware signature when setup claimed to be done.
        if (!PcProfile.IsValidSignature(savedSig))
            return "missing_signature";

        // Meaningful hardware change since setup completed.
        if (pc == null) pc = Detect();
        if (!SignaturesMatch(savedSig, pc.Signature))
            return "hardware_changed";

        return null;
    }

    static bool SignaturesMatch(string saved, string current)
    {
        // Support legacy 4-part signatures saved before FormFactor was added (compare first 4 parts cleanly).
        var a = (saved ?? "").Split('|');
        var b = (current ?? "").Split('|');
        int cmp = Math.Min(Math.Min(a.Length, b.Length), 4);
        if (cmp < 4) return false;
        for (int i = 0; i < cmp; i++)
            if (!string.Equals(a[i], b[i], StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    public static bool ShouldShowPopup(PcProfile pc = null) { return PopupReason(pc) != null; }
    public static bool HardwareChanged(PcProfile pc = null) { return PopupReason(pc) == "hardware_changed"; }

    public static PcProfile Detect(bool refresh = false)
    {
        if (cached != null && !refresh) return cached;
        var p = new PcProfile();

        // 1. CPU model, cores, threads, and clock speed (with graceful fallbacks)
        ReadCpu(p);

        // 2. GPU via DXGI + D3D12 probe in Hardware.cs
        try { p.Gpu = Hardware.Best(); } catch (Exception e) { App.Log("smart opt gpu detect: " + e.Message); }
        if (p.Gpu != null)
        {
            p.GpuName = p.Gpu.Name;
            p.VramGb = p.Gpu.Gb;
            p.DedicatedGpu = !p.Gpu.BuiltIn;
            p.HasRayTracing = p.Gpu.RayTracing;
            p.HasMeshShaders = p.Gpu.MeshShaders;
            p.IsRtx = p.Gpu.Rtx;
            p.IsRtx40Or50 = p.Gpu.Rtx && Regex.IsMatch(p.Gpu.Name, @"RTX [45]\d\d\d", RegexOptions.IgnoreCase);
            p.IsNvidia = p.Gpu.Nvidia;
            p.IsAmd = p.Gpu.Amd;
            p.IsIntel = p.Gpu.Intel;
            p.GpuSpeedScore = EstimateGpuSpeed(p.Gpu);
            ReadGpuDriver(p);
        }
        else
        {
            p.HardwareIncomplete = true;
        }

        // 3. Form Factor (Laptop vs Desktop) using ChassisTypes + battery + GPU name fallback
        ReadFormFactor(p);

        // 4. Effective GPU score accounts for AMD RT cost and laptop thermal headroom
        p.EffectiveGpuScore = p.GpuSpeedScore;
        if (p.IsAmd) p.EffectiveGpuScore *= 0.78;
        if (p.IsLaptop && !NameAlreadyLaptop(p.GpuName)) p.EffectiveGpuScore *= 0.88;

        // 5. System RAM (total, free, pressure %)
        try
        {
            double usedRam, totalRam; int ramPct;
            Native.RamStatus(out usedRam, out totalRam, out ramPct);
            p.TotalRamGb = totalRam;
            p.FreeRamGb = Math.Max(0, totalRam - usedRam);
            p.RamLoadPct = ramPct;
            if (totalRam <= 0.1) p.HardwareIncomplete = true;
        }
        catch (Exception e) { p.HardwareIncomplete = true; App.Log("smart opt ram detect: " + e.Message); }

        // 6. Display resolution & refresh rate (respects Hardware.Screen test override if set)
        try
        {
            int sw, sh; Native.ScreenSize(out sw, out sh);
            if (Hardware.Screen > 0)
            {
                p.ScreenHeight = Hardware.Screen;
                p.ScreenWidth = (int)Math.Round(Hardware.Screen * (16.0 / 9.0));
            }
            else if (sw >= 640 && sh >= 480)
            {
                p.ScreenWidth = sw; p.ScreenHeight = sh;
            }
            else p.HardwareIncomplete = true;
            int hz = Native.ScreenRate();
            if (hz > 0) p.ScreenHz = hz;
        }
        catch (Exception e) { p.HardwareIncomplete = true; App.Log("smart opt display detect: " + e.Message); }

        Classify(p);
        cached = p;
        return p;
    }

    static bool NameAlreadyLaptop(string name)
    {
        return !string.IsNullOrEmpty(name) && (
            name.IndexOf("Laptop", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("Max-Q", StringComparison.OrdinalIgnoreCase) >= 0 ||
            Regex.IsMatch(name, @"RX \d{4}(M|S)\b", RegexOptions.IgnoreCase));
    }

    static void ReadCpu(PcProfile p)
    {
        try
        {
            using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
            {
                if (k != null)
                {
                    string name = k.GetValue("ProcessorNameString") as string;
                    if (!string.IsNullOrWhiteSpace(name))
                        p.CpuName = Regex.Replace(name.Trim(), @"\s+", " ");
                    object mhz = k.GetValue("~MHz");
                    if (mhz != null) p.CpuMaxMhz = Convert.ToInt32(mhz);
                }
            }
        }
        catch { }
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name, NumberOfCores, NumberOfLogicalProcessors, MaxClockSpeed FROM Win32_Processor"))
            using (var col = s.Get())
                foreach (ManagementObject o in col) using (o)
                {
                    if (p.CpuName == "Unknown CPU")
                    {
                        var n = o["Name"] as string;
                        if (!string.IsNullOrWhiteSpace(n)) p.CpuName = Regex.Replace(n.Trim(), @"\s+", " ");
                    }
                    if (o["NumberOfCores"] != null) p.PhysicalCores += Convert.ToInt32(o["NumberOfCores"]);
                    if (o["NumberOfLogicalProcessors"] != null) p.LogicalThreads = Math.Max(p.LogicalThreads, Convert.ToInt32(o["NumberOfLogicalProcessors"]));
                    if (o["MaxClockSpeed"] != null) p.CpuMaxMhz = Math.Max(p.CpuMaxMhz, Convert.ToInt32(o["MaxClockSpeed"]));
                }
        }
        catch { }
        if (p.CpuName == "Unknown CPU")
        {
            p.CpuName = Environment.ProcessorCount + "-thread processor";
            p.HardwareIncomplete = true;
        }
    }

    static void ReadGpuDriver(PcProfile p)
    {
        try
        {
            if (p.IsNvidia)
            {
                var nv = Native.ReadCard();
                if (nv != null && !string.IsNullOrEmpty(nv.Driver)) p.GpuDriver = nv.Driver;
            }
            else if (p.IsAmd)
            {
                string v = Hardware.AmdDriver();
                if (!string.IsNullOrEmpty(v)) p.GpuDriver = v;
            }
        }
        catch { }
    }

    static void ReadFormFactor(PcProfile p)
    {
        // Primary: SMBIOS chassis type via WMI
        try
        {
            var laptopCodes = new HashSet<int> { 8, 9, 10, 11, 12, 14, 18, 21, 30, 31, 32 };
            var desktopCodes = new HashSet<int> { 3, 4, 5, 6, 7, 13, 15, 16, 17, 23 };
            using (var s = new ManagementObjectSearcher("SELECT ChassisTypes FROM Win32_SystemEnclosure"))
            using (var col = s.Get())
                foreach (ManagementObject o in col) using (o)
                {
                    var arr = o["ChassisTypes"] as ushort[];
                    if (arr == null) continue;
                    foreach (var code in arr)
                    {
                        if (laptopCodes.Contains(code)) { p.FormFactor = "Laptop"; return; }
                        if (desktopCodes.Contains(code)) { p.FormFactor = "Desktop"; return; }
                    }
                }
        }
        catch { }

        // Fallback 1: GPU mobile naming
        if (NameAlreadyLaptop(p.GpuName)) { p.FormFactor = "Laptop"; return; }

        // Fallback 2: Windows battery presence
        try
        {
            SYSTEM_POWER_STATUS ps;
            if (GetSystemPowerStatus(out ps))
            {
                if (ps.BatteryFlag != 128 && ps.BatteryFlag != 255) { p.FormFactor = "Laptop"; return; }
                p.FormFactor = "Desktop";
            }
        }
        catch { }
    }

    static readonly string[] GpuSpeeds = {
        "RTX 5090=8; RTX 5080=5.5; RTX 5070 Ti=4.8; RTX 5070=3.9; RTX 5060 Ti=2.8; RTX 5060=2.4; RTX 5050=1.7",
        "RTX 4090=6.3; RTX 4080=4.9; RTX 4070 Ti=3.9; RTX 4070 SUPER=3.7; RTX 4070=3.2; RTX 4060 Ti=2.4; RTX 4060=1.95; RTX 4050=1.8",
        "RTX 3090=3.8; RTX 3080=3.3; RTX 3070 Ti=2.7; RTX 3070=2.5; RTX 3060 Ti=2.2; RTX 3060=1.7; RTX 3050=1.3",
        "RTX 2080 Ti=2.5; RTX 2080=2; RTX 2070=1.7; RTX 2060=1.4; RTX 2050=0.8; GTX 1080 Ti=2.2; GTX 1080=1.7; GTX 1070=1.4; GTX 1060=0.9; GTX 1660=1.1; GTX 1650=0.7",
        "RX 9070=4.2; RX 9060=2.3; RX 7900=4.2; RX 7800=2.8; RX 7700=2.4; RX 7600=1.6; RX 6950=3.4; RX 6900=3; RX 6800=2.6; RX 6750=2.1; RX 6700=1.9; RX 6650=1.5; RX 6600=1.3; RX 6550=0.8; RX 6500=0.8; RX 6400=0.55; RX 6300=0.5; RX 5700=1.6; RX 5600=1.4; RX 5500=0.8",
        "Arc B580=1.9; Arc B570=1.7; Arc A770=1.6; Arc A750=1.5; Arc A580=1.3"
    };

    static double EstimateGpuSpeed(Card c)
    {
        string name = Regex.Replace(c.Name, @"\((R|TM)\)|\s+", m => m.Value.Trim() == "" ? " " : "");
        bool laptop = NameAlreadyLaptop(name);
        foreach (var x in GpuSpeeds.SelectMany(l => l.Split(';')).Select(x => x.Trim().Split('=')))
            if (name.IndexOf(x[0], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                double v = double.Parse(x[1], CultureInfo.InvariantCulture);
                return laptop ? v * (v > 3 ? 0.65 : 0.78) : v;
            }
        return c.BuiltIn ? 0.45 : c.Gb < 3.5 ? 0.7 : c.Gb < 7.2 ? 1.2 : c.Gb < 11 ? 2.0 : c.Gb < 15 ? 2.4 : 3.0;
    }

    /// Evaluates every component independently to classify tier conservatively and identify the weakest link.
    static void Classify(PcProfile p)
    {
        p.Notes.Clear();
        if (p.Gpu == null)
        {
            p.Tier = "Entry";
            p.Bottleneck = "No compatible GPU detected";
            p.Notes.Add("Using safest fallback settings until a compatible GPU is detected");
            return;
        }

        // Compute effective GPU score (AMD RT cost + laptop thermal headroom)
        p.EffectiveGpuScore = p.GpuSpeedScore;
        if (p.IsAmd) p.EffectiveGpuScore *= 0.78;
        if (p.IsLaptop && !NameAlreadyLaptop(p.GpuName)) p.EffectiveGpuScore *= 0.88;

        // Individual component scores (1=Entry, 2=Mainstream, 3=Performance, 4=Enthusiast)
        int vramScore = p.VramGb >= 11.0 ? 4 : p.VramGb >= 7.2 ? 3 : p.VramGb >= 3.6 ? 2 : 1;
        int gpuScore = !p.DedicatedGpu ? 1 : p.EffectiveGpuScore >= 2.8 ? 4 : p.EffectiveGpuScore >= 1.8 ? 3 : p.EffectiveGpuScore >= 0.85 ? 2 : 1;
        int ramScore = p.TotalRamGb >= 20.0 ? 4 : p.TotalRamGb >= 15.0 ? 3 : p.TotalRamGb >= 9.5 ? 2 : 1;
        int cpuScore = p.LogicalThreads >= 12 ? 4 : p.LogicalThreads >= 8 ? 3 : p.LogicalThreads >= 6 ? 2 : 1;
        if (p.Gpu.Asked && !p.HasMeshShaders) gpuScore = 1;

        // Overall tier is capped by the weakest critical component (never over-rated by one big spec!).
        int minScore = Math.Min(Math.Min(vramScore, gpuScore), Math.Min(ramScore, cpuScore));
        p.Tier = minScore >= 4 ? "Enthusiast" : minScore == 3 ? "Performance" : minScore == 2 ? "Mainstream" : "Entry";

        // Identify the primary limiting factor in plain language
        var limits = new List<string>();
        if (p.Gpu.Asked && !p.HasMeshShaders) limits.Add("No mesh shader support");
        if (!p.DedicatedGpu) limits.Add("Integrated GPU (shared RAM)");
        if (vramScore <= minScore && p.VramGb < 7.2) limits.Add(p.VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM");
        if (ramScore <= minScore && p.TotalRamGb < 15.0) limits.Add(p.TotalRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB RAM");
        if (cpuScore <= minScore && p.LogicalThreads < 8) limits.Add(p.LogicalThreads + " CPU threads");
        if (gpuScore <= minScore && p.EffectiveGpuScore < 1.8 && p.DedicatedGpu) limits.Add("GPU speed");
        p.Bottleneck = limits.Count > 0 ? string.Join(", ", limits) : "Well-balanced";

        if (p.Gpu.Asked && !p.HasMeshShaders) p.Notes.Add("GPU lacks mesh shaders required by the game");
        if (!p.DedicatedGpu) p.Notes.Add("Integrated GPU shares system memory — conservative settings recommended");
        if (!p.HasRayTracing && p.Gpu.Asked) p.Notes.Add("No hardware ray tracing — RT disabled for compatibility");
        if (p.VramGb < 5.2) p.Notes.Add(p.VramGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB VRAM — textures capped to prevent crashes");
        if (p.TotalRamGb > 0 && p.TotalRamGb < 12.0) p.Notes.Add(p.TotalRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB system RAM — crowd & streaming kept conservative");
        else if (p.FreeRamGb > 0 && p.FreeRamGb < 5.0) p.Notes.Add("Low free RAM right now (" + p.FreeRamGb.ToString("0.0", CultureInfo.InvariantCulture) + " GB) — closing background apps helps");
        if (p.LogicalThreads < 6) p.Notes.Add("Lower CPU thread count (" + p.LogicalThreads + ") — crowd & traffic reduced");
        if (p.IsLaptop) p.Notes.Add("Laptop detected — settings leave extra thermal & power headroom");
        if (p.ScreenHeight >= 2160 && p.EffectiveGpuScore < 4.5) p.Notes.Add("4K display with mid-range GPU — smart upscaling enabled for smooth FPS");
        if (p.HardwareIncomplete) p.Notes.Add("Some PC specs could not be read — conservative defaults applied safely");
    }

    public static List<OptPlan> BuildAllPlans(PcProfile pc)
    {
        return new List<OptPlan>
        {
            BuildPlan(pc, OptProfileId.Optimized),
            BuildPlan(pc, OptProfileId.HighQuality),
            BuildPlan(pc, OptProfileId.Balanced),
            BuildPlan(pc, OptProfileId.SuperSmooth)
        };
    }

    public static OptPlan BuildPlan(PcProfile pc, OptProfileId id)
    {
        var plan = new OptPlan { Id = id, Key = KeyOf(id), Title = TitleOf(id) };
        var c = pc.Gpu;
        double eff = pc.EffectiveGpuScore;
        bool lowRam = pc.TotalRamGb > 0 && pc.TotalRamGb < 12.0;
        bool veryLowRam = pc.TotalRamGb > 0 && pc.TotalRamGb < 9.5;
        bool tightVram = pc.VramGb < 5.2;
        bool midVram = pc.VramGb >= 5.2 && pc.VramGb < 7.2;
        bool highVram = pc.VramGb >= 11.0;
        bool lowCpu = pc.LogicalThreads < 8;
        bool veryLowCpu = pc.LogicalThreads < 6;
        bool canRt = pc.HasRayTracing && pc.DedicatedGpu;

        // GPU-vendor verified defaults
        string safeUpscaler = pc.IsRtx ? "dlss" : pc.IsIntel ? "xess" : "fsr";
        string safeReflex = pc.IsNvidia ? "boost" : "off";
        string safeSharp = pc.IsRtx ? "0.2" : "0.4";
        string safeFg = "xess";

        // Dynamic target frame cap respects both hardware speed & monitor Hz
        int maxCap = pc.ScreenHz >= 120 && pc.Tier == "Enthusiast" ? 120
                   : pc.Tier == "Entry" || (pc.IsLaptop && eff < 0.9) ? 40 : 60;

        // Engine mode selected using weakest link (VRAM, RT, RAM, CPU, Laptop)
        string mode;
        if (id == OptProfileId.Optimized)
        {
            plan.Badge = "RECOMMENDED";
            plan.ShortTag = "Tailored to your weakest link (" + pc.Bottleneck + ")";
            plan.Description = "Dynamically balances every setting around your actual CPU, GPU, VRAM, RAM, form factor, and display for stable, playable gameplay.";
            mode = c != null ? Hardware.Mode(c) : "fastest";
            if ((lowRam || veryLowCpu || (pc.IsLaptop && eff < 1.15)) && (mode == "ultra" || mode == "high"))
                mode = "balanced";
            if (veryLowRam || !canRt || pc.VramGb < 3.6) mode = "fastest";
        }
        else if (id == OptProfileId.HighQuality)
        {
            plan.Badge = "VISUALS";
            plan.ShortTag = "Best visual quality your hardware can hold";
            plan.Description = "Improves clarity, lighting, and detail strictly within your GPU VRAM and system RAM headroom — never blindly maxes unstable options.";
            if (!canRt || pc.VramGb < 3.6) mode = "fastest";
            else if (pc.Tier == "Enthusiast" && !pc.IsLaptop) mode = "ultra";
            else if ((pc.Tier == "Enthusiast" || pc.Tier == "Performance") && !lowRam) mode = "high";
            else mode = "balanced";
        }
        else if (id == OptProfileId.Balanced)
        {
            plan.Badge = "EVEN";
            plan.ShortTag = "Everyday mix of sharp visuals & smooth FPS";
            plan.Description = "Practical daily-driver configuration balancing clean visuals against unnecessary FPS drops and GPU heat.";
            if (!canRt || pc.VramGb < 3.6 || !pc.DedicatedGpu) mode = "fastest";
            else if (pc.Tier == "Enthusiast" || (pc.Tier == "Performance" && !pc.IsLaptop)) mode = "balanced";
            else mode = "performance";
        }
        else // SuperSmooth
        {
            plan.Badge = "STABILITY";
            plan.ShortTag = "Lightest load for steady, responsive FPS";
            plan.Description = "Trims demanding shadows, crowds, reflections, and post-processing for smooth, stutter-resistant frame delivery.";
            mode = "fastest";
        }

        plan.EngineMode = mode;
        plan.SoftwareRt = "auto";
        plan.StreamBudget = (tightVram || !pc.DedicatedGpu || lowRam) ? "3072" : "auto";
        plan.KeepFps = id == OptProfileId.SuperSmooth ? (eff < 1.0 ? "24" : "20")
                     : id == OptProfileId.Balanced ? (eff < 1.2 ? "18" : "20")
                     : "auto";

        var g = c != null ? new Dictionary<string, string>(Hardware.Changes(c, mode), StringComparer.OrdinalIgnoreCase)
                          : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Clamp output resolution strictly to monitor height
        Func<int, string> clampRes = targetH =>
        {
            int h = Math.Min(targetH, pc.ScreenHeight > 0 ? pc.ScreenHeight : targetH);
            if (h >= 2160) return "3840x2160";
            if (h >= 1440) return "2560x1440";
            if (h >= 1080) return "1920x1080";
            if (h >= 900) return "1600x900";
            return "1280x720";
        };

        // Base verified compatibility values
        g["upscaler"] = safeUpscaler;
        g["reflex"] = safeReflex;
        g["upscaler_sharpening"] = safeSharp;
        g["frame_generator"] = safeFg;
        g["frame_generation"] = "2x";
        g["ray_reconstruction"] = "off";
        g["distance_blur"] = "off";
        g["distance_haze"] = "off";

        if (id == OptProfileId.Optimized)
        {
            if (pc.Tier == "Entry")
            {
                g["resolution"] = clampRes(720);
                g["upscaler_mode"] = "performance";
                g["frame_rate"] = "40";
                g["texture_detail"] = "2 levels down";
                g["crowd_density"] = "25%"; g["traffic_density"] = "25%";
                g["object_detail_distance"] = "0.5"; g["grass_lod"] = "0.5";
                g["directional_shadow_quality"] = "low"; g["shadow_soft_shadows"] = "low";
                g["motion_blur"] = "off"; g["depth_of_field"] = "off"; g["vignette"] = "off";
            }
            else if (pc.Tier == "Mainstream")
            {
                bool use1080 = !tightVram && eff >= 1.45 && !pc.IsLaptop;
                g["resolution"] = clampRes(use1080 ? 1080 : 720);
                g["upscaler_mode"] = use1080 ? "balanced" : (pc.IsRtx ? "ultra quality" : "quality");
                g["frame_rate"] = maxCap.ToString(CultureInfo.InvariantCulture);
                g["texture_detail"] = tightVram ? "1 level down" : "full";
                string den = veryLowCpu || lowRam ? "40%" : (lowCpu || pc.IsLaptop ? "50%" : "65%");
                g["crowd_density"] = den; g["traffic_density"] = den;
                g["object_detail_distance"] = pc.IsLaptop ? "0.5" : "0.75";
            }
            else if (pc.Tier == "Performance")
            {
                bool use1440 = pc.ScreenHeight >= 1440 && eff >= 2.4 && !pc.IsLaptop;
                g["resolution"] = clampRes(use1440 ? 1440 : 1080);
                g["upscaler_mode"] = use1440 ? "balanced" : "quality";
                g["frame_rate"] = maxCap.ToString(CultureInfo.InvariantCulture);
                g["texture_detail"] = "full";
                g["crowd_density"] = lowCpu ? "50%" : "75%";
                g["traffic_density"] = lowCpu ? "50%" : "75%";
                g["directional_shadow_quality"] = pc.IsLaptop ? "low" : "medium";
            }
            else // Enthusiast
            {
                int targetH = eff >= 5.2 && pc.VramGb >= 15 && !pc.IsLaptop ? 2160 : 1440;
                g["resolution"] = clampRes(targetH);
                g["upscaler_mode"] = targetH >= 2160 ? "balanced" : "quality";
                g["frame_rate"] = maxCap.ToString(CultureInfo.InvariantCulture);
                g["texture_detail"] = "full";
                g["rt_directional_shadows"] = "low"; // avoids known foliage/hair artifact
                g["crowd_density"] = pc.LogicalThreads >= 16 && !lowRam ? "85%" : "75%";
                g["traffic_density"] = pc.LogicalThreads >= 16 && !lowRam ? "85%" : "75%";
            }
        }
        else if (id == OptProfileId.HighQuality)
        {
            if (pc.Tier == "Entry")
            {
                g["resolution"] = clampRes(pc.VramGb >= 3.6 && eff >= 0.7 ? 900 : 720);
                g["upscaler_mode"] = "quality";
                g["frame_rate"] = "40";
                g["texture_detail"] = pc.VramGb < 3.6 ? "2 levels down" : "1 level down";
                g["crowd_density"] = veryLowCpu || lowRam ? "25%" : "40%";
                g["traffic_density"] = veryLowCpu || lowRam ? "25%" : "40%";
                g["object_detail_distance"] = "0.75";
                g["directional_shadow_quality"] = "low";
            }
            else if (pc.Tier == "Mainstream")
            {
                int targetH = (midVram && eff >= 1.5 && pc.ScreenHeight >= 1080) ? 1080 : 900;
                g["resolution"] = clampRes(targetH);
                g["upscaler_mode"] = "quality";
                g["frame_rate"] = "60";
                g["texture_detail"] = tightVram ? "1 level down" : "full";
                g["object_detail_distance"] = "0.75";
                g["grass_lod"] = "0.75";
                string den = veryLowCpu || lowRam ? "50%" : "65%";
                g["crowd_density"] = den; g["traffic_density"] = den;
                g["decal_quality"] = tightVram ? "medium" : "high";
                g["alpha_transmission"] = "medium";
                g["vehicle_hd_count"] = tightVram ? "1" : "2";
            }
            else if (pc.Tier == "Performance")
            {
                bool use1440 = pc.ScreenHeight >= 1440 && eff >= 2.2;
                g["resolution"] = clampRes(use1440 ? 1440 : 1080);
                g["upscaler_mode"] = use1440 ? "balanced" : "ultra quality";
                g["frame_rate"] = "60";
                g["texture_detail"] = "full";
                g["object_detail_distance"] = "1";
                g["grass_lod"] = "1";
                g["crowd_density"] = lowCpu ? "65%" : "85%";
                g["traffic_density"] = lowCpu ? "65%" : "85%";
                g["vehicle_hd_count"] = pc.IsLaptop ? "2" : "3";
                g["directional_shadow_quality"] = "medium";
                g["shadow_soft_shadows"] = "medium";
                g["reflection_quality"] = "medium";
            }
            else // Enthusiast
            {
                int targetH = eff >= 4.2 && pc.VramGb >= 15 ? 2160 : 1440;
                g["resolution"] = clampRes(targetH);
                g["upscaler_mode"] = "quality";
                g["frame_rate"] = maxCap.ToString(CultureInfo.InvariantCulture);
                g["texture_detail"] = "full";
                g["vehicle_hd_count"] = pc.IsLaptop ? "3" : "4";
                g["rt_directional_shadows"] = "low"; // safe against foliage/hair glow
                g["crowd_density"] = pc.LogicalThreads >= 16 && pc.TotalRamGb >= 24 ? "100%" : "85%";
                g["traffic_density"] = pc.LogicalThreads >= 16 && pc.TotalRamGb >= 24 ? "100%" : "85%";
            }
        }
        else if (id == OptProfileId.Balanced)
        {
            if (pc.Tier == "Entry")
            {
                g["resolution"] = clampRes(720);
                g["upscaler_mode"] = "balanced";
                g["frame_rate"] = "40";
                g["texture_detail"] = "2 levels down";
                g["crowd_density"] = "25%"; g["traffic_density"] = "25%";
                g["motion_blur"] = "off"; g["film_grain"] = "off";
            }
            else if (pc.Tier == "Mainstream")
            {
                bool use1080 = midVram && eff >= 1.4 && !pc.IsLaptop;
                g["resolution"] = clampRes(use1080 ? 1080 : 720);
                g["upscaler_mode"] = use1080 ? "balanced" : "quality";
                g["frame_rate"] = "60";
                g["texture_detail"] = "1 level down";
                string den = veryLowCpu || lowRam ? "40%" : "50%";
                g["crowd_density"] = den; g["traffic_density"] = den;
                g["motion_blur"] = "off"; g["film_grain"] = "off";
                g["object_detail_distance"] = "0.5";
            }
            else if (pc.Tier == "Performance")
            {
                g["resolution"] = clampRes(1080);
                g["upscaler_mode"] = "balanced";
                g["frame_rate"] = "60";
                g["texture_detail"] = "full";
                g["crowd_density"] = lowCpu ? "50%" : "65%";
                g["traffic_density"] = lowCpu ? "50%" : "65%";
                g["motion_blur"] = "off";
            }
            else // Enthusiast
            {
                g["resolution"] = clampRes(pc.ScreenHeight >= 1440 ? 1440 : 1080);
                g["upscaler_mode"] = "balanced";
                g["frame_rate"] = maxCap.ToString(CultureInfo.InvariantCulture);
                g["crowd_density"] = "75%"; g["traffic_density"] = "75%";
            }
        }
        else // SuperSmooth
        {
            bool veryWeak = !pc.DedicatedGpu || pc.VramGb < 3.6 || eff < 0.8;
            g["resolution"] = clampRes(pc.Tier == "Enthusiast" ? 1080 : pc.VramGb >= 7.2 && !pc.IsLaptop ? 900 : 720);
            g["upscaler_mode"] = "performance";
            g["frame_rate"] = veryWeak ? "40" : "60";
            g["texture_detail"] = tightVram ? "2 levels down" : "1 level down";
            g["texture_quality"] = "low";
            g["people_texture_limit"] = "low";
            g["people_props_texture_limit"] = "low";
            g["vehicle_texture_limit"] = "low";
            g["directional_shadow_quality"] = "low";
            g["shadow_soft_shadows"] = "low";
            g["rt_dynamic_shadows"] = "off";
            g["particle_quality"] = "low";
            g["subsurface_scatter_quality"] = "low";
            g["decal_quality"] = "low";
            g["deepsurface_quality"] = "low";
            g["alpha_transmission"] = "low";
            g["object_detail_distance"] = "0.5";
            g["grass_lod"] = "0.5";
            g["crowd_density"] = veryWeak || veryLowCpu ? "25%" : "40%";
            g["traffic_density"] = veryWeak || veryLowCpu ? "25%" : "40%";
            g["vehicle_hd_count"] = "0";
            g["motion_blur"] = "off";
            g["depth_of_field"] = "off";
            g["film_grain"] = "off";
            g["chromatic_aberration"] = "off";
            g["vignette"] = "off";
            g["texture_upgrades_a_frame"] = "80";
        }

        // Strict final compatibility guards
        if (!pc.IsRtx || !highVram) g["ray_reconstruction"] = "off";
        if (!pc.IsRtx && g.ContainsKey("upscaler") && g["upscaler"] == "dlss") g["upscaler"] = pc.IsIntel ? "xess" : "fsr";
        if (!pc.IsNvidia) g["reflex"] = "off";

        // Never overwrite unrelated user preferences
        foreach (var keep in new[] { "first_person", "fov_on_foot", "fov_in_vehicle", "rain_fix" })
            g.Remove(keep);

        plan.GameKeys = g;

        string res = GetVal(g, "resolution", "1280x720");
        string up = GetVal(g, "upscaler", safeUpscaler).ToUpperInvariant();
        string upm = NiceWord(GetVal(g, "upscaler_mode", "quality"));
        string cap = GetVal(g, "frame_rate", "60") + " fps";
        string crowd = GetVal(g, "crowd_density", "65%");
        string tex = NiceWord(GetVal(g, "texture_detail", "default"));

        plan.PreviewLine = res + "  ·  " + up + " " + upm + "  ·  " + App.Name(mode) + "  ·  " + cap + " cap";
        plan.Highlights.Add("Engine mode: " + App.Name(mode) + (mode == "fastest" || !canRt ? " (no ray tracing)" : " (ray tracing on)"));
        plan.Highlights.Add("Output: " + res + " with " + up + " " + upm + " + 2x XeSS FG");
        plan.Highlights.Add("Textures: " + (tex == "Default" ? "Full" : tex) + "  ·  Stream budget: " + (plan.StreamBudget == "auto" ? "Auto" : plan.StreamBudget + " MB"));
        plan.Highlights.Add("Crowds & traffic: " + crowd + "  ·  Cap: " + cap + "  ·  " + (pc.IsLaptop ? "Laptop-tuned" : "Desktop-tuned"));
        return plan;
    }

    public static OptApplyResult Apply(OptProfileId id, PcProfile pc = null)
    {
        if (pc == null) pc = Detect();
        var plan = BuildPlan(pc, id);
        var res = new OptApplyResult { ProfileKey = plan.Key, ProfileTitle = plan.Title };

        // 1. Always back up current configuration before changing anything.
        res.BackupDir = ConfigSafety.CreateRestorePoint("before-smart-opt-" + plan.Key);
        string backupName = Path.GetFileName(res.BackupDir);

        // 2. Write supported launcher/engine keys to potato.ini (preserving comments & unrelated user keys).
        App.Config.Set("potato", "mode", plan.EngineMode);
        App.Config.Set("potato", "fitted_card", pc.Gpu != null ? pc.Gpu.Id : "");
        App.Config.Set("potato", KeyProfile, plan.Key);
        App.Config.Set("potato", KeyDone, "1");
        App.Config.Set("potato", KeyHardware, pc.Signature);
        App.Config.Set("potato", KeyPrevBackup, backupName);
        App.Config.Set("fast", "stream_budget", plan.StreamBudget);
        App.Config.Set("fast", "LARP_DSTORAGE_WORKERS", Math.Max(2, Math.Min(8, pc.LogicalThreads / 3)).ToString(CultureInfo.InvariantCulture));
        App.Config.Set("fast", "LARP_PRESENT_QUEUE", pc.IsNvidia ? "1" : "");
        App.Config.Set("game", "keep_fps", plan.KeepFps);
        App.Config.Set("game", "SoftwareRTMode", plan.SoftwareRt);
        App.Config.Set("game", "console", "series-s");
        App.Config.Save();

        // 3. Apply ONLY verified, supported keys in data\7952987A\settings.ini.
        int applied; List<string> skipped;
        GameSettings.ApplyVerified(plan.GameKeys, out applied, out skipped);
        res.AppliedCount = applied;
        res.SkippedKeys = skipped;

        App.Log("smart opt applied: profile=" + plan.Key + " mode=" + plan.EngineMode + " tier=" + pc.Tier + " form=" + pc.FormFactor + " bottleneck=\"" + pc.Bottleneck + "\" applied=" + applied + " skipped=" + skipped.Count + " backup=" + backupName);
        return res;
    }

    /// Marks setup dismissed without modifying any game settings.
    public static void DismissFirstRun(PcProfile pc = null)
    {
        if (pc == null) pc = Detect();
        App.Config.Set("potato", KeyDone, "1");
        // Clear any corrupted profile key so subsequent launches know user chose to keep existing settings.
        string cur = CurrentProfileKey;
        if (cur != "" && !IsValidProfileKey(cur)) App.Config.Set("potato", KeyProfile, "");
        App.Config.Set("potato", KeyHardware, pc.Signature);
        App.Config.Save();
        App.Log("smart opt dismissed (kept existing settings, sig=" + pc.Signature + ")");
    }

    public static bool RestorePrevious()
    {
        string dir = PreviousBackupDir;
        if (dir == null) return false;
        ConfigSafety.Restore(dir);
        ResetCache();
        App.Log("smart opt restored previous config from " + Path.GetFileName(dir));
        return true;
    }

    static string GetVal(Dictionary<string, string> d, string k, string fallback)
    {
        string v; return d.TryGetValue(k, out v) && !string.IsNullOrEmpty(v) ? v : fallback;
    }
    static string NiceWord(string v)
    {
        if (string.IsNullOrEmpty(v)) return "";
        return string.Join(" ", v.Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w.Substring(1) : w));
    }
}
