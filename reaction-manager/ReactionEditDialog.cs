namespace ReactionManager;

public static class ImagePreview
{
    public static Image? TryLoad(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var img = Image.FromStream(fs);
            return new Bitmap(img);
        }
        catch
        {
            return null;
        }
    }
}

public sealed class ReactionEditDialog : Form
{
    private readonly ReactionDraft _draft;
    private readonly bool _isNew;
    private readonly string _repoRoot;
    private readonly Func<string, string> _idFactory;
    private readonly OverlayConfig? _overlay;
    private readonly string? _pendingOverlaySource;
    private readonly ToolTip _tips = new();
    private bool _audioRemoved;
    private string? _pickedVisual;
    private string? _pickedAudio;

    private readonly TextBox _txtName = new();
    private readonly ComboBox _cboSize = new();
    private readonly NumericUpDown _numVisualDuration = new();
    private readonly NumericUpDown _numAudioDuration = new();
    private readonly NumericUpDown _numTransparency = new();
    private readonly Label _lblMediaDurations = new();
    private readonly GroupBox _grpFiles = new();
    private readonly Label _lblVisual = new();
    private readonly TextBox _txtVisual = new();
    private readonly Button _btnVisual = new();
    private readonly Label _lblAudio = new();
    private readonly TextBox _txtAudio = new();
    private readonly Button _btnAudio = new();
    private readonly Button _btnRemoveAudio = new();
    private readonly Button _btnToggleMute = new();
    private readonly PictureBox _picPreview = new();
    private readonly Label _lblTypeDesc = new();
    private readonly TrackBar _trackMp3Volume = new();
    private readonly Label _lblMp3VolumeValue = new();
    private readonly Button _btnPreview = new();
    private readonly Button _btnOk = new();
    private readonly Button _btnCancel = new();
    private bool _videoMuted;
    private int _mp3VolumePct = ReactionTypes.DefaultMp3VolumePct;

    public ReactionDraft? ResultDraft { get; private set; }

    public ReactionEditDialog(ReactionDraft draft, bool isNew, string repoRoot, Func<string, string> idFactory,
        OverlayConfig? overlay = null, string? pendingOverlaySource = null)
    {
        _draft = Drafts.Clone(draft);
        _isNew = isNew;
        _repoRoot = repoRoot;
        _idFactory = idFactory;
        _overlay = overlay?.Clone();
        _pendingOverlaySource = pendingOverlaySource;
        _pickedVisual = _draft.NewVideoSource ?? _draft.NewImageSource;
        _pickedAudio = _draft.NewAudioSource;
        // Explicit video-sound choice; legacy drafts without it default to
        // muted only when they already had an MP3 paired with the video.
        _videoMuted = _draft.Def.VideoMuted ?? (_draft.Def.Video is not null && _draft.Def.Audio is not null);
        _mp3VolumePct = Math.Clamp(_draft.Def.Mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);

        BuildUi();
        LoadDraft();
    }

    private static Label MakeLabel(string text, int x, int y, int w, int h = 24) => new()
    {
        Text = text,
        Location = new Point(x, y),
        Size = new Size(w, h),
        TextAlign = ContentAlignment.MiddleLeft,
        AutoEllipsis = true
    };

    // Layout values are logical pixels at 96 DPI; WinForms scales them to the
    // current monitor DPI via AutoScaleMode.Dpi.
    private void BuildUi()
    {
        Text = _isNew ? "Adicionar reação" : "Editar reação";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 684);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(248, 249, 251);

        Controls.Add(MakeLabel("Nome da reação:", 20, 18, 160));
        _txtName.Location = new Point(184, 16);
        _txtName.Size = new Size(556, 28);
        _txtName.MaxLength = 80;
        Controls.Add(_txtName);

