using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Glaustas DI Agento pokalbių langas, skiriantis ~85 % lango aukščio skrolinamam spalvomis atskirtam susirašinėjimui,
/// su integruotu progreso indikatoriumi ir įvesties aukščio slankikliu.
/// </summary>
public sealed class AiChatWindowPage : ContentPage
{
    private readonly TaskRecord _activeTask;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IAiChatRepository _chatRepo;
    private readonly IAiAgentClientService _aiClient;
    private readonly Action<string>? _onAppendToTaskFlow;

    private readonly ScrollView _chatScrollView;
    private readonly VerticalStackLayout _messagesStack;
    private readonly Editor _promptEditor;
    private readonly Switch _includeTaskContextSwitch;
    private readonly ProgressBar _thinkingProgressBar;
    private readonly Label _statusLabel;
    private readonly Label _providerBadgeLabel;
    private readonly Button _sendBtn;

    private List<AiChatMessageRecord> _messages = new();
    private bool _isSending;

    // Vykdomos užklausos būsena: „ruošia atsakymą“ burbulas su laikmačiu ir stabdymu
    private CancellationTokenSource? _sendCts;
    private IDispatcherTimer? _thinkingTimer;
    private DateTime _sendStartedUtc;
    private Border? _thinkingBubble;
    private Label? _thinkingLabel;
    private Label? _thinkingHintLabel;

    public AiChatWindowPage(
        TaskRecord activeTask,
        ISettingsRepository settingsRepo,
        IAiChatRepository chatRepo,
        IAiAgentClientService aiClient,
        Action<string>? onAppendToTaskFlow = null)
    {
        _activeTask = activeTask;
        _settingsRepo = settingsRepo;
        _chatRepo = chatRepo;
        _aiClient = aiClient;
        _onAppendToTaskFlow = onAppendToTaskFlow;

        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        Title = $"{loc["AiChatTitle"]} — #{_activeTask.TaskNumber}";
        BackgroundColor = t.PageBackground;

        _providerBadgeLabel = new Label
        {
            Text = "Claude",
            FontSize = 11,
            FontFamily = "Consolas",
            FontAttributes = FontAttributes.Bold,
            TextColor = t.ActiveTabText,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1
        };

        var clearBtn = SvUiFactory.CreateActionButton("🧹", minWidth: 36);
        clearBtn.Clicked += async (_, _) =>
        {
            if (_activeTask.Id > 0)
            {
                await _chatRepo.ClearMessagesForTaskAsync(_activeTask.Id);
            }
            _messages.Clear();
            RenderMessages();
        };

        var closeBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 36);
        closeBtn.Clicked += (_, _) =>
        {
            if (this.Window is not null && Microsoft.Maui.Controls.Application.Current?.Windows.Count > 1)
            {
                Microsoft.Maui.Controls.Application.Current.CloseWindow(this.Window);
            }
        };

        _thinkingProgressBar = new ProgressBar
        {
            IsVisible = false,
            HeightRequest = 3,
            ProgressColor = t.AccentViolet
        };

