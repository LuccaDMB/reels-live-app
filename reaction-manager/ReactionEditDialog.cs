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
    private sealed class TypeOption
    {
        public string Value { get; init; } = "";
        public string Text { get; init; } = "";
        public override string ToString() => Text;
    }

    private readonly ReactionDraft _draft;
    private readonly bool _isNew;
    private readonly string _repoRoot;
    private readonly Func<string, string> _idFactory;
    private readonly ToolTip _tips = new();
    private bool _loading;
    private string? _pickedImage;
    private string? _pickedVideo;
    private string? _pickedAudio;

    private readonly TextBox _txtName = new();
    private readonly ComboBox _cboType = new();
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

        Controls.Add(MakeLabel("Tipo:", 20, 58, 120));
        _cboType.Location = new Point(144, 55);
        _cboType.Size = new Size(536, 28);
        _cboType.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var t in ReactionTypes.All)
        {
            _cboType.Items.Add(new TypeOption { Value = t, Text = ReactionTypes.DisplayName(t) });
        }
        _cboType.SelectedIndexChanged += (_, _) => { if (!_loading) UpdateVisibility(); };
        Controls.Add(_cboType);

        Controls.Add(MakeLabel("Tamanho:", 20, 98, 120));
        _cboSize.Location = new Point(144, 95);
        _cboSize.Size = new Size(224, 28);
        _cboSize.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var s in SizeChoice.ForReaction) _cboSize.Items.Add(s);
        Controls.Add(_cboSize);
        var lblSizeHint = MakeLabel("100% = visual atual em tela cheia", 380, 97, 304);
        lblSizeHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblSizeHint);

        Controls.Add(MakeLabel("Duração:", 20, 138, 120));
        _numDuration.Location = new Point(144, 135);
        _numDuration.Size = new Size(96, 28);
        _numDuration.DecimalPlaces = 1;
        _numDuration.Minimum = 0.1m;
        _numDuration.Maximum = 600m;
        _numDuration.Increment = 0.5m;
        _numDuration.Value = 5.0m;
        Controls.Add(_numDuration);
        var lblDurHint = MakeLabel("segundos (tempo máximo na tela)", 252, 137, 432);
        lblDurHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblDurHint);

        Controls.Add(MakeLabel("Transparência (%):", 20, 178, 120));
        _numTransparency.Location = new Point(144, 175);
        _numTransparency.Size = new Size(96, 28);
        _numTransparency.Minimum = ReactionTypes.MinTransparencyPct;
        _numTransparency.Maximum = ReactionTypes.MaxTransparencyPct;
        _numTransparency.Increment = 5;
        _numTransparency.Value = ReactionTypes.DefaultTransparencyPct;
        Controls.Add(_numTransparency);
        var lblTransparencyHint = MakeLabel("0% = opaca · 60% = padrão (40% visível) · 90% = quase invisível", 252, 177, 432);
        lblTransparencyHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblTransparencyHint);

        _grpFiles.Text = "Arquivos da reação";
        _grpFiles.Location = new Point(20, 214);
        _grpFiles.Size = new Size(660, 260);
        _grpFiles.BackColor = Color.White;
        Controls.Add(_grpFiles);

        void AddRow(Label lbl, TextBox txt, Button btn, int y)
        {
            lbl.Location = new Point(14, y + 3);
            lbl.Size = new Size(92, 24);
            lbl.TextAlign = ContentAlignment.MiddleLeft;
            txt.Location = new Point(110, y);
            txt.Size = new Size(404, 26);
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

        AddRow(_lblImage, _txtImage, _btnImage, 28);
        AddRow(_lblVideo, _txtVideo, _btnVideo, 64);
        AddRow(_lblAudio, _txtAudio, _btnAudio, 100);

        _picPreview.Location = new Point(110, 140);
        _picPreview.Size = new Size(188, 102);
        _picPreview.BorderStyle = BorderStyle.FixedSingle;
        _picPreview.SizeMode = PictureBoxSizeMode.Zoom;
        _picPreview.BackColor = Color.FromArgb(24, 26, 32);
        _grpFiles.Controls.Add(_picPreview);

        _lblTypeDesc.Location = new Point(310, 142);
        _lblTypeDesc.Size = new Size(334, 100);
        _lblTypeDesc.ForeColor = Color.FromArgb(70, 76, 88);
        _grpFiles.Controls.Add(_lblTypeDesc);

        _btnImage.Click += (_, _) => PickImage();
        _btnVideo.Click += (_, _) => PickVideo();
        _btnAudio.Click += (_, _) => PickAudio();

        var lblFoot = new Label
        {
            Location = new Point(20, 484),
            Size = new Size(660, 84),
            ForeColor = Color.FromArgb(100, 106, 118),
            Text = "A duração é o tempo máximo na tela: o MP3 é cortado nesse limite e some quando termina; " +
                   "vídeos com som próprio terminam quando o vídeo acaba. A transparência vale para a mídia da reação " +
                   "(0% opaca, 60% padrão = 40% de opacidade, 90% quase invisível). " +
                   "O ID vem do nome (sem acentos) e os arquivos são copiados para extension-host/assets/reactions/."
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
        _loading = true;
        try
        {
            _txtName.Text = _draft.Def.Label;
            var type = ReactionTypes.IsValid(_draft.Def.Type) ? _draft.Def.Type : ReactionTypes.Image;
            var typeIdx = ReactionTypes.All.ToList().IndexOf(type);
            _cboType.SelectedIndex = Math.Max(0, typeIdx);

            var sizeIdx = Array.FindIndex(SizeChoice.ForReaction, s => s.Pct == _draft.Def.SizePct);
            _cboSize.SelectedIndex = sizeIdx >= 0 ? sizeIdx : 0;

            var seconds = Math.Clamp(_draft.Def.DurationMs / 1000m, _numDuration.Minimum, _numDuration.Maximum);
            _numDuration.Value = Math.Round(seconds, 1);

            _numTransparency.Value = Math.Clamp(_draft.Def.TransparencyPct, (int)_numTransparency.Minimum, (int)_numTransparency.Maximum);
        }
        finally
        {
            _loading = false;
        }
        UpdateVisibility();
        UpdatePathBoxes();
    }

    private string SelectedType => (_cboType.SelectedItem as TypeOption)?.Value ?? ReactionTypes.Image;

    private string? ExistingFullPath(string? extensionRelative)
    {
        if (string.IsNullOrWhiteSpace(extensionRelative)) return null;
        try { return ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelative); }
        catch { return null; }
    }

    private string? EffectiveImagePath => _pickedImage ?? ExistingFullPath(_draft.Def.Image?.Path);
    private string? EffectiveVideoPath => _pickedVideo ?? ExistingFullPath(_draft.Def.Video?.Path);
    private string? EffectiveAudioPath => _pickedAudio ?? ExistingFullPath(_draft.Def.Audio?.Path);

    private void UpdateVisibility()
    {
        var type = SelectedType;
        var needImg = ReactionTypes.NeedsImage(type);
        var needVid = ReactionTypes.NeedsVideo(type);
        var needAud = ReactionTypes.NeedsAudio(type);

        _lblImage.Visible = _txtImage.Visible = _btnImage.Visible = needImg;
        _lblImage.Text = type == ReactionTypes.Gif ? "GIF:" : "Imagem:";
        _lblVideo.Visible = _txtVideo.Visible = _btnVideo.Visible = needVid;
        _lblVideo.Text = "Vídeo:";
        _lblAudio.Visible = _txtAudio.Visible = _btnAudio.Visible = needAud;
        _lblAudio.Text = "Áudio:";
        _lblTypeDesc.Text = ReactionTypes.Description(type);
        UpdatePreview();
    }

    private void UpdatePreview()
    {
        var old = _picPreview.Image;
        _picPreview.Image = ReactionTypes.NeedsImage(SelectedType) ? ImagePreview.TryLoad(EffectiveImagePath) : null;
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
        var isGif = SelectedType == ReactionTypes.Gif;
        var path = PickFile(this,
            isGif ? "Escolher GIF" : "Escolher imagem",
            isGif ? "GIF (*.gif)|*.gif" : "Imagens (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp");
        if (path is null) return;
        if (isGif && !Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, "Para o tipo GIF escolha um arquivo .gif.", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!ReactionTypes.IsImageFile(path))
        {
            MessageBox.Show(this, "Escolha um arquivo de imagem (png, jpg, jpeg, gif, webp ou bmp).", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckSize(path)) return;
        _pickedImage = path;
        UpdatePathBoxes();
        UpdatePreview();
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
        _pickedVideo = path;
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
        _pickedAudio = path;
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
        if (_cboType.SelectedItem is not TypeOption typeOpt) return;
        var type = typeOpt.Value;
        if (_cboSize.SelectedItem is not SizeChoice sizeOpt) return;
        var durationMs = (int)Math.Round(_numDuration.Value * 1000m);
        if (durationMs <= 0) { Warn("Informe uma duração maior que zero."); return; }

        // Validate required media.
        string? effectiveImage = null, effectiveVideo = null, effectiveAudio = null;
        if (ReactionTypes.NeedsImage(type))
        {
            effectiveImage = EffectiveImagePath;
            if (string.IsNullOrWhiteSpace(effectiveImage)) { Warn("Escolha a imagem" + (type == ReactionTypes.Gif ? " GIF." : ".")); return; }
            if (!File.Exists(effectiveImage)) { Warn("O arquivo de imagem não existe mais:\n" + effectiveImage + "\nEscolha outro."); return; }
            if (!ReactionTypes.IsImageFile(effectiveImage)) { Warn("O arquivo de imagem precisa ser png, jpg, jpeg, gif, webp ou bmp."); return; }
            if (type == ReactionTypes.Gif && !Path.GetExtension(effectiveImage).Equals(".gif", StringComparison.OrdinalIgnoreCase))
            { Warn("Para o tipo GIF escolha um arquivo .gif."); return; }
        }
        if (ReactionTypes.NeedsVideo(type))
        {
            effectiveVideo = EffectiveVideoPath;
            if (string.IsNullOrWhiteSpace(effectiveVideo)) { Warn("Escolha o vídeo."); return; }
            if (!File.Exists(effectiveVideo)) { Warn("O arquivo de vídeo não existe mais:\n" + effectiveVideo + "\nEscolha outro."); return; }
            if (!IsVideoFile(effectiveVideo)) { Warn("O vídeo precisa ser .mp4, .webm, .mov ou .m4v."); return; }
        }
        if (ReactionTypes.NeedsAudio(type))
        {
            effectiveAudio = EffectiveAudioPath;
            if (string.IsNullOrWhiteSpace(effectiveAudio)) { Warn("Escolha o áudio MP3."); return; }
            if (!File.Exists(effectiveAudio)) { Warn("O arquivo MP3 não existe mais:\n" + effectiveAudio + "\nEscolha outro."); return; }
            if (!IsMp3File(effectiveAudio)) { Warn("O áudio precisa ser um arquivo .mp3."); return; }
        }

        // Validate size limit of newly picked files (existing ones were already validated on pick/save).
        if (_pickedImage is not null && ReactionTypes.NeedsImage(type) && !CheckSize(_pickedImage)) return;
        if (_pickedVideo is not null && ReactionTypes.NeedsVideo(type) && !CheckSize(_pickedVideo)) return;
        if (_pickedAudio is not null && ReactionTypes.NeedsAudio(type) && !CheckSize(_pickedAudio)) return;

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

        if (ReactionTypes.NeedsImage(type) && effectiveImage is not null)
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
            else if (_draft.Def.Image is not null)
            {
                result.Def.Image = _draft.Def.Image.Clone();
            }
        }
        if (ReactionTypes.NeedsVideo(type) && effectiveVideo is not null)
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
            else if (_draft.Def.Video is not null)
            {
                result.Def.Video = _draft.Def.Video.Clone();
            }
        }
        if (ReactionTypes.NeedsAudio(type) && effectiveAudio is not null)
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
            else if (_draft.Def.Audio is not null)
            {
                result.Def.Audio = _draft.Def.Audio.Clone();
            }
        }

        // New reactions must always end up with their media chosen (existing ones can keep old refs).
        if (ReactionTypes.NeedsImage(type) && result.Def.Image is null) { Warn("Escolha a imagem."); return; }
        if (ReactionTypes.NeedsVideo(type) && result.Def.Video is null) { Warn("Escolha o vídeo."); return; }
        if (ReactionTypes.NeedsAudio(type) && result.Def.Audio is null) { Warn("Escolha o áudio MP3."); return; }

        ResultDraft = result;
        DialogResult = DialogResult.OK;
        Close();
    }
}
