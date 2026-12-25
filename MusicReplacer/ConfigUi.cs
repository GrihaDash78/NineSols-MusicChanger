using System;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace NineSolsMusicReplacer;

/// <summary>
/// Minimal copy of BepInEx ConfigurationManager's tag object (matched by type name via reflection).
/// Used to override how float range sliders and booleans are drawn, and to control ordering /
/// whether a setting is only shown with "Advanced settings" enabled, as well as the displayed
/// name and category (localized without changing the config section/key names).
/// Keep field names and types identical to ConfigurationManager's template.
/// </summary>
internal sealed class ConfigurationManagerAttributes
{
    public Action<ConfigEntryBase> CustomDrawer;
    public int? Order;
    public bool? IsAdvanced;
    public bool? ShowRangeAsPercent;
    public string DispName;
    public string Category;
}

/// <summary>Float slider + text field formatted with exactly 3 decimal places (millisecond precision).</summary>
internal static class ConfigUi
{
    public static ConfigDescription RangeFloat(string description, float min, float max, string dispName = null, int? order = null, string category = null)
    {
        return new ConfigDescription(description, new AcceptableValueRange<float>(min, max),
            new ConfigurationManagerAttributes
            {
                CustomDrawer = entry => DrawFloatSlider(entry, min, max),
                DispName = dispName,
                Order = order,
                Category = category,
            });
    }

    /// <summary>
    /// Boolean setting drawn as two side-by-side buttons (Disabled / Enabled) instead of a checkbox.
    /// The active state is highlighted; clicking the other button switches the value.
    /// </summary>
    public static ConfigDescription BoolButtons(string description, bool? isAdvanced = null, string dispName = null, int? order = null, string category = null)
    {
        return new ConfigDescription(description, null,
            new ConfigurationManagerAttributes
            {
                CustomDrawer = DrawBoolButtons,
                IsAdvanced = isAdvanced,
                DispName = dispName,
                Order = order,
                Category = category,
            });
    }

    public static void DrawBoolButtons(ConfigEntryBase setting)
    {
        if (setting is not ConfigEntry<bool> entry) return;

        bool value = entry.Value;
        bool clickedOn;
        bool clickedOff;
        GUILayout.BeginHorizontal(GUILayout.ExpandWidth(true));
        clickedOff = GUILayout.Toggle(!value, Loc.S.BoolDisabled, GUI.skin.button, GUILayout.ExpandWidth(true));
        clickedOn = GUILayout.Toggle(value, Loc.S.BoolEnabled, GUI.skin.button, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();

        // A toggle button returns the opposite state when the already active button is clicked;
        // ignore that so the two buttons behave like a segmented switch.
        if (!value && clickedOn) entry.Value = true;
        else if (value && clickedOff) entry.Value = false;
    }

    private static void DrawFloatSlider(ConfigEntryBase setting, float min, float max)
    {
        if (setting is not ConfigEntry<float> entry) return;

        float current = entry.Value;
        float slider = GUILayout.HorizontalSlider(current, min, max, GUILayout.ExpandWidth(true));
        if (Math.Abs(slider - current) > (max - min) / 1000f)
        {
            float rounded = Round3(slider);
            if (Math.Abs(rounded - current) > 0.00005f)
            {
                entry.Value = rounded;
                current = entry.Value;
            }
        }

        string text = current.ToString("0.000", CultureInfo.InvariantCulture);
        string edited = GUILayout.TextField(text, GUILayout.Width(56f));
        if (string.Equals(edited, text, StringComparison.Ordinal)) return;

        string normalized = (edited ?? "").Trim().Replace(',', '.');
        if (!float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)) return;

        parsed = Mathf.Clamp(parsed, min, max);
        parsed = Round3(parsed);
        if (Math.Abs(parsed - current) > 0.00005f) entry.Value = parsed;
    }

    private static float Round3(float value) => Mathf.Round(value * 1000f) / 1000f;
}
