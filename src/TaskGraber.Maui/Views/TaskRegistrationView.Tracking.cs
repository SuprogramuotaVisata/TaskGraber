using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Application.Services;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Darbo eigos sekimas užduoties formoje: failų TFS būsena, kontrolinis sąrašas (darbai / testai),
/// sesijų žurnalas, Claude konteksto kopijavimas ir Task_&lt;Nr&gt; aplankas.
/// Pakeitimai sekimo dalyje išsaugomi iš karto (jei užduotis jau įrašyta), kad statusas niekada nepasimestų.
/// </summary>
public sealed partial class TaskRegistrationView
{
    private const int JournalPreviewCount = 5;

    // ───────────────────────────── Sekcija ─────────────────────────────

    private CollapsibleSectionCard BuildChecklistAndJournalSection()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        // Kontrolinis sąrašas
        _workItemEntry = SvUiFactory.CreateSingleLineEntry(loc["PhWorkItem"], minWidth: 180);
        _workItemEntry.Completed += async (_, _) => await AddWorkItemAsync();
        _workKindPill = new SegmentedPillSlider(new[] { loc["WorkKind_Todo"], loc["WorkKind_Test"] }, initialIndex: 1);
        var addItemBtn = SvUiFactory.CreateActionButton("+", minWidth: 36);
        addItemBtn.Padding = new Thickness(0);
        addItemBtn.WidthRequest = 36;
        ToolTipProperties.SetText(addItemBtn, loc["WorkKind_Test"] + " / " + loc["WorkKind_Todo"]);
        addItemBtn.Clicked += async (_, _) => await AddWorkItemAsync();

        var addItemRow = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        addItemRow.Add(_workKindPill, 0, 0);
        addItemRow.Add(SvUiFactory.WrapFieldBorder(_workItemEntry), 1, 0);
        addItemRow.Add(addItemBtn, 2, 0);

        _workItemsHost = new VerticalStackLayout { Spacing = 3 };