        Controls.Add(MakeLabel("Tamanho:", 20, 56, 160));
        _cboSize.Location = new Point(184, 54);
        _cboSize.Size = new Size(224, 28);
        _cboSize.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var s in SizeChoice.ForReaction) _cboSize.Items.Add(s);
        Controls.Add(_cboSize);
        var lblSizeHint = MakeLabel("100% = visual atual em tela cheia", 420, 56, 320);
        lblSizeHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblSizeHint);

        Controls.Add(MakeLabel("Duração imagem/vídeo:", 20, 94, 160));
        _numVisualDuration.Location = new Point(184, 92);
        _numVisualDuration.Size = new Size(96, 28);
        _numVisualDuration.DecimalPlaces = 1;
        _numVisualDuration.Minimum = 0.1m;
        _numVisualDuration.Maximum = 600m;
        _numVisualDuration.Increment = 0.5m;
        _numVisualDuration.Value = 5.0m;
        Controls.Add(_numVisualDuration);
        var lblVisualHint = MakeLabel("segundos na tela (imagem/GIF/vídeo e overlay somem juntos)", 292, 94, 448);
        lblVisualHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblVisualHint);

        Controls.Add(MakeLabel("Duração áudio:", 20, 132, 160));
        _numAudioDuration.Location = new Point(184, 130);
        _numAudioDuration.Size = new Size(96, 28);
        _numAudioDuration.DecimalPlaces = 1;
        _numAudioDuration.Minimum = 0.1m;
        _numAudioDuration.Maximum = 600m;
        _numAudioDuration.Increment = 0.5m;
        _numAudioDuration.Value = 5.0m;
        Controls.Add(_numAudioDuration);
        var lblAudioHint = MakeLabel("segundos de MP3 (pode continuar depois da imagem/vídeo)", 292, 132, 448);
        lblAudioHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblAudioHint);

        Controls.Add(MakeLabel("Transparência (%):", 20, 170, 160));
        _numTransparency.Location = new Point(184, 168);
        _numTransparency.Size = new Size(96, 28);
        _numTransparency.Minimum = ReactionTypes.MinTransparencyPct;
        _numTransparency.Maximum = ReactionTypes.MaxTransparencyPct;
        _numTransparency.Increment = 5;
        _numTransparency.Value = ReactionTypes.DefaultTransparencyPct;
        Controls.Add(_numTransparency);
        var lblTransparencyHint = MakeLabel("0% = opaca · 60% = padrão (40% visível) · 90% = quase invisível", 292, 170, 448);
        lblTransparencyHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblTransparencyHint);

        _tips.SetToolTip(_numVisualDuration, "Tempo que a imagem/GIF/vídeo fica na tela. O overlay global some junto.");
        _tips.SetToolTip(_numAudioDuration, "Tempo máximo do MP3. Pode ser maior que a imagem/vídeo para o som continuar depois.");

        _grpFiles.Text = "Arquivos da reação (imagem/GIF/vídeo + MP3 opcional)";
        _grpFiles.Location = new Point(20, 206);
        _grpFiles.Size = new Size(720, 348);
        _grpFiles.BackColor = Color.White;
        Controls.Add(_grpFiles);

        void AddRow(Label lbl, TextBox txt, Button btn, int y)
        {
            lbl.Location = new Point(14, y + 3);
            lbl.Size = new Size(96, 24);
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            txt.Location = new Point(114, y);
            txt.Size = new Size(456, 26);
            txt.ReadOnly = true;
            txt.BackColor = Color.White;
            btn.Location = new Point(584, y - 1);
            btn.Size = new Size(118, 30);
            btn.Text = "Escolher...";
            btn.UseVisualStyleBackColor = true;
            _grpFiles.Controls.Add(lbl);
            _grpFiles.Controls.Add(txt);
            _grpFiles.Controls.Add(btn);
        }

        _lblVisual.Text = "Imagem/Vídeo:";
        _lblAudio.Text = "Áudio MP3:";
        AddRow(_lblVisual, _txtVisual, _btnVisual, 22);
        AddRow(_lblAudio, _txtAudio, _btnAudio, 60);

        _btnRemoveAudio.Location = new Point(114, 98);
        _btnRemoveAudio.Size = new Size(118, 30);
        _btnRemoveAudio.Text = "Remover MP3";
        _btnRemoveAudio.UseVisualStyleBackColor = true;
        _btnRemoveAudio.Click += (_, _) => RemoveAudio();
        _grpFiles.Controls.Add(_btnRemoveAudio);

        // Explicit video-sound toggle: video with its own sound vs muted
        // (looping silently). Independent from the optional MP3.
        _btnToggleMute.Location = new Point(240, 98);
        _btnToggleMute.Size = new Size(228, 30);
        _btnToggleMute.UseVisualStyleBackColor = true;
        _btnToggleMute.Click += (_, _) => ToggleVideoMute();
        _tips.SetToolTip(_btnToggleMute, "Alterna entre vídeo com o próprio som e vídeo mudo (em loop), com ou sem MP3.");
        _grpFiles.Controls.Add(_btnToggleMute);

        _picPreview.Location = new Point(114, 140);
        _picPreview.Size = new Size(188, 106);
        _picPreview.BorderStyle = BorderStyle.FixedSingle;
        _picPreview.SizeMode = PictureBoxSizeMode.Zoom;
        _picPreview.BackColor = Color.FromArgb(24, 26, 32);
        _grpFiles.Controls.Add(_picPreview);

        _lblTypeDesc.Location = new Point(310, 140);
        _lblTypeDesc.Size = new Size(392, 106);
        _lblTypeDesc.ForeColor = Color.FromArgb(70, 76, 88);
        _grpFiles.Controls.Add(_lblTypeDesc);

        _lblMediaDurations.Location = new Point(114, 256);
        _lblMediaDurations.Size = new Size(592, 38);
        _lblMediaDurations.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _lblMediaDurations.ForeColor = Color.FromArgb(30, 41, 59);
        _lblMediaDurations.TextAlign = ContentAlignment.MiddleLeft;
        _grpFiles.Controls.Add(_lblMediaDurations);

        // MP3 volume slider (0% = muted MP3, 100% = full volume).
        var lblMp3Volume = new Label
        {
            Text = "Volume do MP3:",
            Location = new Point(14, 304),
            Size = new Size(96, 24),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        _grpFiles.Controls.Add(lblMp3Volume);
        _trackMp3Volume.Location = new Point(114, 298);
        _trackMp3Volume.Size = new Size(300, 32);
        _trackMp3Volume.AutoSize = false;
        _trackMp3Volume.Minimum = ReactionTypes.MinMp3VolumePct;
        _trackMp3Volume.Maximum = ReactionTypes.MaxMp3VolumePct;
        _trackMp3Volume.TickFrequency = 10;
        _trackMp3Volume.SmallChange = 5;
        _trackMp3Volume.LargeChange = 10;
        _trackMp3Volume.TickStyle = TickStyle.None;
        _trackMp3Volume.Value = _mp3VolumePct;
        _trackMp3Volume.ValueChanged += (_, _) =>
        {
            _mp3VolumePct = Math.Clamp(_trackMp3Volume.Value, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
            _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        };
        _tips.SetToolTip(_trackMp3Volume, "Volume do áudio MP3 (0% = mudo, 100% = volume total). Não altera o som próprio do vídeo.");
        _grpFiles.Controls.Add(_trackMp3Volume);
        _lblMp3VolumeValue.Location = new Point(420, 304);
        _lblMp3VolumeValue.Size = new Size(56, 24);
        _lblMp3VolumeValue.TextAlign = ContentAlignment.MiddleLeft;
        _lblMp3VolumeValue.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _lblMp3VolumeValue.ForeColor = Color.FromArgb(30, 41, 59);
        _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        _grpFiles.Controls.Add(_lblMp3VolumeValue);
        var lblMp3VolumeHint = MakeLabel("0% = mudo · 100% = volume total", 480, 304, 226);
        lblMp3VolumeHint.ForeColor = Color.FromArgb(100, 106, 118);
        _grpFiles.Controls.Add(lblMp3VolumeHint);

        _btnVisual.Click += (_, _) => PickVisual();
        _btnAudio.Click += (_, _) => PickAudio();

        var lblFoot = new Label
        {
            Location = new Point(20, 560),
            Size = new Size(720, 64),
            ForeColor = Color.FromArgb(100, 106, 118),
            Text = "Escolha uma imagem, GIF ou vídeo e, se quiser, um MP3. O botão 'Som do vídeo' alterna entre vídeo com som e " +
                   "vídeo mudo (em loop), com ou sem MP3. A duração imagem/vídeo controla a mídia e o overlay; duração áudio e " +
                   "volume controlam o MP3."
        };
        Controls.Add(lblFoot);

        _btnPreview.Location = new Point(20, 632);
        _btnPreview.Size = new Size(190, 34);
        _btnPreview.Text = "▶ Pré-visualizar";
        _btnPreview.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _btnPreview.UseVisualStyleBackColor = true;
        _btnPreview.Click += (_, _) => Preview();
        _tips.SetToolTip(_btnPreview, "Abre uma janela de pré-visualização com os arquivos e valores atuais (tamanho, som do vídeo, volume do MP3, transparência, overlay e durações).");
        Controls.Add(_btnPreview);

        _btnOk.Location = new Point(470, 632);
        _btnOk.Size = new Size(168, 34);
        _btnOk.Text = _isNew ? "Adicionar" : "Salvar";
        _btnOk.UseVisualStyleBackColor = true;
        _btnOk.Click += (_, _) => OnOk();
        Controls.Add(_btnOk);

        _btnCancel.Location = new Point(648, 632);
        _btnCancel.Size = new Size(92, 34);
        _btnCancel.Text = "Cancelar";
        _btnCancel.DialogResult = DialogResult.Cancel;
        _btnCancel.UseVisualStyleBackColor = true;
        Controls.Add(_btnCancel);

        AcceptButton = _btnOk;
        CancelButton = _btnCancel;
        FormClosed += (_, _) => _tips.Dispose();

        // Must be assigned after all controls exist: this is what makes WinForms
        // scale the whole 96-DPI logical layout (and ClientSize) to the real DPI.
        AutoScaleDimensions = new SizeF(96F, 96F);
    }

    private void LoadDraft()
    {
        _txtName.Text = _draft.Def.Label;

        var sizeIdx = Array.FindIndex(SizeChoice.ForReaction, s => s.Pct == _draft.Def.SizePct);
        _cboSize.SelectedIndex = sizeIdx >= 0 ? sizeIdx : 0;

        var visualSeconds = Math.Clamp(_draft.Def.VisualDurationMs / 1000m, _numVisualDuration.Minimum, _numVisualDuration.Maximum);
        _numVisualDuration.Value = Math.Round(visualSeconds, 1);
        var audioSeconds = Math.Clamp(_draft.Def.AudioDurationMs / 1000m, _numAudioDuration.Minimum, _numAudioDuration.Maximum);
        _numAudioDuration.Value = Math.Round(audioSeconds, 1);

        _numTransparency.Value = Math.Clamp(_draft.Def.TransparencyPct, (int)_numTransparency.Minimum, (int)_numTransparency.Maximum);
        _trackMp3Volume.Value = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private string? ExistingFullPath(string? extensionRelative)
    {
        if (string.IsNullOrWhiteSpace(extensionRelative)) return null;
        try { return ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelative); }
        catch { return null; }
    }

    private string? ExistingImagePath => ExistingFullPath(_draft.Def.Image?.Path);
    private string? ExistingVideoPath => ExistingFullPath(_draft.Def.Video?.Path);

    // A reaction shows one visual medium: a picked image/GIF/video replaces any
    // existing one; otherwise the existing image or video is kept.
    private string? EffectiveVisualPath => _pickedVisual ?? ExistingVideoPath ?? ExistingImagePath;
    private bool EffectiveVisualIsVideo => !string.IsNullOrWhiteSpace(EffectiveVisualPath) && ReactionTypes.IsVideoFile(EffectiveVisualPath!);
    private string? EffectiveAudioPath => _pickedAudio ?? (_audioRemoved ? null : ExistingFullPath(_draft.Def.Audio?.Path));

    private bool HasEffectiveVisual => !string.IsNullOrWhiteSpace(EffectiveVisualPath);
    private bool HasEffectiveAudio => !string.IsNullOrWhiteSpace(EffectiveAudioPath);

    private void UpdateVisibility()
    {
        var hasVisual = HasEffectiveVisual;
        var isVideo = EffectiveVisualIsVideo;
        var hasAudio = HasEffectiveAudio;

        // Controls are laid out in logical 96-DPI coordinates in BuildUi; WinForms
        // scales their positions/sizes once at the real DPI. Do not reassign
        // Location here after scaling, or the buttons land at unscaled coordinates.
        _btnRemoveAudio.Visible = hasAudio;
        _tips.SetToolTip(_btnRemoveAudio, "Remove o MP3 desta reação.");

        // The video-sound button appears only for videos; the user chooses
        // between video with its own sound and muted (looping) video.
        _btnToggleMute.Visible = isVideo;
        _btnToggleMute.Text = _videoMuted ? "Som do vídeo: mudo (ativar)" : "Som do vídeo: ligado (mutar)";

        _trackMp3Volume.Enabled = hasAudio;

        if (!hasVisual)
        {
            _lblTypeDesc.Text = "Escolha uma imagem, GIF ou vídeo.\n\nO MP3 é opcional. Com vídeo, o botão 'Som do vídeo' " +
                                "escolhe entre vídeo com som e vídeo mudo (em loop), com ou sem MP3.";
        }
        else
        {
            _lblTypeDesc.Text = ReactionTypes.DisplayName(hasAudio) + "\n\n" +
                                ReactionTypes.Description(isVideo, hasAudio, _videoMuted);
        }
        UpdateDurationInfo();
        UpdatePreview();
    }

    private void ToggleVideoMute()
    {
        _videoMuted = !_videoMuted;
        UpdateVisibility();
    }

    private void UpdateDurationInfo()
    {
        var visualPath = EffectiveVisualPath;
        var hasVideo = EffectiveVisualIsVideo;
        var hasImage = !string.IsNullOrWhiteSpace(visualPath) && !hasVideo;
        var audioPath = EffectiveAudioPath;
        var hasAudio = !string.IsNullOrWhiteSpace(audioPath);

        string visualLine;
        if (hasVideo)
        {
            var vMs = MediaDuration.TryGetVideoDurationMs(visualPath);
            visualLine = vMs is long v
                ? "Vídeo completo: " + MediaDuration.FormatMilliseconds(v)
                : "Vídeo completo: duração indisponível";
        }
        else if (hasImage)
        {
            visualLine = "Imagem/GIF: sem duração fixa (usa a duração imagem/vídeo)";
        }
        else
        {
            visualLine = "Escolha uma imagem, GIF ou vídeo para ver a duração completa.";
        }

        string audioLine;
        if (hasAudio)
        {
            var aMs = MediaDuration.TryGetAudioDurationMs(audioPath);
            audioLine = aMs is long a
                ? "Áudio MP3 completo: " + MediaDuration.FormatMilliseconds(a)
                : "Áudio MP3 completo: duração indisponível";
        }
        else if (hasVideo)
        {
            var soundMs = MediaDuration.TryGetAudioDurationMs(visualPath);
            audioLine = soundMs is long s
                ? "Som do vídeo completo: " + MediaDuration.FormatMilliseconds(s)
                : "Som do vídeo: sem faixa de áudio";
        }
        else
        {
            audioLine = "Áudio: nenhum MP3 escolhido";
        }
        _lblMediaDurations.Text = visualLine + "\r\n" + audioLine;
    }

    private void UpdatePreview()
    {
        var old = _picPreview.Image;
        _picPreview.Image = EffectiveVisualIsVideo || !HasEffectiveVisual
            ? null
            : ImagePreview.TryLoad(EffectiveVisualPath);
        old?.Dispose();
    }

    private void SetPathBox(TextBox box, string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            box.Text = "Nenhum arquivo escolhido";
            box.ForeColor = Color.FromArgb(120, 125, 135);
            _tips.SetToolTip(box, "");
            return;
        }
        box.Text = Path.GetFileName(fullPath);
        box.ForeColor = Color.FromArgb(20, 24, 31);
        _tips.SetToolTip(box, fullPath);
    }

    private void UpdatePathBoxes()
    {
        SetPathBox(_txtVisual, EffectiveVisualPath);
        SetPathBox(_txtAudio, EffectiveAudioPath);
    }

    private static string? PickFile(IWin32Window owner, string title, string filter)
    {
        using var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
            Multiselect = false
        };
        return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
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

    private void PickVisual()
    {
        var path = PickFile(this, "Escolher imagem, GIF ou vídeo",
            "Imagens, GIFs e vídeos (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v|" +
            "Imagens e GIFs (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|" +
            "Vídeos (*.mp4;*.webm;*.mov;*.m4v)|*.mp4;*.webm;*.mov;*.m4v");
        if (path is null) return;
        if (!ReactionTypes.IsImageFile(path) && !ReactionTypes.IsVideoFile(path))
        {
            MessageBox.Show(this, "Escolha uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).",
                "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        AcceptPickedVisual(path);
    }

    // State transition after a file was validated (kept separate from the file
    // dialog so it can be tested directly). Picking a visual replaces any
    // existing image/GIF/video; a picked MP3 is kept and never forces mute.
    private void AcceptPickedVisual(string path)
    {
        _pickedVisual = path;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private void PickAudio()
    {
        var path = PickFile(this, "Escolher áudio MP3", "Áudio MP3 (*.mp3)|*.mp3");
        if (path is null) return;
        if (!ReactionTypes.IsMp3File(path))
        {
            MessageBox.Show(this, "Escolha um arquivo .mp3.", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        AcceptPickedAudio(path);
    }

    private void AcceptPickedAudio(string path)
    {
        _pickedAudio = path;
        _audioRemoved = false;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private void RemoveAudio()
    {
        _pickedAudio = null;
        _audioRemoved = true;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private string? ResolvePreviewOverlayPath()
    {
        if (_overlay is null) return null;
        if (!string.IsNullOrWhiteSpace(_pendingOverlaySource))
        {
            if (File.Exists(_pendingOverlaySource)) return Path.GetFullPath(_pendingOverlaySource);
        }
        var rel = _overlay.Image?.Path;
        if (string.IsNullOrWhiteSpace(rel)) return null;
        var resolved = ExistingFullPath(rel);
        return resolved is not null && File.Exists(resolved) ? resolved : null;
    }

    // Snapshot of the current (possibly unsaved) dialog values for preview.
    private PreviewSpec? BuildPreviewSpec()
    {
        var visual = EffectiveVisualPath;
        if (string.IsNullOrWhiteSpace(visual)) return null;
        return new PreviewSpec
        {
            Label = _txtName.Text.Trim(),
            VisualPath = visual,
            AudioPath = EffectiveAudioPath,
            VisualDurationMs = (int)Math.Round(_numVisualDuration.Value * 1000m),
            AudioDurationMs = (int)Math.Round(_numAudioDuration.Value * 1000m),
            SizePct = _cboSize.SelectedItem is SizeChoice sc ? sc.Pct : 100,
            TransparencyPct = (int)_numTransparency.Value,
            VideoMuted = _videoMuted,
            Mp3VolumePct = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct),
            OverlayPath = ResolvePreviewOverlayPath(),
            OverlaySizePct = _overlay?.SizePct ?? 100,
            OverlayOpacityPct = _overlay?.OpacityPct ?? 100
        };
    }

    private void Preview()
    {
        var visual = EffectiveVisualPath;
        if (string.IsNullOrWhiteSpace(visual))
        {
            Warn("Escolha uma imagem, um GIF ou um vídeo antes de pré-visualizar.");
            return;
        }
        if (!File.Exists(visual))
        {
            Warn("O arquivo de mídia não existe mais:\n" + visual + "\nEscolha outro antes de pré-visualizar.");
            return;
        }
        if (!ReactionTypes.IsImageFile(visual) && !ReactionTypes.IsVideoFile(visual))
        {
            Warn("A mídia precisa ser uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).");
            return;
        }
        var spec = BuildPreviewSpec();
        if (spec is null) return;
        try
        {
            ReactionPreview.Open(spec);
        }
        catch (Exception ex)
        {
            Warn("Não foi possível abrir a pré-visualização:\n" + ex.Message);
        }
    }

    private void Warn(string message)
    {
        MessageBox.Show(this, message, "Reação", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }

    private void OnOk()
    {
        var label = _txtName.Text.Trim();
        if (label.Length == 0) { Warn("Informe um nome para a reação."); _txtName.Focus(); return; }
        if (_cboSize.SelectedItem is not SizeChoice sizeOpt) return;
        var visualDurationMs = (int)Math.Round(_numVisualDuration.Value * 1000m);
        if (visualDurationMs <= 0) { Warn("Informe uma duração de imagem/vídeo maior que zero."); return; }
        var audioDurationMs = (int)Math.Round(_numAudioDuration.Value * 1000m);
        if (audioDurationMs <= 0) { Warn("Informe uma duração de áudio maior que zero."); return; }

        var visualPath = EffectiveVisualPath;
        if (string.IsNullOrWhiteSpace(visualPath))
        {
            Warn("Escolha uma imagem, um GIF ou um vídeo.");
            return;
        }
        if (!File.Exists(visualPath))
        {
            Warn("O arquivo de imagem/vídeo não existe mais:\n" + visualPath + "\nEscolha outro.");
            return;
        }
        var isVideo = ReactionTypes.IsVideoFile(visualPath);
        if (!isVideo && !ReactionTypes.IsImageFile(visualPath))
        {
            Warn("A mídia precisa ser uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).");
            return;
        }
        var effectiveAudio = EffectiveAudioPath;
        if (effectiveAudio is not null)
        {
            if (!File.Exists(effectiveAudio)) { Warn("O arquivo MP3 não existe mais:\n" + effectiveAudio + "\nEscolha outro."); return; }
            if (!ReactionTypes.IsMp3File(effectiveAudio)) { Warn("O áudio precisa ser um arquivo .mp3."); return; }
        }

        // Validate size limit of newly picked files that will be used.
        if (_pickedVisual is not null && !CheckSize(_pickedVisual)) return;
        if (_pickedAudio is not null && effectiveAudio is not null && !CheckSize(_pickedAudio)) return;

        var result = Drafts.Clone(_draft);
        result.IsNew = _isNew;
        if (_isNew)
        {
            result.Def.Id = _idFactory(label);
        }
        var id = result.Def.Id;
        result.Def.Label = label;
        result.Def.SizePct = sizeOpt.Pct;
        result.Def.VisualDurationMs = visualDurationMs;
        result.Def.AudioDurationMs = audioDurationMs;
        result.Def.TransparencyPct = (int)_numTransparency.Value;
        result.Def.VideoMuted = isVideo ? _videoMuted : null;
        result.Def.Mp3VolumePct = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        result.Def.DurationMs = null;
        result.Def.ImageFadeMs = null;
        result.NewImageSource = null;
        result.NewVideoSource = null;
        result.NewAudioSource = null;
        result.Def.Image = null;
        result.Def.Video = null;
        result.Def.Audio = null;

        if (_pickedVisual is not null)
        {
            var ext = Path.GetExtension(_pickedVisual).ToLowerInvariant();
            if (isVideo)
            {
                result.Def.Video = new MediaRef
                {
                    Path = $"assets/reactions/{id}-video{ext}",
                    Mime = ReactionTypes.MimeFor(_pickedVisual) ?? "video/mp4"
                };
                result.NewVideoSource = _pickedVisual;
            }
            else
            {
                result.Def.Image = new MediaRef
                {
                    Path = $"assets/reactions/{id}-image{ext}",
                    Mime = ReactionTypes.MimeFor(_pickedVisual) ?? "image/png"
                };
                result.NewImageSource = _pickedVisual;
            }
        }
        else if (isVideo)
        {
            if (_draft.Def.Video is not null) result.Def.Video = _draft.Def.Video.Clone();
        }
        else if (_draft.Def.Image is not null)
        {
            result.Def.Image = _draft.Def.Image.Clone();
        }

        if (effectiveAudio is not null)
        {
            if (_pickedAudio is not null)
            {
                var ext = Path.GetExtension(_pickedAudio).ToLowerInvariant();
                result.Def.Audio = new MediaRef
                {
                    Path = $"assets/reactions/{id}-audio{ext}",
                    Mime = ReactionTypes.MimeFor(_pickedAudio) ?? "audio/mpeg"
                };
                result.NewAudioSource = _pickedAudio;
            }
            else if (!_audioRemoved && _draft.Def.Audio is not null)
            {
                result.Def.Audio = _draft.Def.Audio.Clone();
            }
        }

        // New reactions (and legacy refs whose file vanished) must resolve to media.
        if (result.Def.Image is null && result.Def.Video is null)
        {
            Warn("Escolha uma imagem, um GIF ou um vídeo.");
            return;
        }

        ResultDraft = result;
        DialogResult = DialogResult.OK;
        Close();
    }
}
