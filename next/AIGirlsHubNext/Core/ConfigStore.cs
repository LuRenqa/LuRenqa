using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIGirlsHubNext.Core;

/// <summary>
/// 配置读写：直接对 PowerShell 版的 settings.json（version 9）做增量修改，
/// 未知字段原样保留；API Key 用 DPAPI(CurrentUser) 加密，落盘只有 apiKeyEnc。
/// </summary>
public sealed class ConfigStore
{
    public const int FormatVersion = 9;
    public const string MutexName = "AIGirlsHub-F0";

    private readonly string _path;
    private JsonObject _root;

    private ConfigStore(string path, JsonObject root)
    {
        _path = path;
        _root = root;
    }

    public static string DataDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AI娘集中营");

    public static string DefaultPath => Path.Combine(DataDir, "settings.json");

    public string Lang
    {
        get => GetString("lang", I18n.DetectDefault());
        set => Set("lang", value);
    }

    /// <summary>当前桌宠形象（whale/neko/…）。</summary>
    public string PetId
    {
        get => GetString("petId", "neko");
        set => Set("petId", value);
    }

    public string UiBackground
    {
        get => GetString("uiBackground", "mimo");
        set => Set("uiBackground", value);
    }

    /// <summary>桌宠外观：none=无背景（老版悬浮）/ glass=液态玻璃卡片。</summary>
    /// <summary>桌宠形象：form1 / form2 / esports。</summary>
    public string PetVariant
    {
        get => GetString("petVariant", "form1");
        set => Set("petVariant", value);
    }

    public bool ParticlesOn { get => GetBool("particlesOn", true); set => Set("particlesOn", value); }
    public bool SoundOn { get => GetBool("soundOn", true); set => Set("soundOn", value); }

    // ── 每只角色的个性设置（petSettings.<id>.{variant,particles,sound,mutter}）──
    private JsonObject? PetNode(string id, bool create)
    {
        var all = _root["petSettings"] as JsonObject;
        if (all is null)
        {
            if (!create) return null;
            all = new JsonObject();
            _root["petSettings"] = all;
        }
        var node = all[id] as JsonObject;
        if (node is null && create)
        {
            node = new JsonObject();
            all[id] = node;
        }
        return node;
    }

    private string GetPetSetting(string id, string key, string def)
    {
        try
        {
            var node = PetNode(id, false);
            return node?[key]?.GetValue<string>() ?? def;
        }
        catch { return def; }
    }

    private bool GetPetSettingBool(string id, string key, bool def)
    {
        try
        {
            var node = PetNode(id, false);
            return node?[key]?.GetValue<bool>() ?? def;
        }
        catch { return def; }
    }

    private void SetPetSetting(string id, string key, string v)
    {
        var node = PetNode(id, true)!;
        node[key] = JsonValue.Create(v);
    }

    private void SetPetSetting(string id, string key, bool v)
    {
        var node = PetNode(id, true)!;
        node[key] = JsonValue.Create(v);
    }

    public string GetPetVariant(string id) => GetPetSetting(id, "variant", PetVariant ?? "form1");
    public void SetPetVariant(string id, string v) => SetPetSetting(id, "variant", v);
    public bool GetPetParticles(string id) => GetPetSettingBool(id, "particles", ParticlesOn);
    public void SetPetParticles(string id, bool v) => SetPetSetting(id, "particles", v);
    public bool GetPetSound(string id) => GetPetSettingBool(id, "sound", SoundOn);
    public void SetPetSound(string id, bool v) => SetPetSetting(id, "sound", v);
    public bool GetPetMutter(string id) => GetPetSettingBool(id, "mutter", MutterOn);
    private double GetPetSettingDouble(string id, string key, double def)
    {
        try
        {
            var node = PetNode(id, false);
            return node?[key]?.GetValue<double>() ?? def;
        }
        catch { return def; }
    }

    private void SetPetSetting(string id, string key, double v)
    {
        var node = PetNode(id, true)!;
        node[key] = JsonValue.Create(v);
    }