        var checklistColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                SvUiFactory.CreateFieldLabel(loc["LblChecklist"]),
                addItemRow,
                _workItemsHost
            }
        };

        // Sesijų žurnalas
        _journalEditor = SvUiFactory.CreateMultilineEditor(loc["PhJournal"], height: 64);
        _journalKindPicker = SvUiFactory.CreateSingleLinePicker(
            new[] { loc["Journal_Note"], loc["Journal_Solved"], loc["Journal_TestResult"], loc["Journal_Decision"] },
            selectedIndex: 0,
            minWidth: 150);

        var addJournalBtn = SvUiFactory.CreateActionButton(loc["BtnAddJournal"]);
        addJournalBtn.Clicked += async (_, _) => await AddJournalEntryAsync(_journalEditor.Text);
        var pasteJournalBtn = SvUiFactory.CreateActionButton(loc["BtnPasteJournal"]);
        pasteJournalBtn.Clicked += async (_, _) => await PasteJournalFromClipboardAsync();

        var journalActions = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        journalActions.Add(SvUiFactory.WrapFieldBorder(_journalKindPicker), 0, 0);
        journalActions.Add(pasteJournalBtn, 2, 0);
        journalActions.Add(addJournalBtn, 3, 0);

        _journalHost = new VerticalStackLayout { Spacing = 5 };

        var journalColumn = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                SvUiFactory.CreateFieldLabel(loc["LblJournal"]),
                SvUiFactory.WrapFieldBorder(_journalEditor),
                journalActions,
                _journalHost
            }
        };

        var columns = new Grid
        {
            ColumnSpacing = 14,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) }
            }
        };
        columns.Add(checklistColumn, 0, 0);
        columns.Add(journalColumn, 1, 0);

        var section = new CollapsibleSectionCard("SecChecklistJournal", columns, initiallyExpanded: true);
        section.ScaleStepChanged += step =>
        {
            _journalEditor.HeightRequest = step == 2 ? 160 : 64;
            _showAllJournal = step == 2;
            RenderChecklistAndJournal();
        };
        return section;
    }

    // ───────────────────────────── Atvaizdavimas ─────────────────────────────

    private void RenderChecklistAndJournal()
    {
        if (_workItemsHost is null || _journalHost is null) return;

        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        var report = _currentTask.GetCompletionReport();

        // Kontrolinis sąrašas: atviri viršuje, atlikti apačioje
        _workItemsHost.Children.Clear();
        if (_currentTask.WorkItems.Count == 0)
        {
            _workItemsHost.Children.Add(MutedLabel(loc["MsgNoWorkItems"]));
        }
        foreach (var item in _currentTask.WorkItems.OrderBy(w => w.IsDone).ThenBy(w => w.CreatedAtUtc))
        {
            _workItemsHost.Children.Add(BuildWorkItemRow(item));
        }

        // Žurnalas: naujausi viršuje
        _journalHost.Children.Clear();
        var entries = _currentTask.Journal.OrderByDescending(j => j.CreatedAtUtc).ToList();
        if (entries.Count == 0)
        {
            _journalHost.Children.Add(MutedLabel(loc["MsgNoJournal"]));
        }
        foreach (var entry in _showAllJournal ? entries : entries.Take(JournalPreviewCount))
        {
            _journalHost.Children.Add(BuildJournalRow(entry));
        }
        if (entries.Count > JournalPreviewCount)
        {
            var toggle = new Button
            {
                Text = _showAllJournal ? loc["LblShowLessJournal"] : string.Format(loc["LblShowAllJournal"], entries.Count),
                FontSize = 11.5,
                BackgroundColor = Colors.Transparent,
                TextColor = t.AccentCyan,
                BorderWidth = 0,
                Padding = new Thickness(2, 0),
                HeightRequest = 26,
                HorizontalOptions = LayoutOptions.Start
            };
            toggle.Clicked += (_, _) =>
            {
                _showAllJournal = !_showAllJournal;
                RenderChecklistAndJournal();
            };
            _journalHost.Children.Add(toggle);
        }

        int open = report.OpenTodos + report.OpenTests;
        _checklistSection.SetBadge(report.TotalItems == 0 ? null : $"{report.DoneItems}/{report.TotalItems}");
        if (report.TotalItems > 0)
        {
            _checklistSection.SetProgressSegments((report.DoneItems, t.AccentEmerald), (open, t.AccentAmber));
        }
        else
        {
            _checklistSection.SetProgressRatio(null);
        }

        var latest = entries.FirstOrDefault()?.Headline;
        var peek = string.Format(loc["LblReadiness"], open, report.FilesPendingTfs);
        _checklistSection.SetPeekText(string.IsNullOrWhiteSpace(latest) ? peek : $"{peek} • {latest}");

        UpdateReadinessIndicators();
    }

    private View BuildWorkItemRow(TaskWorkItem item)
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        var check = new CheckBox { IsChecked = item.IsDone, Color = t.AccentCyan, VerticalOptions = LayoutOptions.Center };
        check.CheckedChanged += async (_, e) =>
        {
            if (item.IsDone == e.Value) return;
            item.SetDone(e.Value);
            if (e.Value)
            {
                var prefix = item.Kind == TaskWorkItemKind.Test ? loc["WorkKind_Test"] : loc["WorkKind_Todo"];
                _currentTask.Journal.Add(new TaskJournalEntry
                {
                    Kind = item.Kind == TaskWorkItemKind.Test ? TaskJournalKind.TestResult : TaskJournalKind.Solved,
                    Text = $"✓ {prefix}: {item.Text}"
                });
            }
            RenderChecklistAndJournal();
            await PersistTrackingChangeAsync();
        };

        var kindChip = new Border
        {
            BackgroundColor = Colors.Transparent,
            Stroke = item.Kind == TaskWorkItemKind.Test ? t.AccentViolet : t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 4 },
            Padding = new Thickness(5, 0),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label
            {
                Text = item.Kind == TaskWorkItemKind.Test ? loc["WorkKind_Test"] : loc["WorkKind_Todo"],
                FontSize = 10,
                TextColor = item.Kind == TaskWorkItemKind.Test ? t.AccentViolet : t.TextMuted
            }
        };

        var text = new Label
        {
            Text = item.Text,
            FontSize = 12.5,
            TextColor = item.IsDone ? t.TextMuted : t.TextPrimary,
            TextDecorations = item.IsDone ? TextDecorations.Strikethrough : TextDecorations.None,
            VerticalTextAlignment = TextAlignment.Center,
            LineBreakMode = LineBreakMode.WordWrap
        };

        var rm = SmallIconButton("✕", danger: true);
        rm.Clicked += async (_, _) =>
        {
            _currentTask.WorkItems.Remove(item);
            RenderChecklistAndJournal();
            await PersistTrackingChangeAsync();
        };

        var row = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        row.Add(check, 0, 0);
        row.Add(kindChip, 1, 0);
        row.Add(text, 2, 0);
        row.Add(rm, 3, 0);
        return row;
    }

    private View BuildJournalRow(TaskJournalEntry entry)
    {
        var t = ThemeManager.Instance;
        var accent = JournalAccent(entry.Kind);

        var header = new Label
        {
            Text = $"{entry.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} • {LocalizeJournalKind(entry.Kind)}",
            FontSize = 10.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = accent,
            VerticalTextAlignment = TextAlignment.Center
        };

        var copy = SmallIconButton(SvIcons.Copy);
        ToolTipProperties.SetText(copy, LocalizationManager.Instance.IsEn ? "Copy" : "Kopijuoti");
        copy.Clicked += async (_, _) => await Clipboard.Default.SetTextAsync(entry.Text);

        var rm = SmallIconButton("✕", danger: true);
        rm.Clicked += async (_, _) =>
        {
            _currentTask.Journal.Remove(entry);
            RenderChecklistAndJournal();
            await PersistTrackingChangeAsync();
        };

        var headerRow = new Grid
        {
            ColumnSpacing = 4,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        headerRow.Add(header, 0, 0);
        headerRow.Add(copy, 1, 0);
        headerRow.Add(rm, 2, 0);

        return new Border
        {
            BackgroundColor = t.ElevatedSurface,
            Stroke = t.SubtleBorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = new Thickness(9, 4, 6, 6),
            Content = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions = { new ColumnDefinition { Width = 3 }, new ColumnDefinition { Width = GridLength.Star } },
                Children =
                {
                    new BoxView { Color = accent, CornerRadius = 1.5, WidthRequest = 3 },
                    new VerticalStackLayout
                    {
                        Spacing = 1,
                        Children =
                        {
                            headerRow,
                            new Label
                            {
                                Text = entry.Text.Trim(),
                                FontSize = 12,
                                TextColor = t.TextSecondary,
                                MaxLines = _showAllJournal ? 40 : 4,
                                LineBreakMode = LineBreakMode.TailTruncation
                            }
                        }
                    }
                }
            }
        }.Also(b => Grid.SetColumn((BindableObject)((Grid)b.Content!).Children[1], 1));
    }

    /// <summary>Viršutinės juostos indikatorius „N atviri • M laukia TFS“ ir TFS eilutė failų sekcijoje.</summary>
    private void UpdateReadinessIndicators()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        var report = _currentTask.GetCompletionReport();

        if (_readinessLabel is not null)
        {
            bool hasAnything = report.TotalItems > 0 || _currentTask.ModifiedFiles.Count > 0;
            _readinessLabel.IsVisible = hasAnything;
            if (report.IsReadyToResolve)
            {
                _readinessLabel.Text = loc["LblReadyToClose"];
                _readinessLabel.TextColor = t.AccentEmerald;
            }
            else
            {
                _readinessLabel.Text = string.Format(loc["LblReadiness"], report.OpenTodos + report.OpenTests, report.FilesPendingTfs);
                _readinessLabel.TextColor = t.AccentAmber;
            }
        }

        if (_tfsSummaryLabel is not null)
        {
            _tfsSummaryLabel.Text = string.Format(loc["LblTfsSummary"], report.FilesModified, report.FilesReadyForCheckIn, report.FilesCheckedIn);
            _tfsSummaryLabel.TextColor = report.FilesPendingTfs == 0 && report.FilesCheckedIn > 0 ? t.AccentEmerald : t.TextSecondary;
        }
    }

    // ───────────────────────────── TFS ─────────────────────────────

    private View BuildTfsChip(TaskModifiedFileEntry mf)
    {
        var t = ThemeManager.Instance;
        var color = TfsAccent(mf.TfsStatus);
        // Trumpas tekstas, kad tilptų ir plytelėse; pilnas pavadinimas — paaiškinime
        var text = mf.TfsStatus switch
        {
            TfsCheckInStatus.CheckedIn when !string.IsNullOrEmpty(mf.TfsChangeset) => $"✓ C{mf.TfsChangeset}",
            TfsCheckInStatus.ReadyForCheckIn => LocalizationManager.Instance["Tfs_ReadyShort"],
            _ => LocalizeTfs(mf.TfsStatus)
        };

        var chip = new Button
        {
            Text = text,
            FontSize = 10.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = color,
            BackgroundColor = color.WithAlpha(t.IsLight ? 0.08f : 0.14f),
            BorderColor = color.WithAlpha(0.6f),
            BorderWidth = 1,
            CornerRadius = 10,
            Padding = new Thickness(8, 0),
            HeightRequest = 22,
            MinimumHeightRequest = 0,
            MinimumWidthRequest = 0,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Start
        };
        var tip = LocalizeTfs(mf.TfsStatus) + (string.IsNullOrEmpty(mf.TfsChangeset) ? string.Empty : $" C{mf.TfsChangeset}");
        ToolTipProperties.SetText(chip, $"TFS: {tip}");
        chip.Clicked += async (_, _) => await ShowTfsStatusMenuAsync(mf);
        return chip;
    }

    private async Task ShowTfsStatusMenuAsync(TaskModifiedFileEntry mf)
    {
        var page = Window?.Page;
        if (page is null) return;
        var loc = LocalizationManager.Instance;

        var options = new[] { TfsCheckInStatus.Modified, TfsCheckInStatus.ReadyForCheckIn, TfsCheckInStatus.CheckedIn, TfsCheckInStatus.Excluded };
        var labels = options.Select(LocalizeTfs).ToArray();
        var choice = await page.DisplayActionSheetAsync(string.Format(loc["ActionTfsStatusTitle"], mf.FileName), loc["BtnCancel"], null, labels);
        var idx = Array.IndexOf(labels, choice);
        if (idx < 0) return;

        var status = options[idx];
        if (status == TfsCheckInStatus.CheckedIn)
        {
            var cs = await page.DisplayPromptAsync(
                loc["PromptChangesetTitle"],
                string.Format(loc["PromptChangesetMsg"], 1, mf.FileName),
                accept: "OK",
                cancel: loc["BtnCancel"],
                placeholder: "C12345",
                initialValue: mf.TfsChangeset);
            if (cs is null) return;
            _currentTask.MarkCheckedIn(new[] { mf }, cs);
        }
        else
        {
            mf.SetTfsStatus(status);
        }

        RenderModifiedFilesList();
        RenderChecklistAndJournal();
        await PersistTrackingChangeAsync();
    }

    private async Task CopyTfsListAsync()
    {
        var page = Window?.Page;
        if (page is null) return;
        var loc = LocalizationManager.Instance;
        SyncFormToModel();

        var files = _currentTask.GetFilesForNextCheckIn();
        if (files.Count == 0)
        {
            SetStatus(loc["MsgNoFilesPendingTfs"]);
            return;
        }

        var choice = await page.DisplayActionSheetAsync(SvIcons.SplitWithClipboard(loc["BtnCopyTfsList"]).Text, loc["BtnCancel"], null,
            loc["TfsCopyPaths"], loc["TfsCopyCommand"]);
        string? text = choice == loc["TfsCopyPaths"]
            ? TaskHandoffService.BuildTfsCheckInList(_currentTask, files)
            : choice == loc["TfsCopyCommand"]
                ? TaskHandoffService.BuildTfCheckinCommand(_currentTask, files)
                : null;
        if (text is null) return;

        await Clipboard.Default.SetTextAsync(text);
        SetStatus(string.Format(loc["MsgTfsListCopied"], files.Count));
    }

    private async Task MarkPendingFilesCheckedInAsync()
    {
        var page = Window?.Page;
        if (page is null) return;
        var loc = LocalizationManager.Instance;

        var files = _currentTask.GetFilesForNextCheckIn();
        if (files.Count == 0)
        {
            SetStatus(loc["MsgNoFilesPendingTfs"]);
            return;
        }

        var names = string.Join("\n", files.Take(12).Select(f => "• " + f.FileName)) + (files.Count > 12 ? "\n…" : string.Empty);
        var cs = await page.DisplayPromptAsync(
            loc["PromptChangesetTitle"],
            string.Format(loc["PromptChangesetMsg"], files.Count, names),
            accept: "OK",
            cancel: loc["BtnCancel"],
            placeholder: "C12345");
        if (cs is null) return;

        int marked = _currentTask.MarkCheckedIn(files, cs);
        RenderModifiedFilesList();
        RenderChecklistAndJournal();
        await PersistTrackingChangeAsync();
        SetStatus(string.Format(loc["MsgFilesCheckedIn"], marked));
    }

    // ───────────────────────────── Kontrolinis sąrašas / žurnalas ─────────────────────────────

    private async Task AddWorkItemAsync()
    {
        var text = (_workItemEntry.Text ?? string.Empty).Trim();
        if (text.Length == 0) return;

        _currentTask.WorkItems.Add(new TaskWorkItem
        {
            Text = text,
            Kind = _workKindPill.SelectedIndex == 1 ? TaskWorkItemKind.Test : TaskWorkItemKind.Todo
        });
        _workItemEntry.Text = string.Empty;
        RenderChecklistAndJournal();
        await PersistTrackingChangeAsync();
        _workItemEntry.Focus();
    }

    private async Task AddJournalEntryAsync(string? rawText)
    {
        var text = (rawText ?? string.Empty).Trim();
        if (text.Length == 0) return;

        _currentTask.Journal.Add(new TaskJournalEntry
        {
            Kind = (TaskJournalKind)Math.Max(0, _journalKindPicker.SelectedIndex),
            Text = text
        });
        _journalEditor.Text = string.Empty;
        RenderChecklistAndJournal();
        await PersistTrackingChangeAsync();
    }

    /// <summary>Claude atsakymo ar santraukos įklijavimas kaip žurnalo įrašas (Ctrl+C Claude lange → šis mygtukas).</summary>
    private async Task PasteJournalFromClipboardAsync()
    {
        var text = Clipboard.Default.HasText ? await Clipboard.Default.GetTextAsync() : null;
        if (string.IsNullOrWhiteSpace(text))
        {
            SetStatus(LocalizationManager.Instance["MsgClipboardNoText"], isError: true);
            return;
        }
        await AddJournalEntryAsync(text);
    }

    // ───────────────────────────── Claude ir aplankas ─────────────────────────────

    private async Task CopyClaudeContextAsync()
    {
        SyncFormToModel();
        var context = TaskHandoffService.BuildClaudeContext(_currentTask, LocalizationManager.Instance.IsEn);
        await Clipboard.Default.SetTextAsync(context);
        SetStatus(LocalizationManager.Instance["MsgClaudeContextCopied"]);
    }

    private async Task OpenTaskFolderAsync()
    {
        try
        {
            SyncFormToModel();
            if (string.IsNullOrWhiteSpace(_currentTask.TaskNumber)) return;

            var settings = await _settingsRepo.LoadAsync();
            var folder = TaskHandoffService.EnsureTaskFolder(_currentTask, settings);
            if (!string.Equals(_currentTask.TaskFolderPath, folder, StringComparison.OrdinalIgnoreCase))
            {
                _currentTask.TaskFolderPath = folder;
                await PersistTrackingChangeAsync();
            }

            WindowsPlatformService.OpenFileOrUrlWithDefaultApp(folder);
            SetStatus(string.Format(LocalizationManager.Instance["MsgTaskFolderReady"], folder));
        }
        catch (Exception ex)
        {
            SetStatus($"⚠ {ex.Message}", isError: true);
        }
    }

    /// <summary>Įspėja, jei žymima „Išspręsta“, bet liko atvirų darbų / testų ar neįkeltų failų.</summary>
    private async Task<bool> ConfirmResolveAsync()
    {
        var report = _currentTask.GetCompletionReport();
        if (report.IsReadyToResolve) return true;

        var page = Window?.Page;
        if (page is null) return true;
        var loc = LocalizationManager.Instance;

        var reasons = new List<string>();
        if (report.OpenTodos > 0) reasons.Add(string.Format(loc["GateOpenTodos"], report.OpenTodos));
        if (report.OpenTests > 0) reasons.Add(string.Format(loc["GateOpenTests"], report.OpenTests));
        if (report.FilesPendingTfs > 0) reasons.Add(string.Format(loc["GateFilesPending"], report.FilesPendingTfs));

        return await page.DisplayAlertAsync(
            loc["MsgResolveGateTitle"],
            string.Format(loc["MsgResolveGateBody"], string.Join("\n", reasons)),
            loc["BtnMarkAnyway"],
            loc["BtnCancel"]);
    }

    /// <summary>Sekimo pakeitimai išsaugomi iš karto, jei užduotis jau yra DB.</summary>
    private async Task PersistTrackingChangeAsync()
    {
        if (_currentTask.Id > 0)
        {
            await SaveCurrentTaskAsync();
        }
        else
        {
            RefreshAllPeeksAndProgress();
        }
    }

    // ───────────────────────────── Pagalbiniai ─────────────────────────────

    private static Label MutedLabel(string text) => new()
    {
        Text = text,
        FontSize = 11.5,
        TextColor = ThemeManager.Instance.TextMuted,
        Margin = new Thickness(2, 2)
    };

    private static Button SmallIconButton(string text, bool danger = false)
    {
        var btn = SvUiFactory.CreateActionButton(text, danger: danger, minWidth: 26);
        btn.HeightRequest = 24;
        btn.WidthRequest = 26;
        btn.Padding = new Thickness(0);
        btn.FontSize = 11;
        btn.BorderWidth = 0;
        btn.BackgroundColor = Colors.Transparent;
        return btn;
    }

    private static string LocalizeTfs(TfsCheckInStatus s) => s switch
    {
        TfsCheckInStatus.ReadyForCheckIn => LocalizationManager.Instance["Tfs_Ready"],
        TfsCheckInStatus.CheckedIn => LocalizationManager.Instance["Tfs_CheckedIn"],
        TfsCheckInStatus.Excluded => LocalizationManager.Instance["Tfs_Excluded"],
        _ => LocalizationManager.Instance["Tfs_Modified"]
    };

    internal static Color TfsAccent(TfsCheckInStatus s)
    {
        var t = ThemeManager.Instance;
        return s switch
        {
            TfsCheckInStatus.ReadyForCheckIn => t.AccentCyan,
            TfsCheckInStatus.CheckedIn => t.AccentEmerald,
            TfsCheckInStatus.Excluded => t.TextMuted,
            _ => t.AccentAmber
        };
    }

    private static string LocalizeJournalKind(TaskJournalKind k) => k switch
    {
        TaskJournalKind.Solved => LocalizationManager.Instance["Journal_Solved"],
        TaskJournalKind.TestResult => LocalizationManager.Instance["Journal_TestResult"],
        TaskJournalKind.Decision => LocalizationManager.Instance["Journal_Decision"],
        _ => LocalizationManager.Instance["Journal_Note"]
    };

    private static Color JournalAccent(TaskJournalKind k)
    {
        var t = ThemeManager.Instance;
        return k switch
        {
            TaskJournalKind.Solved => t.AccentEmerald,
            TaskJournalKind.TestResult => t.AccentViolet,
            TaskJournalKind.Decision => t.AccentAmber,
            _ => t.AccentCyan
        };
    }
}

internal static class ViewExtensions
{
    public static T Also<T>(this T obj, Action<T> action)
    {
        action(obj);
        return obj;
    }
}
