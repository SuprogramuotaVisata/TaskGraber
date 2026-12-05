using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Infrastructure.Services;

/// <summary>
/// DI Agentų komunikacijos paslauga:
/// Default: Anthropic Claude (pagal Microsoft el. pašto paskyros SSO / instaliuotą CLI agentą arba API raktą),
/// taip pat Google Gemini, OpenAI, Azure Microsoft AI, xAI Grok, DeepSeek ir vietinis Ollama.
/// </summary>
public sealed class AiAgentClientService : IAiAgentClientService
{
    private static readonly HttpClient Http = CreateFastIpv4HttpClient();

    private static HttpClient CreateFastIpv4HttpClient()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            ConnectCallback = async (context, ct) =>
            {
                var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, AddressFamily.InterNetwork, ct);
                if (addresses.Length == 0)
                {
                    addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
                }

                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(60)
        };
    }

    public async Task<(bool ok, string statusMessage, IReadOnlyList<string> detectedCliAgents)> ProbeEnvironmentAndTestAsync(
        AppSettingsRecord settings,
        CancellationToken ct = default)
    {
        var detected = await DetectInstalledCliAgentsAsync(ct);

        if (settings.ActiveAiProvider == AiProviderType.ClaudeAnthropic)
        {
            if (!string.IsNullOrWhiteSpace(settings.ClaudeApiKey))
            {
                var test = await SendAnthropicApiAsync(
                    settings.ClaudeApiKey.Trim(),
                    settings.ClaudeModel,
                    "You are a diagnostic assistant.",
                    new[] { ("user", "Reply with OK.") },
                    ct);
                return (test.ok, test.ok ? $"Claude API ryšys veikia ({settings.ClaudeModel})." : test.reply, detected);
            }

            if (detected.Any(a => a.StartsWith("claude", StringComparison.OrdinalIgnoreCase)))
            {
                // Tikrai pabandome CLI, o ne vien patikriname, ar jis įdiegtas
                var cliCmd = string.IsNullOrWhiteSpace(settings.InstalledCliCommand) ? "claude" : settings.InstalledCliCommand.Trim();
                var probe = await TryInvokeInstalledCliAgentAsync(cliCmd, "You are a diagnostic assistant.", new[] { ("user", "Reply with OK.") }, ct);
                if (!probe.ok)
                {
                    return (false, DescribeCliFailure(probe.error, settings.Language == AppLanguage.EN), detected);
                }

                var msNote = string.IsNullOrWhiteSpace(settings.MicrosoftAccountEmail)
                    ? "be nurodyto Microsoft el. pašto"
                    : $"Microsoft paskyra: {settings.MicrosoftAccountEmail}";
                return (true, $"Claude CLI agentas atsako ({msNote}) — pasiruošęs pokalbiams.", detected);
            }
        }

        var (ok, reply, providerUsed, modelUsed) = await SendChatMessageAsync(
            settings,
            null,
            Array.Empty<AiChatMessageRecord>(),
            "Reply briefly: Connection OK.",
            ct);

        return (ok, ok ? $"Ryšys sėkmingas ({providerUsed} • {modelUsed}): {reply}" : reply, detected);
    }

    public async Task<(bool ok, string replyText, string providerUsed, string modelUsed)> SendChatMessageAsync(
        AppSettingsRecord settings,
        TaskRecord? activeTaskContext,
        IReadOnlyList<AiChatMessageRecord> conversationHistory,
        string userPrompt,
        CancellationToken ct = default)
    {
        var systemPrompt = BuildSystemPrompt(activeTaskContext, settings.Language == AppLanguage.EN);
        var turns = conversationHistory
            .TakeLast(16)
            .Select(m => (m.IsUser ? "user" : "assistant", m.Content))
            .Append(("user", userPrompt))
            .ToList();

        switch (settings.ActiveAiProvider)
        {
            case AiProviderType.ClaudeAnthropic:
            {
                // 1) Jei įvestas API raktas arba pasirinktas ApiKey režimas su raktu — kviečiame tiesioginį Anthropic Claude Messages API
                if (!string.IsNullOrWhiteSpace(settings.ClaudeApiKey))
                {
                    var res = await SendAnthropicApiAsync(settings.ClaudeApiKey.Trim(), settings.ClaudeModel, systemPrompt, turns, ct);
                    return (res.ok, res.reply, "Claude (Anthropic API)", settings.ClaudeModel);
                }

                // 2) Jei pasirinkta Microsoft el. pašto paskyra arba įdiegtas CLI agentas — kviečiame instaliuotą Claude CLI agentą (kuris naudoja SSO / Microsoft paskyros sesiją)
                var cliCmd = string.IsNullOrWhiteSpace(settings.InstalledCliCommand) ? "claude" : settings.InstalledCliCommand.Trim();
                var cliReply = await TryInvokeInstalledCliAgentAsync(cliCmd, systemPrompt, turns, ct);
                if (cliReply.ok)
                {
                    var badge = string.IsNullOrWhiteSpace(settings.MicrosoftAccountEmail)
                        ? "Claude CLI Agent"
                        : $"Claude ({settings.MicrosoftAccountEmail})";
                    return (true, cliReply.output, badge, settings.ClaudeModel);
                }

                return (false, DescribeCliFailure(cliReply.error, settings.Language == AppLanguage.EN), "Claude", settings.ClaudeModel);
            }

            case AiProviderType.GoogleGemini:
            {
                if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
                {
                    var geminiCli = await TryInvokeInstalledCliAgentAsync("gemini", systemPrompt, turns, ct);
                    if (geminiCli.ok)
                    {
                        return (true, geminiCli.output, "Gemini CLI", settings.GeminiModel);
                    }
                    return (false, "Nustatymuose įveskite Google Gemini API raktą (AIza...).", "Google Gemini", settings.GeminiModel);
                }
                var res = await SendGeminiApiAsync(settings.GeminiApiKey.Trim(), settings.GeminiModel, systemPrompt, turns, ct);
                return (res.ok, res.reply, "Google Gemini", settings.GeminiModel);
            }

            case AiProviderType.OpenAi:
            {
                if (string.IsNullOrWhiteSpace(settings.OpenAiApiKey))
                    return (false, "Nustatymuose įveskite OpenAI API raktą (sk-...).", "OpenAI", settings.OpenAiModel);

                var res = await SendOpenAiCompatibleAsync(
                    "https://api.openai.com/v1/chat/completions",
                    settings.OpenAiApiKey.Trim(),
                    settings.OpenAiModel,
                    systemPrompt,
                    turns,
                    isAzure: false,
                    ct);
                return (res.ok, res.reply, "OpenAI", settings.OpenAiModel);
            }

            case AiProviderType.AzureMicrosoftAi:
            {
                if (string.IsNullOrWhiteSpace(settings.AzureEndpoint) || string.IsNullOrWhiteSpace(settings.AzureApiKey))
                    return (false, "Nustatymuose nurodykite Azure Microsoft AI Endpoint ir API raktą.", "Azure Microsoft AI", settings.AzureModelDeployment);

                var endpoint = settings.AzureEndpoint.TrimEnd('/');
                if (!endpoint.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase))
                {
                    endpoint = $"{endpoint}/openai/deployments/{settings.AzureModelDeployment}/chat/completions?api-version=2024-10-21";
                }

                var res = await SendOpenAiCompatibleAsync(
                    endpoint,
                    settings.AzureApiKey.Trim(),
                    settings.AzureModelDeployment,
                    systemPrompt,
                    turns,
                    isAzure: true,
                    ct);
                return (res.ok, res.reply, "Azure Microsoft AI", settings.AzureModelDeployment);
            }

            case AiProviderType.XaiGrok:
            {
                if (string.IsNullOrWhiteSpace(settings.GrokApiKey))
                    return (false, "Nustatymuose įveskite xAI Grok API raktą.", "xAI Grok", settings.GrokModel);

                var res = await SendOpenAiCompatibleAsync(
                    "https://api.x.ai/v1/chat/completions",
                    settings.GrokApiKey.Trim(),
                    settings.GrokModel,
                    systemPrompt,
                    turns,
                    isAzure: false,
                    ct);
                return (res.ok, res.reply, "xAI Grok", settings.GrokModel);
            }

            case AiProviderType.DeepSeek:
            {
                if (string.IsNullOrWhiteSpace(settings.DeepSeekApiKey))
                    return (false, "Nustatymuose įveskite DeepSeek API raktą.", "DeepSeek", settings.DeepSeekModel);

                var res = await SendOpenAiCompatibleAsync(
                    "https://api.deepseek.com/chat/completions",
                    settings.DeepSeekApiKey.Trim(),
                    settings.DeepSeekModel,
                    systemPrompt,
                    turns,
                    isAzure: false,
                    ct);
                return (res.ok, res.reply, "DeepSeek", settings.DeepSeekModel);
            }

            case AiProviderType.LocalOllama:
            {
                var endpoint = string.IsNullOrWhiteSpace(settings.OllamaEndpoint)
                    ? "http://127.0.0.1:11434/v1/chat/completions"
                    : settings.OllamaEndpoint.Trim();

                var res = await SendOpenAiCompatibleAsync(
                    endpoint,
                    string.Empty,
                    settings.OllamaModel,
                    systemPrompt,
                    turns,
                    isAzure: false,
                    ct);
                return (res.ok, res.reply, "Local Ollama", settings.OllamaModel);
            }

            default:
                return (false, "Nepalaikomas DI provaideris.", "Unknown", "");
        }
    }

    private static string BuildSystemPrompt(TaskRecord? task, bool isEn)
    {
        var sb = new StringBuilder();
        sb.AppendLine(isEn
            ? "You are TaskGraber Engineering AI Assistant inside the Coded Universe (Suprogramuota Visata) ecosystem. Provide concise, actionable software engineering, C#, Git Diff, and T-SQL solutions."
            : "Tu esi TaskGraber inžinerinis DI asistentas „Suprogramuota Visata“ ekosistemoje. Atsakyk aiškiai, struktūrizuotai ir techniškai tiksliai (C#, architektūra, Git Diff, Sybase/MSSQL/Postgres T-SQL).");

        if (task is not null && !string.IsNullOrWhiteSpace(task.TaskNumber))
        {
            sb.AppendLine();
            sb.AppendLine($"=== ACTIVE TASK CONTEXT (Task_Nr{task.TaskNumber}) ===");
            sb.AppendLine($"Task Number: {task.TaskNumber}");
            sb.AppendLine($"Status: {task.Status} | Priority: {task.Priority}");
            sb.AppendLine($"Summary: {task.ShortDescription}");
            if (!string.IsNullOrWhiteSpace(task.ProblemOrGoalDescription))
                sb.AppendLine($"Problem / Goal: {task.ProblemOrGoalDescription}");
            if (task.ModifiedFiles.Count > 0)
            {
                sb.AppendLine("Modified Files:");
                foreach (var mf in task.ModifiedFiles)
                {
                    sb.AppendLine($" - [{mf.ProjectName}] {mf.FileName} ({mf.FilePath}) [{mf.DiffSummaryBadge}]");
                }
            }
            if (!string.IsNullOrWhiteSpace(task.ExecutionContextAndFlow))
                sb.AppendLine($"Current Execution Flow: {task.ExecutionContextAndFlow}");
            if (!string.IsNullOrWhiteSpace(task.RemainingWorkSummary))
                sb.AppendLine($"Remaining TODO: {task.RemainingWorkSummary}");
        }

        return sb.ToString();
    }

    private static async Task<(bool ok, string reply)> SendAnthropicApiAsync(
        string apiKey,
        string model,
        string systemPrompt,
        IEnumerable<(string role, string content)> turns,
        CancellationToken ct)
    {
        try
        {
            var effectiveModel = string.IsNullOrWhiteSpace(model) ? "claude-sonnet-4-5" : model.Trim();
            var payload = new
            {
                model = effectiveModel,
                max_tokens = 4096,
                system = systemPrompt,
                messages = turns.Select(t => new { role = t.role, content = t.content }).ToArray()
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-api-key", apiKey);
            req.Headers.Add("anthropic-version", "2023-06-01");

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"Claude API klaida ({(int)resp.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("content", out var contentArr))
            {
                var sb = new StringBuilder();
                foreach (var item in contentArr.EnumerateArray())
                {
                    if (item.TryGetProperty("text", out var txt))
                    {
                        sb.AppendLine(txt.GetString());
                    }
                }
                return (true, sb.ToString().Trim());
            }

            return (false, "Claude API negrąžino teksto.");
        }
        catch (Exception ex)
        {
            return (false, $"Claude ryšio klaida: {ex.Message}");
        }
    }

    private static async Task<(bool ok, string reply)> SendGeminiApiAsync(
        string apiKey,
        string model,
        string systemPrompt,
        IEnumerable<(string role, string content)> turns,
        CancellationToken ct)
    {
        try
        {
            var effectiveModel = string.IsNullOrWhiteSpace(model) ? "gemini-2.5-flash" : model.Trim();
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{effectiveModel}:generateContent?key={Uri.EscapeDataString(apiKey)}";

            var payload = new
            {
                system_instruction = new { parts = new[] { new { text = systemPrompt } } },
                contents = turns.Select(t => new
                {
                    role = t.role == "assistant" ? "model" : "user",
                    parts = new[] { new { text = t.content } }
                }).ToArray()
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"Gemini API klaida ({(int)resp.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("candidates", out var cands) && cands.GetArrayLength() > 0)
            {
                var parts = cands[0].GetProperty("content").GetProperty("parts");
                var sb = new StringBuilder();
                foreach (var p in parts.EnumerateArray())
                {
                    if (p.TryGetProperty("text", out var txt))
                    {
                        sb.Append(txt.GetString());
                    }
                }
                return (true, sb.ToString().Trim());
            }
            return (false, "Gemini API negrąžino atsakymo.");
        }
        catch (Exception ex)
        {
            return (false, $"Gemini ryšio klaida: {ex.Message}");
        }
    }

    private static async Task<(bool ok, string reply)> SendOpenAiCompatibleAsync(
        string endpointUrl,
        string apiKey,
        string model,
        string systemPrompt,
        IEnumerable<(string role, string content)> turns,
        bool isAzure,
        CancellationToken ct)
    {
        try
        {
            var messages = new List<object>
            {
                new { role = "system", content = systemPrompt }
            };
            messages.AddRange(turns.Select(t => (object)new { role = t.role, content = t.content }));

            var payload = new
            {
                model,
                messages
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, endpointUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            if (!string.IsNullOrWhiteSpace(apiKey))
            {
                if (isAzure)
                {
                    req.Headers.Add("api-key", apiKey);
                }
                else
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                }
            }

            using var resp = await Http.SendAsync(req, ct);
            var body = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"API klaida ({(int)resp.StatusCode}): {body}");
            }

            using var doc = JsonDocument.Parse(body);
            var reply = doc.RootElement
                .GetProperty("choices")[0]
                .GetProperty("message")
                .GetProperty("content")
                .GetString() ?? string.Empty;

            return (true, reply.Trim());
        }
        catch (Exception ex)
        {
            return (false, $"DI paslaugos klaida: {ex.Message}");
        }
    }

    private static async Task<(bool ok, string output, string error)> TryInvokeInstalledCliAgentAsync(
        string cliCommand,
        string systemPrompt,
        IReadOnlyList<(string role, string content)> turns,
        CancellationToken ct)
    {
        Process? started = null;
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine(systemPrompt);
            sb.AppendLine();
            foreach (var t in turns.TakeLast(8))
            {
                sb.AppendLine($"{t.role.ToUpperInvariant()}: {t.content}");
            }

            var combinedPrompt = sb.ToString();
            var isClaude = cliCommand.Contains("claude", StringComparison.OrdinalIgnoreCase);

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = isClaude
                        ? $"/c {cliCommand} -p"
                        : $"/c {cliCommand}",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8,
                    StandardInputEncoding = new UTF8Encoding(false)
                }
            };

            // Jei TaskGraber paleistas iš kitos Claude Code sesijos, paveldėti CLAUDE* kintamieji
            // sutrikdo atskiro CLI autentifikaciją — šaliname juos.
            foreach (var key in proc.StartInfo.Environment.Keys.ToList())
            {
                if (key.StartsWith("CLAUDE", StringComparison.OrdinalIgnoreCase))
                {
                    proc.StartInfo.Environment.Remove(key);
                }
            }

            proc.Start();
            started = proc;

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(120));

            // stdout ir stderr skaitome lygiagrečiai, kad pilnas buferis neužblokuotų proceso
            var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
            var stderrTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);

            await proc.StandardInput.WriteAsync(combinedPrompt);
            proc.StandardInput.Close();

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            await proc.WaitForExitAsync(timeoutCts.Token);

            if (proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(stdout))
            {
                return (true, stdout.Trim(), string.Empty);
            }

            var detail = string.Join(" ", new[] { stdout, stderr }
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim()));
            if (string.IsNullOrWhiteSpace(detail))
            {
                detail = $"'{cliCommand}' baigėsi su kodu {proc.ExitCode}.";
            }
            return (false, string.Empty, detail);
        }
        catch (OperationCanceledException)
        {
            TryKill(started);
            return (false, string.Empty, ct.IsCancellationRequested
                ? "Užklausa sustabdyta."
                : $"'{cliCommand}' neatsakė per 120 s.");
        }
        catch (Exception ex)
        {
            TryKill(started);
            return (false, string.Empty, $"Nepavyko paleisti '{cliCommand}': {ex.Message}");
        }
    }

    private static void TryKill(Process? proc)
    {
        try
        {
            if (proc is not null && !proc.HasExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private static string DescribeCliFailure(string error, bool isEn)
    {
        if (error.Contains("401", StringComparison.Ordinal)
            || error.Contains("authenticate", StringComparison.OrdinalIgnoreCase)
            || error.Contains("Not logged in", StringComparison.OrdinalIgnoreCase)
            || error.Contains("/login", StringComparison.OrdinalIgnoreCase))
        {
            return isEn
                ? $"Claude CLI sign-in has expired. Open a terminal and run 'claude auth login' (or 'claude' → /login), then try again. CLI said: {error}"
                : $"Claude CLI prisijungimas nebegalioja. Terminale paleiskite 'claude auth login' (arba 'claude' → /login) ir bandykite dar kartą. CLI atsakymas: {error}";
        }

        return isEn ? $"Claude CLI error: {error}" : $"Claude CLI klaida: {error}";
    }

    private static async Task<IReadOnlyList<string>> DetectInstalledCliAgentsAsync(CancellationToken ct)
    {
        var candidates = new[] { "claude", "gemini", "ollama", "gh" };
        var found = new List<string>();

        foreach (var cmd in candidates)
        {
            try
            {
                using var proc = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = "where.exe",
                        Arguments = cmd,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true
                    }
                };
                proc.Start();
                var outText = await proc.StandardOutput.ReadToEndAsync(ct);
                await proc.WaitForExitAsync(ct);
                if (proc.ExitCode == 0 && !string.IsNullOrWhiteSpace(outText))
                {
                    var firstPath = outText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    found.Add($"{cmd} ({firstPath})");
                }
            }
            catch
            {
            }
        }

        return found;
    }
}