        var compactHeader = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(10, 5),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                        Children =
                        {
                            new HorizontalStackLayout
                            {
                                Spacing = 8,
                                VerticalOptions = LayoutOptions.Center,
                                Children =
                                {
                                    new Label { Text = $"🤖 {loc["AiChatTitle"]}", FontSize = 13.5, FontAttributes = FontAttributes.Bold, TextColor = t.TextPrimary, VerticalTextAlignment = TextAlignment.Center },
                                    SvUiFactory.CreateTagChip($"#{_activeTask.TaskNumber}"),
                                    new Border
                                    {
                                        BackgroundColor = t.ActiveTabBackground,
                                        Stroke = t.ActiveTabBorder,
                                        StrokeThickness = 1,
                                        StrokeShape = new RoundRectangle { CornerRadius = 5 },
                                        Padding = new Thickness(7, 2),
                                        Content = _providerBadgeLabel
                                    }
                                }
                            },
                            new HorizontalStackLayout { Spacing = 5, Children = { clearBtn, closeBtn } }
                        }
                    },
                    _thinkingProgressBar
                }
            }
        };
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)compactHeader.Content).Children[0]).Children[1], 1);

        _messagesStack = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(10)
        };

        _chatScrollView = new ScrollView
        {
            Orientation = ScrollOrientation.Vertical,
            Content = _messagesStack
        };

        var chatContainerBorder = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Content = _chatScrollView
        };

        _includeTaskContextSwitch = new Switch
        {
            IsToggled = true,
            OnColor = t.AccentCyan,
            VerticalOptions = LayoutOptions.Center
        };

        _statusLabel = new Label
        {
            Text = string.Empty,
            FontSize = 11,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _promptEditor = SvUiFactory.CreateMultilineEditor(loc["PhChatPrompt"], height: 64);

        // Kompaktiškas slankiklis užklausos įvesties aukščiui reguliuoti (64px <-> 150px)
        var promptSizeSlider = new DensityModeSwitch(
            maxStep: 1,
            initialStep: 0,
            labelResolver: step => step == 0 ? loc["ScaleNormal"] : loc["ScaleExpanded"]);
        promptSizeSlider.StepChanged += step => _promptEditor.HeightRequest = step == 1 ? 150 : 64;

        _sendBtn = SvUiFactory.CreateActionButton(loc["BtnSendPrompt"], primary: true, minWidth: 110);
        _sendBtn.Clicked += async (_, _) =>
        {
            if (_isSending)
            {
                _sendCts?.Cancel();
                return;
            }
            await SendPromptAsync();
        };

        var inputCard = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(10, 7),
            Content = new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Auto },
                            new ColumnDefinition { Width = GridLength.Auto },
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        ColumnSpacing = 6,
                        Children =
                        {
                            _includeTaskContextSwitch,
                            new Label { Text = loc["LblIncludeTaskCtx"], TextColor = t.TextSecondary, FontSize = 11.5, VerticalTextAlignment = TextAlignment.Center },
                            _statusLabel,
                            promptSizeSlider
                        }
                    },
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        ColumnSpacing = 8,
                        Children =
                        {
                            SvUiFactory.WrapFieldBorder(_promptEditor),
                            _sendBtn
                        }
                    }
                }
            }
        };
        var topInputMeta = (Grid)((VerticalStackLayout)inputCard.Content).Children[0];
        Grid.SetColumn((BindableObject)topInputMeta.Children[1], 1);
        Grid.SetColumn((BindableObject)topInputMeta.Children[2], 2);
        Grid.SetColumn((BindableObject)topInputMeta.Children[3], 3);
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)inputCard.Content).Children[1]).Children[1], 1);

        var rootGrid = new Grid
        {
            Padding = new Thickness(10),
            RowSpacing = 8,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        rootGrid.Add(compactHeader, 0, 0);
        rootGrid.Add(chatContainerBorder, 0, 1);
        rootGrid.Add(inputCard, 0, 2);

        Content = rootGrid;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        var settings = await _settingsRepo.LoadAsync();
        var msPart = !string.IsNullOrWhiteSpace(settings.MicrosoftAccountEmail)
            ? $" • {settings.MicrosoftAccountEmail}"
            : string.Empty;
        _providerBadgeLabel.Text = $"{settings.ActiveAiProvider}{msPart}";

        if (_activeTask.Id > 0)
        {
            _messages = (await _chatRepo.GetMessagesForTaskAsync(_activeTask.Id)).ToList();
        }
        RenderMessages();
    }

    protected override void OnDisappearing()
    {
        // Uždarius langą vykdoma užklausa (ir Claude CLI procesas) nutraukiama
        _sendCts?.Cancel();
        base.OnDisappearing();
    }

    private void RenderMessages()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        _messagesStack.Children.Clear();

        if (_messages.Count == 0)
        {
            _messagesStack.Children.Add(new Label
            {
                Text = loc["MsgChatEmpty"],
                TextColor = t.TextMuted,
                FontSize = 12.5,
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(20, 40)
            });
            return;
        }

        foreach (var msg in _messages)
        {
            bool isUser = msg.IsUser;
            var bubbleBg = isUser ? t.UserBubbleBackground : t.AgentBubbleBackground;
            var bubbleBorder = isUser ? t.UserBubbleBorder : t.AgentBubbleBorder;
            var bubbleText = isUser ? t.UserBubbleText : t.AgentBubbleText;

            var capturedText = msg.Content;
            var copyBtn = SvUiFactory.CreateActionButton("📋", minWidth: 32);
            copyBtn.HeightRequest = 24;
            copyBtn.Padding = new Thickness(4, 0);
            copyBtn.Clicked += async (_, _) => await Clipboard.Default.SetTextAsync(capturedText);

            var headerActions = new HorizontalStackLayout { Spacing = 4, Children = { copyBtn } };
            if (!isUser && _onAppendToTaskFlow is not null)
            {
                var appendBtn = SvUiFactory.CreateActionButton(loc["BtnAppendToFlow"], minWidth: 120);
                appendBtn.HeightRequest = 24;
                appendBtn.FontSize = 10.5;
                appendBtn.Padding = new Thickness(6, 0);
                appendBtn.Clicked += (_, _) =>
                {
                    _onAppendToTaskFlow.Invoke(capturedText);
                    _statusLabel.Text = "✓";
                };
                headerActions.Children.Add(appendBtn);
            }

            var topBubbleRow = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                ColumnSpacing = 8,
                Children =
                {
                    new Label
                    {
                        Text = isUser
                            ? $"{loc["RoleUserBadge"]} • {msg.CreatedAtUtc.ToLocalTime():HH:mm:ss}"
                            : $"{loc["RoleAgentBadge"]} ({msg.ProviderName}) • {msg.CreatedAtUtc.ToLocalTime():HH:mm:ss}",
                        FontSize = 10.5,
                        FontFamily = "Consolas",
                        FontAttributes = FontAttributes.Bold,
                        TextColor = isUser ? t.AccentCyan : t.AccentViolet,
                        VerticalTextAlignment = TextAlignment.Center,
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    },
                    headerActions
                }
            };
            Grid.SetColumn((BindableObject)topBubbleRow.Children[1], 1);

            var bubble = new Border
            {
                BackgroundColor = bubbleBg,
                Stroke = bubbleBorder,
                StrokeThickness = 1.2,
                StrokeShape = new RoundRectangle
                {
                    CornerRadius = isUser ? new CornerRadius(11, 11, 11, 3) : new CornerRadius(11, 11, 3, 11)
                },
                Padding = new Thickness(11, 8),
                MaximumWidthRequest = 760,
                HorizontalOptions = isUser ? LayoutOptions.End : LayoutOptions.Start,
                Margin = isUser ? new Thickness(50, 0, 0, 0) : new Thickness(0, 0, 50, 0),
                Content = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        topBubbleRow,
                        new Label
                        {
                            Text = msg.Content,
                            FontSize = 13,
                            TextColor = bubbleText,
                            LineBreakMode = LineBreakMode.WordWrap
                        }
                    }
                }
            };

            _messagesStack.Children.Add(bubble);
        }

        if (_isSending && _thinkingBubble is not null)
        {
            _messagesStack.Children.Add(_thinkingBubble);
        }

        Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(70), async () =>
        {
            await _chatScrollView.ScrollToAsync(0, double.MaxValue, animated: true);
        });
    }

    /// <summary>
    /// Prieš siunčiant užduoties turinį išoriniam DI tiekėjui reikalingas aktyvus naudotojo sutikimas
    /// (vietiniam Ollama — nereikia). Sutikimas išsaugomas su data ir keičiamas Nustatymuose.
    /// </summary>
    private async Task<bool> EnsureAiDataConsentAsync()
    {
        var settings = await _settingsRepo.LoadAsync();
        if (!settings.RequiresAiDataConsent()) return true;

        var loc = LocalizationManager.Instance;
        var message = string.Format(
            loc["MsgAiConsentRequired"],
            settings.ActiveAiProvider,
            TaskGraber.Domain.Legal.LegalTerms.GetAiDataConsentText(loc.IsEn));
        bool agreed = await DisplayAlertAsync(loc["MsgAiConsentRequiredTitle"], message, loc["BtnIAgree"], loc["BtnCancel"]);
        if (!agreed) return false;

        settings.SetAiDataSharingConsent(true);
        await _settingsRepo.SaveAsync(settings);
        return true;
    }

    private async Task SendPromptAsync()
    {
        if (_isSending) return;
        var prompt = (_promptEditor.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(prompt)) return;

        if (!await EnsureAiDataConsentAsync()) return;

        var loc = LocalizationManager.Instance;
        using var cts = new CancellationTokenSource();
        _sendCts = cts;
        _isSending = true;
        _promptEditor.IsEnabled = false;
        BeginThinkingIndicator();

        try
        {
            var settings = await _settingsRepo.LoadAsync();
            var userMsg = new AiChatMessageRecord
            {
                TaskId = _activeTask.Id,
                TaskNumber = _activeTask.TaskNumber,
                Role = "user",
                ProviderName = "User",
                Content = prompt,
                CreatedAtUtc = DateTime.UtcNow
            };

            if (_activeTask.Id > 0)
            {
                userMsg = await _chatRepo.AppendMessageAsync(userMsg);
            }
            _messages.Add(userMsg);
            _promptEditor.Text = string.Empty;
            RenderMessages();

            var historyBeforeLast = _messages.Take(_messages.Count - 1).ToList();
            var (ok, reply, providerUsed, modelUsed) = await _aiClient.SendChatMessageAsync(
                settings,
                _includeTaskContextSwitch.IsToggled ? _activeTask : null,
                historyBeforeLast,
                prompt,
                cts.Token);

            var elapsed = FormatElapsed(DateTime.UtcNow - _sendStartedUtc);
            if (cts.IsCancellationRequested)
            {
                _statusLabel.Text = loc["MsgAiCancelled"];
                return;
            }

            var agentMsg = new AiChatMessageRecord
            {
                TaskId = _activeTask.Id,
                TaskNumber = _activeTask.TaskNumber,
                Role = "assistant",
                ProviderName = providerUsed,
                ModelName = modelUsed,
                Content = reply,
                CreatedAtUtc = DateTime.UtcNow
            };

            if (_activeTask.Id > 0)
            {
                agentMsg = await _chatRepo.AppendMessageAsync(agentMsg);
            }
            _messages.Add(agentMsg);

            _statusLabel.Text = ok
                ? string.Format(loc["MsgAiReplyIn"], providerUsed, elapsed)
                : string.Format(loc["MsgAiFailedIn"], elapsed);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            _statusLabel.Text = loc["MsgAiCancelled"];
        }
        finally
        {
            _sendCts = null;
            _isSending = false;
            EndThinkingIndicator();
            _promptEditor.IsEnabled = true;
            RenderMessages();
        }
    }

    /// <summary>
    /// Rodo, kad užklausa vykdoma: animuotas „ruošia atsakymą“ burbulas su laikmačiu pokalbio apačioje,
    /// laikas būsenos eilutėje, judanti juosta antraštėje ir „Stabdyti“ mygtukas vietoje „Siųsti“.
    /// </summary>
    private void BeginThinkingIndicator()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        _sendStartedUtc = DateTime.UtcNow;

        _thinkingLabel = new Label
        {
            Text = loc["MsgAiThinking"],
            FontSize = 13,
            TextColor = t.AgentBubbleText,
            VerticalTextAlignment = TextAlignment.Center
        };
        _thinkingHintLabel = new Label
        {
            Text = loc["MsgAiThinkingSlow"],
            FontSize = 11,
            TextColor = t.TextMuted,
            IsVisible = false,
            LineBreakMode = LineBreakMode.WordWrap
        };
        _thinkingBubble = new Border
        {
            BackgroundColor = t.AgentBubbleBackground,
            Stroke = t.AgentBubbleBorder,
            StrokeThickness = 1.2,
            StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(11, 11, 3, 11) },
            Padding = new Thickness(11, 8),
            HorizontalOptions = LayoutOptions.Start,
            Margin = new Thickness(0, 0, 50, 0),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            new ActivityIndicator { IsRunning = true, Color = t.AccentViolet, WidthRequest = 18, HeightRequest = 18, VerticalOptions = LayoutOptions.Center },
                            _thinkingLabel
                        }
                    },
                    _thinkingHintLabel
                }
            }
        };

        _sendBtn.Text = loc["BtnStopPrompt"];
        _thinkingProgressBar.Progress = 0;
        _thinkingProgressBar.IsVisible = true;
        UpdateThinkingIndicator();

        _thinkingTimer = Dispatcher.CreateTimer();
        _thinkingTimer.Interval = TimeSpan.FromMilliseconds(500);
        _thinkingTimer.Tick += (_, _) => UpdateThinkingIndicator();
        _thinkingTimer.Start();
    }

    private void UpdateThinkingIndicator()
    {
        var loc = LocalizationManager.Instance;
        var elapsed = DateTime.UtcNow - _sendStartedUtc;
        var dots = new string('.', 1 + (int)(elapsed.TotalMilliseconds / 500) % 3);
        var time = FormatElapsed(elapsed);

        if (_thinkingLabel is not null)
        {
            _thinkingLabel.Text = $"{loc["MsgAiThinking"]}{dots}  {time}";
        }
        if (_thinkingHintLabel is not null)
        {
            _thinkingHintLabel.IsVisible = elapsed.TotalSeconds >= 20;
        }
        _statusLabel.Text = string.Format(loc["MsgAiWaiting"], time);
        // Juosta juda nuolat, kad būtų matyti, jog programa neužstrigo
        _thinkingProgressBar.Progress = (elapsed.TotalSeconds % 3) / 3;
    }

    private void EndThinkingIndicator()
    {
        _thinkingTimer?.Stop();
        _thinkingTimer = null;
        _thinkingBubble = null;
        _thinkingLabel = null;
        _thinkingHintLabel = null;
        _thinkingProgressBar.IsVisible = false;
        _sendBtn.Text = LocalizationManager.Instance["BtnSendPrompt"];
    }

    private static string FormatElapsed(TimeSpan elapsed) =>
        elapsed.TotalMinutes >= 1 ? $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}" : $"{(int)elapsed.TotalSeconds} s";

    public static void OpenInDedicatedWindow(
        TaskRecord task,
        ISettingsRepository settingsRepo,
        IAiChatRepository chatRepo,
        IAiAgentClientService aiClient,
        Action<string>? onAppendToTaskFlow = null)
    {
        var page = new AiChatWindowPage(task, settingsRepo, chatRepo, aiClient, onAppendToTaskFlow);
        var window = new Window(page)
        {
            Title = $"{LocalizationManager.Instance["AiChatTitle"]} — #{task.TaskNumber}",
            Width = 920,
            Height = 760
        };
        Microsoft.Maui.Controls.Application.Current?.OpenWindow(window);
    }
}
