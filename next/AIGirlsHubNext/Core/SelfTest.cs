using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace AIGirlsHubNext.Core;

/// <summary>`--selftest`：配置兼容 / DPAPI / 多语言 的本地自检，不启动 UI。</summary>
public static class SelfTest
{
    private static int _pass;
    private static int _fail;
    private static readonly System.Text.StringBuilder Buffer = new();

    private static void Log(string line)
    {
        Console.WriteLine(line);
        Buffer.AppendLine(line);
    }

    private static void Check(string name, bool ok, string? detail = null)
    {
        if (ok) { _pass++; Log($"[PASS] {name}"); }
        else { _fail++; Log($"[FAIL] {name}{(detail is null ? "" : "  → " + detail)}"); }
    }

    public static int Run()
    {
        Console.WriteLine($"F0 self-test  ({DateTime.Now:yyyy-MM-dd HH:mm:ss})");
        Console.WriteLine($"config: {ConfigStore.DefaultPath}");
        Console.WriteLine(new string('-', 60));

        // 1) 读取真实的 PowerShell 版 settings.json（只读，不改）
        var real = ConfigStore.DefaultPath;
        if (File.Exists(real))
        {
            var s = ConfigStore.Load(real);
            Check("读取真实 settings.json（v9）", s.RawJson.Contains("\"version\""), s.Lang);
            Console.WriteLine($"       lang={s.Lang}  uiBackground={s.UiBackground}  glass={s.Glass}  alert={s.AlertCpu}/{s.AlertGpu}");
        }
        else
        {
            Console.WriteLine("[SKIP] 本机没有 PowerShell 版 settings.json");
        }

        // 2) 未知字段保留 + 已知字段写入（在临时文件上做，不动用户配置）
        var tmp = Path.Combine(Path.GetTempPath(), "f0-config-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        try
        {
            File.WriteAllText(tmp, "{\"version\":9,\"lang\":\"zh-CN\",\"futureField\":{\"a\":1},\"enabled\":[\"mimo\"]}");
            var c = ConfigStore.Load(tmp);
            c.Glass = false;
            c.AlertCpu = 90;
            c.Save();

            var after = (JsonNode.Parse(File.ReadAllText(tmp)) as JsonObject)!;
            Check("保留未知字段 futureField", after.ContainsKey("futureField"));
            Check("写回 glass/alertCpu", !c.Glass && c.AlertCpu == 90);
            Check("enabled 数组未被破坏", (after["enabled"] as JsonArray)?.Count == 1);
        }
        finally { try { File.Delete(tmp); } catch { } }

        // 2b) enabled 必须是对象映射（与 PS 版一致），不能被我们改写成数组
        var tmpE = Path.Combine(Path.GetTempPath(), "f0-enabled-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        try
        {
            File.WriteAllText(tmpE, "{\"version\":9,\"enabled\":{\"neko\":true,\"kimi\":false}}");
            var ce = ConfigStore.Load(tmpE);
            Check("读 enabled 对象映射", ce.IsPetEnabled("neko") && !ce.IsPetEnabled("kimi"));
            ce.SetPetEnabled("glm", true);
            ce.Save();
            var afterE = (JsonNode.Parse(File.ReadAllText(tmpE)) as JsonObject)!["enabled"] as JsonObject;
            Check("写回仍是对象映射", afterE is not null && afterE["glm"]?.GetValue<bool>() == true);
            Check("原有 neko=true 保留", afterE!["neko"]?.GetValue<bool>() == true);
        }
        finally { try { File.Delete(tmpE); } catch { } }

        // 3) DPAPI 往返 + 明文不落盘
        var key = "sk-test-" + Guid.NewGuid().ToString("N")[..12];
        var enc = ConfigStore.Protect(key);
        Check("DPAPI 加解密往返", ConfigStore.Unprotect(enc) == key);
        Check("DPAPI 每次密文不同", enc != ConfigStore.Protect(key));
        var tmp2 = Path.Combine(Path.GetTempPath(), "f0-key-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        try
        {
            File.WriteAllText(tmp2, "{\"version\":9,\"apiKey\":\"sk-plain-old\"}");
            var c = ConfigStore.Load(tmp2);
            c.SetApiKey(key);
            c.Save();
            var txt = File.ReadAllText(tmp2);
            Check("落盘无明文 apiKey", !txt.Contains("sk-plain-old") && !txt.Contains("\"apiKey\""));
            Check("落盘有 apiKeyEnc", txt.Contains("apiKeyEnc"));
            var back = ConfigStore.Load(tmp2);
            Check("重新加载能解出 Key", back.ApiKey == key);
        }
        finally { try { File.Delete(tmp2); } catch { } }

        // 4) 多语言
        foreach (var lang in new[] { "zh-CN", "zh-TW", "en" })
        {
            var t = I18n.T("appTitle", lang);
            Check($"i18n appTitle[{lang}]", !string.IsNullOrWhiteSpace(t) && t != "appTitle", t);
        }
        Check("i18n 未知语言回退", I18n.T("appTitle", "fr") == I18n.T("appTitle", "zh-CN"));

        // 5) 默认值 & 坏文件容错
        var tmp3 = Path.Combine(Path.GetTempPath(), "f0-bad-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        try
        {
            File.WriteAllText(tmp3, "{ this is not json");
            var c = ConfigStore.Load(tmp3);
            Check("坏 JSON 不崩溃且用默认值", c.AlertCpu == 85);
        }
        finally { try { File.Delete(tmp3); } catch { } }

        Console.WriteLine(new string('-', 60));
        Console.WriteLine($"RESULT: {_pass} passed, {_fail} failed");
        try
        {
            Directory.CreateDirectory(ConfigStore.DataDir);
            File.WriteAllText(Path.Combine(ConfigStore.DataDir, "selftest.txt"), Buffer.ToString(), System.Text.Encoding.UTF8);
        }
        catch { }
        return _fail == 0 ? 0 : 1;
    }
}
