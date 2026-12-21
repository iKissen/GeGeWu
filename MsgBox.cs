using System;
using System.Drawing;
using System.Windows.Forms;
using DesktopGrids;

// 自绘消息框（无标题栏圆角卡片）：替代系统 MessageBox；卡片样式见 CardForm（Chrome.cs）
static class MsgBox
{
    public static DialogResult Show(string text) { return Core(null, text, "", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption) { return Core(null, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons) { return Core(null, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Core(null, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def) { return Core(null, text, caption, buttons, icon, def); }
    public static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, MessageBoxOptions opts) { return Core(null, text, caption, buttons, icon, def); }

    public static DialogResult Show(IWin32Window owner, string text) { return Core(owner, text, "", MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption) { return Core(owner, text, caption, MessageBoxButtons.OK, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons) { return Core(owner, text, caption, buttons, MessageBoxIcon.None, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon) { return Core(owner, text, caption, buttons, icon, MessageBoxDefaultButton.Button1); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def) { return Core(owner, text, caption, buttons, icon, def); }
    public static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def, MessageBoxOptions opts) { return Core(owner, text, caption, buttons, icon, def); }

    static DialogResult Core(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, MessageBoxDefaultButton def)
    {
        using (Form f = Build(text, caption, buttons, icon))
        {
            if (owner != null) f.StartPosition = FormStartPosition.CenterParent;
            return f.ShowDialog(owner);
        }
    }

    public static Form Build(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
    {
        string app = I18n.T("appName");
        string cap = string.IsNullOrEmpty(caption) ? app : caption;
        string[] labels = ButtonLabels(buttons);
        DialogResult[] results = ButtonResults(buttons);
        bool danger = IsDangerous(cap + " " + (text ?? ""));
        return CardForm.Message(cap, text ?? "", icon, labels, results, danger);
    }

    // 破坏性操作（删除 / 清空 / 退出…）的确认：主按钮改用危险红，普通确认仍用暖橙
    static bool IsDangerous(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        string[] keys = { "删除", "清空", "卸载", "退出", "解散", "移除", "丢弃", "放弃", "覆盖", "重置", "恢复默认", "注销", "踢出" };
        for (int i = 0; i < keys.Length; i++) if (s.IndexOf(keys[i], StringComparison.Ordinal) >= 0) return true;
        return false;
    }

    static string[] ButtonLabels(MessageBoxButtons b)
    {
        switch (b)
        {
            case MessageBoxButtons.OKCancel: return new string[] { I18n.T("ok"), I18n.T("cancel") };
            case MessageBoxButtons.YesNo: return new string[] { I18n.T("yes"), I18n.T("no") };
            case MessageBoxButtons.YesNoCancel: return new string[] { I18n.T("yes"), I18n.T("no"), I18n.T("cancel") };
            case MessageBoxButtons.RetryCancel: return new string[] { I18n.T("retry"), I18n.T("cancel") };
            case MessageBoxButtons.AbortRetryIgnore: return new string[] { I18n.T("abort"), I18n.T("retry"), I18n.T("ignore") };
            default: return new string[] { I18n.T("ok") };
        }
    }

    static DialogResult[] ButtonResults(MessageBoxButtons b)
    {
        switch (b)
        {
            case MessageBoxButtons.OKCancel: return new DialogResult[] { DialogResult.OK, DialogResult.Cancel };
            case MessageBoxButtons.YesNo: return new DialogResult[] { DialogResult.Yes, DialogResult.No };
            case MessageBoxButtons.YesNoCancel: return new DialogResult[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel };
            case MessageBoxButtons.RetryCancel: return new DialogResult[] { DialogResult.Retry, DialogResult.Cancel };
            case MessageBoxButtons.AbortRetryIgnore: return new DialogResult[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore };
            default: return new DialogResult[] { DialogResult.OK };
        }
    }
}