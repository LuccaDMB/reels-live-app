using System.Globalization;

namespace ReactionManager;

public sealed class MainForm : Form
{
    private string _repoRoot;
    private List<ReactionDraft> _drafts = new();
    private HashSet<string> _knownAssets = new(StringComparer.OrdinalIgnoreCase);
    private OverlayConfig? _overlay;
    private string? _newOverlaySource;
    private SpecialMediaDraft _special = new();
    private bool _busy;
    private bool _updatingOverlayUi;

    private readonly Label _lblRepo = new();
    private readonly Button _btnChooseRepo = new();
    private readonly Label _lblSpecialSummary = new();
    private readonly Button _btnEditSpecial = new();
    private readonly ListView _list = new();
    private readonly Button _btnAdd = new();
    private readonly Button _btnEdit = new();
    private readonly Button _btnRemove = new();
    private readonly Button _btnMoveFirst = new();
    private readonly Button _btnMoveUp = new();
    private readonly Button _btnMoveDown = new();
    private readonly Button _btnMoveLast = new();
    private readonly PictureBox _picOverlay = new();
    private readonly Label _lblOverlayFile = new();
    private readonly Button _btnPickOverlay = new();
    private readonly Button _btnRemoveOverlay = new();
    private readonly ComboBox _cboOverlaySize = new();
    private readonly NumericUpDown _numOverlayTransparency = new();
    private readonly TextBox _txtLog = new();
    private readonly Button _btnSave = new();
    private readonly Button _btnReload = new();

    public MainForm(string repoRoot)
    {
        _repoRoot = repoRoot;
        BuildUi();
        LoadFromDisk();
        AppendLog("Pronto. Projeto: " + _repoRoot);
    }

