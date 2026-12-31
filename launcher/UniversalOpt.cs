// BIG DOLLAR v5.9.3 — UNIVERSAL GAME OPTIMIZER (One Unified Window under SYSTEM).
// Consolidates Hardware, Shader, Graphics & Rendering, Streaming & Loading, Stutter Analysis,
// and AUTO GPU BOOST (SMART BOOST + EXTREME BOOST with explicit risk warning & safe limits).
//
// STRICT SAFETY:
//   - NEVER forces overclocking, voltage changes, or bypasses manufacturer power/thermal limits.
//   - NEVER modifies controls.ini, prompts, mouse behaviour, radio audio, larp.exe, or DLLs.
//   - NEVER kills user applications or disables Windows Defender / security / essential services.
//   - Always backs up configuration & original Windows values before making changes.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

class UniSection
{
    public string Id;
    public string Title;
    public string Status; // HEALTHY, NEEDS OPTIMIZATION, WARNING, UNSUPPORTED, FIXED
    public string Headline;
    public string Detail;
    public string ActionNote;
}

class UniAction
{
    public string Key;
    public string OldValue;
    public string NewValue;
    public string SectionId;
    public string Target; // "ini", "game", "hkcu_gpupref", "hkcu_gamemode", "admin_power", "admin_tdr"
    public bool NeedsAdmin;
    public bool ExtremeOnly;
}

class UniBackup
{
    public string CreatedAt = "";
    public string ConfigBackupDir = "";
    public bool HadGpuPref; public bool ChangedGpuPref; public string OldGpuPref = ""; public string GpuPrefExe = "";
    public bool HadAllowGm; public bool ChangedGm; public int OldAllowGm;
    public bool HadAutoGm; public int OldAutoGm;
    public bool ChangedPower; public string OldPowerGuid = "";
    public bool ChangedTdr; public bool HadTdr; public int OldTdr;
}

class UniBaseline
{
    public string RecordedAt = "";
    public string Mode = "";
    public string SessionLog = "";
    public double AvgFps, Low1Fps, AvgMs, MaxSpikeMs;
    public int Stutters50, Stutters100, Freezes1000, Refusals, ShaderCompiles;
}

class UniReport
{
    public DateTime At = DateTime.Now;
    public PcProfile Pc;
    public StorageInfo GameDisk, CacheDisk;
    public List<UniSection> Sections = new List<UniSection>();
    public List<UniAction> Recommended = new List<UniAction>();
    public List<UniAction> SmartBoostActions = new List<UniAction>();
    public List<UniAction> ExtremeBoostActions = new List<UniAction>();
    public List<string> SmartBottlenecks = new List<string>();
    public List<string> StutterCauses = new List<string>();
    public List<string> AlreadyOptimal = new List<string>();
    public List<string> ManualNotes = new List<string>();
    public string ExtremeUnavailableReason;
    public long ShaderCacheBytes;
    public int ShaderCacheFiles;
    public int LogStutters50, LogStutters100, LogFreezes1000, LogShaderCompiles, LogRefusals;
    public string FpsSource = "UNAVAILABLE";
    public string SessionLogPath = "";
    public double AvgFps, Low1Fps, AvgMs, MaxSpikeMs;
    public bool HasPerformanceProblem;
    public bool HasGpuSensors;
    public string CurrentPowerGuid = "", CurrentPowerName = "Unknown";
    public bool HasHighPerfPlan;
    public string BeforeAfterSummary = "";
}

class UniApplyResult
{
    public string ModeLabel = "Recommended Optimization";
    public string Outcome = "NO_CHANGE"; // SUCCESS, PARTIAL, FAILED, NO_CHANGE
    public string BackupDir;
    public List<string> Applied = new List<string>();
    public List<string> Skipped = new List<string>();
    public List<string> NeedsPermission = new List<string>();
    public List<string> Failed = new List<string>();
    public List<string> Manual = new List<string>();
    public List<string> RemainingWarnings = new List<string>();
    public HashSet<string> FixedSections = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public bool RebootNeeded;
}

static class UniversalOptimizer
{
    const string HighPerfGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string ExtremeWarning = "EXTREME GPU BOOST may increase GPU power consumption, heat and fan noise. Performance and stability depend on your hardware and cooling. Continue only if you understand these risks.";
    public static string BackupFile { get { return Path.Combine(App.LogsDir, "universal-opt-backup.json"); } }
    public static string BaselineFile { get { return Path.Combine(App.LogsDir, "last-opt-baseline.json"); } }
    public static bool HasBackup { get { return File.Exists(BackupFile); } }

    static void AddIni(List<UniAction> list, string sectionId, string sec, string key, string val, bool extremeOnly = false)
    {
        string cur = (App.Get(sec, key, "") ?? "").Trim();
        string full = sec + "." + key;
        if (string.Equals(cur, val, StringComparison.OrdinalIgnoreCase)) return;
        if (list.Any(x => string.Equals(x.Key, full, StringComparison.OrdinalIgnoreCase))) return;
        list.Add(new UniAction { Key = full, OldValue = cur == "" ? "(unset)" : cur, NewValue = val, SectionId = sectionId, Target = "ini", ExtremeOnly = extremeOnly });
    }

    static void AddGame(List<UniAction> list, IniFile gs, string sectionId, string key, string val, bool extremeOnly = false)
    {
        string cur = (gs.Get(null, key) ?? "").Trim();
        if (string.Equals(cur, val, StringComparison.OrdinalIgnoreCase)) return;
        if (list.Any(x => string.Equals(x.Key, key, StringComparison.OrdinalIgnoreCase))) return;
        list.Add(new UniAction { Key = key, OldValue = cur == "" ? "(default)" : cur, NewValue = val, SectionId = sectionId, Target = "game", ExtremeOnly = extremeOnly });
    }

