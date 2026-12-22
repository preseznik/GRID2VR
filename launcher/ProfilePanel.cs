namespace GRID2VR;

// Classic's view of the careers in CareerList.
internal sealed class ProfilePanel : VerticalStack
{
    readonly CareerList careers;
    readonly Label used = Label("");
    readonly Label message = Label("");
    readonly ListBox list = new() { Name = "CareerProfiles", AccessibleName = "Career profiles", Height = 150,
        IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
    readonly Button use = Button("Use this profile", "UseProfile"), refresh = Button("Refresh", "RefreshProfiles"),
        create = Button("Create new profile…", "CreateProfile"), delete = Button("Delete profile…", "DeleteProfile");
    readonly Label name = Label(""), status = Label(""), saved = Label(""), files = Label("");
    bool idle;

    internal ProfilePanel(ProfileStore profiles)
    {
        careers = new(profiles); Name = "ProfilePanel"; used.Text = careers.Used;
        Controls.Add(used); Controls.Add(list);
        var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(0, 8, 0, 12) };
        buttons.Controls.AddRange([use, refresh, create, delete]); Controls.Add(buttons);
        Controls.Add(new SettingRow("Name", name)); Controls.Add(new SettingRow("Career", status));
        Controls.Add(new SettingRow("Last saved", saved)); Controls.Add(new SettingRow("Save files", files));
        foreach (var line in careers.About) Controls.Add(Label(line));
        Controls.Add(message);
        list.SelectedIndexChanged += (_, _) => Details();
        list.DrawItem += DrawProfile;
        list.FontChanged += (_, _) => list.ItemHeight = list.Font.Height + LauncherAppearance.Px(list, 10);
        list.ItemHeight = list.Font.Height + 10;
        refresh.Click += (_, _) => Reload();
        use.Click += (_, _) => After(careers.Use(Current()!));
        create.Click += (_, _) =>
        {
            using var dialog = new CreateProfileForm(careers);
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) Reload();
        };
        delete.Click += (_, _) =>
        {
            var row = Current(); if (row?.Entry.Info == null) return;
            if (MessageBox.Show(FindForm(), $"Delete profile {row.Entry.Info.Name} and its career saves? This cannot be undone.",
                "Delete profile", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                After(careers.Delete(row));
        };
        SetIdle(false);
    }

    CareerRow? Current() => list.SelectedItem as CareerRow;
    internal void SetIdle(bool value) { idle = value; Actions(); }
    void Actions()
    {
        create.Enabled = idle && careers.CanCreate;
        use.Enabled = idle && CareerList.CanUse(Current());
        delete.Enabled = idle && careers.CanDelete(Current());
    }
    void After(bool changed) { if (changed) Reload(); else message.Text = careers.Message; }
    internal void Reload()
    {
        var highlighted = careers.Reload(Current()?.Entry.Id);
        list.BeginUpdate();
        try { list.Items.Clear(); foreach (var row in careers.Rows) list.Items.Add(row); list.SelectedItem = highlighted; }
        finally { list.EndUpdate(); }
        used.Text = careers.Used; message.Text = careers.Message;
        Details();
    }
    void Details()
    {
        (name.Text, status.Text, saved.Text, files.Text) = careers.Details(Current());
        Actions();
    }
    void DrawProfile(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= list.Items.Count) return;
        var row = (CareerRow)list.Items[e.Index]; var focused = (e.State & DrawItemState.Selected) != 0;
        var back = list.BackColor; var ink = list.ForeColor;
        if (focused) { back = SystemColors.Highlight; ink = SystemColors.HighlightText; }
        if (row.Active && !SystemInformation.HighContrast)
        { back = LauncherAppearance.Dark ? Color.FromArgb(83, 36, 39) : Color.FromArgb(255, 221, 219); ink = LauncherAppearance.Accent; }
        using var brush = new SolidBrush(back); e.Graphics.FillRectangle(brush, e.Bounds);
        TextRenderer.DrawText(e.Graphics, row.ToString(), e.Font, Rectangle.Inflate(e.Bounds, -8, 0), ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }
    static Label Label(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 4, 0, 10) };
    static Button Button(string text, string name) => new() { Text = text, Name = name, AutoSize = true, Padding = new Padding(5, 2, 5, 2) };
}

internal sealed class CreateProfileForm : LauncherForm
{
    internal CreateProfileForm(CareerList careers)
    {
        Text = "Create new profile"; Font = new Font("Segoe UI", 10); AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent; MinimizeBox = MaximizeBox = false;
        ClientSize = new Size(440, 420); MinimumSize = new Size(400, 400);
        var body = new VerticalStack { Padding = new Padding(20) };
        var input = new TextBox { Name = "ProfileName", AccessibleName = "Profile name", MaxLength = 24 };
        var starts = careers.Starts.Select(s => (s.Start, s.About, Button: new RadioButton { Name = s.Start + "Career", Text = s.Label, AutoSize = true })).ToArray();
        var hint = new Label { AutoSize = true, Text = CareerList.NameRule, Margin = new Padding(0, 8, 0, 10) };
        var explanation = new Label { AutoSize = true, Margin = new Padding(0, 12, 0, 12) };
        foreach (var start in starts) start.Button.CheckedChanged += (_, _) => { if (start.Button.Checked) explanation.Text = start.About; };
        if (starts.Length > 0) starts[0].Button.Checked = true;
        var error = new Label { AutoSize = true, UseMnemonic = false };
        var submit = new Button { Text = "Create", AutoSize = true, Enabled = false };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true }; buttons.Controls.AddRange([submit, cancel]);
        body.Controls.AddRange([new Label { Text = "Profile name", AutoSize = true }, input, hint]);
        body.Controls.AddRange([.. starts.Select(s => s.Button)]);
        body.Controls.AddRange([explanation, buttons, error]);
        Controls.Add(body); AutoScroll = true; AcceptButton = submit; CancelButton = cancel;
        input.TextChanged += (_, _) => submit.Enabled = ProfileStore.IsValidNewName(input.Text);
        submit.Click += (_, _) =>
        {
            var problem = careers.Create(input.Text, starts.First(s => s.Button.Checked).Start);
            if (problem is not null) { error.Text = problem; return; }
            DialogResult = DialogResult.OK;
            Close();
        };
    }
}
