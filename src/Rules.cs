using System;
using System.Collections.Generic;
using System.Text;

/// What may be touched without his yes, and how labels are compared. Same rules as the phone hand.
static class Rules
{
    static readonly HashSet<string> RISK = Words(
        "send post publish share reply forward submit pay buy purchase order checkout donate transfer subscribe unsubscribe delete remove " +
        "erase discard uninstall install update confirm allow grant accept agree approve ok okay yes continue next proceed login signin " +
        "signup logout signout register call dial video reset disable enable block report join leave follow save connect pair stop " +
        "authorize unlock transact withdraw overwrite replace format shutdown restart merge deploy run " +
        "ارسال ارسل ابعت بعت نشر انشر مشاركه شارك رد تحويل حول توجيه دفع ادفع شراء اشتر اشتري طلب اطلب تبرع اشتراك اشترك حذف احذف " +
        "ازاله ازل مسح امسح محي تجاهل الغاء تثبيت ثبت تنزيل تحديث تاكيد اكد سماح السماح اسمح قبول اقبل موافق موافقه اوافق حسنا نعم " +
        "متابعه استمرار التالي دخول خروج مغادره تسجيل اتصال اتصل مكالمه فيديو اعاده ضبط تعطيل ايقاف تفعيل تشغيل حظر ابلاغ انضمام حفظ ربط اقران " +
        "envoyer supprimer effacer payer acheter confirmer publier partager installer desinstaller appeler autoriser accepter bloquer enregistrer");
    static readonly string[] PAIRS = { "sign in", "log in", "sign up", "sign out", "log out", "turn on", "turn off", "place order", "don t save", "dont save" };
    static readonly string[] BLOCKED = { "bank", "wallet", "paypal", "binance", "coinbase", "whish", "omt", "authenticator", "keepass", "bitwarden",
        "lastpass", "1password", "onepassword", "dashlane", "credential", "passkey", "password", "crypto", "logonui", "lockapp", "consent",
        "accounts.google", "login.microsoftonline", "login.live", "chrome://settings/pass", "مصرف", "بنك" };
    static readonly string[] SYSTEM = { "systemsettings", "taskmgr", "regedit", "mmc", "control", "securityhealth", "sechealthui", "msiexec", "powershell", "pwsh", "cmd",
        "windowsterminal", "conhost", "openconsole", "wscript", "rstrui", "msconfig", "diskpart", "cleanmgr", "optionalfeatures", "winstore.app", "windowsstore", "secpol", "gpedit" };

    public static bool Blocked(string where) { string l = where.ToLowerInvariant(); foreach (string b in BLOCKED) if (l.Contains(b)) return true; return false; }
    public static bool Sys(string proc) { string l = proc.ToLowerInvariant(); foreach (string b in SYSTEM) if (l == b || b.Length > 7 && l.Contains(b)) return true; return false; }

    /// Null when free to touch, else the reason to ask him first.
    public static string Risk(string proc, string label, bool isSwitch, bool row)
    {
        if (Sys(proc)) return "system window";
        if (isSwitch) return "on/off switch";
        if (row) return null;
        string l = Norm(label);
        if (l.Length == 0) return "no name on it";
        foreach (string two in PAIRS) if ((" " + l + " ").Contains(" " + two + " ")) return "words " + two;
        foreach (string w in l.Split(' ')) if (RISK.Contains(w) || w.StartsWith("ال", StringComparison.Ordinal) && RISK.Contains(w.Substring(2))) return "word " + w;
        return null;
    }

    /// The browser's own address field, in English, Arabic or French.
    public static bool AddressBar(string label) { string l = Norm(label); return l.StartsWith("address and search bar") || l.StartsWith("شريط العناوين") || l.StartsWith("barre d adresse"); }

    static readonly HashSet<string> FREEKEYS = new HashSet<string>("esc tab shift+tab up down left right pageup pagedown home end ctrl+home ctrl+end ctrl+a ctrl+c ctrl+z ctrl+y ctrl+f ctrl+l ctrl+t ctrl+tab ctrl+0 ctrl+plus ctrl+minus alt+left alt+right shift+left shift+right shift+up shift+down f3 f11".Split(' '));

    /// Enter can send, save or say yes: free only in an address or search box.
    public static string RiskKey(string proc, string combo, string focusName, string focusId, bool focusIsField)
    {
        if (Sys(proc)) return "system window";
        if (FREEKEYS.Contains(combo)) return null;
        if (combo == "enter" && focusIsField)
        {
            string f = " " + Norm(focusName) + " " + Norm(focusId) + " ";
            foreach (string s in new[] { "search", "address", "بحث", "البحث", "ابحث", "العنوان", "عنوان", "العناوين" }) if (f.Contains(" " + s + " ")) return null;
            if ((focusId ?? "").ToLowerInvariant().Contains("search")) return null;
        }
        return "key " + combo;
    }

