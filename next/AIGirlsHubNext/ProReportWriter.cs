using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AIGirlsHubNext;

/// <summary>专业模式记录报告：内联 CSS + SVG，包含与专业模式界面相同的静态信息与全部曲线。</summary>
public static class ProReportWriter
{
    public static string ReportsDir => ReportWriter.ReportsDir;

    private static string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "");

    public static string Write(ProRecorder rec, string? path = null)
    {
        Directory.CreateDirectory(ReportsDir);
        path ??= Path.Combine(ReportsDir, "专业模式记录-" + rec.StartedAt.ToString("yyyyMMdd-HHmmss") + ".html");
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
        sb.Append("<title>专业模式记录报告</title><style>");
        sb.Append("body{margin:0;background:#080e1a;color:#e5edf7;font:14px/1.65 'Microsoft YaHei',system-ui,sans-serif}");
        sb.Append(".wrap{max-width:1180px;margin:0 auto;padding:26px 20px 60px}");
        sb.Append("h1{font-size:22px;margin:0 0 4px;color:#39d5ff}.sub{color:#8a9bb3;font-size:12.5px}");
        sb.Append("h2{font-size:16px;margin:26px 0 10px;color:#39d5ff;border-left:4px solid #39d5ff;padding-left:8px}");
        sb.Append("h3{font-size:13px;margin:16px 0 6px;color:#cfe6ff}");
        sb.Append(".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(220px,1fr));gap:10px;margin:10px 0}");
        sb.Append(".card{background:#111827;border:1px solid #1f2937;border-radius:10px;padding:12px 14px;margin:10px 0}");
        sb.Append(".kv{display:grid;grid-template-columns:170px 1fr;gap:4px 10px;font-size:12.5px}");
        sb.Append(".kv .k{color:#8a9bb3}.kv .v{color:#e5edf7;word-break:break-all}");
        sb.Append("table{border-collapse:collapse;width:100%;font-size:12px;margin:6px 0}");
        sb.Append("th,td{border:1px solid #1f2937;padding:5px 8px;text-align:left;vertical-align:top}");
        sb.Append("th{color:#8a9bb3;background:#0d1524;font-weight:600}td{color:#dbe7f5}");
        sb.Append(".chart{background:#111827;border:1px solid #1f2937;border-radius:10px;padding:10px 12px;margin:8px 0}");
        sb.Append(".chart .t{display:flex;justify-content:space-between;gap:10px;font-size:12.5px;color:#dbe7f5}");
        sb.Append(".chart .t b{color:#39d5ff;font-weight:600}.chart .s{color:#8a9bb3;font-size:11.5px;margin-top:2px}");
        sb.Append("svg{width:100%;height:100px;display:block;margin-top:4px}");
        sb.Append("footer{color:#5b6b82;font-size:12px;margin-top:24px}");
        sb.Append("</style></head><body><div class=\"wrap\">");

        var ctx = rec.Context;
        var dur = rec.Ticks;
        sb.Append("<h1>专业模式记录报告</h1>");
        sb.Append($"<div class=\"sub\">{rec.StartedAt:yyyy-MM-dd HH:mm:ss} · 时长 {dur} 秒（{dur / 60.0:0.0} 分钟）· 采样 {dur} 条 · 传感器数据源 {E(ctx.SensorSource)} · 由 AI娘集中营 F0.0.5-alpha 生成</div>");

        // 概览
        sb.Append("<h2>硬件配置</h2>");
        sb.Append("<div class=\"grid\">");
        sb.Append($"<div class=\"card\"><h3>处理器</h3>{Kv(ctx.Cpu)}</div>");
        sb.Append($"<div class=\"card\"><h3>主板 / BIOS</h3>{Kv(ctx.Board)}</div>");
        sb.Append($"<div class=\"card\"><h3>内存概况</h3>{Kv(ctx.MemoryInfo)}</div>");
        sb.Append($"<div class=\"card\"><h3>显示器 / 基础数据</h3>{Kv(ctx.Display)}</div>");
        sb.Append("</div>");

        if (ctx.Gpus.Count > 0)
        {
            sb.Append("<h2>显卡信息</h2><div class=\"grid\">");
            for (int i = 0; i < ctx.Gpus.Count; i++)
                sb.Append($"<div class=\"card\"><h3>显卡 #{i + 1}</h3>{Kv(ctx.Gpus[i])}</div>");
            sb.Append("</div>");
        }
        if (ctx.MemoryModules.Count > 0)
        {
            sb.Append("<h2>内存条</h2><div class=\"grid\">");
            for (int i = 0; i < ctx.MemoryModules.Count; i++)
                sb.Append($"<div class=\"card\"><h3>内存条 #{i + 1}</h3>{Kv(ctx.MemoryModules[i])}</div>");
            sb.Append("</div>");
        }

        if (ctx.Disks.Count > 0)
        {
            sb.Append("<h2>磁盘</h2><table><tr><th>状态</th><th>温度</th><th>容量</th><th>型号</th><th>接口</th><th>固件</th><th>序列号</th><th>介质</th><th>通电时间</th><th>剩余寿命</th></tr>");
            foreach (var d in ctx.Disks)
            {
                sb.Append("<tr>");
                sb.Append($"<td>{E(d.Health)}</td><td>{(d.TempC > 0 ? d.TempC.ToString("0") + " °C" : "—")}</td>");
                sb.Append($"<td>{E(HardwareInfo.FmtBytes(d.SizeBytes))}</td><td>{E(d.Model)}</td>");
                sb.Append($"<td>{E(string.IsNullOrEmpty(d.BusType) ? d.Interface : d.BusType)}</td>");
                sb.Append($"<td>{E(d.Firmware)}</td><td>{E(d.Serial)}</td><td>{E(d.MediaType)}</td>");
                sb.Append($"<td>{(d.PowerOnHours >= 0 ? d.PowerOnHours.ToString("0") + " 小时" : "—")}</td>");
                sb.Append($"<td>{(d.Wear >= 0 ? (100 - d.Wear).ToString("0") + " %" : "—")}</td>");
                sb.Append("</tr>");
            }
            sb.Append("</table>");
        }

        // 曲线
        sb.Append("<h2>实时曲线</h2>");
        var cats = new[] { "CPU", "GPU", "内存", "主板", "磁盘", "显示器", "键鼠" };
        int chartCount = 0;
        foreach (var cat in cats)
        {
            var metas = rec.Meta.Where(kv => kv.Value.Category == cat && rec.Series.ContainsKey(kv.Key)).Select(kv => (Key: kv.Key, M: kv.Value)).ToList();
            if (metas.Count == 0) continue;
            sb.Append($"<h2>{E(cat)}</h2>");
            foreach (var grp in metas.GroupBy(x => x.M.Group).OrderBy(g => g.Key))
            {
                if (!string.IsNullOrEmpty(grp.Key)) sb.Append($"<h3>{E(grp.Key)}</h3>");
                foreach (var item in grp.OrderBy(x => x.M.Label))
                {
                    var data = rec.Series[item.Key];
                    var valid = data.Where(v => !double.IsNaN(v) && !double.IsInfinity(v)).ToList();
                    if (valid.Count == 0) continue;
                    var last = valid[^1];
                    var mn = valid.Min(); var mx = valid.Max(); var avg = valid.Average();
                    sb.Append("<div class=\"chart\">");
                    sb.Append($"<div class=\"t\"><b>{E(item.M.Label)}</b><span>当前 {last:0.###} · 最小 {mn:0.###} · 最大 {mx:0.###} · 平均 {avg:0.###}</span></div>");
                    sb.Append("<div class=\"s\">采样 " + valid.Count + " 点</div>");
                    sb.Append(Svg(data, ColorFor(item.Key, item.M.Group)));
                    sb.Append("</div>");
                    chartCount++;
                }
            }
        }
        if (chartCount == 0)
            sb.Append("<div class=\"card\">记录时间太短或没有可用数据。</div>");

        sb.Append($"<footer>每秒采样一条，最多记录 2 小时；共 {dur} 条样本、{chartCount} 条曲线。曲线按数据实际范围自动缩放。</footer>");
        sb.Append("</div></body></html>");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return path;
    }

    private static string ColorFor(string key, string group)
    {
        if (group.Contains("温度")) return "#F59E0B";
        if (group.Contains("占用")) return "#39D5FF";
        if (group.Contains("频率")) return "#4ADE80";
        if (group.Contains("电压")) return "#C084FC";
        if (group.Contains("功耗")) return "#F87171";
        if (group.Contains("风扇")) return "#38BDF8";
        if (key.StartsWith("disp:")) return "#39D5FF";
        if (key.StartsWith("in:")) return "#4ADE80";
        return "#F59E0B";
    }

    private static string Kv(Dictionary<string, string> d)
    {
        var sb = new StringBuilder("<div class=\"kv\">");
        foreach (var kv in d)
            sb.Append($"<div class=\"k\">{E(kv.Key)}</div><div class=\"v\">{E(kv.Value)}</div>");
        sb.Append("</div>");
        return sb.ToString();
    }

    private static string Svg(List<double> data, string color)
    {
        // 保留 NaN 间隙：抽稀到最多 600 点
        int n = data.Count;
        int step = Math.Max(1, n / 600);
        var pts = new List<(int idx, double v)>();
        for (int i = 0; i < n; i += step)
        {
            var v = data[i];
            if (!double.IsNaN(v) && !double.IsInfinity(v)) pts.Add((i, v));
        }
        if (n > 0 && (n - 1) % step != 0 && !double.IsNaN(data[^1]) && !double.IsInfinity(data[^1]))
            pts.Add((n - 1, data[^1]));
        if (pts.Count < 2) return "<div class=\"s\">数据点不足 2 个</div>";

        double mn = pts.Min(p => p.v), mx = pts.Max(p => p.v);
        var span = mx - mn;
        if (span < 1e-9) span = Math.Max(Math.Abs(mx) * 0.02, 0.5);
        var pad = span * 0.15;
        mn -= pad; mx += pad;
        const double W = 1000, H = 100;
        double X(int idx) => n <= 1 ? W / 2 : (double)idx / (n - 1) * W;
        double Y(double v) => H - (v - mn) / (mx - mn) * H;

        var sb = new StringBuilder();
        sb.Append($"<svg viewBox=\"0 0 {W} {H}\" preserveAspectRatio=\"none\">");
        sb.Append("<line x1=\"0\" y1=\"" + (H / 3).ToString("0.#") + "\" x2=\"1000\" y2=\"" + (H / 3).ToString("0.#") + "\" stroke=\"#182338\" stroke-width=\"1\"/>");
        sb.Append("<line x1=\"0\" y1=\"" + (H * 2 / 3).ToString("0.#") + "\" x2=\"1000\" y2=\"" + (H * 2 / 3).ToString("0.#") + "\" stroke=\"#182338\" stroke-width=\"1\"/>");
        sb.Append("<polyline fill=\"none\" stroke=\"" + color + "\" stroke-width=\"1.6\" points=\"");
        foreach (var p in pts) sb.Append(X(p.idx).ToString("0.#") + "," + Y(p.v).ToString("0.#") + " ");
        sb.Append("\"/>");
        sb.Append($"<text x=\"4\" y=\"12\" fill=\"#5b6b82\" font-size=\"10\">{mx:0.##}</text>");
        sb.Append($"<text x=\"4\" y=\"{(H - 4).ToString("0.#")}\" fill=\"#5b6b82\" font-size=\"10\">{mn:0.##}</text>");
        sb.Append("</svg>");
        return sb.ToString();
    }
}
