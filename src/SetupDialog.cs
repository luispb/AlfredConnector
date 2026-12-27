namespace AlfredConnector;

internal static class SetupDialog
{
    public static int Configure()
    {
        ApplicationConfiguration.Initialize();
        using var dialog = new Form
        {
            Text = "AlfredConnector | Cloudflare Access",
            ClientSize = new(544, 340),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false
        };
        var host = new TextBox { Left = 164, Top = 68, Width = 360, PlaceholderText = "gateway.example.org" };
        var mode = new ComboBox { Left = 164, Top = 108, Width = 360, DropDownStyle = ComboBoxStyle.DropDownList };
        mode.Items.AddRange(["Direct installation", "Microsoft Store"]);
        var port = new NumericUpDown
        {
            Left = 164, Top = 148, Width = 110,
            Minimum = Settings.MinPort, Maximum = Settings.MaxPort, Value = Settings.DefaultPort
        };
        var id = new TextBox { Left = 164, Top = 188, Width = 360, UseSystemPasswordChar = true };
        var secret = new TextBox { Left = 164, Top = 228, Width = 360, UseSystemPasswordChar = true };
        var save = new Button { Text = "Encrypt and save", Left = 354, Top = 284, Width = 170, Height = 34 };
        var cancel = new Button { Text = "Cancel", Left = 230, Top = 284, Width = 110, Height = 34, DialogResult = DialogResult.Cancel };
        static Label Caption(string text, int top) => new() { Left = 18, Top = top + 3, Width = 144, Text = text };
        dialog.SuspendLayout();
        dialog.AutoScaleDimensions = new(96, 96);
        dialog.AutoScaleMode = AutoScaleMode.Dpi;
        dialog.Controls.AddRange([
            new Label { Left = 18, Top = 14, Width = 506, Height = 48,
                Text = "Check the domain before saving. Use a Cloudflare Access service token, not your password or OpenClaw token." },
            Caption("Gateway domain", host.Top), host,
            Caption("Windows Companion", mode.Top), mode,
            Caption("Local port", port.Top), port,
            Caption("Client ID", id.Top), id,
            Caption("Client Secret", secret.Top), secret, save, cancel
        ]);
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        dialog.ResumeLayout();

        if (File.Exists(Settings.FileName))
        {
            try
            {
                var previous = Settings.Load(Settings.FileName);
                host.Text = previous.Host;
                port.Value = previous.Port;
                mode.SelectedIndex = previous.Mode == CompanionMode.Direct ? 0 : 1;
            }
            catch (Exception e) when (Settings.IsStorageError(e))
            {
                MessageBox.Show(dialog, "Could not read the existing settings. Saving will replace them.");
            }
        }

        save.Click += (_, _) =>
        {
            var settings = new Settings
            {
                Host = host.Text.Trim().ToLowerInvariant(),
                Mode = mode.SelectedIndex switch { 0 => CompanionMode.Direct, 1 => CompanionMode.Store, _ => default },
                Port = (int)port.Value,
                ClientId = id.Text.Trim(),
                ClientSecret = secret.Text.Trim()
            };
            if (settings.ValidationError() is string error)
            {
                MessageBox.Show(dialog, error);
                return;
            }
            try
            {
                settings.Save(Settings.FileName);
                id.Clear();
                secret.Clear();
                dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (Settings.IsStorageError(e))
            {
                MessageBox.Show(dialog, $"Could not save settings: {e.GetType().Name}");
            }
        };
        return dialog.ShowDialog() == DialogResult.OK ? 0 : 1;
    }
}
