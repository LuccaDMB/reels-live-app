using System.Drawing.Drawing2D;

namespace ReactionManager;

/// <summary>
/// Editor for the PRO MAX and GUSTAVO media (GIF/image/video per slot) and the
/// alarm / GUSTAVO-sound volumes. Animations, timers, cooldowns and the sound
/// files themselves are not changed here — only the six media slots and the two
/// volume percentages.
/// </summary>
public sealed class SpecialMediaDialog : Form
{
    private const string MediaFilter =
        "Imagens, GIFs e vídeos (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v|" +
        "Imagens e GIFs (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|" +
        "Vídeos (*.mp4;*.webm;*.mov;*.m4v)|*.mp4;*.webm;*.mov;*.m4v";

    private sealed class SlotRow
    {
        public string Key = "";
        public string AssetBase = "";
        public string DefaultPath = "";
        public string DefaultMime = "";
        public string Title = "";
        public MediaRef Ref = new();
        public readonly PictureBox Pic = new();
        public readonly Label FileLabel = new();
        public readonly Button Pick = new();
        public readonly Button Reset = new();
    }

    private readonly SpecialMediaDraft _draft;
    private readonly string _repoRoot;
    private readonly ToolTip _tips = new();
    private readonly List<SlotRow> _rows = new();
    private readonly TrackBar _trackPmVolume = new();
    private readonly Label _lblPmVolumeValue = new();
    private readonly TrackBar _trackGusVolume = new();
    private readonly Label _lblGusVolumeValue = new();
    private readonly Button _btnOk = new();
    private readonly Button _btnCancel = new();

    public SpecialMediaDraft? ResultDraft { get; private set; }

    public SpecialMediaDialog(SpecialMediaDraft draft, string repoRoot)
    {
        _draft = draft.Clone();
        _repoRoot = repoRoot;
        BuildUi();
        RefreshAll();
    }

