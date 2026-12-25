using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using NineSolsMusicReplacer;

namespace PackTool;

/// <summary>Asks for a Wwise event name (with suggestions of known music events not yet in the pack).</summary>
internal sealed class EventPromptDialog : Form
{
    private readonly ComboBox _combo;

    public string EventName { get; private set; } = "";

    public EventPromptDialog(IEnumerable<PackEntry> existing)
    {
        var s = Loc.S;
        Text = s.DialogNewEntryTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(440, 150);
        Font = new Font("Segoe UI", 9f);

        var used = new HashSet<string>(existing.Select(t => t.Event), StringComparer.Ordinal);
        var suggestions = new List<string>();
        foreach (var ev in BossRegistry.Known) if (!used.Contains(ev)) suggestions.Add(ev);
        // Any extra events already present in the pack can serve as spelling examples.
        foreach (var t in existing)
            if (!string.IsNullOrWhiteSpace(t.Event) && !suggestions.Contains(t.Event) && !BossRegistry.IsKnown(t.Event))
                suggestions.Add(t.Event);

        var label = new Label
        {
            Text = s.EventPromptLabel,
            AutoSize = true,
            Location = new Point(12, 12),
        };
        _combo = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Location = new Point(12, 36),
            Width = 416,
        };
        _combo.Items.AddRange(suggestions.Cast<object>().ToArray());
        _combo.Text = suggestions.Count > 0 ? suggestions[0] : "";

        var hint = new Label
        {
            Text = s.EventPromptHint,
            AutoSize = true,
            ForeColor = Color.DimGray,
            Location = new Point(12, 66),
        };

        var ok = new Button { Text = "OK", Width = 92, Height = 28, Location = new Point(244, 104), DialogResult = DialogResult.None };
        var cancel = new Button { Text = s.Cancel, Width = 92, Height = 28, Location = new Point(340, 104), DialogResult = DialogResult.Cancel };
        ok.Click += Ok_Click;

        Controls.AddRange(new Control[] { label, _combo, hint, ok, cancel });
        AcceptButton = ok;
        CancelButton = cancel;
        Shown += (s2, e) => { _combo.Focus(); _combo.SelectAll(); };
    }

    private void Ok_Click(object sender, EventArgs e)
    {
        var s = Loc.S;
        string name = (_combo.Text ?? "").Trim();
        if (name.Length == 0)
        {
            MessageBox.Show(this, s.DialogEmptyEvent, s.DialogNewEntryTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!BossRegistry.IsKnown(name))
        {
            var r = MessageBox.Show(this,
                Loc.Fmt(s.DialogUnknownEvent, name),
                s.DialogUnknownEventTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (r != DialogResult.Yes) return;
        }
        EventName = name;
        DialogResult = DialogResult.OK;
        Close();
    }
}
