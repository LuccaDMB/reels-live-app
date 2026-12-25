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
    private readonly NumericUpDown _numDuration = new();
    private readonly NumericUpDown _numTransparency = new();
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
        ClientSize = new Size(700, 648);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(248, 249, 251);

        Controls.Add(MakeLabel("Nome da reação:", 20, 18, 120));
        _txtName.Location = new Point(144, 16);
        _txtName.Size = new Size(536, 28);
        _txtName.MaxLength = 80;
        Controls.Add(_txtName);

        Controls.Add(MakeLabel("Tamanho:", 20, 58, 120));
        _cboSize.Location = new Point(144, 55);
        _cboSize.Size = new Size(224, 28);
        _cboSize.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var s in SizeChoice.ForReaction) _cboSize.Items.Add(s);
        Controls.Add(_cboSize);
        var lblSizeHint = MakeLabel("100% = visual atual em tela cheia", 380, 57, 304);
        lblSizeHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblSizeHint);

        Controls.Add(MakeLabel("Duração:", 20, 98, 120));
        _numDuration.Location = new Point(144, 95);
        _numDuration.Size = new Size(96, 28);
        _numDuration.DecimalPlaces = 1;
        _numDuration.Minimum = 0.1m;
        _numDuration.Maximum = 600m;
        _numDuration.Increment = 0.5m;
        _numDuration.Value = 5.0m;
        Controls.Add(_numDuration);
        var lblDurHint = MakeLabel("segundos (tempo máximo na tela)", 252, 97, 432);
        lblDurHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblDurHint);

        Controls.Add(MakeLabel("Transparência (%):", 20, 138, 120));
        _numTransparency.Location = new Point(144, 135);
        _numTransparency.Size = new Size(96, 28);
        _numTransparency.Minimum = ReactionTypes.MinTransparencyPct;
        _numTransparency.Maximum = ReactionTypes.MaxTransparencyPct;
        _numTransparency.Increment = 5;
        _numTransparency.Value = ReactionTypes.DefaultTransparencyPct;
        Controls.Add(_numTransparency);
        var lblTransparencyHint = MakeLabel("0% = opaca · 60% = padrão (40% visível) · 90% = quase invisível", 252, 137, 432);
        lblTransparencyHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblTransparencyHint);

        _grpFiles.Text = "Arquivos da reação (o tipo é detectado automaticamente)";
        _grpFiles.Location = new Point(20, 176);
        _grpFiles.Size = new Size(660, 302);
        _grpFiles.BackColor = Color.White;
        Controls.Add(_grpFiles);

        void AddRow(Label lbl, TextBox txt, Button btn, int y)
        {
            lbl.Location = new Point(14, y + 3);
            lbl.Size = new Size(96, 24);
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            txt.Location = new Point(114, y);
            txt.Size = new Size(400, 26);
            txt.ReadOnly = true;
            txt.BackColor = Color.White;
            btn.Location = new Point(526, y - 1);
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
        AddRow(_lblImage, _txtImage, _btnImage, 24);
        AddRow(_lblVideo, _txtVideo, _btnVideo, 60);
        AddRow(_lblAudio, _txtAudio, _btnAudio, 96);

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

        _lblTypeDesc.Location = new Point(310, 176);
        _lblTypeDesc.Size = new Size(334, 104);
        _lblTypeDesc.ForeColor = Color.FromArgb(70, 76, 88);
        _grpFiles.Controls.Add(_lblTypeDesc);

        _btnImage.Click += (_, _) => PickImage();
        _btnVideo.Click += (_, _) => PickVideo();
        _btnAudio.Click += (_, _) => PickAudio();

        var lblFoot = new Label
        {
            Location = new Point(20, 490),
            Size = new Size(660, 78),
            ForeColor = Color.FromArgb(100, 106, 118),
            Text = "O tipo é detectado pelos arquivos: imagem/GIF, vídeo e áudio MP3. Com um vídeo, use \"Mutar vídeo\" " +
                   "para deixá-lo em loop sem o som próprio (e você pode acrescentar um MP3). O MP3 é opcional e toca " +
                   "junto com a imagem/GIF ou com o vídeo mudo. A duração é o tempo máximo na tela e a transparência " +
                   "vale para a mídia da reação. Os arquivos são copiados para extension-host/assets/reactions/."
        };
        Controls.Add(lblFoot);

        _btnOk.Location = new Point(418, 584);
        _btnOk.Size = new Size(160, 36);
        _btnOk.Text = _isNew ? "Adicionar" : "Salvar";
        _btnOk.UseVisualStyleBackColor = true;
        _btnOk.Click += (_, _) => OnOk();
        Controls.Add(_btnOk);

        _btnCancel.Location = new Point(590, 584);
        _btnCancel.Size = new Size(90, 36);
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

        var seconds = Math.Clamp(_draft.Def.DurationMs / 1000m, _numDuration.Minimum, _numDuration.Maximum);
        _numDuration.Value = Math.Round(seconds, 1);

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
        UpdatePreview();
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
        var durationMs = (int)Math.Round(_numDuration.Value * 1000m);
        if (durationMs <= 0) { Warn("Informe uma duração maior que zero."); return; }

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
        result.Def.DurationMs = durationMs;
        result.Def.TransparencyPct = (int)_numTransparency.Value;
        result.Def.ImageFadeMs = (type == ReactionTypes.ImageMp3 && _draft.Def.ImageFadeMs is > 0) ? _draft.Def.ImageFadeMs : null;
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