    private static Label MakeLabel(string text, int x, int y, int w, int h = 24, Font? font = null, Color? color = null) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(w, h),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true,
        Font = font,
        ForeColor = color ?? Color.FromArgb(30, 41, 59)
    };

    // Layout values are logical pixels at 96 DPI; WinForms scales them via AutoScaleMode.Dpi.
    private void BuildUi()
    {
        Text = "PRO MAX e GUSTAVO — mídias e volumes";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(780, 602);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(248, 249, 251);

        BuildSection("PRO MAX — mídias (GIF, imagem ou vídeo) e volume do alarme", 12,
            "Volume do alarme (promax-alarm.m4a):", _trackPmVolume, _lblPmVolumeValue,
            "0% = mudo · 100% = total", _draft.ProMax.VolumePct,
            new (string, string, string, string, string, MediaRef)[]
            {
                (SpecialMediaDraft.ProMaxAlarmKey, "Cartão 1 — alarme", SpecialMediaDefaults.ProMaxAlarmPath, SpecialMediaDefaults.ProMaxAlarmMime, "promax-alarm", _draft.ProMax.Alarm),
                (SpecialMediaDraft.ProMaxAlertKey, "Cartão 2 — alerta", SpecialMediaDefaults.ProMaxAlertPath, SpecialMediaDefaults.ProMaxAlertMime, "promax-alert", _draft.ProMax.Alert),
                (SpecialMediaDraft.ProMaxArtKey, "Arte que voa girando", SpecialMediaDefaults.ProMaxArtPath, SpecialMediaDefaults.ProMaxArtMime, "promax-art", _draft.ProMax.Art)
            });

        BuildSection("GUSTAVO — mídias (GIF, imagem ou vídeo) e volume do som", 284,
            "Volume do som do GUSTAVO:", _trackGusVolume, _lblGusVolumeValue,
            "0% = mudo · 100% = total", _draft.Gustavo.VolumePct,
            new (string, string, string, string, string, MediaRef)[]
            {
                (SpecialMediaDraft.GustavoVid1Key, "Cartão 1 — vídeo/arte", SpecialMediaDefaults.GustavoVid1Path, SpecialMediaDefaults.GustavoVid1Mime, "gustavo-vid1", _draft.Gustavo.Vid1),
                (SpecialMediaDraft.GustavoVid2Key, "Cartão 2 — vídeo/arte", SpecialMediaDefaults.GustavoVid2Path, SpecialMediaDefaults.GustavoVid2Mime, "gustavo-vid2", _draft.Gustavo.Vid2),
                (SpecialMediaDraft.GustavoArtKey, "Arte que voa girando", SpecialMediaDefaults.GustavoArtPath, SpecialMediaDefaults.GustavoArtMime, "gustavo-art", _draft.Gustavo.Art)
            });

        var hint = MakeLabel(
            "As animações, os tempos e os cooldowns do PRO MAX e do GUSTAVO não mudam: só as mídias acima e os volumes.",
            16, 556, 496, 36, new Font("Segoe UI", 8.5f), Color.FromArgb(100, 106, 118));
        hint.AutoEllipsis = false;
        Controls.Add(hint);

        _btnOk.Location = new Point(526, 556);
        _btnOk.Size = new Size(120, 34);
        _btnOk.Text = "Salvar";
        _btnOk.UseVisualStyleBackColor = true;
        _btnOk.Click += (_, _) => OnOk();
        Controls.Add(_btnOk);

        _btnCancel.Location = new Point(656, 556);
        _btnCancel.Size = new Size(108, 34);
        _btnCancel.Text = "Cancelar";
        _btnCancel.DialogResult = DialogResult.Cancel;
        _btnCancel.UseVisualStyleBackColor = true;
        Controls.Add(_btnCancel);

        AcceptButton = _btnOk;
        CancelButton = _btnCancel;
        FormClosed += (_, _) => _tips.Dispose();

        // Must be assigned after all controls exist (scales everything to the real DPI).
        AutoScaleDimensions = new SizeF(96F, 96F);
    }

    private void BuildSection(string title, int top, string volumeLabel, TrackBar track, Label valueLabel,
        string volumeHint, int initialVolume,
        (string Key, string Title, string DefaultPath, string DefaultMime, string AssetBase, MediaRef Ref)[] slots)
    {
        var grp = new GroupBox
        {
            Text = title,
            Location = new Point(16, top),
            Size = new Size(748, 264),
            BackColor = Color.White
        };
        Controls.Add(grp);

        grp.Controls.Add(MakeLabel(volumeLabel, 14, 26, 256, 24));
        track.Location = new Point(272, 22);
        track.Size = new Size(228, 30);
        track.AutoSize = false;
        track.Minimum = SpecialMediaDefaults.MinVolumePct;
        track.Maximum = SpecialMediaDefaults.MaxVolumePct;
        track.TickFrequency = 10;
        track.SmallChange = 5;
        track.LargeChange = 10;
        track.TickStyle = TickStyle.None;
        track.Value = Math.Clamp(initialVolume, SpecialMediaDefaults.MinVolumePct, SpecialMediaDefaults.MaxVolumePct);
        track.ValueChanged += (_, _) =>
        {
            valueLabel.Text = track.Value + "%";
        };
        _tips.SetToolTip(track, "Volume do som (0% = mudo, 100% = volume total). Não altera as mídias nem as animações.");
        grp.Controls.Add(track);

        valueLabel.Location = new Point(504, 24);
        valueLabel.Size = new Size(52, 24);
        valueLabel.Text = track.Value + "%";
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;
        valueLabel.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        valueLabel.ForeColor = Color.FromArgb(30, 41, 59);
        grp.Controls.Add(valueLabel);

        var hint = MakeLabel(volumeHint, 560, 24, 174, 24, new Font("Segoe UI", 8.5f), Color.FromArgb(100, 106, 118));
        grp.Controls.Add(hint);

        var y = 58;
        foreach (var s in slots)
        {
            AddSlotRow(grp, s.Key, s.Title, s.DefaultPath, s.DefaultMime, s.AssetBase, s.Ref, y);
            y += 64;
        }
    }

    private void AddSlotRow(GroupBox parent, string key, string title, string defaultPath, string defaultMime,
        string assetBase, MediaRef mediaRef, int y)
    {
        var row = new SlotRow
        {
            Key = key,
            Title = title,
            DefaultPath = defaultPath,
            DefaultMime = defaultMime,
            AssetBase = assetBase,
            Ref = mediaRef
        };
        _rows.Add(row);

        row.Pic.Location = new Point(14, y);
        row.Pic.Size = new Size(96, 56);
        row.Pic.BorderStyle = BorderStyle.FixedSingle;
        row.Pic.SizeMode = PictureBoxSizeMode.Zoom;
        row.Pic.BackColor = Color.FromArgb(20, 23, 32);
        row.Pic.TabStop = false;
        parent.Controls.Add(row.Pic);

        var titleLabel = MakeLabel(title, 120, y + 2, 420, 24, new Font("Segoe UI", 9.5f, FontStyle.Bold));
        parent.Controls.Add(titleLabel);

        row.FileLabel.Location = new Point(120, y + 28);
        row.FileLabel.Size = new Size(420, 22);
        row.FileLabel.TextAlign = ContentAlignment.MiddleLeft;
        row.FileLabel.AutoEllipsis = true;
        row.FileLabel.Font = new Font("Segoe UI", 8.75f);
        row.FileLabel.ForeColor = Color.FromArgb(100, 106, 118);
        parent.Controls.Add(row.FileLabel);

        row.Pick.Location = new Point(550, y + 12);
        row.Pick.Size = new Size(104, 32);
        row.Pick.Text = "Escolher…";
        row.Pick.UseVisualStyleBackColor = true;
        row.Pick.Click += (_, _) => PickSlot(row);
        _tips.SetToolTip(row.Pick, "Escolhe uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).");
        parent.Controls.Add(row.Pick);

        row.Reset.Location = new Point(660, y + 12);
        row.Reset.Size = new Size(74, 32);
        row.Reset.Text = "Padrão";
        row.Reset.UseVisualStyleBackColor = true;
        row.Reset.Click += (_, _) => ResetSlot(row);
        _tips.SetToolTip(row.Reset, "Volta para a mídia padrão desta posição.");
        parent.Controls.Add(row.Reset);
    }

    // ------------------------------------------------------------------ state
    private void RefreshAll()
    {
        foreach (var row in _rows) RefreshRow(row);
        _lblPmVolumeValue.Text = _trackPmVolume.Value + "%";
        _lblGusVolumeValue.Text = _trackGusVolume.Value + "%";
    }

    private string? ResolveSlotFullPath(SlotRow row)
    {
        if (_draft.PendingSources.TryGetValue(row.Key, out var src) && !string.IsNullOrWhiteSpace(src))
        {
            try { return Path.GetFullPath(src); } catch { return src; }
        }
        try { return ConfigStore.ResolveExtensionPath(_repoRoot, row.Ref.Path); }
        catch { return null; }
    }

    private void RefreshRow(SlotRow row)
    {
        var pending = _draft.PendingSources.TryGetValue(row.Key, out var src) && !string.IsNullOrWhiteSpace(src);
        var isDefault = !pending && string.Equals(row.Ref.Path, row.DefaultPath, StringComparison.OrdinalIgnoreCase);
        var effective = pending ? src : row.Ref.Path;
        var name = string.IsNullOrWhiteSpace(effective) ? "(sem arquivo)" : Path.GetFileName(effective);
        row.FileLabel.Text = name + (pending ? "  ·  novo (pendente)" : isDefault ? "  ·  padrão" : "  ·  personalizado");

        var full = ResolveSlotFullPath(row);
        Image? img = null;
        if (!string.IsNullOrWhiteSpace(full) && File.Exists(full))
        {
            if (ReactionTypes.IsVideoFile(full)) img = BuildVideoThumb();
            else img = ImagePreview.TryLoad(full);
        }
        var old = row.Pic.Image;
        row.Pic.Image = img;
        old?.Dispose();
    }

    private static Image BuildVideoThumb()
    {
        var bmp = new Bitmap(96, 56);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.FromArgb(24, 28, 42));
        var tri = new[] { new PointF(38f, 15f), new PointF(38f, 41f), new PointF(64f, 28f) };
        using var brush = new SolidBrush(Color.FromArgb(235, 240, 250));
        g.FillPolygon(brush, tri);
        return bmp;
    }

    private bool CheckSize(string path)
    {
        try
        {
            var len = new FileInfo(path).Length;
            if (len <= ReactionTypes.MaxFileBytes) return true;
            MessageBox.Show(this,
                $"O arquivo {Path.GetFileName(path)} tem {len / (1024.0 * 1024.0):0.0} MB e passa do limite de " +
                $"{ReactionTypes.MaxFileBytes / (1024 * 1024)} MB por arquivo.",
                "Arquivo muito grande", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Não foi possível ler o arquivo: " + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
    }

    private void PickSlot(SlotRow row)
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Escolher mídia — " + row.Title,
            Filter = MediaFilter,
            CheckFileExists = true,
            Multiselect = false
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        AcceptPickedSlot(row, dlg.FileName);
    }

    // Validates a chosen file and applies it to the slot (kept separate from the
    // file dialog so the state transition can be tested directly).
    private void AcceptPickedSlot(SlotRow row, string path)
    {
        if (!ReactionTypes.IsImageFile(path) && !ReactionTypes.IsVideoFile(path))
        {
            MessageBox.Show(this,
                "Escolha uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).",
                "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        row.Ref.Path = "assets/reactions/" + row.AssetBase + ext;
        row.Ref.Mime = ReactionTypes.MimeFor(path) ?? (ReactionTypes.IsVideoFile(path) ? "video/mp4" : "image/png");
        _draft.PendingSources[row.Key] = path;
        RefreshRow(row);
    }

    private void ResetSlot(SlotRow row)
    {
        row.Ref.Path = row.DefaultPath;
        row.Ref.Mime = row.DefaultMime;
        _draft.PendingSources.Remove(row.Key);
        RefreshRow(row);
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "PRO MAX / GUSTAVO", MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void OnOk()
    {
        foreach (var row in _rows)
        {
            var full = ResolveSlotFullPath(row);
            if (string.IsNullOrWhiteSpace(full) || !File.Exists(full))
            {
                Warn($"O arquivo de \"{row.Title}\" não existe mais:\n{full ?? row.Ref.Path}\nEscolha outro.");
                return;
            }
            if (!ReactionTypes.IsImageFile(full) && !ReactionTypes.IsVideoFile(full))
            {
                Warn($"A mídia de \"{row.Title}\" precisa ser uma imagem/GIF ou um vídeo.");
                return;
            }
            if (_draft.PendingSources.TryGetValue(row.Key, out var pending) && !string.IsNullOrWhiteSpace(pending) && !CheckSize(pending))
                return;
            // Keep the stored MIME in sync with the effective file extension.
            row.Ref.Mime = ReactionTypes.MimeFor(full) ?? row.Ref.Mime;
        }
        _draft.ProMax.VolumePct = Math.Clamp(_trackPmVolume.Value, SpecialMediaDefaults.MinVolumePct, SpecialMediaDefaults.MaxVolumePct);
        _draft.Gustavo.VolumePct = Math.Clamp(_trackGusVolume.Value, SpecialMediaDefaults.MinVolumePct, SpecialMediaDefaults.MaxVolumePct);
        ResultDraft = _draft;
        DialogResult = DialogResult.OK;
        Close();
    }
}