    public static string Norm(string s)
    {
        if (s == null) return "";
        StringBuilder b = new StringBuilder();
        foreach (char c0 in s.ToLowerInvariant())
        {
            char c = c0;
            if (c >= 0x064B && c <= 0x0652 || c == 0x0640 || c >= 0x200B && c <= 0x200F || c >= 0x202A && c <= 0x202E || c >= 0x2066 && c <= 0x2069 || c == 0xFEFF) continue;
            if (c == 'أ' || c == 'إ' || c == 'آ') c = 'ا';
            else if (c == 'ى' || c == 'ئ') c = 'ي';
            else if (c == 'ة') c = 'ه';
            else if (c == 'ؤ') c = 'و';
            else if (c == 'é' || c == 'è') c = 'e';
            if (char.IsLetterOrDigit(c)) b.Append(c); else if (b.Length > 0 && b[b.Length - 1] != ' ') b.Append(' ');
        }
        return b.ToString().Trim();
    }

    /// 3 same, 2 starts with, 1 holds as whole words, 0 no.
    public static int Match(string have, string want)
    {
        string h = Norm(have), w = Norm(want);
        if (w.Length == 0) return have != null && want.Trim().Length > 0 && have.Trim() == want.Trim() ? 3 : 0;   // names like + or =
        if (h.Length == 0) return 0;
        if (h == w) return 3;
        if (h.StartsWith(w + " ", StringComparison.Ordinal)) return 2;
        return (" " + h + " ").Contains(" " + w + " ") ? 1 : 0;
    }

    static HashSet<string> Words(string s) { HashSet<string> r = new HashSet<string>(); foreach (string w in s.Split(' ')) r.Add(Norm(w)); return r; }

    public static int Test()
    {
        int bad = 0, n = 0;
        Action<bool, string> t = delegate(bool ok, string what) { n++; if (!ok) { bad++; Console.WriteLine("FAILED " + what); } };
        t(Risk("chrome", "Send", false, false) != null, "send");
        t(Risk("chrome", "إرسال", false, false) != null, "ar send");
        t(Risk("chrome", "الحذف", false, false) != null, "ar delete with al");
        t(Risk("chrome", "Don't save", false, false) != null, "dont save");
        t(Risk("chrome", "Sign in with Google", false, false) != null, "sign in");
        t(Risk("chrome", "", false, false) != null, "unnamed");
        t(Risk("chrome", "Zoom in", false, false) == null, "zoom in free");
        t(Risk("calculatorapp", "Five", false, false) == null, "five free");
        t(Risk("chrome", "send me the file", false, true) == null, "row is content");
        t(Risk("SystemSettings", "Display", false, false) != null, "settings");
        t(Sys("SecHealthUI"), "security window"); t(Risk("chrome", "Wi-Fi", true, false) != null, "switch");
        t(Sys("cmd") && Sys("powershell") && !Sys("notepad") && !Sys("cmdrunner"), "terminals");
        t(Blocked("chrome | Online Banking - Bank Audi") && Blocked("KeePassXC") && !Blocked("notepad | shopping"), "blocked");
        t(RiskKey("chrome", "enter", "Address and search bar", "", true) == null, "enter in address bar");
        t(RiskKey("chrome", "enter", "Type a message", "", true) != null, "enter in chat");
        t(RiskKey("notepad", "alt+f4", "", "", false) != null && RiskKey("explorer", "delete", "", "", false) != null && RiskKey("chrome", "ctrl+w", "", "", false) != null, "closing keys");
        t(RiskKey("chrome", "ctrl+plus", "", "", false) == null, "zoom key");
        t(AddressBar("شريط العناوين والبحث | https://www.blombank.com/login") && Blocked("شريط العناوين والبحث | https://www.blombank.com/login") && !AddressBar("Bank address"), "bank page in an Arabic browser");
        t(RiskKey("chrome", "enter", "شريط العناوين والبحث | x", "view_1012", true) == null, "enter in the Arabic address bar");
        t(Match("Paint - Untitled", "paint") == 2 && Match("المنبّه", "المنبه") == 3 && Match("+", "+") == 3 && Match("-", "+") == 0 && Match("x", "") == 0, "match");
        Console.WriteLine("tests " + n + " failed " + bad);
        return bad;
    }
}
