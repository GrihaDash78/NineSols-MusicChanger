using System.Collections.Generic;

namespace NineSolsMusicReplacer;

/// <summary>
/// Well-known music events (Wwise event names from BGM_All.bnk / BGM_Final.bnk): boss themes and the ending credits.
/// Used by PackTool as suggestions for new pack entries and for its "unknown event" hint.
/// The plugin itself does not restrict replacement to this list: any event mapped in an enabled
/// music pack is intercepted (for example area music such as BGM_Area_A9_Party, or custom events
/// added by other mods).
/// </summary>
internal static class BossRegistry
{
    public const string Yingzhao = "BGM_A2_S5_SpearHorse";
    public const string Goumang = "BGM_A3_Boss";
    public const string Yanlao = "BGM_A4_Boss";
    public const string Jiequan = "BGM_A5_Boss";
    public const string LadyEthereal = "BGM_A7_Boss";
    public const string Ji = "BGM_Boss_A10";
    public const string FuxiNuwa = "BGM_A9_Boss";
    public const string EigongP1 = "BGM_Boss_A11_P1";
    public const string EigongP2 = "BGM_Boss_A11_P2";
    public const string EigongP3 = "BGM_Boss_A11_P3";
    public const string EigongEnd = "BGM_Boss_A11_End";
    public const string EndCredit = "BGM_EndCredit_NineSols";

    public static readonly string[] Known =
    {
        Yingzhao, Goumang, Yanlao, Jiequan, LadyEthereal, Ji, FuxiNuwa,
        EigongP1, EigongP2, EigongP3, EigongEnd, EndCredit
    };

    private static readonly HashSet<string> _known = new HashSet<string>(Known);

    public static bool IsKnown(string eventName) => eventName != null && _known.Contains(eventName);
}
