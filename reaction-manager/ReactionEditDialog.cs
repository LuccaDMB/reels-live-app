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
    private readonly ToolTip _tips = new();
    private bool _mutedVideo;
    private bool _imageRemoved;
    private bool _videoRemoved;
    private bool _audioRemoved;
    private string? _pickedImage;
    private string? _pickedVideo;
    private string? _pickedAudio;

    private readonly TextBox _txtName = new();
    private readonly ComboBox _cboSize = new();
    private readonly NumericUpDown _numVisualDuration = new();
    private readonly NumericUpDown _numAudioDuration = new();
    private readonly NumericUpDown _numTransparency = new();
    private readonly Label _lblMediaDurations = new();
    private readonly GroupBox _grpFiles = new();
    private readonly Label _lblImage = new();
    private readonly TextBox _txtImage = new();
    private readonly Button _btnImage = new();
    private readonly Label _lblVideo = new();
    private readonly TextBox _txtVideo = new();
    private readonly Button _btnVideo = new();
    private readonly Label _lblAudio = new();
    private readonly TextBox _txtAudio = new();
    private readonly Button _btnAudio = new();
    private readonly Button _btnMuteVideo = new();
    private readonly Button _btnRemoveAudio = new();
    private readonly PictureBox _picPreview = new();
    private readonly Label _lblTypeDesc = new();
    private readonly Button _btnOk = new();
    private readonly Button _btnCancel = new();

    public ReactionDraft? ResultDraft { get; private set; }

    public ReactionEditDialog(ReactionDraft draft, bool isNew, string repoRoot, Func<string, string> idFactory)
    {
        _draft = Drafts.Clone(draft);
        _isNew = isNew;
        _repoRoot = repoRoot;
        _idFactory = idFactory;
        _pickedImage = _draft.NewImageSource;
        _pickedVideo = _draft.NewVideoSource;
        _pickedAudio = _draft.NewAudioSource;
        _mutedVideo = _draft.Def.Type == ReactionTypes.MutedVideoMp3 ||
                      (!ReactionTypes.IsValid(_draft.Def.Type) && _draft.Def.Video is not null && _draft.Def.Audio is not null);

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
        ClientSize = new Size(760, 660);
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

        _grpFiles.Text = "Arquivos da reação (o tipo é detectado automaticamente)";
        _grpFiles.Location = new Point(20, 206);
        _grpFiles.Size = new Size(720, 324);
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

        _lblImage.Text = "Imagem/GIF:";
        _lblVideo.Text = "Vídeo:";
        _lblAudio.Text = "Áudio MP3:";
        AddRow(_lblImage, _txtImage, _btnImage, 22);
        AddRow(_lblVideo, _txtVideo, _btnVideo, 58);
        AddRow(_lblAudio, _txtAudio, _btnAudio, 94);

        _btnMuteVideo.Location = new Point(114, 132);
        _btnMuteVideo.Size = new Size(220, 30);
        _btnMuteVideo.Text = "Mutar vídeo";
        _btnMuteVideo.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _btnMuteVideo.UseVisualStyleBackColor = false;
        _btnMuteVideo.FlatStyle = FlatStyle.Flat;
        _btnMuteVideo.FlatAppearance.BorderColor = Color.FromArgb(190, 196, 206);
        _btnMuteVideo.Click += (_, _) => ToggleMuteVideo();
        _grpFiles.Controls.Add(_btnMuteVideo);

        _btnRemoveAudio.Location = new Point(342, 132);
        _btnRemoveAudio.Size = new Size(118, 30);
        _btnRemoveAudio.Text = "Remover MP3";
        _btnRemoveAudio.UseVisualStyleBackColor = true;
        _btnRemoveAudio.Click += (_, _) => RemoveAudio();
        _grpFiles.Controls.Add(_btnRemoveAudio);

        _picPreview.Location = new Point(114, 174);
        _picPreview.Size = new Size(188, 106);
        _picPreview.BorderStyle = BorderStyle.FixedSingle;
        _picPreview.SizeMode = PictureBoxSizeMode.Zoom;
        _picPreview.BackColor = Color.FromArgb(24, 26, 32);
        _grpFiles.Controls.Add(_picPreview);

        _lblTypeDesc.Location = new Point(310, 174);
        _lblTypeDesc.Size = new Size(396, 104);
        _lblTypeDesc.ForeColor = Color.FromArgb(70, 76, 88);
        _grpFiles.Controls.Add(_lblTypeDesc);

        _lblMediaDurations.Location = new Point(114, 284);
        _lblMediaDurations.Size = new Size(592, 34);
        _lblMediaDurations.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
        _lblMediaDurations.ForeColor = Color.FromArgb(30, 41, 59);
        _lblMediaDurations.TextAlign = ContentAlignment.MiddleLeft;
        _grpFiles.Controls.Add(_lblMediaDurations);

        _btnImage.Click += (_, _) => PickImage();
        _btnVideo.Click += (_, _) => PickVideo();
        _btnAudio.Click += (_, _) => PickAudio();

        var lblFoot = new Label
        {
            Location = new Point(20, 540),
            Size = new Size(720, 58),
            ForeColor = Color.FromArgb(100, 106, 118),
            Text = "O tipo é detectado pelos arquivos: imagem/GIF, vídeo e áudio MP3. Com um vídeo, use \"Mutar vídeo\" " +
                   "para deixá-lo em loop sem o som próprio (e você pode acrescentar um MP3). A duração imagem/vídeo " +
                   "controla quanto tempo a mídia e o overlay ficam na tela; a duração áudio controla o MP3 e pode ser " +
                   "maior (o som continua depois que a imagem/vídeo some). A transparência vale para a mídia da reação."
        };
        Controls.Add(lblFoot);

        _btnOk.Location = new Point(478, 610);
        _btnOk.Size = new Size(160, 34);
        _btnOk.Text = _isNew ? "Adicionar" : "Salvar";
        _btnOk.UseVisualStyleBackColor = true;
        _btnOk.Click += (_, _) => OnOk();
        Controls.Add(_btnOk);

        _btnCancel.Location = new Point(650, 610);
        _btnCancel.Size = new Size(90, 34);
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
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private string? ExistingFullPath(string? extensionRelative)
    {
        if (string.IsNullOrWhiteSpace(extensionRelative)) return null;
        try { return ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelative); }
        catch { return null; }
    }

    private string? EffectiveImagePath => _pickedImage ?? (_imageRemoved ? null : ExistingFullPath(_draft.Def.Image?.Path));
    private string? EffectiveVideoPath => _pickedVideo ?? (_videoRemoved ? null : ExistingFullPath(_draft.Def.Video?.Path));
    private string? EffectiveAudioPath => _pickedAudio ?? (_audioRemoved ? null : ExistingFullPath(_draft.Def.Audio?.Path));

    private bool HasEffectiveImage => !string.IsNullOrWhiteSpace(EffectiveImagePath);
    private bool HasEffectiveVideo => !string.IsNullOrWhiteSpace(EffectiveVideoPath);
    private bool HasEffectiveAudio => !string.IsNullOrWhiteSpace(EffectiveAudioPath);

    // The reaction type is inferred from the picked files (no manual type picker):
    // video + audio => muted-video-mp3, video alone with mute => muted-video-mp3,
    // video alone => video, image + audio (GIF included) => image-mp3,
    // GIF alone => gif, other image alone => image.
    private string InferredType
    {
        get
        {
            if (HasEffectiveVideo)
                return _mutedVideo || HasEffectiveAudio ? ReactionTypes.MutedVideoMp3 : ReactionTypes.Video;
            if (HasEffectiveImage)
            {
                if (HasEffectiveAudio) return ReactionTypes.ImageMp3;
                var img = EffectiveImagePath!;
                return Path.GetExtension(img).Equals(".gif", StringComparison.OrdinalIgnoreCase) ? ReactionTypes.Gif : ReactionTypes.Image;
            }
            return ReactionTypes.IsValid(_draft.Def.Type) ? _draft.Def.Type : ReactionTypes.ImageMp3;
        }
    }

    private void UpdateVisibility()
    {
        var videoPath = EffectiveVideoPath;
        var audioPath = EffectiveAudioPath;
        var hasVideo = !string.IsNullOrWhiteSpace(videoPath);
        var hasVisual = HasEffectiveImage || hasVideo;

        // Controls are laid out in logical 96-DPI coordinates in BuildUi; WinForms
        // scales their positions/sizes once at the real DPI. Do not reassign
        // Location here after scaling, or the buttons land at unscaled coordinates.
        _btnMuteVideo.Visible = hasVideo;
        _btnMuteVideo.Text = _mutedVideo ? "Desmutar vídeo" : "Mutar vídeo";
        _btnMuteVideo.BackColor = _mutedVideo ? Color.FromArgb(254, 226, 226) : Color.FromArgb(241, 245, 249);
        _btnMuteVideo.ForeColor = Color.FromArgb(30, 41, 59);
        _tips.SetToolTip(_btnMuteVideo, _mutedVideo
            ? "Vídeo mudo em loop (sem o som próprio). Clique para voltar ao som original do vídeo."
            : "Deixa o vídeo em loop e sem o som próprio. Você pode acrescentar um MP3 se quiser.");

        var hasAudio = !string.IsNullOrWhiteSpace(audioPath);
        _btnRemoveAudio.Visible = hasAudio;
        _tips.SetToolTip(_btnRemoveAudio, "Remove o MP3 desta reação.");

        if (!hasVisual)
        {
            _lblTypeDesc.Text = "Escolha uma imagem/GIF ou um vídeo.\n\nO áudio MP3 é opcional: toca junto com a imagem/GIF ou com o vídeo mudo.";
        }
        else
        {
            var type = InferredType;
            var withAudio = hasAudio && ReactionTypes.SupportsAudio(type);
            _lblTypeDesc.Text = "Tipo detectado: " + ReactionTypes.DisplayName(type, withAudio) + "\n\n" + ReactionTypes.Description(type, withAudio);
        }
        UpdateDurationInfo();
        UpdatePreview();
    }

    private void UpdateDurationInfo()
    {
        var videoPath = EffectiveVideoPath;
        var audioPath = EffectiveAudioPath;
        var hasVideo = !string.IsNullOrWhiteSpace(videoPath);
        var hasImage = HasEffectiveImage;
        var hasAudio = !string.IsNullOrWhiteSpace(audioPath);

        string visualLine;
        if (hasVideo)
        {
            var vMs = MediaDuration.TryGetVideoDurationMs(videoPath);
            var tag = _mutedVideo ? " (mudo, em loop)" : "";
            visualLine = vMs is long v
                ? "Vídeo completo: " + MediaDuration.FormatMilliseconds(v) + tag
                : "Vídeo completo: duração indisponível" + tag;
        }
        else if (hasImage)
        {
            visualLine = "Imagem/GIF: sem duração fixa (usa a duração imagem/vídeo)";
        }
        else
        {
            visualLine = "Escolha uma imagem/GIF ou um vídeo para ver a duração completa.";
        }

        string audioLine;
        if (hasAudio)
        {
            var aMs = MediaDuration.TryGetAudioDurationMs(audioPath);
            audioLine = aMs is long a
                ? "Áudio MP3 completo: " + MediaDuration.FormatMilliseconds(a)
                : "Áudio MP3 completo: duração indisponível";
        }
        else if (hasVideo && !_mutedVideo)
        {
            var soundMs = MediaDuration.TryGetAudioDurationMs(videoPath);
            audioLine = soundMs is long s
                ? "Som do vídeo completo: " + MediaDuration.FormatMilliseconds(s)
                : "Som do vídeo: sem faixa de áudio";
        }
        else if (hasVideo)
        {
            audioLine = "Áudio: nenhum MP3 escolhido (vídeo mudo)";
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
        _picPreview.Image = HasEffectiveVideo ? null : ImagePreview.TryLoad(EffectiveImagePath);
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
        SetPathBox(_txtImage, EffectiveImagePath);
        SetPathBox(_txtVideo, EffectiveVideoPath);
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

    private static bool IsVideoFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".mp4" or ".webm" or ".mov" or ".m4v";

    private static bool IsMp3File(string path) =>
        Path.GetExtension(path).Equals(".mp3", StringComparison.OrdinalIgnoreCase);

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

    private void PickImage()
    {
        var path = PickFile(this, "Escolher imagem ou GIF",
            "Imagens e GIFs (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp");
        if (path is null) return;
        if (!ReactionTypes.IsImageFile(path))
        {
            MessageBox.Show(this, "Escolha um arquivo de imagem (png, jpg, jpeg, gif, webp ou bmp).", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        AcceptPickedImage(path);
    }

    // State transitions after a file was validated (kept separate from the file
    // dialog so they can be tested directly).
    private void AcceptPickedImage(string path)
    {
        _pickedImage = path;
        _imageRemoved = false;
        // A reaction shows one visual medium: picking an image/GIF replaces any video.
        _pickedVideo = null;
        _videoRemoved = true;
        _mutedVideo = false;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private void PickVideo()
    {
        var path = PickFile(this, "Escolher vídeo", "Vídeos (*.mp4;*.webm;*.mov;*.m4v)|*.mp4;*.webm;*.mov;*.m4v");
        if (path is null) return;
        if (!IsVideoFile(path))
        {
            MessageBox.Show(this, "Escolha um vídeo .mp4, .webm, .mov ou .m4v.", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        AcceptPickedVideo(path);
    }

    private void AcceptPickedVideo(string path)
    {
        var hadVideo = HasEffectiveVideo;
        var hadAudio = HasEffectiveAudio;
        _pickedVideo = path;
        _videoRemoved = false;
        // Picking a video replaces any image/GIF. Replacing a video keeps its
        // mute state; converting an image+MP3 reaction auto-mutes to keep the MP3.
        _pickedImage = null;
        _imageRemoved = true;
        _mutedVideo = hadVideo ? _mutedVideo : hadAudio;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private void PickAudio()
    {
        var path = PickFile(this, "Escolher áudio MP3", "Áudio MP3 (*.mp3)|*.mp3");
        if (path is null) return;
        if (!IsMp3File(path))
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
        // An MP3 attached to a video means a muted looping video + MP3.
        if (HasEffectiveVideo) _mutedVideo = true;
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private void ToggleMuteVideo()
    {
        if (!HasEffectiveVideo) return;
        if (_mutedVideo)
        {
            // Unmuting returns to the video's own audio, so a reaction MP3 is dropped.
            _mutedVideo = false;
            _pickedAudio = null;
            _audioRemoved = true;
        }
        else
        {
            _mutedVideo = true;
        }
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

        var type = InferredType;
        var effectiveImage = ReactionTypes.NeedsImage(type) ? EffectiveImagePath : null;
        var effectiveVideo = ReactionTypes.NeedsVideo(type) ? EffectiveVideoPath : null;
        var keepAudio = ReactionTypes.SupportsAudio(type);
        var effectiveAudio = keepAudio ? EffectiveAudioPath : null;

        if (!ReactionTypes.NeedsImage(type) && !ReactionTypes.NeedsVideo(type))
        {
            Warn("Escolha uma imagem, um GIF ou um vídeo.");
            return;
        }
        if (ReactionTypes.NeedsImage(type))
        {
            if (string.IsNullOrWhiteSpace(effectiveImage)) { Warn("Escolha uma imagem ou GIF."); return; }
            if (!File.Exists(effectiveImage)) { Warn("O arquivo de imagem não existe mais:\n" + effectiveImage + "\nEscolha outro."); return; }
            if (!ReactionTypes.IsImageFile(effectiveImage)) { Warn("O arquivo de imagem precisa ser png, jpg, jpeg, gif, webp ou bmp."); return; }
        }
        if (ReactionTypes.NeedsVideo(type))
        {
            if (string.IsNullOrWhiteSpace(effectiveVideo)) { Warn("Escolha o vídeo."); return; }
            if (!File.Exists(effectiveVideo)) { Warn("O arquivo de vídeo não existe mais:\n" + effectiveVideo + "\nEscolha outro."); return; }
            if (!IsVideoFile(effectiveVideo)) { Warn("O vídeo precisa ser .mp4, .webm, .mov ou .m4v."); return; }
        }
        if (ReactionTypes.NeedsAudio(type) && string.IsNullOrWhiteSpace(effectiveAudio))
        {
            Warn("Escolha o áudio MP3.");
            return;
        }
        if (effectiveAudio is not null)
        {
            if (!File.Exists(effectiveAudio)) { Warn("O arquivo MP3 não existe mais:\n" + effectiveAudio + "\nEscolha outro."); return; }
            if (!IsMp3File(effectiveAudio)) { Warn("O áudio precisa ser um arquivo .mp3."); return; }
        }

        // Validate size limit of newly picked files that will be used.
        if (_pickedImage is not null && ReactionTypes.NeedsImage(type) && !CheckSize(_pickedImage)) return;
        if (_pickedVideo is not null && ReactionTypes.NeedsVideo(type) && !CheckSize(_pickedVideo)) return;
        if (_pickedAudio is not null && effectiveAudio is not null && !CheckSize(_pickedAudio)) return;

        var result = Drafts.Clone(_draft);
        result.IsNew = _isNew;
        if (_isNew)
        {
            result.Def.Id = _idFactory(label);
        }
        var id = result.Def.Id;
        result.Def.Label = label;
        result.Def.Type = type;
        result.Def.SizePct = sizeOpt.Pct;
        result.Def.VisualDurationMs = visualDurationMs;
        result.Def.AudioDurationMs = audioDurationMs;
        result.Def.TransparencyPct = (int)_numTransparency.Value;
        result.Def.DurationMs = null;
        result.Def.ImageFadeMs = null;
        result.NewImageSource = null;
        result.NewVideoSource = null;
        result.NewAudioSource = null;
        result.Def.Image = null;
        result.Def.Video = null;
        result.Def.Audio = null;

        if (ReactionTypes.NeedsImage(type))
        {
            if (_pickedImage is not null)
            {
                var ext = Path.GetExtension(_pickedImage).ToLowerInvariant();
                result.Def.Image = new MediaRef
                {
                    Path = $"assets/reactions/{id}-image{ext}",
                    Mime = ReactionTypes.MimeFor(_pickedImage) ?? "application/octet-stream"
                };
                result.NewImageSource = _pickedImage;
            }
            else if (!_imageRemoved && _draft.Def.Image is not null)
            {
                result.Def.Image = _draft.Def.Image.Clone();
            }
        }
        if (ReactionTypes.NeedsVideo(type))
        {
            if (_pickedVideo is not null)
            {
                var ext = Path.GetExtension(_pickedVideo).ToLowerInvariant();
                result.Def.Video = new MediaRef
                {
                    Path = $"assets/reactions/{id}-video{ext}",
                    Mime = ReactionTypes.MimeFor(_pickedVideo) ?? "application/octet-stream"
                };
                result.NewVideoSource = _pickedVideo;
            }
            else if (!_videoRemoved && _draft.Def.Video is not null)
            {
                result.Def.Video = _draft.Def.Video.Clone();
            }
        }
        if (keepAudio && effectiveAudio is not null)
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
        if (ReactionTypes.NeedsImage(type) && result.Def.Image is null) { Warn("Escolha a imagem."); return; }
        if (ReactionTypes.NeedsVideo(type) && result.Def.Video is null) { Warn("Escolha o vídeo."); return; }
        if (ReactionTypes.NeedsAudio(type) && result.Def.Audio is null) { Warn("Escolha o áudio MP3."); return; }

        ResultDraft = result;
        DialogResult = DialogResult.OK;
        Close();
    }
}
