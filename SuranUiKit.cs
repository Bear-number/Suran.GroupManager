using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Suran.GroupManager;

/// <summary>
/// 通用配置界面，页面结构与 EgoBrowser / Obsidian / QQEmoji 完全一致：
/// br-page > hero（大图、两行标题、pills、主题/保存、票根）> 四格统计 > 分组面板 > 快捷操作。
/// 控件仍然按配置项的 [DisplayName("分组·名称")] 自动生成，插件里只需要调一次 Render。
///
/// 样式直接用 Breeze 资产（BreezeUiAssets.Css），不再自带精简 CSS，
/// 所以这 16 个插件的设置页和手写页是同一份皮肤、同一套间距。
/// </summary>
public static class SuranUiKit
{
    /// <summary>头部按钮最近一次的结果，按配置类型记，直接显示在按钮下面（不发到对话）</summary>
    static readonly Dictionary<string, string> Reports = new(StringComparer.Ordinal);
    /// <summary>是否有未保存的修改</summary>
    static readonly Dictionary<string, bool> Dirty = new(StringComparer.Ordinal);
    /// <summary>上次保存的提示</summary>
    static readonly Dictionary<string, string> SaveMsgs = new(StringComparer.Ordinal);

    // ── 每个插件拷贝这份文件时替换下面四行（标记 @hero-*）──────────
    /// <summary>hero 背景图；留空则不铺图，只用底色</summary>
    const string HeroImage = "https://thumb.wikimedia.org/wikipedia/commons/thumb/4/44/Discussion_on_artificial_intelligence_at_Winter_Meeting%2C_Vienna%2C_22_Feb._2024_%2853545869468%29.jpg/1280px-Discussion_on_artificial_intelligence_at_Winter_Meeting%2C_Vienna%2C_22_Feb._2024_%2853545869468%29.jpg";        // @hero-image
    /// <summary>hero 第一行标题</summary>
    const string HeroLine1 = "禁言、踢人、公告，";        // @hero-line1
    /// <summary>hero 第二行强调标题（句号自动补）</summary>
    const string HeroLine2 = "一步都不出错";        // @hero-line2
    /// <summary>kicker 与票根上的英文品牌名</summary>
    const string HeroBrand = "GROUP";  // @hero-brand

    /// <summary>渲染上下文：ComponentBase.StateHasChanged 是 protected，只能由调用方传刷新委托</summary>
    sealed class Ctx
    {
        public ComponentBase Host = null!;
        public Action Refresh = static () => { };
        public Action<RenderTreeBuilder, int, string>? RowTail;
    }

    /// <summary>头部动作按钮。点一下跑个探测，返回的文本显示在按钮下面</summary>
    public sealed record UiAction(string Label, Func<Task<string>> Run);

    sealed class Field
    {
        public PropertyInfo Prop = null!;
        public string Group = "常规";
        public string Label = "";
        public string Hint = "";
        public int Order;
    }

    public static void Render(ComponentBase host, Action refresh, RenderTreeBuilder b, object config,
        string title, string subtitle,
        IReadOnlyList<UiAction>? actions = null, string? notice = null,
        Action<RenderTreeBuilder, int, string>? rowTail = null)
    {
        Ctx ctx = new() { Host = host, Refresh = refresh, RowTail = rowTail };
        int i = 0;
        string key = config.GetType().FullName ?? "config";

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-page br-compact");
        b.AddAttribute(i++, "data-theme", ReadTheme(config));
        b.AddAttribute(i++, "style",
            "height:auto;min-height:0;max-width:100%;overflow:visible;padding:22px;"
            + "display:grid;gap:16px;align-content:start;");
        InjectStyles(b, ref i);

        List<Field> fields = Describe(config);

        BuildHero(ctx, b, ref i, config, key, title, subtitle, fields);
        BuildStats(b, ref i, config, fields, actions?.Count ?? 0);
        BuildGroups(ctx, b, ref i, config, fields);
        if (actions is { Count: > 0 })
            BuildActions(ctx, b, ref i, key, actions);

        if (!string.IsNullOrWhiteSpace(notice))
        {
            b.OpenElement(i++, "pre");
            b.AddAttribute(i++, "class", "su-result");
            b.AddContent(i++, notice);
            b.CloseElement();
        }

        b.CloseElement();
    }

