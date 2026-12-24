using System;
using System.Collections.Generic;

// ============================================================================
// V11.10.0 临时自检：PetBehavior 纯逻辑 + PetWhaleLines 场景池。
// 编译：csc /nologo /target:exe /out:PetBehaviorTest.exe Program.cs ../PetBehavior.cs ../PetWhaleLines.cs
// 退出码 0 = 全部通过；1 = 有失败断言。不进入宿主 Build.ps1 编译清单。
// ============================================================================

internal static class PetBehaviorTest
{
    private static int _fail;
    private static int _pass;

    private static void Check(bool cond, string name)
    {
        if (cond) { _pass++; Console.WriteLine("  PASS  " + name); }
        else { _fail++; Console.WriteLine("  FAIL  " + name); }
    }

    private static void Main()
    {
        const long T0 = 10_000_000_000L;
        const string Today = "2026-12-23";
        const string Tomorrow = "2026-12-24";
        const string Yesterday = "2026-12-22";

        // ---- 1) 连点躺平：3 次不触发，第 4 次触发；窗口外旧点击被裁 ----
        Console.WriteLine("[连点躺平]");
        var clicks = new List<long>();
        Check(PetBehavior.AddClick(clicks, T0) == 1, "click 1 -> count 1");
        Check(PetBehavior.AddClick(clicks, T0 + 100) == 2, "click 2 -> count 2");
        Check(PetBehavior.AddClick(clicks, T0 + 200) == 3, "click 3 -> count 3");
        Check(!PetBehavior.LieDownTriggered(3), "3 次不触发躺平");
        Check(PetBehavior.AddClick(clicks, T0 + 300) == 4, "click 4 -> count 4");
        Check(PetBehavior.LieDownTriggered(4), "4 次触发躺平");

        var clicks2 = new List<long>();
        PetBehavior.AddClick(clicks2, T0);
        PetBehavior.AddClick(clicks2, T0 + PetBehavior.ClickWindowMs + 100);
        Check(clicks2.Count == 1, "窗口外旧点击被裁剪");

        // ---- 2) fat / jing 计数：当日累计；跨日清零并留存昨日计数 ----
        Console.WriteLine("[叫法计数]");
        var d = new PetBehaviorData();
        PetBehavior.RecordFat(d, T0, Today);
        PetBehavior.RecordFat(d, T0, Today);
        PetBehavior.RecordFat(d, T0, Today);
        Check(d.FatCount == 3, "当日 fatCount=3");
        PetBehavior.RecordFat(d, T0, Tomorrow);
        Check(d.FatCount == 1, "跨日 fatCount 清零后 +1");
        Check(d.PrevFatCount == 3, "跨日留存 PrevFatCount=3");

        PetBehavior.RecordJing(d, T0, Today);
        PetBehavior.RecordJing(d, T0, Today);
        Check(d.JingCount == 2, "当日 jingCount=2");
        PetBehavior.RecordJing(d, T0, Tomorrow);
        Check(d.JingCount == 1 && d.PrevJingCount == 2, "跨日 jingCount 清零并留存");

        // ---- 3) 触摸分区 ----
        Console.WriteLine("[触摸分区]");
        Check(PetBehavior.TouchZone(0.10) == "head", "0.10 → 头");
        Check(PetBehavior.TouchZone(0.34) == "body", "0.34 → 身体（边界）");
        Check(PetBehavior.TouchZone(0.50) == "body", "0.50 → 身体");
        Check(PetBehavior.TouchZone(0.67) == "legs", "0.67 → 腿（边界）");
        Check(PetBehavior.TouchZone(0.90) == "legs", "0.90 → 腿");

        var head = PetBehavior.ApplyTouch("head", 0.0);
        Check(head.IntimacyDelta == 5 && head.LineScene == "touchHead", "头 +5");
        var body = PetBehavior.ApplyTouch("body", 0.0);
        Check(body.IntimacyDelta == 10 && body.LineScene == "touchBody", "身体 +10");
        var shy = PetBehavior.ApplyTouch("legs", 0.20);
        Check(shy.IntimacyDelta == 10 && shy.LineScene == "legShy", "腿 30% 害羞 +10");
        var angry = PetBehavior.ApplyTouch("legs", 0.35);
        Check(angry.IntimacyDelta == -5 && angry.LineScene == "legAngry", "腿 7% 生气 -5");
        var norm = PetBehavior.ApplyTouch("legs", 0.80);
        Check(norm.IntimacyDelta == 0 && norm.LineScene == "legNormal", "腿 63% 普通 +0");

        // ---- 4) 打工 roll 边界 / 睡觉回能 ----
        Console.WriteLine("[打工 / 睡觉]");
        Check(PetBehavior.WorkRoll(0.49, 0.5) == true, "roll 0.49 → 成功");
        Check(PetBehavior.WorkRoll(0.51, 0.5) == false, "roll 0.51 → 失败");
        Check(PetBehavior.SleepEnergyGain(30) == 4, "睡 30s 精力 +4");
        Check(PetBehavior.SleepEnergyGain(60) == 8, "睡 60s 精力 +8");

        // ---- 5) 问候裁决 ----
        Console.WriteLine("[问候裁决]");
        var g = new PetBehaviorData();
        Check(PetBehavior.DecideGreeting(g, T0, Today) == PetGreetKind.First, "首见 → First");
        g.FirstSeenMs = T0;
        g.LastSeenMs = T0 - PetBehavior.ReunitedMs - 1000;
        Check(PetBehavior.DecideGreeting(g, T0, Today) == PetGreetKind.Reunited, "久别 → Reunited");
        g.LastSeenMs = T0;
        g.GreetDate = "";
        g.PrevFatCount = 3;
        Check(PetBehavior.DecideGreeting(g, T0, Today) == PetGreetKind.Cold, "昨日 fat≥3 → Cold");
        g.PrevFatCount = 0;
        g.PrevJingCount = 3;
        Check(PetBehavior.DecideGreeting(g, T0, Today) == PetGreetKind.Warm, "昨日 jing≥3 → Warm");
        g.GreetDate = Today;
        Check(PetBehavior.DecideGreeting(g, T0, Today) == PetGreetKind.None, "当日已播报 → None");

        // 跨日加载归一：昨日 fat=3 且今日未新记录 → 留存 PrevFatCount 并可出 Cold。
        var g2 = new PetBehaviorData { FatDate = Yesterday, FatCount = 3, FirstSeenMs = T0, LastSeenMs = T0 };
        PetBehavior.NormalizeDaily(g2, Today);
        Check(g2.FatCount == 0 && g2.PrevFatCount == 3, "加载归一：昨日 fat 留存 Prev");
        Check(PetBehavior.DecideGreeting(g2, T0, Today) == PetGreetKind.Cold, "归一后 Cold 可读昨日计数");

        // ---- 6) 序列化往返 ----
        Console.WriteLine("[序列化]");
        var map = PetBehavior.ToMap(d);
        var p = PetBehavior.Parse(map, T0);
        Check(p.FatCount == d.FatCount && p.PrevFatCount == d.PrevFatCount &&
              p.JingCount == d.JingCount && p.PrevJingCount == d.PrevJingCount, "ToMap/Parse 往返一致");

        // ---- 7) jyn 单击动作概率 ----
        Console.WriteLine("[jyn 动作轨]");
        Check(PetBehavior.PickJynClickAction("jyn-anyejinjin", 0.20) == "angry", "暗夜 30% angry");
        Check(PetBehavior.PickJynClickAction("jyn-anyejinjin", 0.50) == "", "暗夜 70% 无动作");
        Check(PetBehavior.PickJynClickAction("jyn-lanhainishang", 0.20) == "lift_skirt", "蓝海 30% lift_skirt");
        Check(PetBehavior.PickJynClickAction("jyn-bingjing", 0.20) == "staff", "冰晶 1/3 staff");
        Check(PetBehavior.PickJynClickAction("jyn-bingjing", 0.50) == "angry", "冰晶 2/3 angry");
        Check(PetBehavior.PickJynClickAction("jyn-bingjing", 0.90) == "tsundere", "冰晶 末段 tsundere");

        // ---- 8) 新场景台词池非空 ----
        Console.WriteLine("[台词池]");
        string[] scenes =
        {
            "lie", "lieWake", "fat", "jing", "shy", "reunited", "greetCold", "greetWarm",
            "touchHead", "touchBody", "legShy", "legAngry", "legNormal", "skinChange",
            "workSuccess", "workFail"
        };
        var rng = new Random(20261223);
        foreach (string sc in scenes)
            Check(!string.IsNullOrEmpty(PetWhaleLines.Pick(sc, rng)), "场景 " + sc + " 有台词");

        Console.WriteLine();
        Console.WriteLine("RESULT: {0} passed, {1} failed", _pass, _fail);
        Environment.ExitCode = _fail == 0 ? 0 : 1;
    }
}