    public double GetPetSize(string id) => Math.Clamp(GetPetSettingDouble(id, "size", 340), 140, 760);
    public void SetPetSize(string id, double px) => SetPetSetting(id, "size", Math.Clamp(px, 140, 760));
    public double GetPetTextScale(string id) => Math.Clamp(GetPetSettingDouble(id, "textScale", 1.0), 0.7, 2.0);
    public void SetPetTextScale(string id, double v) => SetPetSetting(id, "textScale", Math.Clamp(v, 0.7, 2.0));
    public double GetPetVolume(string id) => Math.Clamp(GetPetSettingDouble(id, "volume", 0.8), 0, 1);
    public void SetPetVolume(string id, double v) => SetPetSetting(id, "volume", Math.Clamp(v, 0, 1));
    public string GetPetSoundPick(string id) => GetPetSetting(id, "soundPick", "");
    public void SetPetSoundPick(string id, string v) => SetPetSetting(id, "soundPick", v ?? "");
    public double GetPetMutterWait(string id) => Math.Clamp(GetPetSettingDouble(id, "mutterWait", 60), 10, 600);
    public void SetPetMutterWait(string id, double v) => SetPetSetting(id, "mutterWait", Math.Clamp(v, 10, 600));
    public string GetPetMutterFont(string id) => GetPetSetting(id, "mutterFont", "");
    public void SetPetMutterFont(string id, string v) => SetPetSetting(id, "mutterFont", v ?? "");
    public bool GetPetAlertOn(string id) => GetPetSettingBool(id, "alertOn", true);
    public void SetPetAlertOn(string id, bool v) => SetPetSetting(id, "alertOn", v);

    public string[] GetPetMutterOff(string id)
    {
        try
        {
            var node = PetNode(id, false);
            if (node?["mutterOff"] is JsonArray arr)
                return arr.Select(x => { try { return x?.GetValue<string>() ?? ""; } catch { return ""; } })
                    .Where(x => x.Length > 0).ToArray();
        }
        catch { }
        return System.Array.Empty<string>();
    }

    public void SetPetMutterOff(string id, string[] lines)
    {
        var node = PetNode(id, true)!;
        var arr = new JsonArray();
        foreach (var l in lines ?? System.Array.Empty<string>()) arr.Add(JsonValue.Create(l));
        node["mutterOff"] = arr;
    }

    public void SetPetMutter(string id, bool v) => SetPetSetting(id, "mutter", v);
    public bool MutterOn { get => GetBool("mutterOn", true); set => Set("mutterOn", value); }

    public string PetBg
    {
        get => GetString("petBg", "glass");
        set => Set("petBg", value);
    }

    public bool Glass
    {
        get => GetBool("glass", true);
        set => Set("glass", value);
    }

    /// <summary>玻璃不透明度档位：clear（几乎全透）/ normal（默认）/ solid（可读优先）。</summary>
    public string GlassLevel
    {
        get => GetString("glassLevel", "normal");
        set => Set("glassLevel", value);
    }

    /// <summary>
    /// 真折射液态玻璃：抓「窗口背后的桌面」做透镜，需要把窗口排除出屏幕捕获。
    /// 后果是本窗口不会被截图/录屏拍到 → 默认关闭。
    /// </summary>
    public bool Refract
    {
        get => GetBool("refract", false);
        set => Set("refract", value);
    }

    /// <summary>专业模式：硬件检测界面；开启后禁用透明背景 / 折射 / 高斯模糊。</summary>
    public bool ProMode
    {
        get => GetBool("proMode", false);
        set => Set("proMode", value);
    }

    public bool OpenOnStart
    {
        get => GetBool("openOnStart", false);
        set => Set("openOnStart", value);
    }

    public int AlertCpu
    {
        get => GetInt("alertCpu", 85);
        set => Set("alertCpu", value);
    }

    public int AlertGpu
    {
        get => GetInt("alertGpu", 85);
        set => Set("alertGpu", value);
    }