    // Layout values below are logical pixels at 96 DPI; WinForms scales them to
    // the current monitor DPI (e.g. 175% on 4K screens) via AutoScaleMode.Dpi.
    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        ApplyWindowMetrics();
    }

    private void ApplyWindowMetrics()
    {
        var scale = DeviceDpi / 96f;
        MinimumSize = new Size((int)Math.Round(860 * scale), (int)Math.Round(580 * scale));
        ApplyListColumnWidths(scale);

        // Never open larger than the working area: if the screen is too small,
        // shrink to fit and let AutoScroll expose the rest.
        var wa = Screen.FromControl(this).WorkingArea;
        var targetW = Math.Min(Width, wa.Width);
        var targetH = Math.Min(Height, wa.Height);
        if (targetW < Width || targetH < Height)
            Size = new Size(Math.Max(MinimumSize.Width, targetW), Math.Max(MinimumSize.Height, targetH));
        Location = new Point(
            wa.Left + Math.Max(0, (wa.Width - Width) / 2),
            wa.Top + Math.Max(0, (wa.Height - Height) / 2));
    }

    private void ApplyListColumnWidths(float scale)
    {
        if (_list.Columns.Count != 7) return;
        int S(int logical) => (int)Math.Round(logical * scale);
        _list.Columns[0].Width = S(36);
        _list.Columns[1].Width = S(244);
        _list.Columns[2].Width = S(146);
        _list.Columns[3].Width = S(70);
        _list.Columns[4].Width = S(122);
        _list.Columns[5].Width = S(90);
        _list.Columns[6].Width = S(110);
    }

    // ------------------------------------------------------------------ UI
    private void BuildUi()
    {
        Text = "Gerenciador de Reações — Reels Live";
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1080, 912);
        MinimumSize = new Size(860, 640);
        FormBorderStyle = FormBorderStyle.Sizable;
        MaximizeBox = true;
        AutoScroll = true;
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Color.FromArgb(245, 246, 249);

        var title = new Label
        {
            Text = "Gerenciador de Reações — Reels Live",
            Location = new Point(18, 10),
            Size = new Size(900, 36),
            Font = new Font("Segoe UI", 15f, FontStyle.Bold),
            ForeColor = Color.FromArgb(20, 24, 31)
        };
        Controls.Add(title);

        var subtitle = new Label
        {
            Text = "Adicione, edite ou remova reações e escolha o overlay global. Ao salvar, o app atualiza a extensão do host, " +
                   "o espectador web e faz commit + push no Git.",
            Location = new Point(20, 48),
            Size = new Size(1040, 24),
            ForeColor = Color.FromArgb(88, 94, 106)
        };
        Controls.Add(subtitle);

        _lblRepo.Location = new Point(20, 78);
        _lblRepo.Size = new Size(850, 26);
        _lblRepo.AutoEllipsis = true;
        _lblRepo.TextAlign = ContentAlignment.MiddleLeft;
        _lblRepo.ForeColor = Color.FromArgb(50, 56, 68);
        Controls.Add(_lblRepo);

        _btnChooseRepo.Text = "Alterar pasta…";
        _btnChooseRepo.Location = new Point(896, 74);
        _btnChooseRepo.Size = new Size(168, 32);
        _btnChooseRepo.UseVisualStyleBackColor = true;
        _btnChooseRepo.Click += (_, _) => ChooseRepoFolder();
        Controls.Add(_btnChooseRepo);

        // Reactions
        var grpReactions = new GroupBox
        {
            Text = "Reações (aparecem no overlay do host quando acionadas pelo host ou por espectadores)",
            Location = new Point(16, 110),
            Size = new Size(1048, 290),
            BackColor = Color.White
        };
        Controls.Add(grpReactions);

        _list.Location = new Point(14, 28);
        _list.Size = new Size(850, 246);
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.MultiSelect = false;
        _list.GridLines = true;
        _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        _list.Columns.Add("#", 36);
        _list.Columns.Add("Reação", 244);
        _list.Columns.Add("Mídias", 146);
        _list.Columns.Add("Qtd", 70);
        _list.Columns.Add("Dur. imagem/vídeo", 122);
        _list.Columns.Add("Dur. áudio", 90);
        _list.Columns.Add("Transparência", 110);
        _list.SelectedIndexChanged += (_, _) => UpdateReactionButtons();
        _list.DoubleClick += (_, _) => EditSelected();
        grpReactions.Controls.Add(_list);

        void AddActionButton(Button b, string text, int y, int height = 34)
        {
            b.Text = text;
            b.Location = new Point(880, y);
            b.Size = new Size(152, height);
            b.UseVisualStyleBackColor = true;
            grpReactions.Controls.Add(b);
        }
        AddActionButton(_btnAdd, "Adicionar reação…", 22);
        AddActionButton(_btnEdit, "Editar…", 62);
        AddActionButton(_btnRemove, "Remover", 102);
        _btnAdd.Click += (_, _) => AddReaction();
        _btnEdit.Click += (_, _) => EditSelected();
        _btnRemove.Click += (_, _) => RemoveSelected();

        var lblOrder = new Label
        {
            Text = "Ordem:",
            Location = new Point(880, 145),
            Size = new Size(152, 20),
            ForeColor = Color.FromArgb(50, 56, 68),
            TextAlign = ContentAlignment.MiddleLeft
        };
        grpReactions.Controls.Add(lblOrder);

        void AddOrderButton(Button b, string text, int x, int y, int width, string tip)
        {
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(width, 31);
            b.UseVisualStyleBackColor = true;
            b.AccessibleDescription = tip;
            grpReactions.Controls.Add(b);
        }
        AddOrderButton(_btnMoveFirst, "Primeiro", 880, 168, 74, "Mover a reação selecionada para a posição 1");
        AddOrderButton(_btnMoveLast, "Último", 958, 168, 74, "Mover a reação selecionada para a última posição");
        AddOrderButton(_btnMoveUp, "▲ Subir", 880, 203, 74, "Mover a reação selecionada uma posição para cima");
        AddOrderButton(_btnMoveDown, "▼ Descer", 958, 203, 74, "Mover a reação selecionada uma posição para baixo");
        _btnMoveFirst.Click += (_, _) => MoveSelectedFirst();
        _btnMoveLast.Click += (_, _) => MoveSelectedLast();
        _btnMoveUp.Click += (_, _) => MoveSelectedUp();
        _btnMoveDown.Click += (_, _) => MoveSelectedDown();

        var reactionHint = new Label
        {
            Text = "O número é a ordem nos menus.",
            Location = new Point(880, 238),
            Size = new Size(152, 36),
            ForeColor = Color.FromArgb(100, 106, 118)
        };
        grpReactions.Controls.Add(reactionHint);

        // Global overlay
        var grpOverlay = new GroupBox
        {
            Text = "Overlay global (aparece por cima de qualquer reação, do PRO MAX e do GUSTAVO)",
            Location = new Point(16, 408),
            Size = new Size(1048, 208),
            BackColor = Color.White
        };
        Controls.Add(grpOverlay);

        _picOverlay.Location = new Point(16, 26);
        _picOverlay.Size = new Size(232, 136);
        _picOverlay.BorderStyle = BorderStyle.FixedSingle;
        _picOverlay.SizeMode = PictureBoxSizeMode.Zoom;
        _picOverlay.BackColor = Color.FromArgb(24, 26, 32);
        grpOverlay.Controls.Add(_picOverlay);

        _lblOverlayFile.Location = new Point(272, 26);
        _lblOverlayFile.Size = new Size(360, 24);
        _lblOverlayFile.AutoEllipsis = true;
        _lblOverlayFile.TextAlign = ContentAlignment.MiddleLeft;
        _lblOverlayFile.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _lblOverlayFile.ForeColor = Color.FromArgb(36, 42, 54);
        grpOverlay.Controls.Add(_lblOverlayFile);

        var overlayHint = new Label
        {
            Text = "PNG, JPG, GIF ou WEBP exibido sobre as reações, o PRO MAX e o GUSTAVO enquanto estiverem na tela (some junto).",
            Location = new Point(272, 52),
            Size = new Size(360, 48),
            ForeColor = Color.FromArgb(100, 106, 118)
        };
        grpOverlay.Controls.Add(overlayHint);

        _btnPickOverlay.Text = "Escolher imagem…";
        _btnPickOverlay.Location = new Point(272, 106);
        _btnPickOverlay.Size = new Size(168, 34);
        _btnPickOverlay.UseVisualStyleBackColor = true;
        _btnPickOverlay.Click += (_, _) => PickOverlay();
        grpOverlay.Controls.Add(_btnPickOverlay);

        _btnRemoveOverlay.Text = "Remover overlay";
        _btnRemoveOverlay.Location = new Point(448, 106);
        _btnRemoveOverlay.Size = new Size(168, 34);
        _btnRemoveOverlay.UseVisualStyleBackColor = true;
        _btnRemoveOverlay.Click += (_, _) => RemoveOverlay();
        grpOverlay.Controls.Add(_btnRemoveOverlay);

        var lblSize = new Label { Text = "Tamanho do overlay:", Location = new Point(636, 26), Size = new Size(148, 24), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(50, 56, 68) };
        grpOverlay.Controls.Add(lblSize);
        _cboOverlaySize.Location = new Point(636, 52);
        _cboOverlaySize.Size = new Size(136, 28);
        _cboOverlaySize.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var s in SizeChoice.ForOverlay) _cboOverlaySize.Items.Add(s);
        _cboOverlaySize.SelectedIndexChanged += (_, _) =>
        {
            if (_updatingOverlayUi || _overlay is null) return;
            if (_cboOverlaySize.SelectedItem is SizeChoice sc) _overlay.SizePct = sc.Pct;
        };
        grpOverlay.Controls.Add(_cboOverlaySize);

        var lblOverlayTransparency = new Label { Text = "Transparência (%):", Location = new Point(800, 26), Size = new Size(232, 24), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(50, 56, 68) };
        grpOverlay.Controls.Add(lblOverlayTransparency);
        _numOverlayTransparency.Location = new Point(800, 52);
        _numOverlayTransparency.Size = new Size(96, 28);
        _numOverlayTransparency.Minimum = 0;
        _numOverlayTransparency.Maximum = 90;
        _numOverlayTransparency.Increment = 5;
        _numOverlayTransparency.Value = 0;
        _numOverlayTransparency.ValueChanged += (_, _) =>
        {
            if (_updatingOverlayUi || _overlay is null) return;
            _overlay.OpacityPct = 100 - (int)_numOverlayTransparency.Value;
        };
        grpOverlay.Controls.Add(_numOverlayTransparency);
        var lblPct = new Label { Text = "%", Location = new Point(904, 56), Size = new Size(24, 24), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.FromArgb(50, 56, 68) };
        grpOverlay.Controls.Add(lblPct);

        var overlayHint2 = new Label
        {
            Text = "Tamanho 100% cobre a tela inteira (igual às reações em 100%).\r\nTransparência 0% = imagem sólida; 90% = quase invisível.",
            Location = new Point(636, 98),
            Size = new Size(396, 64),
            ForeColor = Color.FromArgb(100, 106, 118)
        };
        grpOverlay.Controls.Add(overlayHint2);

        // PRO MAX + GUSTAVO media and volumes
        var grpSpecial = new GroupBox
        {
            Text = "PRO MAX e GUSTAVO (mídias e volumes — animações, tempos e cooldowns não mudam)",
            Location = new Point(16, 624),
            Size = new Size(1048, 132),
            BackColor = Color.White
        };
        Controls.Add(grpSpecial);

        _lblSpecialSummary.Location = new Point(14, 28);
        _lblSpecialSummary.Size = new Size(856, 90);
        _lblSpecialSummary.Font = new Font("Segoe UI", 9f);
        _lblSpecialSummary.ForeColor = Color.FromArgb(50, 56, 68);
        _lblSpecialSummary.AutoEllipsis = true;
        grpSpecial.Controls.Add(_lblSpecialSummary);

        _btnEditSpecial.Text = "Editar PRO MAX / GUSTAVO…";
        _btnEditSpecial.Location = new Point(880, 36);
        _btnEditSpecial.Size = new Size(152, 60);
        _btnEditSpecial.UseVisualStyleBackColor = true;
        _btnEditSpecial.Click += (_, _) => EditSpecial();
        grpSpecial.Controls.Add(_btnEditSpecial);

        // Log + actions
        var lblLog = new Label { Text = "Registro:", Location = new Point(20, 768), Size = new Size(200, 22), ForeColor = Color.FromArgb(50, 56, 68) };
        Controls.Add(lblLog);

        _txtLog.Location = new Point(16, 792);
        _txtLog.Size = new Size(860, 100);
        _txtLog.Multiline = true;
        _txtLog.ReadOnly = true;
        _txtLog.ScrollBars = ScrollBars.Vertical;
        _txtLog.BackColor = Color.White;
        _txtLog.Font = new Font("Consolas", 9f);
        Controls.Add(_txtLog);

        _btnSave.Text = "Salvar e publicar no Git";
        _btnSave.Location = new Point(892, 792);
        _btnSave.Size = new Size(172, 52);
        _btnSave.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        _btnSave.BackColor = Color.FromArgb(22, 163, 74);
        _btnSave.ForeColor = Color.White;
        _btnSave.FlatStyle = FlatStyle.Flat;
        _btnSave.FlatAppearance.BorderSize = 0;
        _btnSave.FlatAppearance.MouseOverBackColor = Color.FromArgb(21, 128, 61);
        _btnSave.UseVisualStyleBackColor = false;
        _btnSave.Click += async (_, _) => await SaveAndPublishAsync();
        Controls.Add(_btnSave);

        _btnReload.Text = "Recarregar do disco";
        _btnReload.Location = new Point(892, 852);
        _btnReload.Size = new Size(172, 40);
        _btnReload.UseVisualStyleBackColor = true;
        _btnReload.Click += (_, _) => ReloadFromDiskClicked();
        Controls.Add(_btnReload);

        // Must be assigned after all controls exist: this is what makes WinForms
        // scale the whole 96-DPI logical layout (and ClientSize) to the real DPI.
        AutoScaleDimensions = new SizeF(96F, 96F);
    }

    // ------------------------------------------------------------- data load
    private void LoadFromDisk()
    {
        var cfg = ConfigStore.Load(_repoRoot);
        _drafts = cfg.Reactions.Select(r => new ReactionDraft { Def = r.Clone(), IsNew = false }).ToList();
        _knownAssets = PublishService.CollectReferencedAssetPaths(_repoRoot, cfg);
        _overlay = cfg.Overlay?.Clone();
        _newOverlaySource = null;
        _special = new SpecialMediaDraft
        {
            ProMax = cfg.ProMax?.Clone() ?? new ProMaxConfig(),
            Gustavo = cfg.Gustavo?.Clone() ?? new GustavoConfig()
        };
        _lblRepo.Text = "Projeto: " + _repoRoot;
        RefreshList();
        RefreshOverlayUi();
        RefreshSpecialUi();
    }

    // ------------------------------------------------------- PRO MAX / GUSTAVO
    private static string SpecialFileLabel(string key, MediaRef media, SpecialMediaDraft special)
    {
        var pending = special.PendingSources.TryGetValue(key, out var src) && !string.IsNullOrWhiteSpace(src);
        var effective = pending ? src : media.Path;
        var name = string.IsNullOrWhiteSpace(effective) ? "(sem arquivo)" : Path.GetFileName(effective);
        return name + (pending ? " (novo)" : "");
    }

    private void RefreshSpecialUi()
    {
        var pm = _special.ProMax;
        var gu = _special.Gustavo;
        _lblSpecialSummary.Text =
            "PRO MAX: Cartão 1 (alarme) = " + SpecialFileLabel(SpecialMediaDraft.ProMaxAlarmKey, pm.Alarm, _special) +
            " · Cartão 2 (alerta) = " + SpecialFileLabel(SpecialMediaDraft.ProMaxAlertKey, pm.Alert, _special) +
            " · Arte = " + SpecialFileLabel(SpecialMediaDraft.ProMaxArtKey, pm.Art, _special) +
            " · Volume do alarme = " + pm.VolumePct + "%\r\n" +
            "GUSTAVO: Cartão 1 = " + SpecialFileLabel(SpecialMediaDraft.GustavoVid1Key, gu.Vid1, _special) +
            " · Cartão 2 = " + SpecialFileLabel(SpecialMediaDraft.GustavoVid2Key, gu.Vid2, _special) +
            " · Arte = " + SpecialFileLabel(SpecialMediaDraft.GustavoArtKey, gu.Art, _special) +
            " · Volume do som = " + gu.VolumePct + "%\r\n" +
            "Aceita GIF, imagem (PNG/JPG/WEBP/BMP) ou vídeo (MP4/WEBM/MOV/M4V) em cada posição; as animações e os cooldowns continuam iguais.";
        UpdateSpecialEnabled();
    }

    private void UpdateSpecialEnabled()
    {
        _btnEditSpecial.Enabled = !_busy;
    }

    private void EditSpecial()
    {
        if (_busy) return;
        using var dlg = new SpecialMediaDialog(_special, _repoRoot);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultDraft is null) return;
        _special = dlg.ResultDraft;
        RefreshSpecialUi();
        AppendLog("Mídias/volumes de PRO MAX e GUSTAVO alterados (pendente de salvar).");
    }

    private void RefreshList(int? selectIndex = null)
    {
        var keep = selectIndex ?? (_list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1);
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            for (var i = 0; i < _drafts.Count; i++)
            {
                var d = _drafts[i].Def;
                var item = new ListViewItem(new[]
                {
                    (i + 1).ToString(CultureInfo.InvariantCulture),
                    d.Label,
                    ReactionTypes.MediaSummary(d),
                    d.Media.Count + (d.Audio is not null ? " + MP3" : ""),
                    ReactionTypes.FormatDuration(d.VisualDurationMs),
                    ReactionTypes.FormatDuration(d.AudioDurationMs),
                    ReactionTypes.TransparencySummary(d)
                })
                { Tag = _drafts[i] };
                _list.Items.Add(item);
            }
        }
        finally
        {
            _list.EndUpdate();
        }

        if (_drafts.Count > 0)
        {
            if (keep < 0) keep = 0;
            if (keep >= _drafts.Count) keep = _drafts.Count - 1;
            _list.Items[keep].Selected = true;
            _list.Items[keep].Focused = true;
            _list.EnsureVisible(keep);
        }
        UpdateReactionButtons();
    }

    private void UpdateReactionButtons()
    {
        var idx = _list.SelectedIndices.Count > 0 ? _list.SelectedIndices[0] : -1;
        var hasSel = idx >= 0 && idx < _drafts.Count;
        _btnAdd.Enabled = !_busy;
        _btnEdit.Enabled = !_busy && hasSel;
        _btnRemove.Enabled = !_busy && hasSel;
        _btnMoveFirst.Enabled = !_busy && hasSel && idx > 0;
        _btnMoveUp.Enabled = !_busy && hasSel && idx > 0;
        _btnMoveDown.Enabled = !_busy && hasSel && idx < _drafts.Count - 1;
        _btnMoveLast.Enabled = !_busy && hasSel && idx < _drafts.Count - 1;
    }

    private void MoveSelectedTo(int targetIndex)
    {
        if (_busy || _list.SelectedIndices.Count == 0 || _drafts.Count == 0) return;
        var index = _list.SelectedIndices[0];
        if (index < 0 || index >= _drafts.Count) return;
        targetIndex = Math.Clamp(targetIndex, 0, _drafts.Count - 1);
        if (targetIndex == index) return;
        var draft = _drafts[index];
        _drafts.RemoveAt(index);
        _drafts.Insert(targetIndex, draft);
        RefreshList(targetIndex);
        AppendLog($"Reação movida para a posição {targetIndex + 1}: {draft.Def.Label}");
    }

    private void MoveSelectedFirst() => MoveSelectedTo(0);

    private void MoveSelectedUp()
    {
        if (_list.SelectedIndices.Count > 0) MoveSelectedTo(_list.SelectedIndices[0] - 1);
    }

    private void MoveSelectedDown()
    {
        if (_list.SelectedIndices.Count > 0) MoveSelectedTo(_list.SelectedIndices[0] + 1);
    }

    private void MoveSelectedLast() => MoveSelectedTo(_drafts.Count - 1);

    private void UpdateOverlayEnabled()
    {
        var hasOverlay = _overlay is not null;
        _cboOverlaySize.Enabled = !_busy && hasOverlay;
        _numOverlayTransparency.Enabled = !_busy && hasOverlay;
        _btnRemoveOverlay.Enabled = !_busy && hasOverlay;
        _btnPickOverlay.Enabled = !_busy;
    }

    private void RefreshOverlayUi()
    {
        _updatingOverlayUi = true;
        try
        {
            if (_overlay is not null)
            {
                var ov = _overlay;
                var idx = Array.FindIndex(SizeChoice.ForOverlay, s => s.Pct == ov.SizePct);
                _cboOverlaySize.SelectedIndex = idx >= 0 ? idx : 0;
                _numOverlayTransparency.Value = Math.Clamp(100 - ov.OpacityPct, (int)_numOverlayTransparency.Minimum, (int)_numOverlayTransparency.Maximum);

                string? srcPath = _newOverlaySource;
                if (string.IsNullOrEmpty(srcPath))
                {
                    try { srcPath = ConfigStore.ResolveExtensionPath(_repoRoot, ov.Image.Path); }
                    catch { srcPath = null; }
                }
                var name = string.IsNullOrEmpty(srcPath) ? ov.Image.Path : Path.GetFileName(srcPath);
                _lblOverlayFile.Text = (_newOverlaySource is not null ? "Novo overlay: " + name + " (pendente)" : "Overlay atual: " + name);

                var img = ImagePreview.TryLoad(srcPath);
                var old = _picOverlay.Image;
                _picOverlay.Image = img;
                old?.Dispose();
            }
            else
            {
                _cboOverlaySize.SelectedIndex = 0;
                _numOverlayTransparency.Value = 0;
                _lblOverlayFile.Text = "Nenhum overlay configurado.";
                var old = _picOverlay.Image;
                _picOverlay.Image = null;
                old?.Dispose();
            }
        }
        finally
        {
            _updatingOverlayUi = false;
        }
        UpdateOverlayEnabled();
    }

    // ------------------------------------------------------------- reactions
    private void AddReaction()
    {
        if (_busy) return;
        var used = new HashSet<string>(_drafts.Select(d => d.Def.Id), StringComparer.Ordinal);
        var draft = new ReactionDraft
        {
            IsNew = true,
            Def = new ReactionDef
            {
                Label = "",
                VisualDurationMs = ReactionTypes.DefaultVisualDurationMs,
                AudioDurationMs = ReactionTypes.DefaultAudioDurationMs,
                TransparencyPct = ReactionTypes.DefaultTransparencyPct
            }
        };
        using var dlg = new ReactionEditDialog(draft, isNew: true, _repoRoot, label => Slug.Unique(Slug.FromLabel(label), used), _overlay, _newOverlaySource);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultDraft is null) return;
        _drafts.Add(dlg.ResultDraft);
        RefreshList();
        var last = _list.Items.Count - 1;
        if (last >= 0)
        {
            _list.Items[last].Selected = true;
            _list.Items[last].Focused = true;
            _list.EnsureVisible(last);
        }
        AppendLog($"Reação adicionada (pendente de salvar): {dlg.ResultDraft.Def.Label} [{dlg.ResultDraft.Def.Id}]");
    }

    private void EditSelected()
    {
        if (_busy || _list.SelectedItems.Count == 0) return;
        var draft = _list.SelectedItems[0].Tag as ReactionDraft;
        if (draft is null) return;
        var index = _drafts.IndexOf(draft);
        if (index < 0) return;
        using var dlg = new ReactionEditDialog(draft, isNew: false, _repoRoot, _ => draft.Def.Id, _overlay, _newOverlaySource);
        if (dlg.ShowDialog(this) != DialogResult.OK || dlg.ResultDraft is null) return;
        _drafts[index] = dlg.ResultDraft;
        RefreshList();
        if (index < _list.Items.Count)
        {
            _list.Items[index].Selected = true;
            _list.Items[index].Focused = true;
            _list.EnsureVisible(index);
        }
        AppendLog($"Reação editada (pendente de salvar): {dlg.ResultDraft.Def.Label} [{dlg.ResultDraft.Def.Id}]");
    }

    private void RemoveSelected()
    {
        if (_busy || _list.SelectedItems.Count == 0) return;
        var draft = _list.SelectedItems[0].Tag as ReactionDraft;
        if (draft is null) return;
        var index = _drafts.IndexOf(draft);
        if (index < 0) return;
        var answer = MessageBox.Show(this,
            $"Remover a reação \"{draft.Def.Label}\"?\n\nOs arquivos de mídia usados só por ela serão apagados ao salvar.",
            "Remover reação", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes) return;
        _drafts.RemoveAt(index);
        RefreshList();
        if (_drafts.Count > 0)
        {
            var next = Math.Min(index, _drafts.Count - 1);
            _list.Items[next].Selected = true;
            _list.Items[next].Focused = true;
            _list.EnsureVisible(next);
        }
        AppendLog($"Reação removida (pendente de salvar): {draft.Def.Label} [{draft.Def.Id}]");
    }

    // --------------------------------------------------------------- overlay
    private void PickOverlay()
    {
        if (_busy) return;
        using var dlg = new OpenFileDialog
        {
            Title = "Escolher imagem do overlay",
            Filter = "Imagens (*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp)|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var path = dlg.FileName;
        if (!ReactionTypes.IsImageFile(path))
        {
            MessageBox.Show(this, "Escolha um arquivo de imagem (png, jpg, jpeg, gif, webp ou bmp).", "Arquivo inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!CheckFileSize(path)) return;

        var prevSize = _overlay?.SizePct ?? 100;
        var prevOpacity = _overlay?.OpacityPct ?? 100;
        var ext = Path.GetExtension(path).ToLowerInvariant();
        _overlay = new OverlayConfig
        {
            Image = new MediaRef { Path = "assets/reactions/_overlay" + ext, Mime = ReactionTypes.MimeFor(path) ?? "image/png" },
            SizePct = prevSize,
            OpacityPct = prevOpacity
        };
        _newOverlaySource = path;
        RefreshOverlayUi();
        AppendLog("Overlay escolhido (pendente de salvar): " + Path.GetFileName(path));
    }

    private void RemoveOverlay()
    {
        if (_busy || _overlay is null) return;
        _overlay = null;
        _newOverlaySource = null;
        RefreshOverlayUi();
        AppendLog("Overlay removido (pendente de salvar).");
    }

    private bool CheckFileSize(string path)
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

    // ---------------------------------------------------------------- saving
    private void BuildFinalConfigAndCopies(out ReactionsConfig cfg, out List<PendingCopy> copies)
    {
        cfg = new ReactionsConfig
        {
            Version = 1,
            Overlay = _overlay?.Clone(),
            ProMax = _special.ProMax.Clone(),
            Gustavo = _special.Gustavo.Clone(),
            Reactions = _drafts.Select(d => d.Def.Clone()).ToList()
        };
        ConfigStore.Normalize(cfg);

        var pending = new List<PendingCopy>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < cfg.Reactions.Count; i++)
        {
            var def = cfg.Reactions[i];
            var draft = _drafts[i];
            if (string.IsNullOrWhiteSpace(def.Id) || !ids.Add(def.Id))
                throw new InvalidOperationException($"ID vazio ou duplicado na reação {i + 1}.");
            if (string.IsNullOrWhiteSpace(def.Label))
                throw new InvalidOperationException($"A reação {i + 1} está sem nome.");
            if (def.VisualDurationMs <= 0)
                throw new InvalidOperationException($"Duração imagem/vídeo inválida na reação \"{def.Label}\".");
            if (def.AudioDurationMs <= 0)
                throw new InvalidOperationException($"Duração áudio inválida na reação \"{def.Label}\".");

            void RequireMedia(MediaRef? media, string what)
            {
                if (media is null || string.IsNullOrWhiteSpace(media.Path))
                    throw new InvalidOperationException($"A reação \"{def.Label}\" precisa de {what}.");
                RequireReactionAssetPath(media.Path, $"reação \"{def.Label}\"");
            }
            if (def.Media.Count == 0)
                throw new InvalidOperationException($"A reação \"{def.Label}\" precisa de pelo menos uma imagem, GIF ou vídeo.");
            var seenMediaPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in def.Media)
            {
                if (m is null || string.IsNullOrWhiteSpace(m.Path))
                    throw new InvalidOperationException($"A reação \"{def.Label}\" tem uma mídia sem arquivo.");
                RequireReactionAssetPath(m.Path, $"reação \"{def.Label}\"");
                if (!seenMediaPaths.Add(m.Path))
                    throw new InvalidOperationException($"A reação \"{def.Label}\" referencia o mesmo arquivo de mídia mais de uma vez: {m.Path}");
            }
            // MP3 is optional for both images/GIFs and videos.
            if (def.Audio is not null) RequireMedia(def.Audio, "um áudio MP3");

            void AddPending(string? source, string? rel)
            {
                if (string.IsNullOrWhiteSpace(source)) return;
                if (string.IsNullOrWhiteSpace(rel))
                    throw new InvalidOperationException($"Mídia sem caminho de destino na reação \"{def.Label}\".");
                pending.Add(new PendingCopy(Path.GetFullPath(source), ConfigStore.ResolveExtensionPath(_repoRoot, rel)));
            }
            var draftMedia = draft.Def.Media ?? new List<MediaItem>();
            for (var mi = 0; mi < def.Media.Count && mi < draftMedia.Count; mi++)
                AddPending(draftMedia[mi]?.PendingSource, def.Media[mi].Path);
            AddPending(draft.NewAudioSource, def.Audio?.Path);
        }

        if (cfg.Overlay is not null)
        {
            if (cfg.Overlay.SizePct is not (25 or 50 or 75 or 100))
                throw new InvalidOperationException("Tamanho de overlay inválido (use 100%, 75%, 50% ou 25%).");
            if (cfg.Overlay.OpacityPct is < 1 or > 100)
                throw new InvalidOperationException("Opacidade de overlay inválida (use de 1 a 100%).");
            var rel = cfg.Overlay.Image?.Path;
            if (string.IsNullOrWhiteSpace(rel))
                throw new InvalidOperationException("Caminho de imagem do overlay inválido.");
            RequireReactionAssetPath(rel, "overlay");
            if (!string.IsNullOrWhiteSpace(_newOverlaySource))
                pending.Add(new PendingCopy(Path.GetFullPath(_newOverlaySource), ConfigStore.ResolveExtensionPath(_repoRoot, rel)));
        }

        // PRO MAX / GUSTAVO media slots + pending copies. Default paths live
        // outside assets/reactions/ (assets/gem-*.gif, assets/gustavo/*), so
        // those are allowed as-is; newly picked files always go to assets/reactions/.
        void AddSpecialSlot(string key, MediaRef? media, string context)
        {
            if (media is null || string.IsNullOrWhiteSpace(media.Path))
                throw new InvalidOperationException("Mídia ausente em " + context + ".");
            if (!ReactionTypes.IsImageFile(media.Path) && !ReactionTypes.IsVideoFile(media.Path))
                throw new InvalidOperationException($"Mídia inválida em {context}: {media.Path} (use imagem/GIF ou vídeo).");
            RequireSpecialAssetPath(media.Path, context);
            if (_special.PendingSources.TryGetValue(key, out var source) && !string.IsNullOrWhiteSpace(source))
            {
                if (!media.Path.StartsWith("assets/reactions/", StringComparison.Ordinal))
                    throw new InvalidOperationException($"Mídia nova em {context} precisa ficar em assets/reactions/: {media.Path}");
                pending.Add(new PendingCopy(Path.GetFullPath(source), ConfigStore.ResolveExtensionPath(_repoRoot, media.Path)));
            }
        }
        AddSpecialSlot(SpecialMediaDraft.ProMaxAlarmKey, cfg.ProMax?.Alarm, "PRO MAX (cartão 1 — alarme)");
        AddSpecialSlot(SpecialMediaDraft.ProMaxAlertKey, cfg.ProMax?.Alert, "PRO MAX (cartão 2 — alerta)");
        AddSpecialSlot(SpecialMediaDraft.ProMaxArtKey, cfg.ProMax?.Art, "PRO MAX (arte)");
        AddSpecialSlot(SpecialMediaDraft.GustavoVid1Key, cfg.Gustavo?.Vid1, "GUSTAVO (cartão 1)");
        AddSpecialSlot(SpecialMediaDraft.GustavoVid2Key, cfg.Gustavo?.Vid2, "GUSTAVO (cartão 2)");
        AddSpecialSlot(SpecialMediaDraft.GustavoArtKey, cfg.Gustavo?.Art, "GUSTAVO (arte)");

        PublishService.ValidatePendingCopies(pending);
        var pendingDest = new HashSet<string>(pending.Select(p => p.DestinationFullPath), StringComparer.OrdinalIgnoreCase);
        foreach (var full in PublishService.CollectReferencedAssetPaths(_repoRoot, cfg))
        {
            if (!pendingDest.Contains(full) && !File.Exists(full))
                throw new FileNotFoundException("Arquivo referenciado não encontrado: " + PublishService.ToRepoRelPath(_repoRoot, full));
        }
        copies = pending;
    }

    private void RequireReactionAssetPath(string extensionRelPath, string context)
    {
        var assetsDir = Path.GetFullPath(Path.Combine(ConfigStore.HostDir(_repoRoot), "assets", "reactions"))
                        + Path.DirectorySeparatorChar;
        string resolved;
        try { resolved = ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelPath); }
        catch { throw new InvalidOperationException($"Caminho de mídia inválido em {context}: {extensionRelPath}"); }
        if (!extensionRelPath.StartsWith("assets/reactions/", StringComparison.Ordinal) ||
            !resolved.StartsWith(assetsDir, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Caminho de mídia inesperado em {context}: {extensionRelPath}");
    }

    private void RequireSpecialAssetPath(string extensionRelPath, string context)
    {
        var assetsDir = Path.GetFullPath(Path.Combine(ConfigStore.HostDir(_repoRoot), "assets"))
                        + Path.DirectorySeparatorChar;
        string resolved;
        try { resolved = ConfigStore.ResolveExtensionPath(_repoRoot, extensionRelPath); }
        catch { throw new InvalidOperationException($"Caminho de mídia inválido em {context}: {extensionRelPath}"); }
        if (!extensionRelPath.StartsWith("assets/", StringComparison.Ordinal) ||
            !resolved.StartsWith(assetsDir, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Caminho de mídia inesperado em {context}: {extensionRelPath}");
    }

    private static string BuildCommitMessage(ReactionsConfig cfg)
    {
        var overlay = cfg.Overlay is not null ? " + overlay" : "";
        return $"Reações atualizadas pelo ReactionManager: {cfg.Reactions.Count} reação(ões){overlay}";
    }

    private async Task SaveAndPublishAsync()
    {
        if (_busy) return;
        ReactionsConfig cfg;
        List<PendingCopy> copies;
        string message;
        try
        {
            BuildFinalConfigAndCopies(out cfg, out copies);
            message = BuildCommitMessage(cfg);
        }
        catch (Exception ex)
        {
            AppendLog("ERRO de validação: " + ex.Message);
            MessageBox.Show(this, ex.Message, "Não foi possível salvar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        SetBusy(true);
        AppendLog("――――――――――――――――――――――――――――――――――――――――");
        AppendLog("Salvando configuração e arquivos...");

        FileSaveResult fileResult;
        try
        {
            fileResult = await Task.Run(() => PublishService.SaveFiles(_repoRoot, cfg, copies, _knownAssets, AppendLog));
        }
        catch (Exception ex)
        {
            SetBusy(false);
            AppendLog("ERRO ao salvar arquivos: " + ex.Message);
            MessageBox.Show(this, "Não foi possível salvar:\n\n" + ex.Message, "Erro ao salvar", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        // Files are written: pending sources are now copied into the repo.
        _knownAssets = fileResult.NewReferencedAssets;
        foreach (var d in _drafts)
        {
            foreach (var m in d.Def.Media) m.PendingSource = null;
            d.NewAudioSource = null;
        }
        _newOverlaySource = null;
        _special.PendingSources.Clear();
        RefreshList();
        RefreshOverlayUi();
        RefreshSpecialUi();
        AppendLog("Arquivos salvos no repositório.");

        GitResult git;
        try
        {
            git = await Task.Run(() => GitPublisher.Publish(_repoRoot, fileResult.RelPathsToPublish, message, AppendLog));
        }
        catch (Exception ex)
        {
            git = new GitResult(false, ex.Message);
        }

        SetBusy(false);
        if (git.Ok)
        {
            AppendLog("Concluído: " + git.Message);
            MessageBox.Show(this,
                "Reações salvas e publicadas no Git.\n\n" + git.Message +
                "\n\nRecarregue a extensão do host e a extensão do espectador em chrome://extensions para aplicar.",
                "Publicado", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        else
        {
            AppendLog("ERRO no Git: " + git.Message);
            MessageBox.Show(this,
                "Os arquivos foram salvos no repositório, mas houve um erro ao publicar no Git:\n\n" + git.Message +
                "\n\nVeja o registro na janela. Corrija o problema e clique em \"Salvar e publicar no Git\" novamente.",
                "Falha ao publicar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    // ----------------------------------------------------------- misc actions
    private void SetBusy(bool busy)
    {
        _busy = busy;
        _btnChooseRepo.Enabled = !busy;
        _btnReload.Enabled = !busy;
        _btnSave.Enabled = !busy;
        _btnSave.Text = busy ? "Publicando..." : "Salvar e publicar no Git";
        UpdateReactionButtons();
        UpdateOverlayEnabled();
        UpdateSpecialEnabled();
        UseWaitCursor = busy;
    }

    private void ReloadFromDiskClicked()
    {
        if (_busy) return;
        var answer = MessageBox.Show(this,
            "Descartar alterações não salvas e recarregar reactions.json do disco?",
            "Recarregar", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        try
        {
            LoadFromDisk();
            AppendLog("Configuração recarregada do disco.");
        }
        catch (Exception ex)
        {
            AppendLog("ERRO ao recarregar: " + ex.Message);
            MessageBox.Show(this, "Não foi possível recarregar:\n\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ChooseRepoFolder()
    {
        if (_busy) return;
        using var dlg = new FolderBrowserDialog
        {
            Description = "Selecione a pasta raiz do repositório Reels Live (a que contém extension-host e docs)",
            UseDescriptionForTitle = true,
            SelectedPath = _repoRoot
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var chosen = ConfigStore.FindRepoRoot(dlg.SelectedPath)
                     ?? (ConfigStore.IsRepoRoot(dlg.SelectedPath) ? Path.GetFullPath(dlg.SelectedPath) : null);
        if (chosen is null)
        {
            MessageBox.Show(this,
                "A pasta escolhida não parece ser o repositório Reels Live.\n\nSelecione a pasta que contém extension-host/reactions.json e docs/.",
                "Pasta inválida", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (string.Equals(chosen, _repoRoot, StringComparison.OrdinalIgnoreCase)) return;
        var answer = MessageBox.Show(this,
            "Alterar o projeto para:\n" + chosen + "\n\nAlterações não salvas serão descartadas.",
            "Alterar pasta do projeto", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        var old = _repoRoot;
        _repoRoot = chosen;
        try
        {
            LoadFromDisk();
            AppendLog("Projeto alterado para: " + _repoRoot);
        }
        catch (Exception ex)
        {
            _repoRoot = old;
            LoadFromDisk();
            AppendLog("ERRO ao abrir o projeto escolhido: " + ex.Message);
            MessageBox.Show(this, "Não foi possível abrir esse projeto:\n\n" + ex.Message, "Erro", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ------------------------------------------------------------------- log
    private void AppendLog(string message)
    {
        if (_txtLog.IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action<string>(AppendLog), message); } catch { }
            return;
        }
        _txtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        _txtLog.SelectionStart = _txtLog.TextLength;
        _txtLog.ScrollToCaret();
    }
}