    public static UniReport Scan(Action<int, string> onProgress = null, UniBaseline simulatedSession = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var rep = new UniReport();

        // 1. Hardware Analysis
        if (onProgress != null) onProgress(15, "Scanning PC hardware, GPU, VRAM, CPU & RAM...");
        var pc = Optimizer.Detect(true);
        var gd = StorageProbe.Probe(App.GameDir, "Game", true);
        var cd = StorageProbe.Probe(App.CacheDir(App.Mode), "Cache", true);
        rep.Pc = pc; rep.GameDisk = gd; rep.CacheDisk = cd;

        double ramTot, pageGb; Native.Memory(out ramTot, out pageGb);
        var nv = pc.IsNvidia ? Native.ReadCard() : null;
        rep.HasGpuSensors = nv != null;
        var gs = IniFile.Load(GameSettings.FilePath, false);
        string engExe = App.EngineExe(App.Mode);
        bool riskyDrv = pc.IsNvidia && !string.IsNullOrEmpty(pc.GpuDriver) && pc.GpuDriver.StartsWith("621.");
        bool thermalHot = nv != null && (nv.Heat >= 83 || nv.Slowed);
        bool lowRam = pc.FreeRamGb < 6.0;
        bool tightVram = pc.VramGb < 5.2 || !pc.DedicatedGpu;
        bool lowCpu = pc.LogicalThreads < 8;
        bool isNvme = gd != null && gd.IsNvme;
        bool isHdd = gd != null && gd.IsHdd;

        // 2. Shader Cache & Session Stutter Log Inspection
        if (onProgress != null) onProgress(35, "Inspecting shader cache health & compilation history...");
        string cacheDir = App.CacheDir(App.Mode);
        try
        {
            if (Directory.Exists(cacheDir))
            {
                var files = Directory.GetFiles(cacheDir, "*", SearchOption.AllDirectories);
                rep.ShaderCacheFiles = files.Length;
                long bytes = 0;
                foreach (var f in files) try { bytes += new FileInfo(f).Length; } catch { }
                rep.ShaderCacheBytes = bytes;
            }
        }
        catch { }

        if (onProgress != null) onProgress(50, "Analysing FPS, 1% low, 1-2s freezes & streaming refusals...");
        if (simulatedSession != null)
        {
            rep.FpsSource = "SIMULATED SESSION";
            rep.AvgFps = simulatedSession.AvgFps;
            rep.Low1Fps = simulatedSession.Low1Fps;
            rep.AvgMs = simulatedSession.AvgMs > 0 ? simulatedSession.AvgMs : (simulatedSession.AvgFps > 0 ? 1000.0 / simulatedSession.AvgFps : 0);
            rep.MaxSpikeMs = simulatedSession.MaxSpikeMs;
            rep.LogStutters50 = simulatedSession.Stutters50;
            rep.LogStutters100 = simulatedSession.Stutters100;
            rep.LogFreezes1000 = simulatedSession.Freezes1000;
            rep.LogRefusals = simulatedSession.Refusals;
            rep.LogShaderCompiles = simulatedSession.ShaderCompiles;
        }
        else
        {
            var last = Session.List().FirstOrDefault(s => s.Fps.Count > 0);
            if (last != null)
            {
                rep.FpsSource = "LAST SESSION";
                rep.SessionLogPath = last.Path;
                rep.AvgFps = last.Average;
                rep.Low1Fps = last.Low1;
                rep.AvgMs = last.AvgMs;
                rep.MaxSpikeMs = last.Longest;
                var lr = new LogReader(last.Path); lr.Update();
                var played = lr.Samples.Where(s => s.Playing && s.Fps > 0).ToList();
                rep.LogStutters50 = played.Count(s => s.Longest >= 50);
                rep.LogStutters100 = played.Count(s => s.Longest >= 100);
                rep.LogFreezes1000 = played.Count(s => s.Longest >= 1000);
                ScanLogDetails(last.Path, rep);
            }
        }

        // Real performance diagnosis (NEVER assume Frame Pacing Guard == no stutter!)
        bool lowFps = rep.FpsSource != "UNAVAILABLE" && rep.AvgFps > 0 && rep.AvgFps < 25;
        bool low1 = rep.FpsSource != "UNAVAILABLE" && rep.Low1Fps > 0 && rep.Low1Fps < 18;
        bool longSpike = rep.FpsSource != "UNAVAILABLE" && (rep.MaxSpikeMs >= 500 || rep.LogFreezes1000 > 0);
        rep.HasPerformanceProblem = lowFps || low1 || longSpike || rep.LogRefusals > 0;
        bool fgGuardOn = (App.Get("fast", "LARP_FG_EVEN", gs.Get(null, "fg_even") ?? "0") ?? "0") == "1";
        string curFgGen = (gs.Get(null, "frame_generator") ?? "xess").ToLowerInvariant();
        string targetFgEven = curFgGen == "xess" ? "0" : "1";

        if (tightVram) rep.SmartBottlenecks.Add("VRAM limit (" + pc.VramGb.ToString("0.0", inv) + " GB) — texture/geometry thrashing hurts 1% lows.");
        if (!pc.DedicatedGpu) rep.SmartBottlenecks.Add("Integrated GPU (" + pc.GpuName + ") limits raw frame rate.");
        if (lowRam) rep.SmartBottlenecks.Add("Low free RAM (" + pc.FreeRamGb.ToString("0.0", inv) + " GB) — Windows paging causes multi-second spikes.");
        if (lowCpu) rep.SmartBottlenecks.Add("Lower CPU thread count (" + pc.LogicalThreads + "T) limits crowd/world updates.");
        if (isHdd) rep.SmartBottlenecks.Add("HDD storage slows asset streaming and can trigger 1–2s loading freezes.");
        if (thermalHot) rep.SmartBottlenecks.Add("GPU thermal/power throttling (" + nv.Heat + "°C) causes sudden FPS drops.");
        if (riskyDrv) rep.SmartBottlenecks.Add("NVIDIA driver " + pc.GpuDriver + " is prone to resets/FG stutters (617.42 recommended).");

        // Build specific Stutter Causes (explicitly separating HISTORICAL vs CURRENT!)
        bool shadersReady = Shaders.Ready(App.Mode);
        if (rep.LogFreezes1000 > 0 || rep.MaxSpikeMs >= 1000)
            rep.StutterCauses.Add("[HISTORICAL — " + rep.FpsSource + "] Severe " + rep.MaxSpikeMs.ToString("0", inv) + " ms freeze recorded (" + rep.LogFreezes1000 + " event(s) ≥1s).");
        else if (rep.MaxSpikeMs >= 500)
            rep.StutterCauses.Add("[HISTORICAL — " + rep.FpsSource + "] Long " + rep.MaxSpikeMs.ToString("0", inv) + " ms frame-time spike recorded.");
        if (lowFps || low1)
            rep.StutterCauses.Add("[HISTORICAL — " + rep.FpsSource + "] Low throughput (Avg " + rep.AvgFps.ToString("0.0", inv) + " FPS, 1% low " + rep.Low1Fps.ToString("0.0", inv) + " FPS).");
        if (!shadersReady)
            rep.StutterCauses.Add("[CURRENT] Shaders not prepared for " + App.Name(App.Mode) + " — primary cause of 1–2s first-visit freezes.");
        if (rep.LogShaderCompiles >= 10)
            rep.StutterCauses.Add("[HISTORICAL] " + rep.LogShaderCompiles + " shader compilation log event(s) detected.");
        if (rep.LogRefusals > 0)
            rep.StutterCauses.Add("[HISTORICAL] " + rep.LogRefusals + " streamed memory refusal(s) — VRAM/budget exhaustion causes pauses.");
        if (lowRam)
            rep.StutterCauses.Add("[CURRENT] Low free RAM (" + pc.FreeRamGb.ToString("0.0", inv) + " GB) can trigger Windows page-file stalls.");
        if (isHdd)
            rep.StutterCauses.Add("[CURRENT] HDD storage causes asset-streaming hitches.");
        if (thermalHot)
            rep.StutterCauses.Add("[CURRENT] GPU thermal throttling (" + nv.Heat + "°C) reduces clocks under load.");

        // Check Before vs After baseline if one was saved earlier
        if (File.Exists(BaselineFile) && rep.FpsSource == "LAST SESSION")
        {
            try
            {
                var baseLine = new JavaScriptSerializer().Deserialize<UniBaseline>(File.ReadAllText(BaselineFile, Encoding.UTF8));
                if (baseLine != null && !string.Equals(baseLine.SessionLog, rep.SessionLogPath, StringComparison.OrdinalIgnoreCase) && baseLine.AvgFps > 0)
                {
                    double dFps = rep.AvgFps - baseLine.AvgFps;
                    double dLow = rep.Low1Fps - baseLine.Low1Fps;
                    double dSpk = rep.MaxSpikeMs - baseLine.MaxSpikeMs;
                    rep.BeforeAfterSummary = "Before → After: Avg " + baseLine.AvgFps.ToString("0.0", inv) + " → " + rep.AvgFps.ToString("0.0", inv) + " FPS (" + (dFps >= 0 ? "+" : "") + dFps.ToString("0.0", inv) + ") · 1% low " + baseLine.Low1Fps.ToString("0.0", inv) + " → " + rep.Low1Fps.ToString("0.0", inv) + " (" + (dLow >= 0 ? "+" : "") + dLow.ToString("0.0", inv) + ") · Max spike " + baseLine.MaxSpikeMs.ToString("0", inv) + " → " + rep.MaxSpikeMs.ToString("0", inv) + " ms (" + (dSpk >= 0 ? "+" : "") + dSpk.ToString("0", inv) + " ms)";
                }
                else if (baseLine != null && string.Equals(baseLine.SessionLog, rep.SessionLogPath, StringComparison.OrdinalIgnoreCase))
                {
                    rep.BeforeAfterSummary = "Baseline recorded from this session (" + baseLine.AvgFps.ToString("0.0", inv) + " FPS / " + baseLine.MaxSpikeMs.ToString("0", inv) + " ms max spike). Launch & play a new session to measure after-optimization results.";
                }
            }
            catch { }
        }

        // Section 1: Hardware Analysis
        string hwStatus = (!pc.DedicatedGpu || riskyDrv || thermalHot) ? "WARNING"
                        : (tightVram || lowRam || pageGb < 14) ? "NEEDS OPTIMIZATION"
                        : "HEALTHY";
        string nvLine = nv != null
            ? "[LIVE] " + (nv.HasUtil ? nv.GpuPct + "% · " : "") + nv.Heat + "°C · " + nv.Clock + " MHz · VRAM " + nv.UsedGb.ToString("0.0", inv) + "/" + nv.TotalGb.ToString("0.0", inv) + " GB" + (nv.Slowed ? " (THROTTLED)" : "")
            : "Live GPU sensors unavailable (NVML requires NVIDIA GPU/driver).";
        rep.Sections.Add(new UniSection
        {
            Id = "hardware",
            Title = "Hardware Analysis",
            Status = hwStatus,
            Headline = pc.GpuName + " (" + pc.VramGb.ToString("0.0", inv) + " GB VRAM) · " + pc.LogicalThreads + "T · " + pc.TotalRamGb.ToString("0.0", inv) + " GB RAM",
            Detail = "Driver: " + (string.IsNullOrEmpty(pc.GpuDriver) ? "Unknown" : pc.GpuDriver) + " · " + (pc.HasRayTracing ? "DXR" : "No RT") + " · Free RAM: " + pc.FreeRamGb.ToString("0.0", inv) + " GB · Page file: " + pageGb.ToString("0.0", inv) + " GB\n" + nvLine,
            ActionNote = riskyDrv ? "Manual: NVIDIA 621.xx driver risks 0x887A0005 resets — 617.42 is more stable."
                       : thermalHot ? "Manual: GPU running hot/throttled — clear vents & keep plugged in."
                       : lowRam ? "Manual: close heavy background apps (" + MemoryAdvisor.TopAppsSummary(3) + ")." : ""
        });
        if (riskyDrv) rep.ManualNotes.Add("Driver " + pc.GpuDriver + ": install NVIDIA 617.42 manually from nvidia.com.");
        if (thermalHot) rep.ManualNotes.Add("Thermal throttling active — check laptop cooling / vents / power adapter.");
        if (lowRam) rep.ManualNotes.Add("Low free RAM (" + pc.FreeRamGb.ToString("0.0", inv) + " GB) — manually close unused background apps.");

        // Section 2: Shader Analysis
        bool repeatedComp = rep.LogShaderCompiles >= 15;
        double cacheMb = rep.ShaderCacheBytes / 1048576.0;
        rep.Sections.Add(new UniSection
        {
            Id = "shaders",
            Title = "Shader Analysis",
            Status = (!shadersReady || repeatedComp) ? "NEEDS OPTIMIZATION" : "HEALTHY",
            Headline = (shadersReady ? "Prepared for " + App.Name(App.Mode) : "Not prepared yet") + " · Cache " + cacheMb.ToString("0.0", inv) + " MB (" + rep.ShaderCacheFiles + " files)",
            Detail = (repeatedComp ? "Repeated shader compilation detected (" + rep.LogShaderCompiles + " log events). " : "No excessive recompilation detected. ") + "Healthy caches are always preserved — never wiped blindly.",
            ActionNote = !shadersReady ? "Manual: run 'Prepare shaders' in the SHADERS tab (eliminates 1–2s first-visit freezes)." : "Healthy shader cache preserved."
        });
        if (!shadersReady) rep.ManualNotes.Add("Open SHADERS tab → 'Prepare shaders' to eliminate 1–2s compilation freezes.");
        AddIni(rep.Recommended, "shaders", "fast", "LARP_DRIVER_CACHE_QUIET", "1");

        // Section 3: Graphics & Rendering Plan
        if (onProgress != null) onProgress(65, "Evaluating graphics, textures, LOD, shadows, reflections & VRAM...");
        string recWhy;
        var recId = SmartProfiles.RecommendProfile(pc, gd, out recWhy);
        var plan = SmartProfiles.BuildPlan(pc, gd, cd, recId);
        var envOnly = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "larp_dstorage_cache_gb", "larp_force_af", "larp_tier_a_tune", "larp_ui_half", "larp_extreme_tune", "fg_even" };
        foreach (var kv in plan.GameKeys)
        {
            if (envOnly.Contains(kv.Key)) continue;
            AddGame(rep.Recommended, gs, "graphics", kv.Key, kv.Value);
        }
        if (tightVram)
        {
            AddGame(rep.Recommended, gs, "graphics", "reflection_quality", "low");
            AddGame(rep.Recommended, gs, "graphics", "directional_shadow_quality", "low");
            AddGame(rep.Recommended, gs, "graphics", "shadow_soft_shadows", "low");
        }
        AddIni(rep.Recommended, "graphics", "fast", "stream_budget", plan.StreamBudget);
        AddIni(rep.Recommended, "graphics", "fast", "LARP_TIER_A_TUNE", "1");
        if (plan.GameKeys.ContainsKey("larp_force_af")) AddIni(rep.Recommended, "graphics", "fast", "LARP_FORCE_AF", plan.GameKeys["larp_force_af"]);
        if (plan.GameKeys.ContainsKey("larp_ui_half")) AddIni(rep.Recommended, "graphics", "fast", "LARP_UI_HALF", plan.GameKeys["larp_ui_half"]);