    // ==================== Hero ====================

    static void BuildHero(Ctx ctx, RenderTreeBuilder b, ref int i, object config, string key,
        string title, string subtitle, List<Field> fields)
    {
        bool dark = ReadTheme(config) == "dark";
        bool dirty = Dirty.TryGetValue(key, out bool d) && d;
        string line1 = HeroLine1.Length > 0 ? HeroLine1 : title + "，";
        string line2 = HeroLine2.Length > 0 ? HeroLine2 : "设置都在这页里";
        string brand = HeroBrand.Length > 0 ? HeroBrand : "PLUGIN";

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-hero");
        b.AddAttribute(i++, "style", "min-height:clamp(300px,26vw,360px);margin-bottom:16px;"
            + (HeroImage.Length > 0 ? "--br-hero-image:url(\"" + HeroImage + "\");" : ""));

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-hero-art");
        b.CloseElement();

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-hero-copy");

        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-kicker");
        b.AddContent(i++, "SURAN · " + brand.ToUpperInvariant());
        b.CloseElement();

        b.OpenElement(i++, "h1");
        b.AddAttribute(i++, "class", "br-hero-title");
        b.OpenElement(i++, "span");
        b.AddAttribute(i++, "class", "br-title-line");
        b.AddContent(i++, line1);
        b.CloseElement();
        b.OpenElement(i++, "span");
        b.AddAttribute(i++, "class", "br-title-line br-title-line--accent");
        b.OpenElement(i++, "em");
        b.AddContent(i++, line2);
        b.CloseElement();
        b.OpenElement(i++, "b");
        b.AddContent(i++, "。");
        b.CloseElement();
        b.CloseElement();
        b.CloseElement();

        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-hero-lead");
        b.AddContent(i++, subtitle);
        b.CloseElement();

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-pills");
        b.AddAttribute(i++, "style", "margin-top:12px;");
        foreach (string group in fields.Select(f => f.Group).Distinct())
        {
            b.OpenElement(i++, "span");
            b.AddContent(i++, group);
            b.CloseElement();
        }
        b.CloseElement();

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "style", "display:flex;gap:8px;flex-wrap:wrap;margin-top:16px;");

        b.OpenElement(i++, "button");
        b.AddAttribute(i++, "type", "button");
        b.AddAttribute(i++, "class", "br-button br-small br-ghost");
        b.AddAttribute(i++, "onclick", EventCallback.Factory.Create<MouseEventArgs>(ctx.Host, _ =>
        {
            WriteTheme(config, dark ? "pink" : "dark");
            ctx.Refresh();
        }));
        b.AddContent(i++, dark ? "◐ 粉色主题" : "◑ 黑夜主题");
        b.CloseElement();

        b.OpenElement(i++, "button");
        b.AddAttribute(i++, "type", "button");
        b.AddAttribute(i++, "class", dirty ? "br-button br-small br-primary" : "br-button br-small br-ghost");
        b.AddAttribute(i++, "onclick", EventCallback.Factory.Create<MouseEventArgs>(ctx.Host, _ =>
        {
            SaveMsgs[key] = Save(ctx.Host, config);
            Dirty[key] = false;
            ctx.Refresh();
        }));
        b.AddContent(i++, dirty ? "● 保存并生效" : "已保存");
        b.CloseElement();

        b.CloseElement();   // button row

