using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace AstroModLoader
{
    public enum AppLanguage
    {
        English,
        SimplifiedChinese
    }

    /// <summary>
    /// Display-only localization. English is the source language; when
    /// Simplified Chinese is selected, known UI strings are looked up here.
    /// Mod files, integration and save data are never touched by this class.
    /// </summary>
    public static class Localization
    {
        public static AppLanguage CurrentLanguage = AppLanguage.English;
        public static bool IsChinese => CurrentLanguage == AppLanguage.SimplifiedChinese;

        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Main window
            { "Mods:", "模组：" },
            { "Integrating...", "正在整合..." },
            { "Exit", "退出" },
            { "Settings...", "设置..." },
            { "Play", "启动游戏" },
            { "Refresh", "刷新" },
            { "Profiles...", "配置方案..." },
            { "Sync from IP", "从 IP 同步" },
            { "Add mod...", "添加模组..." },

            // Common buttons
            { "OK", "确定" },
            { "Cancel", "取消" },
            { "Yes", "是" },
            { "No", "否" },
            { "Continue", "继续" },
            { "Continue anyways", "仍然继续" },
            { "Install", "安装" },
            { "Open in browser", "在浏览器中打开" },
            { "Delete artifacts", "删除残留文件" },
            { "Exit program", "退出程序" },
            { "No, disable mods", "否，禁用模组" },

            // Settings
            { "Close", "关闭" },
            { "Settings", "设置" },
            { "Settings:", "设置：" },
            { "Game Installation Path:", "游戏安装路径：" },
            { "Accent Color:", "强调色：" },
            { "Theme:", "主题：" },
            { "Platform:", "平台：" },
            { "Set", "选" },
            { "Local Data Path:", "本地数据路径：" },
            { "Refuse mismatched connections", "拒绝不匹配的联机连接" },
            { "About...", "关于..." },
            { "Uninstall UE4SS...", "卸载 UE4SS..." },
            { "Install UE4SS...", "安装 UE4SS..." },
            { "Disable Lua clean-up (for mod makers)", "禁用 Lua 清理（供模组作者使用）" },
            { "Enable custom integrator routines", "启用自定义整合例程" },
            { "Reset...", "重置..." },

            // Profiles
            { "Profiles:", "配置方案：" },
            { "Save", "保存" },
            { "Delete", "删除" },
            { "New...", "新建..." },
            { "Load", "加载" },
            { "ProfileSelector", "配置方案" },
            { "InitialPathPrompt", "选择游戏路径" },
            { "ProgressBarPopup", "正在同步服务器" },

            // Prompts / about / progress
            { "About", "关于" },
            { "View license", "许可协议" },
            { "View 3rd-party software", "查看第三方软件" },
            { "License", "许可协议" },
            { "List of 3rd-party software", "第三方软件列表" },
            { "Select your game installation directory:", "选择游戏安装目录：" },
            { "Invalid path!", "路径无效！" },
            { "Browse", "浏览..." },
            { "Working...", "正在处理..." },

            // Language selection and additional UI text
            { "Language:", "语言：" },
            { "AstroModLoader Classic", "AstroModLoader Classic 中文版" },
            { "The language has been changed. Restart AstroModLoader Classic to apply it.", "语言已更改。请重新启动 AstroModLoader Classic 后生效。" },
            { "Unknown", "未知" },
            { "(Pirated?)", "（疑似盗版？）" },
            { "Invalid color!", "颜色值无效！" },
            { "The specified game path is invalid!", "指定的游戏路径无效！" },
            { "The specified local path is invalid!", "指定的本地路径无效！" },
            { "This is not a valid path!", "路径格式无效！" },
            { "This is not the correct path!", "该路径不正确！" },
            { "Please select a profile to load it.", "请选择一个要加载的配置方案。" },
            { "Successfully loaded from profile.", "已从配置方案成功加载。" },
            { "Successfully overwrote profile.", "配置方案已成功覆盖。" },
            { "Successfully created profile.", "配置方案已成功创建。" },
            { "Please select a profile to delete it.", "请选择一个要删除的配置方案。" },
            { "Are you sure you want to delete this profile?", "确定要删除这个配置方案吗？" },
            { "Successfully deleted profile.", "配置方案已成功删除。" },
            { "Please select a profile to export it as a .zip file.", "请选择要导出为 .zip 文件的配置方案。" },
            { "Export a profile", "导出配置方案" },
            { "Successfully exported profile.", "配置方案已成功导出。" },
            { "Please select a profile to save to it.", "请选择要保存到的配置方案。" },
            { "Successfully saved to profile.", "已成功保存到配置方案。" },
            { "Name this profile:", "为此配置方案命名：" },
            { "Do you want to overwrite this profile?", "要覆盖此配置方案吗？" },
            { "Finding server", "正在查找服务器" },
            { "Fetching index files", "正在获取索引文件" },
            { "Refreshing version display", "正在刷新版本显示" },
            { "Reordering mods", "正在重新排序模组" },
            { "Adding profile", "正在添加配置方案" },
            { "Done!", "完成！" },
            { "Failed to access PlayFab!", "访问 PlayFab 失败！" },
            { "The syncing process was canceled.", "同步过程已取消。" },
            { "Failed to find an online AML-compatible server with the requested address!", "未找到指定地址的在线 AML 兼容服务器！" },
            { "Canceled!", "已取消！" },
            { "Successfully installed UE4SS.", "UE4SS 安装成功。" },
            { "Successfully uninstalled UE4SS.", "UE4SS 卸载成功。" },
            { "Failed to download UE4SS from the web!", "从网络下载 UE4SS 失败！" },
            { "Failed to unpack UE4SS!", "解压 UE4SS 失败！" },
            { "Failed to uninstall UE4SS!", "卸载 UE4SS 失败！" },
            { "Latest", "最新版" },
            { "Optional?", "可选？" },
            { "Game Build", "游戏版本" },
            { "Version", "版本" },
            { "Author", "作者" },
            { "Name", "名称" },
        };

        public static string T(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            if (!IsChinese) return text;
            return Texts.TryGetValue(text, out string translated) ? translated : text;
        }

        public static string L(string english, string chinese)
        {
            return IsChinese ? chinese : english;
        }

        public static string LanguageName(string value)
        {
            if (value == nameof(AppLanguage.SimplifiedChinese)) return "简体中文";
            return "English";
        }

        // Accent preset names double as configuration keys. Only the displayed
        // text is localized; the underlying key stays in English.
        private static readonly Dictionary<string, string> AccentNames = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Sleek Yellow", "流线黄" },
            { "Fern Green", "蕨绿" },
            { "Soft Pink", "柔粉" },
            { "Astro Blue", "星际蓝" },
            { "Alert Red", "警示红" },
            { "Safety Orange", "安全橙" },
            { "Asphalt Gray", "沥青灰" },
            { "Polar White", "极地白" },
            { "Jet Black", "曜石黑" },
        };

        public static string AccentName(string key)
        {
            if (string.IsNullOrEmpty(key) || !IsChinese) return key;
            return AccentNames.TryGetValue(key, out string name) ? name : key;
        }

        public static string AccentKey(string displayedName)
        {
            if (!IsChinese) return displayedName;
            foreach (KeyValuePair<string, string> pair in AccentNames)
            {
                if (string.Equals(pair.Value, displayedName, StringComparison.Ordinal)) return pair.Key;
            }
            return displayedName;
        }

        public static string ThemeName(string value)
        {
            if (!IsChinese) return value;
            switch (value)
            {
                case "Dark": return "深色";
                case "Light": return "浅色";
                case "Blue": return "蓝色";
                default: return value;
            }
        }

        public static string PlatformName(string value)
        {
            if (!IsChinese) return value;
            switch (value)
            {
                case "Steam": return "Steam 平台";
                case "SteamEA": return "Steam EA 平台";
                case "Win10": return "Win10 / 微软商店";
                case "Custom": return "自定义路径";
                case "Server": return "服务端";
                case "Unknown": return "未知";
                default: return value;
            }
        }

        /// <summary>Translate static text in the designer-generated controls.</summary>
        public static void Apply(Control root)
        {
            if (root == null || !IsChinese) return;
            if (!string.IsNullOrEmpty(root.Text) && Texts.TryGetValue(root.Text, out string translated))
            {
                root.Text = translated;
            }
            foreach (Control child in root.Controls)
            {
                Apply(child);
            }
        }
    }
}