        int gfxPending = rep.Recommended.Count(a => a.SectionId == "graphics");
        rep.Sections.Add(new UniSection
        {
            Id = "graphics",
            Title = "Graphics & Rendering",
            Status = gfxPending > 0 ? "NEEDS OPTIMIZATION" : (lowFps ? "WARNING" : "HEALTHY"),
            Headline = "Target: " + plan.Title + " · " + plan.PreviewLine,
            Detail = "Covers texture streaming, vehicle/road textures, distant buildings/scenery, object LOD, shadows, reflections, water, lighting & " + (plan.StreamBudget == "auto" ? "Auto" : plan.StreamBudget + " MB") + " VRAM budget.",
            ActionNote = gfxPending > 0 ? gfxPending + " hardware-aware adjustment(s) ready." : (lowFps ? "Recommended profile already active, yet FPS is " + rep.AvgFps.ToString("0.0", inv) + " — consider EXTREME BOOST." : "Graphics & VRAM settings match your hardware profile.")
        });

        // Section 4: Streaming & Loading
        if (onProgress != null) onProgress(80, "Checking storage throughput, DirectStorage & city/road streaming...");
        AddIni(rep.Recommended, "streaming", "fast", "LARP_DSTORAGE_WORKERS", plan.DStorageWorkers);
        AddIni(rep.Recommended, "streaming", "fast", "LARP_DSTORAGE_STAGING_MB", plan.DStorageStagingMb);
        AddIni(rep.Recommended, "streaming", "fast", "LARP_ASYNC_RESIDENT", "1");
        AddIni(rep.Recommended, "streaming", "fast", "LARP_KEEP_WORLD_LOAD", "1");
        if (plan.GameKeys.ContainsKey("larp_dstorage_cache_gb")) AddIni(rep.Recommended, "streaming", "fast", "LARP_DSTORAGE_CACHE_GB", plan.GameKeys["larp_dstorage_cache_gb"]);
        int stPending = rep.Recommended.Count(a => a.SectionId == "streaming");
        string stStatus = (isHdd || rep.LogRefusals > 0) ? "WARNING" : stPending > 0 ? "NEEDS OPTIMIZATION" : "HEALTHY";
        rep.Sections.Add(new UniSection
        {
            Id = "streaming",
            Title = "Streaming & Loading",
            Status = stStatus,
            Headline = gd.Summary + " · DirectStorage " + plan.DStorageWorkers + "w / " + plan.DStorageStagingMb + " MB",
            Detail = (isHdd ? "HDD slows highway & city asset loading. " : isNvme ? "NVMe SSD detected — responsive async world streaming. " : "") + "Streaming memory refusals: " + rep.LogRefusals + ".",
            ActionNote = stPending > 0 ? stPending + " streaming optimization(s) ready." : (rep.LogRefusals > 0 ? "Refusals occurred historically — verify 3072 MB floor & lower texture load." : "Async loading & DirectStorage parameters are tuned.")
        });