        string status = SaveMsgs.TryGetValue(key, out string? saved) && saved.Length > 0
            ? saved
            : (dirty ? "有未保存的修改" : "改动点「保存并生效」才写入配置");
        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-note");
        b.AddAttribute(i++, "style", "margin-top:10px;");
        b.AddContent(i++, status);
        b.CloseElement();

        b.CloseElement();   // br-hero-copy

        b.OpenElement(i++, "span");
        b.AddAttribute(i++, "class", "br-hero-ticket");
        b.AddAttribute(i++, "aria-hidden", "true");
        b.OpenElement(i++, "strong");
        b.AddContent(i++, "SURAN");
        b.CloseElement();
        b.OpenElement(i++, "span");
        b.AddContent(i++, brand.ToUpperInvariant() + " ✦");
        b.CloseElement();
        b.CloseElement();

        b.CloseElement();   // br-hero
    }

    static string ReadTheme(object config) =>
        string.Equals(config.GetType().GetProperty("UiTheme", BindingFlags.Public | BindingFlags.Instance)?
            .GetValue(config) as string, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "pink";

    static void WriteTheme(object config, string theme)
    {
        try
        {
            config.GetType().GetProperty("UiTheme", BindingFlags.Public | BindingFlags.Instance)?
                .SetValue(config, theme);
        }
        catch (Exception)
        {
            // 主题只是外观，写不进去不影响配置本身
        }
    }

    /// <summary>
    /// 保存：模块若实现了 ApplyConfigAndSave(TConfig) / Rebuild() 就调一下（和手写页一样），
    /// 没实现则交给框架自己的保存流程，这里只给个提示。
    /// </summary>
    static string Save(ComponentBase host, object config)
    {
        object? module = host.GetType().GetProperty("Module")?.GetValue(host);
        if (module == null)
            return "模块还没激活，刷新后再试";

        try
        {
            MethodInfo? apply = module.GetType().GetMethod("ApplyConfigAndSave", new[] { config.GetType() });
            if (apply == null)
                return "已保存（交给框架写入）";

            apply.Invoke(module, new[] { config });
            module.GetType().GetMethod("Rebuild", Type.EmptyTypes)?.Invoke(module, null);
            return "✓ 已保存并生效 " + DateTime.Now.ToString("HH:mm:ss");
        }
        catch (Exception error)
        {
            return "✗ 保存失败：" + (error.InnerException?.Message ?? error.Message);
        }
    }

    // ==================== 统计 ====================

    static void BuildStats(RenderTreeBuilder b, ref int i, object config, List<Field> fields, int actionCount)
    {
        bool dark = ReadTheme(config) == "dark";

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-stats");
        StatCell(b, ref i, "配置项", fields.Count.ToString(CultureInfo.InvariantCulture) + " 项", "idle");
        StatCell(b, ref i, "分组", fields.Select(f => f.Group).Distinct().Count().ToString(CultureInfo.InvariantCulture) + " 组", "idle");
        StatCell(b, ref i, "主题", dark ? "黑夜" : "粉色", "ok");
        StatCell(b, ref i, "快捷动作", actionCount > 0 ? actionCount.ToString(CultureInfo.InvariantCulture) + " 个" : "无", actionCount > 0 ? "ok" : "idle");
        b.CloseElement();
    }

    static void StatCell(RenderTreeBuilder b, ref int i, string label, string value, string tone)
    {
        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-cell su-cell-" + tone);
        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-cell-label");
        b.AddContent(i++, label);
        b.CloseElement();
        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-cell-value");
        b.AddContent(i++, value);
        b.CloseElement();
        b.CloseElement();
    }

    // ==================== 分组面板 ====================

    static void BuildGroups(Ctx ctx, RenderTreeBuilder b, ref int i, object config, List<Field> fields)
    {
        foreach (IGrouping<string, Field> group in fields.GroupBy(f => f.Group))
        {
            b.OpenElement(i++, "div");
            b.AddAttribute(i++, "class", "br-panel");
            b.OpenElement(i++, "div");
            b.AddAttribute(i++, "class", "br-panel-header");
            b.OpenElement(i++, "p");
            b.AddAttribute(i++, "class", "br-kicker");
            b.AddContent(i++, group.Key);
            b.CloseElement();
            b.CloseElement();

            List<Field> list = group.ToList();
            b.OpenElement(i++, "p");
            b.AddAttribute(i++, "class", "br-note");
            b.AddContent(i++, list.Count.ToString(CultureInfo.InvariantCulture) + " 项设置");
            b.CloseElement();

            foreach (Field field in list)
                BuildRow(ctx, b, ref i, config, field);

            b.CloseElement();
        }
    }

    static void BuildRow(Ctx ctx, RenderTreeBuilder b, ref int i, object config, Field field)
    {
        Type type = field.Prop.PropertyType;
        object? value = SafeGet(field.Prop, config);
        bool multiline = type == typeof(string)
            && field.Prop.GetCustomAttribute<UiTextAreaAttribute>() != null;

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-field");

        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-kicker");
        b.AddAttribute(i++, "style", "margin:12px 0 0;");
        b.AddContent(i++, field.Label);
        b.CloseElement();

        if (type == typeof(bool))
        {
            bool current = value is bool flag && flag;
            b.OpenElement(i++, "label");
            b.AddAttribute(i++, "class", "br-toggle");
            b.OpenElement(i++, "input");
            b.AddAttribute(i++, "type", "checkbox");
            if (current)
                b.AddAttribute(i++, "checked", true);
            b.AddAttribute(i++, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(ctx.Host,
                (ChangeEventArgs e) => Commit(ctx, config, field.Prop, e.Value is bool next && next)));
            b.CloseElement();
            b.OpenElement(i++, "span");
            b.AddContent(i++, current ? "开" : "关");
            b.CloseElement();
            b.CloseElement();
        }
        else if (type == typeof(int))
        {
            int current = value is int number ? number : 0;
            b.OpenElement(i++, "input");
            b.AddAttribute(i++, "class", "br-input");
            b.AddAttribute(i++, "type", "number");
            b.AddAttribute(i++, "value", current.ToString(CultureInfo.InvariantCulture));
            b.AddAttribute(i++, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(ctx.Host,
                (ChangeEventArgs e) =>
                {
                    if (int.TryParse(e.Value?.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int next))
                        Commit(ctx, config, field.Prop, next);
                }));
            b.CloseElement();
        }
        else if (type == typeof(double) || type == typeof(float))
        {
            double current = value is double dd ? dd : value is float f ? f : 0;
            b.OpenElement(i++, "input");
            b.AddAttribute(i++, "class", "br-input");
            b.AddAttribute(i++, "type", "number");
            b.AddAttribute(i++, "step", "0.1");
            b.AddAttribute(i++, "value", current.ToString(CultureInfo.InvariantCulture));
            b.AddAttribute(i++, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(ctx.Host,
                (ChangeEventArgs e) =>
                {
                    if (double.TryParse(e.Value?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double next))
                        Commit(ctx, config, field.Prop, (float)next);
                }));
            b.CloseElement();
        }
        else if (type == typeof(string))
        {
            string text = value as string ?? "";
            if (multiline)
            {
                b.OpenElement(i++, "textarea");
                b.AddAttribute(i++, "class", "br-textarea");
                b.AddAttribute(i++, "rows", "6");
                b.AddAttribute(i++, "value", text);
                b.AddAttribute(i++, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(ctx.Host,
                    (ChangeEventArgs e) => Commit(ctx, config, field.Prop, e.Value?.ToString() ?? "")));
                b.AddContent(i++, text);
                b.CloseElement();
            }
            else
            {
                b.OpenElement(i++, "input");
                b.AddAttribute(i++, "class", "br-input");
                b.AddAttribute(i++, "type", "text");
                b.AddAttribute(i++, "value", text);
                b.AddAttribute(i++, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(ctx.Host,
                    (ChangeEventArgs e) => Commit(ctx, config, field.Prop, e.Value?.ToString() ?? "")));
                b.CloseElement();
            }
        }
        else
        {
            b.OpenElement(i++, "p");
            b.AddAttribute(i++, "class", "br-note");
            b.AddContent(i++, value?.ToString() ?? "（不支持的类型）");
            b.CloseElement();
        }

        if (field.Hint.Length > 0)
        {
            b.OpenElement(i++, "p");
            b.AddAttribute(i++, "class", "br-note");
            b.AddContent(i++, field.Hint);
            b.CloseElement();
        }

        // 插件追加的按钮（比如「查看 / 填入内置提示词」）：跟着配置项渲染
        ctx.RowTail?.Invoke(b, i, field.Prop.Name);

        b.CloseElement();
    }

    static object? SafeGet(PropertyInfo prop, object config)
    {
        try { return prop.GetValue(config); }
        catch (Exception) { return null; }
    }

    /// <summary>
    /// 写回配置。失败不抛——一个字段写不进去不该让整个设置页白掉。
    /// </summary>
    static void Commit(Ctx ctx, object config, PropertyInfo prop, object value)
    {
        try
        {
            if (prop.PropertyType == typeof(float) && value is double d)
                value = (float)d;
            prop.SetValue(config, value);
            Dirty[config.GetType().FullName ?? "config"] = true;
        }
        catch (Exception)
        {
            // 类型不匹配（比如把空串写给 int）就保持旧值
        }
        ctx.Refresh();
    }

    // ── 反射：把 Config 的公开可写属性变成字段描述 ──────────────

    static List<Field> Describe(object config)
    {
        List<Field> list = new();
        foreach (PropertyInfo prop in config.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanRead || !prop.CanWrite)
                continue;

            // 主题由页头的切换按钮管，不当作普通配置项渲染
            if (prop.Name == "UiTheme")
                continue;

            string raw = prop.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? prop.Name;
            (string group, string label) = Split(raw);

            list.Add(new Field
            {
                Prop = prop,
                Group = group,
                Label = label,
                Hint = prop.GetCustomAttribute<DescriptionAttribute>()?.Description ?? "",
                Order = prop.MetadataToken,   // 声明顺序，GetProperties 不保证
            });
        }
        return list.OrderBy(f => f.Order).ToList();
    }

    static (string Group, string Label) Split(string raw)
    {
        int dot = raw.IndexOf('·');
        if (dot <= 0 || dot >= raw.Length - 1)
            return ("常规", raw.Trim());
        return (raw[..dot].Trim(), raw[(dot + 1)..].Trim());
    }

    // ==================== 快捷操作 ====================

    static void BuildActions(Ctx ctx, RenderTreeBuilder b, ref int i, string key, IReadOnlyList<UiAction> actions)
    {
        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-panel");
        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "br-panel-header");
        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-kicker");
        b.AddContent(i++, "快捷操作");
        b.CloseElement();
        b.CloseElement();
        b.OpenElement(i++, "p");
        b.AddAttribute(i++, "class", "br-note");
        b.AddContent(i++, "结果只显示在本页，不会发到对话");
        b.CloseElement();

        b.OpenElement(i++, "div");
        b.AddAttribute(i++, "class", "su-actions");
        foreach (UiAction action in actions)
        {
            UiAction captured = action;
            b.OpenElement(i++, "button");
            b.AddAttribute(i++, "type", "button");
            b.AddAttribute(i++, "class", "br-button br-small br-primary");
            b.AddAttribute(i++, "onclick", EventCallback.Factory.Create<MouseEventArgs>(ctx.Host, async _ =>
            {
                try
                {
                    string text = await captured.Run();
                    if (string.IsNullOrWhiteSpace(text))
                        Reports.Remove(key);
                    else
                        Reports[key] = text;
                }
                catch (Exception ex)
                {
                    Reports[key] = "操作失败：" + ex.Message;
                }
                ctx.Refresh();
            }));
            b.AddContent(i++, captured.Label);
            b.CloseElement();
        }
        b.CloseElement();

        if (Reports.TryGetValue(key, out string? report) && report.Length > 0)
        {
            b.OpenElement(i++, "pre");
            b.AddAttribute(i++, "class", "su-result");
            b.AddContent(i++, report);
            b.CloseElement();
        }

        b.CloseElement();
    }

    // ==================== 样式 ====================

    static void InjectStyles(RenderTreeBuilder b, ref int i)
    {
        b.OpenElement(i++, "style");
        b.AddContent(i++, BreezeUiAssets.Css);
        b.CloseElement();

        b.OpenElement(i++, "style");
        b.AddContent(i++, """
        .su-stats{display:grid;grid-template-columns:repeat(4,1fr);gap:8px;margin:0;}
        .su-cell{padding:9px 12px;border-radius:10px;background:var(--br-surface);border:1px solid var(--br-line);}
        .su-cell-label{font-size:10.5px;color:var(--br-dim);}
        .su-cell-value{font-size:12.5px;font-weight:700;color:var(--br-ink);margin-top:2px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;}
        .su-cell-ok .su-cell-value{color:#0f8a5f;}
        .su-cell-bad .su-cell-value{color:var(--br-danger);}
        .su-cell-warn .su-cell-value{color:var(--br-warn);}
        .su-actions{display:flex;gap:8px;flex-wrap:wrap;margin-top:12px;}
        .su-result{white-space:pre-wrap;word-break:break-word;max-height:340px;overflow:auto;margin:10px 0 0;padding:10px 12px;border-radius:10px;background:var(--br-field);border:1px solid var(--br-line-soft);font-size:11.5px;line-height:1.65;color:var(--br-ink);font-family:inherit;}
        .su-field .br-input,.su-field .br-textarea{margin-top:6px;}
        .br-page .br-kicker{text-transform:none;}
        .br-page .br-panel-title{font-size:15px;}
        /* 紧凑模式也显示票根，和 EgoBrowser / QQ 工作台一致 */
        .br-page.br-compact .br-hero-ticket{display:block !important;}

        /* 本插件的粉/黑开关；框架切黑夜时同样强制黑夜 */
        .br-page[data-theme="dark"],
        html[data-theme="dark"] .br-page{
          --br-bg:#151016;--br-bg-2:#1b1420;
          --br-surface:#211a26;--br-surface-2:#2a2131;--br-surface-3:#33283b;--br-field:#1c1621;
          --br-ink:#f4e9f1;--br-muted:#b9a7b7;--br-dim:#8e7b8d;
          --br-line:#3c2f43;--br-line-soft:#2f2536;
          --br-accent:#ff7ab8;--br-accent-rgb:255,122,184;--br-accent-ink:#2b1220;
          --br-secondary:#c6a2e6;--br-secondary-rgb:198,162,230;
          --br-warn:#f0b46a;--br-danger:#ff6f92;
          --br-glass:rgba(31,24,36,.92);--br-shadow:0 24px 60px rgba(0,0,0,.5);
          --br-sun:#ffb3d3;--br-sun-ink:#2b1220;
          --br-lilac:#2c2433;--br-mint:#22302a;
          --br-paper:#251d2a;--br-paper-edge:#3c2f43;--br-petal:#4b2f44;
          --br-hero-bg:#241a2a;--br-hero-ink:#f7ecf3;--br-hero-wash:30,22,36;
          --br-scheme:dark;
        }
        .br-page[data-theme="dark"] .su-cell-ok .su-cell-value{color:#6be0a8;}
""");
        b.CloseElement();
    }
}

/// <summary>标记「多行文本框」的字符串配置项（普通 string 用单行输入框）</summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class UiTextAreaAttribute : Attribute
{
}
