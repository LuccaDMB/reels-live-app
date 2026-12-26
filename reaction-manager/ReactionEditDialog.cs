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
    private const string MediaFilter =
        "Imagens, GIFs e vídeos (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp;*.mp4;*.webm;*.mov;*.m4v|" +
        "Imagens e GIFs (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|" +
        "Vídeos (*.mp4;*.webm;*.mov;*.m4v)|*.mp4;*.webm;*.mov;*.m4v";

    private readonly ReactionDraft _draft;
    private readonly bool _isNew;
    private readonly string _repoRoot;
    private readonly Func<string, string> _idFactory;
    private readonly OverlayConfig? _overlay;
    private readonly string? _pendingOverlaySource;
    private readonly ToolTip _tips = new();
    private readonly List<MediaItem> _items;
    private bool _audioRemoved;
    private string? _pickedAudio;
    private int _selectedIndex;
    private bool _updatingUi;
    private int _mp3VolumePct = ReactionTypes.DefaultMp3VolumePct;

    private readonly TextBox _txtName = new();
    private readonly NumericUpDown _numVisualDuration = new();
    private readonly NumericUpDown _numAudioDuration = new();
    private readonly NumericUpDown _numTransparency = new();
    private readonly GroupBox _grpMedia = new();
    private readonly ListBox _lstMedia = new();
    private readonly Button _btnAddMedia = new();
    private readonly Button _btnRemoveMedia = new();
    private readonly Label _lblSelected = new();
    private readonly Button _btnToggleMute = new();
    private readonly Label _lblVideoVolume = new();
    private readonly Label _lblVideoVolumeValue = new();
    private readonly TrackBar _trackVideoVolume = new();
    private readonly Dictionary<string, Button> _positionButtons = new();
    private readonly Dictionary<int, Button> _sizeButtons = new();
    private readonly MediaStageControl _stage;
    private readonly GroupBox _grpAudio = new();
    private readonly Label _lblAudio = new();
    private readonly TextBox _txtAudio = new();
    private readonly Button _btnAudio = new();
    private readonly Button _btnRemoveAudio = new();
    private readonly TrackBar _trackMp3Volume = new();
    private readonly Label _lblMp3VolumeValue = new();
    private readonly Label _lblMediaDurations = new();
    private readonly Button _btnPreview = new();
    private readonly Button _btnOk = new();
    private readonly Button _btnCancel = new();

    public ReactionDraft? ResultDraft { get; private set; }

    public ReactionEditDialog(ReactionDraft draft, bool isNew, string repoRoot, Func<string, string> idFactory,
        OverlayConfig? overlay = null, string? pendingOverlaySource = null)
    {
        _draft = Drafts.Clone(draft);
        ConfigStore.NormalizeReaction(_draft.Def);
        _isNew = isNew;
        _repoRoot = repoRoot;
        _idFactory = idFactory;
        _overlay = overlay?.Clone();
        _pendingOverlaySource = pendingOverlaySource;
        _items = _draft.Def.Media.Select(m => m.Clone()).ToList();
        // Aspect-lock each item's box to its media's real aspect (shrink
        // inside the current box, keeping the center), and materialize
        // per-item transparency from the reaction-level value when absent.
        foreach (var it in _items)
        {
            var aspect = MediaAspect.TryGet(ResolveMediaSource(it), ReactionTypes.IsVideoMedia(it));
            if (aspect is > 0) MediaGeometry.TightenToAspect(it, MediaGeometry.PctAspectForMedia(aspect.Value));
            it.TransparencyPct ??= _draft.Def.TransparencyPct;
        }
        _pickedAudio = _draft.NewAudioSource;
        _selectedIndex = _items.Count > 0 ? 0 : -1;
        _mp3VolumePct = Math.Clamp(_draft.Def.Mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        _stage = new MediaStageControl(_items) { SourceResolver = ResolveMediaSource };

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
        ClientSize = new Size(880, 672);
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(248, 249, 251);

        // ---- Top: name, durations, transparency ----
        Controls.Add(MakeLabel("Nome da reação:", 20, 16, 130));
        _txtName.Location = new Point(160, 14);
        _txtName.Size = new Size(700, 28);
        _txtName.MaxLength = 80;
        Controls.Add(_txtName);

        Controls.Add(MakeLabel("Duração imagem/vídeo:", 20, 52, 136));
        _numVisualDuration.Location = new Point(160, 50);
        _numVisualDuration.Size = new Size(86, 28);
        _numVisualDuration.DecimalPlaces = 1;
        _numVisualDuration.Minimum = 0.1m;
        _numVisualDuration.Maximum = 600m;
        _numVisualDuration.Increment = 0.5m;
        _numVisualDuration.Value = 5.0m;
        Controls.Add(_numVisualDuration);
        var lblVisualHint = MakeLabel("segundos na tela (todas as mídias e overlay somem juntos)", 254, 52, 606);
        lblVisualHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblVisualHint);

        Controls.Add(MakeLabel("Duração áudio (MP3):", 20, 88, 136));
        _numAudioDuration.Location = new Point(160, 86);
        _numAudioDuration.Size = new Size(86, 28);
        _numAudioDuration.DecimalPlaces = 1;
        _numAudioDuration.Minimum = 0.1m;
        _numAudioDuration.Maximum = 600m;
        _numAudioDuration.Increment = 0.5m;
        _numAudioDuration.Value = 5.0m;
        Controls.Add(_numAudioDuration);
        var lblAudioHint = MakeLabel("segundos de MP3 (pode continuar depois das imagens/vídeos)", 254, 88, 606);
        lblAudioHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblAudioHint);

        Controls.Add(MakeLabel("Transparência (%):", 20, 124, 136));
        _numTransparency.Location = new Point(160, 122);
        _numTransparency.Size = new Size(86, 28);
        _numTransparency.Minimum = ReactionTypes.MinTransparencyPct;
        _numTransparency.Maximum = ReactionTypes.MaxTransparencyPct;
        _numTransparency.Increment = 5;
        _numTransparency.Value = ReactionTypes.DefaultTransparencyPct;
        Controls.Add(_numTransparency);
        var lblTransparencyHint = MakeLabel("da mídia selecionada · 0% = opaca · 60% = padrão (40% visível) · 90% = quase invisível", 254, 124, 606);
        lblTransparencyHint.ForeColor = Color.FromArgb(100, 106, 118);
        Controls.Add(lblTransparencyHint);

        _numTransparency.ValueChanged += (_, _) =>
        {
            if (_updatingUi) return;
            var sel = SelectedItem;
            if (sel is null) return;
            sel.TransparencyPct = Math.Clamp((int)Math.Round(_numTransparency.Value), ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
            UpdateSelectedUi();
        };
        _tips.SetToolTip(_numTransparency, "Transparência da mídia selecionada (0% = opaca, 60% = padrão, 90% = quase invisível). Cada mídia pode ter a própria; quando não há seleção mantém a da reação.");

        _tips.SetToolTip(_numVisualDuration, "Tempo que todas as imagens/GIFs/vídeos ficam na tela. O overlay global some junto.");
        _tips.SetToolTip(_numAudioDuration, "Tempo máximo do MP3. Pode ser maior que as mídias para o som continuar depois.");

        // ---- Media group: list + selected-item controls + placement stage + presets ----
        _grpMedia.Text = "Mídias da reação (imagens, GIFs e vídeos — quantos quiser, sem limite de tipo ou quantidade)";
        _grpMedia.Location = new Point(16, 162);
        _grpMedia.Size = new Size(848, 308);
        _grpMedia.BackColor = Color.White;
        Controls.Add(_grpMedia);

        _lstMedia.Location = new Point(14, 24);
        _lstMedia.Size = new Size(252, 114);
        _lstMedia.IntegralHeight = false;
        _lstMedia.HorizontalScrollbar = true;
        _lstMedia.Font = new Font("Segoe UI", 9f);
        _lstMedia.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingUi) return;
            _selectedIndex = _lstMedia.SelectedIndex;
            UpdateSelectedUi();
        };
        _grpMedia.Controls.Add(_lstMedia);

        _btnAddMedia.Location = new Point(14, 144);
        _btnAddMedia.Size = new Size(122, 30);
        _btnAddMedia.Text = "Adicionar mídia…";
        _btnAddMedia.UseVisualStyleBackColor = true;
        _btnAddMedia.Click += (_, _) => PickMedia();
        _tips.SetToolTip(_btnAddMedia, "Escolha uma ou várias imagens, GIFs e/ou vídeos (pode misturar tipos e quantidades).");
        _grpMedia.Controls.Add(_btnAddMedia);

        _btnRemoveMedia.Location = new Point(144, 144);
        _btnRemoveMedia.Size = new Size(122, 30);
        _btnRemoveMedia.Text = "Remover mídia";
        _btnRemoveMedia.UseVisualStyleBackColor = true;
        _btnRemoveMedia.Click += (_, _) => RemoveSelectedMedia();
        _tips.SetToolTip(_btnRemoveMedia, "Remove a mídia selecionada desta reação.");
        _grpMedia.Controls.Add(_btnRemoveMedia);

        _lblSelected.Location = new Point(14, 180);
        _lblSelected.Size = new Size(252, 38);
        _lblSelected.Font = new Font("Segoe UI", 8.5f);
        _lblSelected.ForeColor = Color.FromArgb(50, 56, 68);
        _lblSelected.AutoEllipsis = true;
        _grpMedia.Controls.Add(_lblSelected);

        _btnToggleMute.Location = new Point(14, 222);
        _btnToggleMute.Size = new Size(252, 30);
        _btnToggleMute.UseVisualStyleBackColor = true;
        _btnToggleMute.Click += (_, _) => ToggleVideoMute();
        _tips.SetToolTip(_btnToggleMute, "Alterna o som próprio da mídia de vídeo selecionada: ligado (toca uma vez com som) ou mudo (em loop, sem som). O MP3 é independente.");
        _grpMedia.Controls.Add(_btnToggleMute);

        _lblVideoVolume.Location = new Point(14, 254);
        _lblVideoVolume.Size = new Size(196, 20);
        _lblVideoVolume.Font = new Font("Segoe UI", 8.75f);
        _lblVideoVolume.TextAlign = ContentAlignment.MiddleLeft;
        _lblVideoVolume.AutoEllipsis = true;
        _grpMedia.Controls.Add(_lblVideoVolume);

        _lblVideoVolumeValue.Location = new Point(212, 254);
        _lblVideoVolumeValue.Size = new Size(54, 20);
        _lblVideoVolumeValue.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
        _lblVideoVolumeValue.ForeColor = Color.FromArgb(30, 41, 59);
        _lblVideoVolumeValue.TextAlign = ContentAlignment.MiddleRight;
        _grpMedia.Controls.Add(_lblVideoVolumeValue);

        _trackVideoVolume.Location = new Point(10, 276);
        _trackVideoVolume.Size = new Size(260, 28);
        _trackVideoVolume.AutoSize = false;
        _trackVideoVolume.Minimum = ReactionTypes.MinVideoVolumePct;
        _trackVideoVolume.Maximum = ReactionTypes.MaxVideoVolumePct;
        _trackVideoVolume.TickFrequency = 10;
        _trackVideoVolume.SmallChange = 5;
        _trackVideoVolume.LargeChange = 10;
        _trackVideoVolume.TickStyle = TickStyle.None;
        _trackVideoVolume.Value = ReactionTypes.DefaultVideoVolumePct;
        _trackVideoVolume.ValueChanged += (_, _) =>
        {
            if (_updatingUi) return;
            var sel = SelectedItem;
            _lblVideoVolumeValue.Text = _trackVideoVolume.Value + "%";
            if (sel is not null && ReactionTypes.IsVideoMedia(sel))
                sel.VolumePct = Math.Clamp(_trackVideoVolume.Value, ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct);
        };
        _tips.SetToolTip(_trackVideoVolume, "Volume do som próprio do vídeo selecionado (0% = mudo, 100% = volume total). Não altera o MP3.");
        _grpMedia.Controls.Add(_trackVideoVolume);

        // Placement stage (drag to move, handles to resize).
        _stage.Location = new Point(282, 24);
        _stage.Size = new Size(384, 216);
        _stage.SelectionChanged += (_, _) =>
        {
            _selectedIndex = _stage.SelectedIndex;
            SyncListSelection();
            UpdateSelectedUi();
        };
        _stage.ItemsChanged += (_, _) => UpdateSelectedUi();
        _grpMedia.Controls.Add(_stage);

        // 3x3 placement grid on the right of the stage.
        void AddPosButton(string key, string text, string tip, int col, int row, float fontSize = 9f)
        {
            var b = new Button
            {
                Text = text,
                Location = new Point(682 + col * 50, 24 + row * 40),
                Size = new Size(46, 36),
                UseVisualStyleBackColor = true,
                Font = new Font("Segoe UI", fontSize, fontSize < 9f ? FontStyle.Bold : FontStyle.Regular)
            };
            b.Click += (_, _) => ApplyPosition(key);
            _tips.SetToolTip(b, tip);
            _positionButtons[key] = b;
            _grpMedia.Controls.Add(b);
        }
        AddPosButton("top-left", "↖", "Canto superior esquerdo", 0, 0);
        AddPosButton("top", "↑", "Topo (centralizado no topo)", 1, 0);
        AddPosButton("top-right", "↗", "Canto superior direito", 2, 0);
        AddPosButton("left", "←", "Esquerda (centralizado à esquerda)", 0, 1);
        AddPosButton("center", "Centro", "Centro da tela", 1, 1, 8f);
        AddPosButton("right", "→", "Direita (centralizado à direita)", 2, 1);
        AddPosButton("bottom-left", "↙", "Canto inferior esquerdo", 0, 2);
        AddPosButton("bottom", "↓", "Embaixo (centralizado embaixo)", 1, 2);
        AddPosButton("bottom-right", "↘", "Canto inferior direito", 2, 2);

        // Quick size presets under the placement grid (box is always square here).
        void AddSizeButton(int pct, int col, int row, string tip)
        {
            var b = new Button
            {
                Text = pct + "%",
                Location = new Point(682 + col * 75, 152 + row * 32),
                Size = new Size(71, 28),
                UseVisualStyleBackColor = true,
                Font = new Font("Segoe UI", 8.5f)
            };
            b.Click += (_, _) => ApplySize(pct);
            _tips.SetToolTip(b, tip);
            _sizeButtons[pct] = b;
            _grpMedia.Controls.Add(b);
        }
        AddSizeButton(100, 0, 0, "Caixa em tela cheia (100% × 100%)");
        AddSizeButton(75, 1, 0, "Caixa com 75% × 75% da tela");
        AddSizeButton(50, 0, 1, "Caixa com 50% × 50% da tela");
        AddSizeButton(25, 1, 1, "Caixa com 25% × 25% da tela");

        var lblStageHint = new Label
        {
            Location = new Point(282, 250),
            Size = new Size(544, 46),
            ForeColor = Color.FromArgb(100, 106, 118),
            Font = new Font("Segoe UI", 8.75f),
            Text = "Arraste a mídia selecionada na área acima para posicionar. Puxe as alças (cantos e bordas) para redimensionar. " +
                   "A caixa representa a tela inteira do host; o conteúdo é ajustado sem distorcer."
        };
        _grpMedia.Controls.Add(lblStageHint);

        // ---- Audio group: optional MP3 + volume + duration info ----
        _grpAudio.Text = "Áudio MP3 (opcional — independente do som dos vídeos)";
        _grpAudio.Location = new Point(16, 478);
        _grpAudio.Size = new Size(848, 136);
        _grpAudio.BackColor = Color.White;
        Controls.Add(_grpAudio);

        _lblAudio.Text = "Áudio MP3:";
        _lblAudio.Location = new Point(14, 26);
        _lblAudio.Size = new Size(86, 24);
        _lblAudio.TextAlign = ContentAlignment.MiddleLeft;
        _grpAudio.Controls.Add(_lblAudio);

        _txtAudio.Location = new Point(104, 24);
        _txtAudio.Size = new Size(444, 26);
        _txtAudio.ReadOnly = true;
        _txtAudio.BackColor = Color.White;
        _grpAudio.Controls.Add(_txtAudio);

        _btnAudio.Location = new Point(556, 22);
        _btnAudio.Size = new Size(108, 30);
        _btnAudio.Text = "Escolher MP3…";
        _btnAudio.UseVisualStyleBackColor = true;
        _btnAudio.Click += (_, _) => PickAudio();
        _grpAudio.Controls.Add(_btnAudio);

        _btnRemoveAudio.Location = new Point(672, 22);
        _btnRemoveAudio.Size = new Size(108, 30);
        _btnRemoveAudio.Text = "Remover MP3";
        _btnRemoveAudio.UseVisualStyleBackColor = true;
        _btnRemoveAudio.Click += (_, _) => RemoveAudio();
        _grpAudio.Controls.Add(_btnRemoveAudio);

        var lblMp3Volume = MakeLabel("Volume do MP3:", 104, 62, 90, 24);
        lblMp3Volume.Font = new Font("Segoe UI", 8.75f);
        _grpAudio.Controls.Add(lblMp3Volume);
        _trackMp3Volume.Location = new Point(196, 58);
        _trackMp3Volume.Size = new Size(240, 32);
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
            if (_updatingUi) return;
            _mp3VolumePct = Math.Clamp(_trackMp3Volume.Value, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
            _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        };
        _tips.SetToolTip(_trackMp3Volume, "Volume do áudio MP3 (0% = mudo, 100% = volume total). Não altera o som próprio dos vídeos.");
        _grpAudio.Controls.Add(_trackMp3Volume);
        _lblMp3VolumeValue.Location = new Point(444, 62);
        _lblMp3VolumeValue.Size = new Size(48, 24);
        _lblMp3VolumeValue.TextAlign = ContentAlignment.MiddleLeft;
        _lblMp3VolumeValue.Font = new Font("Segoe UI", 8.75f, FontStyle.Bold);
        _lblMp3VolumeValue.ForeColor = Color.FromArgb(30, 41, 59);
        _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        _grpAudio.Controls.Add(_lblMp3VolumeValue);
        var lblMp3VolumeHint = MakeLabel("0% = mudo · 100% = volume total", 500, 62, 332, 24);
        lblMp3VolumeHint.Font = new Font("Segoe UI", 8.75f);
        lblMp3VolumeHint.ForeColor = Color.FromArgb(100, 106, 118);
        _grpAudio.Controls.Add(lblMp3VolumeHint);

        _lblMediaDurations.Location = new Point(104, 96);
        _lblMediaDurations.Size = new Size(728, 34);
        _lblMediaDurations.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        _lblMediaDurations.ForeColor = Color.FromArgb(30, 41, 59);
        _lblMediaDurations.TextAlign = ContentAlignment.MiddleLeft;
        _lblMediaDurations.AutoEllipsis = true;
        _grpAudio.Controls.Add(_lblMediaDurations);

        // ---- Footer buttons ----
        _btnPreview.Location = new Point(16, 624);
        _btnPreview.Size = new Size(200, 34);
        _btnPreview.Text = "▶ Pré-visualizar";
        _btnPreview.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _btnPreview.UseVisualStyleBackColor = true;
        _btnPreview.Click += (_, _) => Preview();
        _tips.SetToolTip(_btnPreview, "Abre uma janela de pré-visualização com todas as mídias nas posições/tamanhos atuais, o som/volume dos vídeos, o MP3, a transparência, o overlay e as durações.");
        Controls.Add(_btnPreview);

        _btnOk.Location = new Point(594, 624);
        _btnOk.Size = new Size(168, 34);
        _btnOk.Text = _isNew ? "Adicionar" : "Salvar";
        _btnOk.UseVisualStyleBackColor = true;
        _btnOk.Click += (_, _) => OnOk();
        Controls.Add(_btnOk);

        _btnCancel.Location = new Point(770, 624);
        _btnCancel.Size = new Size(94, 34);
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

    // ------------------------------------------------------------------ state
    private MediaItem? SelectedItem =>
        _selectedIndex >= 0 && _selectedIndex < _items.Count ? _items[_selectedIndex] : null;

    private void LoadDraft()
    {
        _txtName.Text = _draft.Def.Label;

        var visualSeconds = Math.Clamp(_draft.Def.VisualDurationMs / 1000m, _numVisualDuration.Minimum, _numVisualDuration.Maximum);
        _numVisualDuration.Value = Math.Round(visualSeconds, 1);
        var audioSeconds = Math.Clamp(_draft.Def.AudioDurationMs / 1000m, _numAudioDuration.Minimum, _numAudioDuration.Maximum);
        _numAudioDuration.Value = Math.Round(audioSeconds, 1);

        _numTransparency.Value = Math.Clamp(_draft.Def.TransparencyPct, (int)_numTransparency.Minimum, (int)_numTransparency.Maximum);
        _updatingUi = true;
        _trackMp3Volume.Value = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        _updatingUi = false;
        _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        RefreshMediaList();
        UpdateSelectedUi();
        UpdateAudioUi();
    }

    private string? ExistingFullPath(string? extensionRelative)
    {
        if (string.IsNullOrWhiteSpace(extensionRelative)) return null;
        try { return ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelative); }
        catch { return null; }
    }

    // Full path of the file a media item will use right now (pending source
    // wins over the destination path chosen when it is saved).
    private string? ResolveMediaSource(MediaItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.PendingSource))
        {
            try { return Path.GetFullPath(item.PendingSource); } catch { return item.PendingSource; }
        }
        return ExistingFullPath(item.Path);
    }

    private string? EffectiveAudioPath => _pickedAudio ?? (_audioRemoved ? null : ExistingFullPath(_draft.Def.Audio?.Path));
    private bool HasEffectiveAudio => !string.IsNullOrWhiteSpace(EffectiveAudioPath);

    private static string ItemKind(MediaItem m)
    {
        if (ReactionTypes.IsVideoMedia(m)) return "vídeo";
        var p = !string.IsNullOrWhiteSpace(m.PendingSource) ? m.PendingSource : (m.Path ?? "");
        return Path.GetExtension(p).Equals(".gif", StringComparison.OrdinalIgnoreCase) ? "GIF" : "imagem";
    }

    private static string ItemFileName(MediaItem m)
    {
        var p = string.IsNullOrWhiteSpace(m.PendingSource) ? m.Path : m.PendingSource;
        var name = string.IsNullOrWhiteSpace(p) ? "" : Path.GetFileName(p);
        return string.IsNullOrWhiteSpace(name) ? "mídia" : name;
    }

    private string MediaListLabel(MediaItem m, int index)
    {
        var pending = !string.IsNullOrWhiteSpace(m.PendingSource) ? " · novo" : "";
        return $"{index + 1}. {ItemFileName(m)} ({ItemKind(m)}){pending}";
    }

    // --------------------------------------------------------------- UI refresh
    private void RefreshMediaList()
    {
        _updatingUi = true;
        try
        {
            _lstMedia.BeginUpdate();
            _lstMedia.Items.Clear();
            for (var i = 0; i < _items.Count; i++) _lstMedia.Items.Add(MediaListLabel(_items[i], i));
            _lstMedia.EndUpdate();
            if (_selectedIndex >= _items.Count) _selectedIndex = _items.Count - 1;
            if (_selectedIndex < 0 && _items.Count > 0) _selectedIndex = 0;
            _lstMedia.SelectedIndex = _selectedIndex;
        }
        finally
        {
            _updatingUi = false;
        }
    }

    private void SyncListSelection()
    {
        _updatingUi = true;
        try
        {
            if (_selectedIndex >= 0 && _selectedIndex < _lstMedia.Items.Count) _lstMedia.SelectedIndex = _selectedIndex;
            else _lstMedia.ClearSelected();
        }
        finally
        {
            _updatingUi = false;
        }
    }

    private void UpdateSelectedUi()
    {
        var sel = SelectedItem;
        _btnRemoveMedia.Enabled = sel is not null;

        if (sel is null)
        {
            _lblSelected.Text = _items.Count == 0
                ? "Nenhuma mídia ainda. Clique em \"Adicionar mídia…\" — pode escolher várias imagens, GIFs e vídeos de uma vez."
                : "Selecione uma mídia na lista ou na área de posicionamento.";
        }
        else
        {
            var heading = _items.Count == 1 ? "Mídia 1 de 1" : $"Mídia {_selectedIndex + 1} de {_items.Count}";
            var transp = sel.TransparencyPct ?? _draft.Def.TransparencyPct;
            _lblSelected.Text = $"{heading}: {ItemFileName(sel)}\r\n" +
                                $"{ItemKind(sel)} · caixa {sel.WPct:0.#}% × {sel.HPct:0.#}% · transparência {transp}% · {MediaGeometry.DescribePosition(sel)}";
        }

        _numTransparency.Enabled = sel is not null;
        _updatingUi = true;
        try
        {
            _numTransparency.Value = Math.Clamp((int)(sel?.TransparencyPct ?? _draft.Def.TransparencyPct), (int)_numTransparency.Minimum, (int)_numTransparency.Maximum);
        }
        finally
        {
            _updatingUi = false;
        }

        var isVideo = sel is not null && ReactionTypes.IsVideoMedia(sel);
        _btnToggleMute.Visible = isVideo;
        _btnToggleMute.Text = isVideo && (sel!.Muted ?? false)
            ? "Som do vídeo: mudo (ativar)"
            : "Som do vídeo: ligado (mutar)";

        _lblVideoVolume.Text = isVideo ? "Volume do vídeo:" : "Volume do vídeo (só para vídeo):";
        _trackVideoVolume.Enabled = isVideo;
        _updatingUi = true;
        try
        {
            var vol = isVideo ? Math.Clamp(sel!.VolumePct ?? ReactionTypes.DefaultVideoVolumePct,
                ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct) : ReactionTypes.DefaultVideoVolumePct;
            _trackVideoVolume.Value = vol;
            _lblVideoVolumeValue.Text = isVideo ? vol + "%" : "—";
        }
        finally
        {
            _updatingUi = false;
        }

        // No geometry edit needed here; keep the stage's selection in sync and repaint.
        _stage.SelectedIndex = _selectedIndex;
        _stage.Invalidate();
        UpdateDurationInfo();
    }

    private void UpdateAudioUi()
    {
        SetPathBox(_txtAudio, EffectiveAudioPath);
        var hasAudio = HasEffectiveAudio;
        _btnRemoveAudio.Visible = hasAudio;
        _tips.SetToolTip(_btnRemoveAudio, "Remove o MP3 desta reação.");
        _trackMp3Volume.Enabled = hasAudio;
        _lblMp3VolumeValue.Text = _mp3VolumePct + "%";
        UpdateDurationInfo();
    }

    private void ToggleVideoMute()
    {
        var sel = SelectedItem;
        if (sel is null || !ReactionTypes.IsVideoMedia(sel)) return;
        sel.Muted = !(sel.Muted ?? false);
        UpdateSelectedUi();
    }

    private void ApplyPosition(string key)
    {
        var sel = SelectedItem;
        if (sel is null) return;
        MediaGeometry.Place(sel, key);
        _stage.RefreshView();
        UpdateSelectedUi();
    }

    private void ApplySize(int pct)
    {
        var sel = SelectedItem;
        if (sel is null) return;
        // Preserve the media's real aspect: the preset is the largest
        // aspect-correct box whose biggest dimension is <= pct.
        var aspect = MediaAspect.TryGet(ResolveMediaSource(sel), ReactionTypes.IsVideoMedia(sel));
        double pctAspect = aspect is > 0 ? MediaGeometry.PctAspectForMedia(aspect.Value) : MediaGeometry.CurrentPctAspect(sel);
        MediaGeometry.ResizeUniformToAspect(sel, pctAspect, pct);
        _stage.RefreshView();
        UpdateSelectedUi();
    }

    private string BuildDurationInfo()
    {
        var sel = SelectedItem;
        string visualLine;
        if (sel is null)
        {
            visualLine = "Adicione uma imagem, GIF ou vídeo para ver a duração completa.";
        }
        else if (ReactionTypes.IsVideoMedia(sel))
        {
            var src = ResolveMediaSource(sel);
            var vMs = src is null ? null : MediaDuration.TryGetVideoDurationMs(src);
            visualLine = $"Vídeo completo ({ItemFileName(sel)}): " + (vMs is long v ? MediaDuration.FormatMilliseconds(v) : "duração indisponível");
        }
        else
        {
            visualLine = "Imagem/GIF: sem duração fixa (usa a duração imagem/vídeo).";
        }

        string audioLine;
        var audioPath = EffectiveAudioPath;
        if (HasEffectiveAudio && audioPath is not null)
        {
            var aMs = MediaDuration.TryGetAudioDurationMs(audioPath);
            audioLine = aMs is long a
                ? "Áudio MP3 completo: " + MediaDuration.FormatMilliseconds(a)
                : "Áudio MP3 completo: duração indisponível";
        }
        else if (sel is not null && ReactionTypes.IsVideoMedia(sel))
        {
            var src = ResolveMediaSource(sel);
            var soundMs = src is null ? null : MediaDuration.TryGetAudioDurationMs(src);
            audioLine = soundMs is long s
                ? "Som do vídeo completo: " + MediaDuration.FormatMilliseconds(s)
                : "Som do vídeo: sem faixa de áudio (ou mudo)";
        }
        else
        {
            audioLine = "Áudio: nenhum MP3 escolhido";
        }
        return visualLine + "\r\n" + audioLine;
    }

    private void UpdateDurationInfo()
    {
        _lblMediaDurations.Text = BuildDurationInfo();
    }

    private static void SetPathBox(TextBox box, string? fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            box.Text = "Nenhum arquivo escolhido";
            box.ForeColor = Color.FromArgb(120, 125, 135);
            return;
        }
        box.Text = Path.GetFileName(fullPath);
        box.ForeColor = Color.FromArgb(20, 24, 31);
    }

    // --------------------------------------------------------------- picking
    private static string? PickFile(IWin32Window owner, string title, string filter, bool multiSelect = false)
    {
        using var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            CheckFileExists = true,
            Multiselect = multiSelect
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

    private void PickMedia()
    {
        string[] files;
        using (var dlg = new OpenFileDialog
        {
            Title = "Adicionar mídias (imagem, GIF ou vídeo) — pode escolher várias",
            Filter = MediaFilter,
            CheckFileExists = true,
            Multiselect = true
        })
        {
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            files = dlg.FileNames;
        }
        var rejected = 0;
        var added = 0;
        foreach (var path in files)
        {
            if (!ReactionTypes.IsImageFile(path) && !ReactionTypes.IsVideoFile(path)) { rejected++; continue; }
            if (!CheckSize(path)) { rejected++; continue; }
            AcceptPickedMedia(path);
            added++;
        }
        if (rejected > 0 && added == 0)
        {
            MessageBox.Show(this, "Escolha imagens (png, jpg, jpeg, gif, webp ou bmp) ou vídeos (mp4, webm, mov ou m4v) dentro do limite de tamanho.",
                "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // State transition after a file was validated (kept separate from the file
    // dialog so it can be tested directly). Every picked file becomes a new
    // media item; nothing replaces or removes the existing ones.
    private void AcceptPickedMedia(string path)
    {
        var isVideo = ReactionTypes.IsVideoFile(path);
        var first = _items.Count == 0;
        var item = new MediaItem
        {
            Path = "",
            Mime = ReactionTypes.MimeFor(path) ?? (isVideo ? "video/mp4" : "image/png"),
            PendingSource = path,
            XPct = MediaGeometry.DefaultXPct,
            YPct = MediaGeometry.DefaultYPct,
            WPct = MediaGeometry.DefaultWPct,
            HPct = MediaGeometry.DefaultHPct
        };
        // The box matches the media's real aspect, as large as the current
        // max (first medium: full-screen, extras: half).
        var aspect = MediaAspect.TryGet(path, isVideo);
        double pctAspect = aspect is > 0 ? MediaGeometry.PctAspectForMedia(aspect.Value) : MediaGeometry.CurrentPctAspect(item);
        var max = first ? (double)MediaGeometry.MaxSizePct : 50.0;
        var (w, h) = MediaGeometry.FitBox(pctAspect, max, max);
        item.WPct = w;
        item.HPct = h;
        item.TransparencyPct = Math.Clamp(_draft.Def.TransparencyPct, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
        if (isVideo)
        {
            item.Muted = false;
            item.VolumePct = ReactionTypes.DefaultVideoVolumePct;
        }
        MediaGeometry.Normalize(item);
        _items.Add(item);
        _selectedIndex = _items.Count - 1;
        RefreshMediaList();
        _stage.InvalidateMedia();
        UpdateSelectedUi();
    }

    private void RemoveSelectedMedia()
    {
        if (_selectedIndex < 0 || _selectedIndex >= _items.Count) return;
        _items.RemoveAt(_selectedIndex);
        if (_items.Count == 0) _selectedIndex = -1;
        else if (_selectedIndex >= _items.Count) _selectedIndex = _items.Count - 1;
        RefreshMediaList();
        _stage.InvalidateMedia();
        UpdateSelectedUi();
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
        UpdateAudioUi();
    }

    private void RemoveAudio()
    {
        _pickedAudio = null;
        _audioRemoved = true;
        UpdateAudioUi();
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
        if (_items.Count == 0) return null;
        var items = new List<PreviewMediaItem>();
        foreach (var it in _items)
        {
            var src = ResolveMediaSource(it);
            items.Add(new PreviewMediaItem
            {
                Path = src is not null && File.Exists(src) ? Path.GetFullPath(src) : "",
                IsVideo = ReactionTypes.IsVideoMedia(it),
                XPct = it.XPct,
                YPct = it.YPct,
                WPct = it.WPct,
                HPct = it.HPct,
                Muted = it.Muted ?? false,
                VolumePct = Math.Clamp(it.VolumePct ?? ReactionTypes.DefaultVideoVolumePct,
                    ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct),
                TransparencyPct = Math.Clamp(it.TransparencyPct ?? _draft.Def.TransparencyPct,
                    ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct)
            });
        }
        return new PreviewSpec
        {
            Label = _txtName.Text.Trim(),
            Items = items,
            AudioPath = EffectiveAudioPath,
            VisualDurationMs = (int)Math.Round(_numVisualDuration.Value * 1000m),
            AudioDurationMs = (int)Math.Round(_numAudioDuration.Value * 1000m),
            TransparencyPct = Math.Clamp(_draft.Def.TransparencyPct, ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct),
            Mp3VolumePct = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct),
            OverlayPath = ResolvePreviewOverlayPath(),
            OverlaySizePct = _overlay?.SizePct ?? 100,
            OverlayOpacityPct = _overlay?.OpacityPct ?? 100
        };
    }

    private void Preview()
    {
        if (_items.Count == 0)
        {
            Warn("Adicione uma imagem, um GIF ou um vídeo antes de pré-visualizar.");
            return;
        }
        foreach (var it in _items)
        {
            var src = ResolveMediaSource(it);
            if (string.IsNullOrWhiteSpace(src) || !File.Exists(src))
            {
                Warn("O arquivo de mídia não existe mais:\n" + (src ?? it.Path) + "\nEscolha outro antes de pré-visualizar.");
                return;
            }
            if (!ReactionTypes.IsImageFile(src) && !ReactionTypes.IsVideoFile(src))
            {
                Warn("A mídia precisa ser uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).");
                return;
            }
        }
        var spec = BuildPreviewSpec();
        if (spec is null) return;
        try
        {
            ReactionPreview.Open(spec, null, DeviceDpi / 96.0);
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

    // ------------------------------------------------------------------ save
    private void OnOk()
    {
        var label = _txtName.Text.Trim();
        if (label.Length == 0) { Warn("Informe um nome para a reação."); _txtName.Focus(); return; }
        var visualDurationMs = (int)Math.Round(_numVisualDuration.Value * 1000m);
        if (visualDurationMs <= 0) { Warn("Informe uma duração de imagem/vídeo maior que zero."); return; }
        var audioDurationMs = (int)Math.Round(_numAudioDuration.Value * 1000m);
        if (audioDurationMs <= 0) { Warn("Informe uma duração de áudio maior que zero."); return; }

        if (_items.Count == 0)
        {
            Warn("Adicione pelo menos uma imagem, um GIF ou um vídeo.");
            return;
        }
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var src = ResolveMediaSource(item);
            if (string.IsNullOrWhiteSpace(src) || !File.Exists(src))
            {
                Warn($"O arquivo de mídia {i + 1} não existe mais:\n" + (src ?? item.Path) + "\nEscolha outro.");
                return;
            }
            if (!ReactionTypes.IsImageFile(src) && !ReactionTypes.IsVideoFile(src))
            {
                Warn($"A mídia {i + 1} precisa ser uma imagem (png, jpg, jpeg, gif, webp ou bmp) ou um vídeo (mp4, webm, mov ou m4v).");
                return;
            }
            if (!string.IsNullOrWhiteSpace(item.PendingSource) && !CheckSize(item.PendingSource!)) return;
            MediaGeometry.Normalize(item);
            // Per-media transparency: explicit value or inherit the reaction's.
            item.TransparencyPct = Math.Clamp(item.TransparencyPct ?? _draft.Def.TransparencyPct,
                ReactionTypes.MinTransparencyPct, ReactionTypes.MaxTransparencyPct);
            if (ReactionTypes.IsVideoMedia(item))
            {
                item.Muted ??= false;
                item.VolumePct = Math.Clamp(item.VolumePct ?? ReactionTypes.DefaultVideoVolumePct,
                    ReactionTypes.MinVideoVolumePct, ReactionTypes.MaxVideoVolumePct);
            }
            else
            {
                item.Muted = null;
                item.VolumePct = null;
            }
        }

        var effectiveAudio = EffectiveAudioPath;
        if (effectiveAudio is not null)
        {
            if (!File.Exists(effectiveAudio)) { Warn("O arquivo MP3 não existe mais:\n" + effectiveAudio + "\nEscolha outro."); return; }
            if (!ReactionTypes.IsMp3File(effectiveAudio)) { Warn("O áudio precisa ser um arquivo .mp3."); return; }
            if (_pickedAudio is not null && !CheckSize(_pickedAudio)) return;
        }

        var result = Drafts.Clone(_draft);
        result.IsNew = _isNew;
        if (_isNew)
        {
            result.Def.Id = _idFactory(label);
        }
        var id = result.Def.Id;
        result.Def.Label = label;
        result.Def.VisualDurationMs = visualDurationMs;
        result.Def.AudioDurationMs = audioDurationMs;
        result.Def.Mp3VolumePct = Math.Clamp(_mp3VolumePct, ReactionTypes.MinMp3VolumePct, ReactionTypes.MaxMp3VolumePct);
        result.Def.SizePct = null;
        result.Def.VideoMuted = null;
        result.Def.DurationMs = null;
        result.Def.ImageFadeMs = null;
        result.Def.Image = null;
        result.Def.Video = null;
        result.Def.Audio = null;
        result.NewAudioSource = null;

        // Clone the edited media items (pending sources are preserved so the
        // MainForm can copy them on save).
        var media = _items.Select(m => m.Clone()).ToList();
        var usedPaths = new HashSet<string>(
            media.Where(m => string.IsNullOrWhiteSpace(m.PendingSource) && !string.IsNullOrWhiteSpace(m.Path)).Select(m => m.Path),
            StringComparer.OrdinalIgnoreCase);
        var next = 1;
        foreach (var item in media)
        {
            if (string.IsNullOrWhiteSpace(item.PendingSource)) continue;
            var ext = Path.GetExtension(item.PendingSource!).ToLowerInvariant();
            var isVideo = ReactionTypes.IsVideoFile(item.PendingSource!);
            string rel;
            do
            {
                rel = $"assets/reactions/{id}-media{next}{ext}";
                next++;
            } while (!usedPaths.Add(rel));
            item.Path = rel;
            item.Mime = ReactionTypes.MimeFor(item.PendingSource!) ?? (isVideo ? "video/mp4" : "image/png");
        }
        // Ensure every saved media item has a unique path (legacy/manual drafts).
        if (media.Any(m => string.IsNullOrWhiteSpace(m.Path)))
        {
            Warn("Uma das mídias está sem arquivo. Remova-a e adicione novamente.");
            return;
        }
        result.Def.Media = media;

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

        ResultDraft = result;
        DialogResult = DialogResult.OK;
        Close();
    }
}