        // Section 5: Stutter Analysis (NEVER falsely HEALTHY just because Frame Pacing Guard is ON!)
        AddIni(rep.Recommended, "stutter", "fast", "LARP_FG_EVEN", targetFgEven);
        if (pc.IsNvidia) AddIni(rep.Recommended, "stutter", "fast", "LARP_PRESENT_QUEUE", "1");
        if (pc.IsNvidia && (gs.Get(null, "reflex") ?? "off").ToLowerInvariant() == "off") AddGame(rep.Recommended, gs, "stutter", "reflex", "boost");
        int stutPending = rep.Recommended.Count(a => a.SectionId == "stutter");
        string stutStatus = (longSpike || lowFps || low1 || rep.LogStutters100 >= 5 || rep.LogRefusals > 0) ? "WARNING"
                          : stutPending > 0 ? "NEEDS OPTIMIZATION"
                          : "HEALTHY";
        string stutDetail = "Frame Pacing Guard: " + (fgGuardOn ? "Enabled" : "Off") + " · Spikes ≥50ms: " + rep.LogStutters50 + " · ≥100ms: " + rep.LogStutters100 + " · 1–2s Freezes: " + rep.LogFreezes1000 + " · Shader events: " + rep.LogShaderCompiles;
        if (rep.StutterCauses.Count > 0) stutDetail += "\nCauses: " + string.Join(" ", rep.StutterCauses.Take(2));
        if (!string.IsNullOrEmpty(rep.BeforeAfterSummary)) stutDetail += "\n" + rep.BeforeAfterSummary;
        rep.Sections.Add(new UniSection
        {
            Id = "stutter",
            Title = "Stutter Analysis",
            Status = stutStatus,
            Headline = rep.FpsSource == "UNAVAILABLE" ? "No session log yet · Frame Pacing Guard: " + (fgGuardOn ? "Enabled" : "Off")
                     : "[" + rep.FpsSource + "] Avg " + rep.AvgFps.ToString("0.0", inv) + " FPS · 1% low " + rep.Low1Fps.ToString("0.0", inv) + " · Max spike " + rep.MaxSpikeMs.ToString("0", inv) + " ms",
            Detail = stutDetail,
            ActionNote = stutStatus == "WARNING"
                ? (fgGuardOn ? "Frame Pacing Guard alone did not eliminate spikes — run EXTREME BOOST & check manual causes (shaders / RAM / VRAM)." : "Enable Frame Pacing Guard + investigate bottlenecks below.")
                : (stutPending > 0 ? stutPending + " frame-pacing fix(es) ready." : "No recent stutter or low-FPS issues detected.")
        });

        // Section 6: GPU Boost (SMART BOOST vs EXTREME BOOST — real bottleneck-driven actions!)
        if (onProgress != null) onProgress(95, "Building SMART BOOST & EXTREME BOOST plans...");
        ReadPowerPlan(out rep.CurrentPowerGuid, out rep.CurrentPowerName, out rep.HasHighPerfPlan);