    /// <summary>已加密的 API Key（Base64 DPAPI）。空串表示没有。</summary>
    // PS 版的 enabled 是对象映射：{ "neko": true, "kimi": false, ... }
    // 老版本/手工文件也可能是数组，这里两种都认，写回统一用对象映射。
    public bool IsPetEnabled(string id)
    {
        var obj = _root["enabled"] as JsonObject;
        if (obj is not null)
        {
            try { return obj[id]?.GetValue<bool>() ?? false; } catch { return false; }
        }
        var arr = _root["enabled"] as JsonArray;
        if (arr is not null)
            foreach (var n in arr) { try { if (n?.GetValue<string>() == id) return true; } catch { } }
        return false;
    }

    public void SetPetEnabled(string id, bool on)
    {
        var obj = _root["enabled"] as JsonObject ?? new JsonObject();
        obj[id] = JsonValue.Create(on);
        _root["enabled"] = obj;
    }

    public string ApiKeyEnc => GetString("apiKeyEnc", "");

    public string ApiKey
    {
        get => Unprotect(ApiKeyEnc);
    }

    public void SetApiKey(string plain)
    {
        Set("apiKeyEnc", Protect(plain ?? ""));
        // 旧版明文不留在文件里
        if (_root.ContainsKey("apiKey")) _root.Remove("apiKey");
    }

    public static ConfigStore Load(string? path = null)
    {
        path ??= DefaultPath;
        JsonObject root;
        try
        {
            if (File.Exists(path))
                root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject();
            else
                root = new JsonObject();
        }
        catch
        {
            // 坏文件不覆盖：备份后重建
            try { File.Copy(path, path + ".bad-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
            root = new JsonObject();
        }

        var store = new ConfigStore(path, root);
        store.EnsureDefaults();
        return store;
    }

    private void EnsureDefaults()
    {
        if (!_root.ContainsKey("version")) Set("version", FormatVersion);
        if (!_root.ContainsKey("lang")) Set("lang", I18n.DetectDefault());
        if (!_root.ContainsKey("uiBackground")) Set("uiBackground", "mimo");
        if (!_root.ContainsKey("glass")) Set("glass", true);
        if (!_root.ContainsKey("alertCpu")) Set("alertCpu", 85);
        if (!_root.ContainsKey("alertGpu")) Set("alertGpu", 85);
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        Set("version", FormatVersion);
        var json = _root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, json, new UTF8Encoding(true));
        if (File.Exists(_path)) File.Replace(tmp, _path, null);
        else File.Move(tmp, _path);
    }

    public string RawJson => _root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    // ── 基础读写 ────────────────────────────────────────────────
    private string GetString(string key, string def)
    {
        try { return _root[key]?.GetValue<string>() ?? def; } catch { return def; }
    }

    private bool GetBool(string key, bool def)
    {
        try { return _root[key]?.GetValue<bool>() ?? def; } catch { return def; }
    }

    private int GetInt(string key, int def)
    {
        try { return _root[key]?.GetValue<int>() ?? def; } catch { return def; }
    }

    private void Set(string key, JsonNode? value) => _root[key] = value;

    private void Set(string key, string value) => _root[key] = JsonValue.Create(value);

    private void Set(string key, bool value) => _root[key] = JsonValue.Create(value);

    private void Set(string key, int value) => _root[key] = JsonValue.Create(value);

    // ── DPAPI ──────────────────────────────────────────────────
    public static string Protect(string plain)
    {
        if (string.IsNullOrEmpty(plain)) return "";
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(plain), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public static string Unprotect(string enc)
    {
        if (string.IsNullOrEmpty(enc)) return "";
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch { return ""; }
    }

    public static IReadOnlyList<string> KnownKeys => new[]
    {
        "version", "lang", "uiBackground", "glass", "openOnStart", "autoStartPet",
        "alertCpu", "alertGpu", "apiKey", "apiKeyEnc", "lastRunVersion", "reportDir", "enabled", "bg"
    };
}
