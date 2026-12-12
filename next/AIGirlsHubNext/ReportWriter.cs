using System;
using System.IO;
using System.Linq;
using System.Text;

namespace AIGirlsHubNext;

/// <summary>生成自包含 HTML 报告（内联 SVG + 统计，无外部依赖）。</summary>
public static class ReportWriter
{
    public static string ReportsDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营", "reports");

    public static string Write(Recorder rec, string? path = null)
    {
        Directory.CreateDirectory(ReportsDir);
        path ??= Path.Combine(ReportsDir, "性能记录-" + rec.StartedAt.ToString("yyyyMMdd-HHmmss") + ".html");
        var s = rec.Samples;
        var dur = s.Count == 0 ? 0 : s[^1].T + 1;
        var sb = new StringBuilder();
        sb.Append("<!doctype html><html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
        sb.Append("<title>性能记录报告</title><style>");
        sb.Append("body{margin:0;background:#0b1220;color:#e8f2ff;font:14px/1.6 'Microsoft YaHei',system-ui,sans-serif}");
        sb.Append(".wrap{max-width:1080px;margin:0 auto;padding:28px 20px 60px}");
        sb.Append("h1{font-size:22px;margin:0 0 6px}.sub{color:#8ba0b8;font-size:12.5px}");
        sb.Append(".grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px;margin:20px 0}");
        sb.Append(".kpi{background:#111c2f;border:1px solid #1e2f47;border-radius:12px;padding:12px 14px}");
        sb.Append(".kpi b{display:block;font-size:22px;color:#7fe3ff}.kpi span{color:#8ba0b8;font-size:12px}");
        sb.Append(".card{background:#111c2f;border:1px solid #1e2f47;border-radius:14px;padding:14px 16px;margin:12px 0}");
        sb.Append(".card h2{margin:0 0 8px;font-size:14px;color:#cfe6ff;font-weight:600}");
        sb.Append(".card .meta{color:#8ba0b8;font-size:12px;margin-bottom:6px;line-height:1.8}");
        sb.Append("svg{width:100%;height:120px;display:block}");
        sb.Append("footer{color:#5f7c99;font-size:12px;margin-top:26px}");
        sb.Append(".plot{position:relative;margin-top:4px}.plot svg{cursor:crosshair}.cross{stroke:rgba(255,255,255,.32);stroke-width:1;display:none}.tip{position:absolute;top:0;left:0;background:#0b1220;border:1px solid #2a405c;color:#dbeaff;font-size:11.5px;padding:3px 7px;border-radius:6px;pointer-events:none;display:none;white-space:nowrap;transform:translate(-50%,-100%)}");
        sb.Append("</style></head><body><div class=\"wrap\">");
        sb.Append("<h1>性能记录报告</h1>");
        sb.Append($"<div class=\"sub\">{rec.StartedAt:yyyy-MM-dd HH:mm:ss} · 时长 {dur} 秒 · 数据源 {rec.Source} · 由 AI娘集中营 F0.0.3-alpha 生成</div>");
        AppendConfig(sb, rec);

        if (s.Count == 0)
        {
            sb.Append("<div class=\"card\">没有采到数据（记录时间太短或传感器不可用）</div>");
        }
        else
        {
            var totalPow = s.Select(x => x.CpuPow + x.GpuPow.Sum()).ToArray();

            sb.Append("<div class=\"grid\">");
            Kpi(sb, "CPU 平均", Avg(s.Select(x => x.CpuLoad)), "%");
            Kpi(sb, "CPU 峰值", Max(s.Select(x => x.CpuLoad)), "%");
            Kpi(sb, "CPU 温度峰值", Max(s.Select(x => x.CpuTemp)), "°C");
            Kpi(sb, "内存峰值", Max(s.Select(x => x.MemPct)), "%");
            Kpi(sb, "帧率平均", Avg(s.Select(x => x.Fps)), " fps");
            Kpi(sb, "1% Low", Max(s.Select(x => x.FpsLow)), " fps");
            Kpi(sb, "总功耗峰值", Max(totalPow), " W");
            Kpi(sb, "磁盘峰值", Max(s.Select(x => x.DiskRead + x.DiskWrite)) / 1024, " KB/s");
            Kpi(sb, "网络峰值", Max(s.Select(x => x.NetRx + x.NetTx)) / 1024, " KB/s");
            for (int g = 0; g < rec.GpuCount; g++)
            {
                var idx = g;
                Kpi(sb, $"GPU{idx + 1} 平均", Avg(s.Select(x => idx < x.GpuLoad.Length ? x.GpuLoad[idx] : 0)), "%");
                Kpi(sb, $"GPU{idx + 1} 温度峰值", Max(s.Select(x => idx < x.GpuTemp.Length ? x.GpuTemp[idx] : 0)), "°C");
            }
            sb.Append("</div>");

            Chart(sb, "帧率", s.Select(x => x.Fps).ToArray(), "#5ce1e6", 144, " fps");
            Chart(sb, "1% Low 帧率", s.Select(x => x.FpsLow).ToArray(), "#ffd166", 144, " fps");
            Chart(sb, "CPU 占用", s.Select(x => x.CpuLoad).ToArray(), "#7fe3ff", 100);
            Chart(sb, "CPU 温度", s.Select(x => x.CpuTemp).ToArray(), "#ff9f6b", 110, "°C");
            Chart(sb, "CPU 功耗", s.Select(x => x.CpuPow).ToArray(), "#fb923c", 200, " W");
            Chart(sb, "内存占用", s.Select(x => x.MemPct).ToArray(), "#8ab4ff", 100);
            for (int g = 0; g < rec.GpuCount; g++)
            {
                var idx = g;
                Chart(sb, $"GPU{idx + 1} 占用", s.Select(x => idx < x.GpuLoad.Length ? x.GpuLoad[idx] : 0).ToArray(), "#b28dff", 100);
                Chart(sb, $"GPU{idx + 1} 温度", s.Select(x => idx < x.GpuTemp.Length ? x.GpuTemp[idx] : 0).ToArray(), "#ffb3c7", 110, "°C");
                Chart(sb, $"GPU{idx + 1} 功耗", s.Select(x => idx < x.GpuPow.Length ? x.GpuPow[idx] : 0).ToArray(), "#a3e635", 400, " W");
            }
            Chart(sb, "总功耗", totalPow, "#f87171", 600, " W");
            Chart(sb, "磁盘读取", s.Select(x => x.DiskRead / 1024).ToArray(), "#fbbf24", 2048, " KB/s");
            Chart(sb, "磁盘写入", s.Select(x => x.DiskWrite / 1024).ToArray(), "#fb923c", 1024, " KB/s");
            Chart(sb, "网络下行", s.Select(x => x.NetRx / 1024).ToArray(), "#34d399", 1024, " KB/s");
            Chart(sb, "网络上行", s.Select(x => x.NetTx / 1024).ToArray(), "#22d3ee", 512, " KB/s");
        }

        sb.Append("<footer>每秒采样一条；数值为 0 表示该传感器不可用。磁盘/网络为每秒速率（KB/s）。</footer>");
        sb.Append("<script>document.querySelectorAll('.plot').forEach(function(p){");
        sb.Append("var vals=p.dataset.values.trim().split(/\\s+/).map(Number), unit=p.dataset.unit||'';");
        sb.Append("var svg=p.querySelector('svg'), cross=p.querySelector('.cross'), tip=p.querySelector('.tip');");
        sb.Append("function move(e){var r=svg.getBoundingClientRect();var x=Math.min(Math.max(e.clientX-r.left,0),r.width);");
        sb.Append("var i=Math.round(x/r.width*(vals.length-1));var v=vals[i]||0;var vx=r.width?x/r.width*1000:0;");
        sb.Append("cross.setAttribute('x1',vx);cross.setAttribute('x2',vx);cross.style.display='block';");
        sb.Append("tip.textContent=i+'s · '+v+unit;tip.style.display='block';tip.style.left=Math.min(Math.max(x,46),r.width-46)+'px';tip.style.top='0px';}");
        sb.Append("svg.addEventListener('mousemove',move);svg.addEventListener('mouseleave',function(){cross.style.display='none';tip.style.display='none';});});</script>");
        sb.Append("</div></body></html>");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        return path;
    }

    private static void AppendConfig(StringBuilder sb, Recorder rec)
    {
        var os = Environment.OSVersion.VersionString;
        var machine = Environment.MachineName;
        var ram = rec.MemTotal > 0 ? (rec.MemTotal / 1024).ToString("0.0") + " GB" : "—";
        var gpus = rec.GpuNames.Length > 0 ? string.Join(" / ", rec.GpuNames) : "—";
        var cpu = string.IsNullOrWhiteSpace(rec.CpuName) ? "—" : rec.CpuName;

        sb.Append("<section class=\"card\"><h2>电脑配置</h2><div class=\"meta\">");
        sb.Append($"CPU：{cpu}<br>");
        sb.Append($"GPU：{gpus}<br>");
        sb.Append($"内存：{ram}<br>");
        sb.Append($"系统：{os} · {machine}（{Environment.ProcessorCount} 线程）");
        if (string.Equals(rec.Source, "cim", StringComparison.OrdinalIgnoreCase))
            sb.Append("<br>传感器：CIM 兜底（温度/功耗不可用；若已装 LibreHardwareMonitor 驱动仍为空，请尝试以管理员身份运行，或关闭 Win11 内存完整性）");
        sb.Append("</div></section>");
    }

    private static double Avg(System.Collections.Generic.IEnumerable<double> v)
    {
        var a = v.Where(x => x > 0).ToArray();
        return a.Length == 0 ? 0 : Math.Round(a.Average(), 1);
    }

    private static double Max(System.Collections.Generic.IEnumerable<double> v)
    {
        var a = v.ToArray();
        return a.Length == 0 ? 0 : Math.Round(a.Max(), 1);
    }

    private static void Kpi(StringBuilder sb, string label, double v, string unit)
    {
        var text = Math.Abs(v) >= 100 ? v.ToString("0") : v.ToString("0.0");
        sb.Append($"<div class=\"kpi\"><b>{text}{unit}</b><span>{label}</span></div>");
    }

    private static void Chart(StringBuilder sb, string title, double[] data, string color, double scaleMax, string unit = "%", int decimals = 0)
    {
        if (data.Length < 2) return;
        const double w = 1000, h = 100;
        var max = Math.Max(scaleMax * 0.5, data.Max());
        var pts = new StringBuilder();
        for (int i = 0; i < data.Length; i++)
        {
            var x = w * i / (data.Length - 1);
            var y = h - (h - 6) * Math.Clamp(data[i] / max, 0, 1) - 3;
            pts.Append(x.ToString("0.#")).Append(',').Append(y.ToString("0.#")).Append(' ');
        }
        var fmt = decimals <= 0 ? "0" : "0." + new string('0', decimals);
        var positive = data.Where(x => x > 0).ToArray();
        var peak = positive.Length == 0 ? 0 : positive.Max();
        var avg = positive.Length == 0 ? 0 : positive.Average();

        sb.Append("<section class=\"card\">");
        sb.Append($"<h2>{title}</h2>");
        sb.Append($"<div class=\"meta\">峰值 {peak.ToString(fmt)}{unit} · 平均 {avg.ToString(fmt)}{unit}</div>");
        var vals = string.Join(" ", data.Select(v => v.ToString(fmt)));
        sb.Append($"<div class=\"plot\" data-values=\"{vals}\" data-unit=\"{unit}\">");
        sb.Append($"<svg viewBox=\"0 0 {w} {h}\" preserveAspectRatio=\"none\"><polyline points=\"{pts}\" fill=\"none\" stroke=\"{color}\" stroke-width=\"1.6\" stroke-linejoin=\"round\" stroke-linecap=\"round\"/><line class=\"cross\" x1=\"0\" y1=\"0\" x2=\"0\" y2=\"{h}\"/></svg>");
        sb.Append("<div class=\"tip\"></div></div></section>");
    }
}