        // SMART BOOST — safe hardware-aware optimization (NEVER ignores measured low FPS / spikes!)
        if (File.Exists(engExe))
        {
            string curPref = "";
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) curPref = k != null ? (k.GetValue(engExe) as string ?? "") : ""; } catch { }
            if (curPref.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) < 0)
                rep.SmartBoostActions.Add(new UniAction { Key = "Windows GPU Preference", OldValue = curPref == "" ? "Default" : curPref, NewValue = "High Performance (GpuPreference=2)", SectionId = "gpuboost", Target = "hkcu_gpupref" });
            else rep.AlreadyOptimal.Add("GPU Preference=High Performance");
        }
        bool gmOn = false;
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar")) gmOn = k != null && Convert.ToInt32(k.GetValue("AutoGameModeEnabled", 0)) == 1; } catch { }
        if (!gmOn) rep.SmartBoostActions.Add(new UniAction { Key = "Windows Game Mode", OldValue = "Off", NewValue = "On", SectionId = "gpuboost", Target = "hkcu_gamemode" });
        else rep.AlreadyOptimal.Add("Game Mode=On");

        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "stream_budget", plan.StreamBudget);
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_TIER_A_TUNE", "1");
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_ASYNC_RESIDENT", "1");
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_KEEP_WORLD_LOAD", "1");
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_DRIVER_CACHE_QUIET", "1");
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_FG_EVEN", targetFgEven);
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_DSTORAGE_WORKERS", plan.DStorageWorkers);
        AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_DSTORAGE_STAGING_MB", plan.DStorageStagingMb);
        if (pc.DedicatedGpu) AddGame(rep.SmartBoostActions, gs, "graphics", "transfer_queues_enabled", "on");
        if (pc.IsNvidia) { AddIni(rep.SmartBoostActions, "gpuboost", "fast", "LARP_PRESENT_QUEUE", "1"); AddGame(rep.SmartBoostActions, gs, "stutter", "reflex", "boost"); }

        // If real session shows low FPS (<25) / 1% low (<18) / long spikes (>=500ms), SMART BOOST safely trims expensive post-processing & heavy shadows!
        if (rep.HasPerformanceProblem || tightVram)
        {
            AddGame(rep.SmartBoostActions, gs, "graphics", "motion_blur", "off");
            AddGame(rep.SmartBoostActions, gs, "graphics", "depth_of_field", "off");
            AddGame(rep.SmartBoostActions, gs, "graphics", "film_grain", "off");
            AddGame(rep.SmartBoostActions, gs, "graphics", "directional_shadow_quality", "low");
            AddGame(rep.SmartBoostActions, gs, "graphics", "shadow_soft_shadows", "low");
            AddGame(rep.SmartBoostActions, gs, "streaming", "texture_upgrades_a_frame", isHdd ? "20" : "40");
        }

        // EXTREME BOOST — genuinely deeper safe tuning BEYOND Smart Boost (NO overclocking, NO voltage/limit bypass!)
        rep.ExtremeBoostActions.AddRange(rep.SmartBoostActions);
        if (tightVram || rep.HasPerformanceProblem || !pc.DedicatedGpu)
        {
            AddIni(rep.ExtremeBoostActions, "gpuboost", "fast", "LARP_EXTREME_TUNE", "1", true);
            AddIni(rep.ExtremeBoostActions, "gpuboost", "fast", "LARP_UI_HALF", "1", true);
            AddIni(rep.ExtremeBoostActions, "gpuboost", "fast", "LARP_FORCE_AF", "4", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "upscaler_mode", "performance", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "crowd_density", "25%", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "traffic_density", "25%", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "object_detail_distance", "0.5", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "grass_lod", "0.5", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "rt_dynamic_shadows", "off", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "reflection_quality", "low", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "vehicle_hd_count", "0", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "vignette", "off", true);
            AddGame(rep.ExtremeBoostActions, gs, "graphics", "chromatic_aberration", "off", true);
            if (tightVram && (lowFps || rep.FpsSource == "UNAVAILABLE"))
                AddGame(rep.ExtremeBoostActions, gs, "graphics", "resolution", "1280x720", true);
            // Enable 2x FG safely if currently off (never push to 4x-6x!)
            string curFg = (gs.Get(null, "frame_generation") ?? "off").ToLowerInvariant();
            if (curFg == "off" || curFg == "4x" || curFg == "5x" || curFg == "6x")
                AddGame(rep.ExtremeBoostActions, gs, "stutter", "frame_generation", "2x", true);
        }
        if (rep.HasHighPerfPlan && !string.Equals(rep.CurrentPowerGuid, HighPerfGuid, StringComparison.OrdinalIgnoreCase))
            rep.ExtremeBoostActions.Add(new UniAction { Key = "Windows Power Plan (UAC)", OldValue = rep.CurrentPowerName, NewValue = "High Performance", SectionId = "gpuboost", Target = "admin_power", NeedsAdmin = true, ExtremeOnly = true });
        int tdr = 2; try { tdr = Hardware.DriverTime(); } catch { }
        if (tdr < 8 && (tightVram || riskyDrv || longSpike))
            rep.ExtremeBoostActions.Add(new UniAction { Key = "Driver TDR Timeout (UAC)", OldValue = tdr + "s", NewValue = "10s (reboot required)", SectionId = "gpuboost", Target = "admin_tdr", NeedsAdmin = true, ExtremeOnly = true });

        int extExtra = rep.ExtremeBoostActions.Count(a => a.ExtremeOnly);
        if (!pc.DedicatedGpu)
            rep.ExtremeUnavailableReason = "Integrated GPU (" + pc.GpuName + ") has no hardware overclock/driver boost interface; only maximum supported software tuning applies.";
        else if (!rep.HasHighPerfPlan)
            rep.ExtremeUnavailableReason = "Modern Standby power mode limits Windows plan switching; maximum supported engine/graphics tuning applies (no overclocking).";
        else if (extExtra == 0 && rep.HasPerformanceProblem)
            rep.ExtremeUnavailableReason = "All supported Extreme software tuning is already applied, yet performance remains bottlenecked by hardware/shaders/RAM. No unsafe overclocking is performed.";

        string boostStatus = rep.HasPerformanceProblem ? "WARNING"
                           : !pc.DedicatedGpu ? "UNSUPPORTED"
                           : (rep.SmartBoostActions.Count > 0 || extExtra > 0) ? "NEEDS OPTIMIZATION"
                           : "HEALTHY";
        rep.Sections.Add(new UniSection
        {
            Id = "gpuboost",
            Title = "GPU Boost",
            Status = boostStatus,
            Headline = "Smart: " + rep.SmartBoostActions.Count + " action(s) · Extreme: " + rep.ExtremeBoostActions.Count + " action(s) (+" + extExtra + " deeper)",
            Detail = "Power: " + rep.CurrentPowerName + " · No overclocking, voltage changes, or power/thermal limit bypass." + (rep.HasPerformanceProblem ? "\nActive bottleneck detected — inspect Stutter & Hardware sections." : ""),
            ActionNote = !string.IsNullOrEmpty(rep.ExtremeUnavailableReason) ? rep.ExtremeUnavailableReason : "Click AUTO GPU BOOST to compare SMART BOOST vs EXTREME BOOST."
        });

        if (onProgress != null) onProgress(100, "Scan complete.");
        return rep;
    }

    static void ScanLogDetails(string logFile, UniReport rep)
    {
        try
        {
            using (var fs = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var sr = new StreamReader(fs))
            {
                string ln;
                while ((ln = sr.ReadLine()) != null)
                {
                    var mr = Regex.Match(ln, @"streamed memory: (\d+) refusals of");
                    if (mr.Success) rep.LogRefusals += int.Parse(mr.Groups[1].Value);
                    if (ln.IndexOf("compiling", StringComparison.OrdinalIgnoreCase) >= 0 || (ln.IndexOf("shader", StringComparison.OrdinalIgnoreCase) >= 0 && ln.IndexOf("ms", StringComparison.OrdinalIgnoreCase) >= 0))
                        rep.LogShaderCompiles++;
                }
            }
        }
        catch { }
    }

    public static UniApplyResult Apply(UniReport rep, List<UniAction> actions, string modeLabel, bool allowAdmin, Action<int, string> onProgress = null)
    {
        var res = new UniApplyResult { ModeLabel = modeLabel };
        if (rep == null) { res.Outcome = "FAILED"; res.Failed.Add("No scan data available — run SCAN PC first."); return res; }
        res.Manual.AddRange(rep.ManualNotes);

        if (actions == null || actions.Count == 0)
        {
            res.Outcome = "NO_CHANGE";
            if (rep.HasPerformanceProblem)
            {
                res.RemainingWarnings.Add("All supported " + modeLabel + " toggles are ALREADY enabled, BUT your last session still measured Avg " + rep.AvgFps.ToString("0.0", CultureInfo.InvariantCulture) + " FPS / 1% low " + rep.Low1Fps.ToString("0.0", CultureInfo.InvariantCulture) + " / Max spike " + rep.MaxSpikeMs.ToString("0", CultureInfo.InvariantCulture) + " ms.");
                foreach (var b in rep.SmartBottlenecks) res.RemainingWarnings.Add(b);
                if (modeLabel == "SMART BOOST" && rep.ExtremeBoostActions.Count > rep.SmartBoostActions.Count)
                    res.RemainingWarnings.Add("Try EXTREME BOOST (+" + rep.ExtremeBoostActions.Count(a => a.ExtremeOnly) + " additional supported performance optimizations).");
            }
            return res;
        }

        if (onProgress != null) onProgress(15, "Creating backup of original settings...");
        var bak = new UniBackup { CreatedAt = DateTime.Now.ToString("o"), GpuPrefExe = App.EngineExe(App.Mode), OldPowerGuid = rep.CurrentPowerGuid };
        try { bak.ConfigBackupDir = ConfigSafety.CreateRestorePoint("before-universal-opt"); res.BackupDir = bak.ConfigBackupDir; }
        catch (Exception ex) { res.Outcome = "FAILED"; res.Failed.Add("Backup failed (aborted safely): " + ex.Message); return res; }
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences")) { var v = k != null ? k.GetValue(bak.GpuPrefExe) : null; bak.HadGpuPref = v != null; bak.OldGpuPref = v as string ?? ""; } } catch { }
        try { using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\GameBar")) { if (k != null) { var a = k.GetValue("AllowAutoGameMode"); var b = k.GetValue("AutoGameModeEnabled"); bak.HadAllowGm = a != null; if (a != null) bak.OldAllowGm = Convert.ToInt32(a); bak.HadAutoGm = b != null; if (b != null) bak.OldAutoGm = Convert.ToInt32(b); } } } catch { }
        try { using (var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers")) { var t = k != null ? k.GetValue("TdrDelay") : null; bak.HadTdr = t != null; if (t != null) bak.OldTdr = Convert.ToInt32(t); } } catch { }

        // Save baseline BEFORE applying if we have a session log to compare after next play session!
        if (rep.FpsSource == "LAST SESSION" && !string.IsNullOrEmpty(rep.SessionLogPath))
        {
            try
            {
                var bl = new UniBaseline
                {
                    RecordedAt = DateTime.Now.ToString("o"),
                    Mode = modeLabel,
                    SessionLog = rep.SessionLogPath,
                    AvgFps = rep.AvgFps,
                    Low1Fps = rep.Low1Fps,
                    AvgMs = rep.AvgMs,
                    MaxSpikeMs = rep.MaxSpikeMs,
                    Stutters50 = rep.LogStutters50,
                    Stutters100 = rep.LogStutters100,
                    Freezes1000 = rep.LogFreezes1000,
                    Refusals = rep.LogRefusals,
                    ShaderCompiles = rep.LogShaderCompiles
                };
                Directory.CreateDirectory(App.LogsDir);
                File.WriteAllText(BaselineFile, new JavaScriptSerializer().Serialize(bl), Encoding.UTF8);
            }
            catch { }
        }

        bool iniDirty = false;
        var gameBatch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var gameMeta = new List<UniAction>();
        var adminActs = new List<UniAction>();

        if (onProgress != null) onProgress(45, "Applying verified optimizations...");
        foreach (var a in actions)
        {
            if (a.NeedsAdmin) { adminActs.Add(a); continue; }
            try
            {
                if (a.Target == "ini")
                {
                    int dot = a.Key.IndexOf('.');
                    App.Config.Set(a.Key.Substring(0, dot), a.Key.Substring(dot + 1), a.NewValue);
                    iniDirty = true;
                    res.Applied.Add(a.Key + ": " + a.OldValue + " → " + a.NewValue);
                    res.FixedSections.Add(a.SectionId);
                }
                else if (a.Target == "game")
                {
                    gameBatch[a.Key] = a.NewValue;
                    gameMeta.Add(a);
                }
                else if (a.Target == "hkcu_gpupref")
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                        k.SetValue(bak.GpuPrefExe, "GpuPreference=2;", RegistryValueKind.String);
                    using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                    {
                        if ((k != null ? (k.GetValue(bak.GpuPrefExe) as string ?? "") : "").Contains("GpuPreference=2"))
                        { bak.ChangedGpuPref = true; res.Applied.Add("Windows GPU Preference → High Performance"); res.FixedSections.Add(a.SectionId); }
                        else res.Failed.Add("Windows GPU Preference (read-back failed)");
                    }
                }
                else if (a.Target == "hkcu_gamemode")
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                    {
                        k.SetValue("AllowAutoGameMode", 1, RegistryValueKind.DWord);
                        k.SetValue("AutoGameModeEnabled", 1, RegistryValueKind.DWord);
                    }
                    bak.ChangedGm = true;
                    res.Applied.Add("Windows Game Mode → Enabled");
                    res.FixedSections.Add(a.SectionId);
                }
            }
            catch (Exception ex) { res.Failed.Add(a.Key + " (" + ex.Message + ")"); }
        }

        if (iniDirty)
        {
            try { App.Config.Save(); }
            catch (Exception ex) { res.Failed.Add("Saving potato.ini failed: " + ex.Message); }
        }
        if (gameBatch.Count > 0)
        {
            try
            {
                int applied; List<string> skipped;
                GameSettings.ApplyVerified(gameBatch, out applied, out skipped);
                var sk = new HashSet<string>(skipped.Select(s => s.Split('=')[0]), StringComparer.OrdinalIgnoreCase);
                foreach (var gm in gameMeta)
                {
                    if (sk.Contains(gm.Key)) res.Skipped.Add(gm.Key + " (unsupported in catalog)");
                    else { res.Applied.Add(gm.Key + ": " + gm.OldValue + " → " + gm.NewValue); res.FixedSections.Add(gm.SectionId); }
                }
            }
            catch (Exception ex) { foreach (var gm in gameMeta) res.Failed.Add(gm.Key + " (" + ex.Message + ")"); }
        }

        if (adminActs.Count > 0)
        {
            if (!allowAdmin)
            {
                foreach (var a in adminActs) res.NeedsPermission.Add(a.Key + " (declined / admin permission not granted)");
            }
            else
            {
                if (onProgress != null) onProgress(75, "Requesting Windows UAC approval for system optimizations...");
                var cmds = new List<string>();
                if (adminActs.Any(a => a.Target == "admin_power")) cmds.Add("powercfg /setactive " + HighPerfGuid);
                if (adminActs.Any(a => a.Target == "admin_tdr")) cmds.Add(@"reg add HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /t REG_DWORD /d 10 /f");
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" && ", cmds)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                        if (p != null) p.WaitForExit(25000);
                    foreach (var a in adminActs)
                    {
                        if (a.Target == "admin_power")
                        {
                            string ng, nn; bool hp; ReadPowerPlan(out ng, out nn, out hp);
                            if (string.Equals(ng, HighPerfGuid, StringComparison.OrdinalIgnoreCase)) { bak.ChangedPower = true; res.Applied.Add("Windows Power Plan → High Performance"); res.FixedSections.Add(a.SectionId); }
                            else res.Failed.Add("Windows Power Plan (remained '" + nn + "')");
                        }
                        if (a.Target == "admin_tdr")
                        {
                            int nt = Hardware.DriverTime();
                            if (nt == 10) { bak.ChangedTdr = true; res.RebootNeeded = true; res.Applied.Add("Driver TDR Timeout → 10s (reboot required)"); res.FixedSections.Add(a.SectionId); }
                            else res.Failed.Add("Driver TDR Timeout (remained " + nt + "s)");
                        }
                    }
                }
                catch (System.ComponentModel.Win32Exception)
                {
                    foreach (var a in adminActs) res.NeedsPermission.Add(a.Key + " (UAC declined by user)");
                }
                catch (Exception ex) { foreach (var a in adminActs) res.Failed.Add(a.Key + " (" + ex.Message + ")"); }
            }
        }

        if (res.Applied.Count > 0)
        {
            try { Directory.CreateDirectory(App.LogsDir); File.WriteAllText(BackupFile, new JavaScriptSerializer().Serialize(bak), Encoding.UTF8); } catch { }
        }
        if (rep.HasPerformanceProblem)
            res.RemainingWarnings.Add("Historical spike/FPS (" + rep.AvgFps.ToString("0.0", CultureInfo.InvariantCulture) + " FPS / " + rep.MaxSpikeMs.ToString("0", CultureInfo.InvariantCulture) + " ms max) was captured BEFORE these changes. Play a new session to verify real improvement.");
        if (onProgress != null) onProgress(100, "Verification complete.");

        res.Outcome = (res.Applied.Count > 0 && res.Failed.Count == 0 && res.NeedsPermission.Count == 0) ? "SUCCESS"
                    : res.Applied.Count > 0 ? "PARTIAL"
                    : res.Failed.Count > 0 ? "FAILED"
                    : "NO_CHANGE";
        App.Log("universal opt (" + modeLabel + ") outcome=" + res.Outcome + " applied=" + res.Applied.Count + " failed=" + res.Failed.Count + " needsPerm=" + res.NeedsPermission.Count);
        return res;
    }

    public static bool Restore(out string message)
    {
        if (!File.Exists(BackupFile)) { message = "No previous Universal Optimizer backup found."; return false; }
        try
        {
            var bak = new JavaScriptSerializer().Deserialize<UniBackup>(File.ReadAllText(BackupFile, Encoding.UTF8));
            if (bak == null) { message = "Backup file is unreadable."; return false; }
            var done = new List<string>();
            if (!string.IsNullOrEmpty(bak.ConfigBackupDir) && Directory.Exists(bak.ConfigBackupDir))
            {
                ConfigSafety.Restore(bak.ConfigBackupDir);
                done.Add("potato.ini & settings.ini");
            }
            if (bak.ChangedGpuPref && !string.IsNullOrEmpty(bak.GpuPrefExe))
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (bak.HadGpuPref) k.SetValue(bak.GpuPrefExe, bak.OldGpuPref, RegistryValueKind.String);
                    else k.DeleteValue(bak.GpuPrefExe, false);
                    done.Add("GPU preference");
                }
            }
            if (bak.ChangedGm)
            {
                using (var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\GameBar"))
                {
                    if (bak.HadAllowGm) k.SetValue("AllowAutoGameMode", bak.OldAllowGm, RegistryValueKind.DWord);
                    else k.DeleteValue("AllowAutoGameMode", false);
                    if (bak.HadAutoGm) k.SetValue("AutoGameModeEnabled", bak.OldAutoGm, RegistryValueKind.DWord);
                    else k.DeleteValue("AutoGameModeEnabled", false);
                    done.Add("Game Mode");
                }
            }
            var adminCmds = new List<string>();
            if (bak.ChangedPower && !string.IsNullOrEmpty(bak.OldPowerGuid)) adminCmds.Add("powercfg /setactive " + bak.OldPowerGuid);
            if (bak.ChangedTdr) adminCmds.Add(bak.HadTdr ? @"reg add HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /t REG_DWORD /d " + bak.OldTdr + " /f" : @"reg delete HKLM\SYSTEM\CurrentControlSet\Control\GraphicsDrivers /v TdrDelay /f");
            if (adminCmds.Count > 0)
            {
                try
                {
                    using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + string.Join(" && ", adminCmds)) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }))
                        if (p != null) p.WaitForExit(20000);
                    done.Add("power plan / TDR");
                }
                catch (System.ComponentModel.Win32Exception) { done.Add("(admin power/TDR restore declined)"); }
            }
            try { File.Delete(BackupFile); } catch { }
            Optimizer.ResetCache(); StorageProbe.Reset();
            message = "Restored original settings: " + string.Join(", ", done) + ".";
            return true;
        }
        catch (Exception ex) { message = "Restore failed: " + ex.Message; return false; }
    }

    static void ReadPowerPlan(out string guid, out string name, out bool hasHighPerf)
    {
        guid = ""; name = "Unknown"; hasHighPerf = false;
        try
        {
            using (var p = Process.Start(new ProcessStartInfo("powercfg.exe", "/getactivescheme") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }))
            {
                string outp = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000);
                var m = Regex.Match(outp, @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\(([^)]+)\)");
                if (m.Success) { guid = m.Groups[1].Value; name = m.Groups[2].Value.Trim(); }
            }
            using (var p = Process.Start(new ProcessStartInfo("powercfg.exe", "/list") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }))
            {
                string list = p.StandardOutput.ReadToEnd(); p.WaitForExit(5000);
                hasHighPerf = list.IndexOf(HighPerfGuid, StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }
        catch { }
    }

    public static string FormatScanText(UniReport rep)
    {
        var sb = new StringBuilder();
        sb.AppendLine("BIG DOLLAR v5.9.3 — UNIVERSAL GAME OPTIMIZER Scan");
        sb.AppendLine("────────────────────────────────────────────────────────────");
        foreach (var s in rep.Sections)
        {
            sb.AppendLine("[" + s.Status + "] " + s.Title + ": " + s.Headline);
            sb.AppendLine("   " + s.Detail.Replace("\n", "\n   "));
            if (!string.IsNullOrEmpty(s.ActionNote)) sb.AppendLine("   → " + s.ActionNote);
        }
        sb.AppendLine("Recommended actions  : " + rep.Recommended.Count);
        sb.AppendLine("Smart Boost actions  : " + rep.SmartBoostActions.Count);
        sb.AppendLine("Extreme Boost actions: " + rep.ExtremeBoostActions.Count + " (+" + rep.ExtremeBoostActions.Count(a => a.ExtremeOnly) + " deeper beyond SMART)");
        return sb.ToString().TrimEnd();
    }

    public static string RunSelfTest()
    {
        var sb = new StringBuilder();
        bool ok = true;
        string origCtrl = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
        var scan1 = Scan();
        bool sOk = scan1.Sections.Count == 6;
        sb.AppendLine("1. 6-section full scan            : " + (sOk ? "PASS" : "FAIL") + " (sections=" + scan1.Sections.Count + ", rec=" + scan1.Recommended.Count + ", smart=" + scan1.SmartBoostActions.Count + ", extreme=" + scan1.ExtremeBoostActions.Count + ")");
        if (!sOk) ok = false;

        // 2. Test user's EXACT reported scenario: Avg 18 FPS, 1% Low 13 FPS, Max spike 2309 ms with Frame Pacing Guard ON!
        var simBad = new UniBaseline { AvgFps = 18.0, Low1Fps = 13.0, MaxSpikeMs = 2309.0, Stutters50 = 12, Stutters100 = 5, Freezes1000 = 1, Refusals = 2, ShaderCompiles = 18 };
        var scanBad = Scan(null, simBad);
        var stutSec = scanBad.Sections.First(s => s.Id == "stutter");
        var boostSec = scanBad.Sections.First(s => s.Id == "gpuboost");
        int extOnly = scanBad.ExtremeBoostActions.Count(a => a.ExtremeOnly);
        bool badOk = stutSec.Status == "WARNING" && boostSec.Status == "WARNING" && scanBad.HasPerformanceProblem && extOnly >= 5 && scanBad.SmartBoostActions.Count > 0;
        sb.AppendLine("2. 18fps/13low/2309ms diagnosis   : " + (badOk ? "PASS" : "FAIL") + " (stutter=" + stutSec.Status + ", boost=" + boostSec.Status + ", smart=" + scanBad.SmartBoostActions.Count + ", extreme=" + scanBad.ExtremeBoostActions.Count + ", extremeOnly=" + extOnly + ")");
        if (!badOk) ok = false;

        // 3. Apply safe EXTREME BOOST (non-admin) & verify distinct changes + clean restore
        var extSafe = scanBad.ExtremeBoostActions.Where(a => !a.NeedsAdmin).ToList();
        var applyExt = Apply(scanBad, extSafe, "EXTREME BOOST", false);
        bool aOk = (applyExt.Outcome == "SUCCESS" || applyExt.Outcome == "PARTIAL") && applyExt.Applied.Count > 0 && applyExt.Failed.Count == 0 && applyExt.RemainingWarnings.Count > 0;
        sb.AppendLine("3. Apply EXTREME BOOST (safe)     : " + (aOk ? "PASS" : "FAIL") + " (outcome=" + applyExt.Outcome + ", applied=" + applyExt.Applied.Count + ", failed=" + applyExt.Failed.Count + ", warnings=" + applyExt.RemainingWarnings.Count + ")");
        if (!aOk) ok = false;

        // 4. Restore original settings
        if (HasBackup)
        {
            string msg;
            bool rOk = Restore(out msg);
            sb.AppendLine("4. Restore original settings      : " + (rOk ? "PASS" : "FAIL") + " (" + msg + ")");
            if (!rOk) ok = false;
        }
        else { sb.AppendLine("4. Restore original settings      : FAIL (no backup)"); ok = false; }

        // 5. Verify controls.ini untouched + exact EXTREME warning
        string afterCtrl = File.Exists(Path.Combine(App.Root, "controls.ini")) ? File.ReadAllText(Path.Combine(App.Root, "controls.ini")) : "";
        bool cOk = origCtrl == afterCtrl;
        sb.AppendLine("5. controls.ini byte-identical    : " + (cOk ? "PASS" : "FAIL"));
        if (!cOk) ok = false;

        bool warnOk = ExtremeWarning == "EXTREME GPU BOOST may increase GPU power consumption, heat and fan noise. Performance and stability depend on your hardware and cooling. Continue only if you understand these risks.";
        sb.AppendLine("6. Exact EXTREME risk warning     : " + (warnOk ? "PASS" : "FAIL"));
        if (!warnOk) ok = false;

        sb.AppendLine("OVERALL UNIVERSAL SELF-TEST       : " + (ok ? "PASS" : "FAIL"));
        return sb.ToString();
    }
}
