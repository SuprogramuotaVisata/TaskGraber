using System.ComponentModel;
using TaskGraber.Domain.Enums;

namespace TaskGraber.Domain.Localization;

/// <summary>
/// Reaktyvus dvikalbis (LT / EN) vertimų centras.
/// Visi grupių, formų ir laukų pavadinimai yra lakoniški, vienos aktyvios kalbos (be „LT / EN“ dubliavimo)
/// ir su aiškiais BDAR saugiais pavyzdžiais (placeholders).
/// </summary>
public sealed class LocalizationManager : INotifyPropertyChanged
{
    public static LocalizationManager Instance { get; } = new();

    private AppLanguage _currentLanguage = AppLanguage.LT;

    public event PropertyChangedEventHandler? PropertyChanged;

    public AppLanguage CurrentLanguage
    {
        get => _currentLanguage;
        set
        {
            if (_currentLanguage != value)
            {
                _currentLanguage = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
            }
        }
    }

    public bool IsEn => _currentLanguage == AppLanguage.EN;

    public string this[string key] => Get(key);

    public string Get(string key)
    {
        if (Translations.TryGetValue(key, out var pair))
        {
            return IsEn ? pair.En : pair.Lt;
        }
        return key;
    }

    private static readonly Dictionary<string, (string Lt, string En)> Translations = new(StringComparer.OrdinalIgnoreCase)
    {
        // Pagrindinė navigacija ir bendri elementai
        ["AppTitle"] = ("TaskGraber", "TaskGraber"),
        ["BrandSubtitle"] = ("Užduočių valdymas", "Task management"),
        ["NavSectionWorkspace"] = ("Darbo sritis", "Workspace"),
        ["NavTasks"] = ("Užduotys", "Tasks"),
        ["NavHistory"] = ("Istorija", "History"),
        ["NavSqlRunner"] = ("SQL užklausos", "SQL Queries"),
        ["NavObjectBox"] = ("Duomenų bazė", "Database"),
        ["NavSettings"] = ("Nustatymai", "Settings"),

        ["ThemeDark"] = ("Tamsi", "Dark"),
        ["ThemeLight"] = ("Šviesi", "Light"),
        ["BtnThemeDark"] = ("🌙 Tamsi", "🌙 Dark"),
        ["BtnThemeLight"] = ("☀ Šviesi", "☀ Light"),
        ["ViewCards"] = ("Kortelės", "Cards"),
        ["ViewTable"] = ("Lentelė", "Table"),
        ["DensitySummary"] = ("▬ Santrauka", "▬ Summary"),
        ["DensityList"] = ("☰ Sąrašas", "☰ List"),
        ["DensityMedium"] = ("▦ Plytelės", "▦ Tiles"),
        ["DensityLarge"] = ("🎴 Kortelės", "🎴 Large"),
        ["ScalePeek"] = ("▬ Glaustai", "▬ Peek"),
        ["ScaleNormal"] = ("▤ Vidutinis", "▤ Medium"),
        ["ScaleExpanded"] = ("▣ Išplėstas", "▣ Expanded"),
        ["LblCompletion"] = ("Užpildymas", "Completion"),
        ["LblWorkspaceSplit"] = ("Redaktoriaus aukštis", "Editor Size"),
        ["MsgEmptyPeek"] = ("Nėra įvesto turinio", "No content yet"),
        ["Collapse"] = ("▲ Sutraukti", "▲ Collapse"),
        ["Expand"] = ("▼ Išskleisti", "▼ Expand"),
        ["BtnClose"] = ("✕ Uždaryti", "✕ Close"),
        ["BtnCopy"] = ("📋 Kopijuoti", "📋 Copy"),
        ["BtnBrowse"] = ("📂 Parinkti", "📂 Browse"),
        ["BtnFilter"] = ("Filtruoti", "Filter"),
        ["BtnSearch"] = ("Ieškoti", "Search"),
        ["BtnOpen"] = ("👁 Atidaryti", "👁 Open"),
        ["BtnOpenFolder"] = ("📂 Katalogas", "📂 Folder"),
        ["MenuActions"] = ("Veiksmai", "Actions"),
        ["MenuPasteImage"] = ("Įklijuoti vaizdą iš iškarpinės", "Paste Clipboard Image"),
        ["MenuOpenAiChat"] = ("Atidaryti DI pokalbį", "Open AI Chat"),

        // Būsenos ir prioritetai
        ["Status_New"] = ("Nauja", "New"),
        ["Status_InProgress"] = ("Vykdoma", "In Progress"),
        ["Status_Testing"] = ("Testuojama", "Testing"),
        ["Status_Resolved"] = ("Išspręsta", "Resolved"),
        ["Status_Archived"] = ("Archyvuota", "Archived"),
        ["StatusAll"] = ("Visos būsenos", "All Statuses"),

        ["Prio_Low"] = ("Žemas", "Low"),
        ["Prio_Medium"] = ("Vidutinis", "Medium"),
        ["Prio_High"] = ("Aukštas", "High"),
        ["Prio_Critical"] = ("Kritinis", "Critical"),

        // 1. Užduočių registracijos langas
        ["BtnNewTask"] = ("+ Nauja", "+ New"),
        ["BtnSaveTask"] = ("💾 Išsaugoti", "💾 Save"),
        ["BtnDeleteTask"] = ("🗑 Šalinti", "🗑 Delete"),
        ["BtnOpenAiChat"] = ("🤖 DI pokalbis", "🤖 AI Chat"),
        ["BtnGenerateMd"] = ("📄 Eksportuoti MD", "📄 Export MD"),
        ["PhQuickTaskSelect"] = ("Pasirinkite užduotį...", "Select task..."),

        ["SecTaskIdentity"] = ("Pagrindinė informacija", "General Information"),
        ["SecProblemGoal"] = ("Problema ir tikslas", "Problem & Goal"),
        ["SecModifiedFiles"] = ("Koreguojami failai", "Modified Files"),
        ["SecAttachments"] = ("Vaizdai ir priedai", "Images & Attachments"),
        ["SecExecutionFlow"] = ("Vykdymo eiga", "Execution Progress"),

        ["LblTaskNumber"] = ("Užduoties Nr. *", "Task No. *"),
        ["PhTaskNumber"] = ("Pvz.: 1042", "e.g. 1042"),
        ["LblStatus"] = ("Būsena", "Status"),
        ["LblPriority"] = ("Prioritetas", "Priority"),
        ["LblTags"] = ("Žymos", "Tags"),
        ["PhTags"] = ("Pvz.: sql, ui, pataisa", "e.g. sql, ui, hotfix"),
        ["LblTaskDesc"] = ("Trumpas aprašymas *", "Short Summary *"),
        ["PhTaskDesc"] = ("Įveskite trumpą užduoties aprašymą...", "Enter a concise task summary..."),
        ["PhProblemGoal"] = ("Aprašykite problemą, atkartojimo žingsnius arba užduoties tikslą...", "Describe the issue, reproduction steps, or task goal..."),

        // Koreguojami failai
        ["ColProjectName"] = ("Projektas", "Project"),
        ["ColFileName"] = ("Failas", "File"),
        ["ColFilePath"] = ("Kelias", "Path"),
        ["ColDiffAction"] = ("Pokyčiai", "Changes"),
        ["BtnAddModifiedFiles"] = ("+ Pridėti failus", "+ Add Files"),
        ["BtnShowDiff"] = ("± Pokyčiai", "± Diff"),
        ["PhManualProject"] = ("Projekto pavadinimas...", "Project name..."),
        ["PhManualFilePath"] = (" Kelias iki failo...", "Path to file..."),
        ["MsgNoModifiedFiles"] = ("Koreguojamų failų dar nepridėta.", "No modified files added yet."),
        ["MsgAddedFilesCount"] = ("Pridėta failų: {0}", "Files added: {0}"),

        // Vaizdai iš buferio ir failų prijungimas
        ["ClipboardDropTitle"] = ("📋 Įklijuoti vaizdą iš iškarpinės (Ctrl+B)", "📋 Paste Image from Clipboard (Ctrl+B)"),
        ["ClipboardDropHint"] = ("Nukopijuokite ekrano vaizdą (Win+Shift+S) ir spustelėkite čia.", "Copy a screenshot (Win+Shift+S) and click here."),
        ["BtnPasteClipboard"] = ("📋 Įklijuoti", "📋 Paste"),
        ["LblFilterTemplate"] = ("Failų filtras", "File Filter"),
        ["Filter1All"] = ("1. Visi failai (*.*)", "1. All Files (*.*)"),
        ["Filter2Md"] = ("2. Dokumentai (*.md)", "2. Markdown (*.md)"),
        ["Filter3Img"] = ("3. Vaizdai (*.jpg,*.png,*.bmp,*.gif)", "3. Images (*.jpg,*.png,*.bmp,*.gif)"),
        ["Filter4Pdf"] = ("4. PDF failai (*.pdf)", "4. PDF Files (*.pdf)"),
        ["BtnAttachPlus"] = ("+ Prijungti", "+ Attach"),
        ["MsgNoAttachments"] = ("Vaizdų ar priedų dar nėra.", "No images or attachments yet."),
        ["LblClipboardSource"] = ("Iškarpinė", "Clipboard"),
        ["LblFileSource"] = ("Failas", "File"),

        // Vykdymo eiga
        ["LblExecutionContext"] = ("Tyrimo kontekstas ir sprendimų eiga", "Context & Solution Steps"),
        ["PhExecutionContext"] = ("Fiksuokite tyrimo eigą, priimtus sprendimus ir pastabas...", "Record investigation notes, decisions, and progress..."),
        ["LblFixedSummary"] = ("Atlikti darbai", "Completed Fixes"),
        ["PhFixedSummary"] = ("Įrašykite, kas jau ištaisyta ir patikrinta...", "List completed fixes and verified items..."),
        ["LblRemainingSummary"] = ("Likę darbai", "Remaining Tasks"),
        ["PhRemainingSummary"] = ("Įrašykite, ką dar liko išspręsti...", "List remaining open items..."),

        // Diff langas
        ["DiffWindowTitle"] = ("Failo pokyčiai", "File Changes"),
        ["BtnUpdateBaseline"] = ("📌 Fiksuoti kaip bazinę", "📌 Set as Baseline"),
        ["BtnCompareExternal"] = ("📄 Palyginti su failu...", "📄 Compare With File..."),
        ["BtnCopyDiff"] = ("📋 Kopijuoti pokyčius", "📋 Copy Diff"),
        ["MsgDiffCopied"] = ("Pokyčių išrašas nukopijuotas į iškarpinę.", "Unified diff copied to clipboard."),

        // DI pokalbių langas
        ["AiChatTitle"] = ("DI asistento pokalbis", "AI Assistant Chat"),
        ["LblIncludeTaskCtx"] = ("Įtraukti užduoties kontekstą", "Include task context"),
        ["PhChatPrompt"] = ("Įrašykite klausimą arba užduotį DI asistentui...", "Type a question or instruction for the AI assistant..."),
        ["BtnSendPrompt"] = ("▶ Siųsti", "▶ Send"),
        ["BtnAppendToFlow"] = ("➕ Įtraukti į eigą", "➕ Add to Progress"),
        ["BtnClearChat"] = ("🧹 Išvalyti", "🧹 Clear"),
        ["RoleUserBadge"] = ("👤 AŠ", "👤 ME"),
        ["RoleAgentBadge"] = ("🤖 DI ASISTENTAS", "🤖 AI ASSISTANT"),
        ["MsgChatEmpty"] = ("Pradėkite pokalbį su DI asistentu. Susirašinėjimo istorija išsaugoma automatiškai.", "Start chatting with the AI assistant. Conversation history is saved automatically."),
        ["BtnStopPrompt"] = ("■ Stabdyti", "■ Stop"),
        ["MsgAiThinking"] = ("Ruošia atsakymą", "Preparing a reply"),
        ["MsgAiWaiting"] = ("⏳ Laukiama atsakymo • {0}", "⏳ Waiting for reply • {0}"),
        ["MsgAiThinkingSlow"] = ("Ilgesnės užklausos per Claude CLI gali užtrukti iki 2 min. Galite stabdyti.", "Longer requests via Claude CLI can take up to 2 min. You can stop it."),
        ["MsgAiCancelled"] = ("⏹ Užklausa sustabdyta", "⏹ Request stopped"),
        ["MsgAiReplyIn"] = ("✓ {0} • {1}", "✓ {0} • {1}"),
        ["MsgAiFailedIn"] = ("⚠ Klaida • {0}", "⚠ Error • {0}"),

        // SQL vykdymo langas
        ["SqlPageTitle"] = ("SQL užklausų testavimas", "SQL Query Runner"),
        ["SecSqlEditor"] = ("Užklausos vykdymas", "Query Execution"),
        ["SecSqlResults"] = ("Rezultatai", "Results"),
        ["SecSqlHistory"] = ("Vykdymų istorija", "Execution History"),
        ["LblSqlConnection"] = ("Prisijungimas", "Connection"),
        ["PhSqlScript"] = ("Įrašykite T-SQL arba SQL užklausą...", "Enter T-SQL or SQL query..."),
        ["BtnRunSql"] = ("▶ Vykdyti", "▶ Execute"),
        ["BtnTestSqlConn"] = ("🔌 Tikrinti ryšį", "🔌 Test Connection"),
        ["BtnExportCsv"] = ("📊 Eksportuoti CSV", "📊 Export CSV"),
        ["BtnAttachSqlToTask"] = ("🔗 Susieti su užduotimi", "🔗 Link to Task"),
        ["BtnLoadSql"] = ("↺ Įkelti", "↺ Load"),
        ["LblCsvPreview"] = ("CSV išrašas", "CSV Output"),
        ["MsgSqlEmptyHint"] = ("Įvykdykite užklausą rezultatų peržiūrai.", "Run a query to inspect results."),

        // Duomenų bazės peržiūros langas
        ["DbPageTitle"] = ("Vietinė duomenų bazė", "Local Database"),
        ["SecDbStats"] = ("Kolekcijos", "Collections"),
        ["SecDbRecords"] = ("Įrašai ir peržiūra", "Records & Inspector"),
        ["BtnRefreshDb"] = ("🔄 Atnaujinti", "🔄 Refresh"),
        ["BtnCompactDb"] = ("⚡ Optimizuoti", "⚡ Compact"),
        ["BtnBackupDb"] = ("📦 Atsarginė kopija", "📦 Backup"),
        ["PhDbSearch"] = ("Ieškoti įrašo, failo ar maišos kodo...", "Search record, file name, or hash..."),
        ["LblDbInspector"] = ("Dokumento struktūra ir vaizdo peržiūra", "Document Structure & Binary Preview"),
        ["BtnInspect"] = ("🔍 Peržiūrėti", "🔍 Inspect"),
        ["BtnOpenBinary"] = ("👁 Vaizdas", "👁 Binary"),
        ["BtnBrowseBox"] = ("Atidaryti", "Browse"),
        ["MsgNoBoxRecords"] = ("Šioje kolekcijoje įrašų nerasta.", "No records found in this collection."),

        // Istorijos ir paieškos langas
        ["HistoryPageTitle"] = ("Istorija ir paieška", "History & Search"),
        ["SecHistoryFilter"] = ("Paieška ir suvestinė", "Search & Summary"),
        ["SecHistoryResults"] = ("Rastos užduotys", "Matched Tasks"),
        ["SecAuditTimeline"] = ("Veiksmų žurnalas", "Activity Log"),
        ["PhSearchHistory"] = ("Ieškoti pagal Nr., aprašymą, projektą, failą ar SQL...", "Search by task #, summary, project, file, or SQL..."),
        ["ChkOnlyImages"] = ("Tik su vaizdais", "With images only"),
        ["ChkOnlySql"] = ("Tik su SQL testais", "With SQL tests only"),
        ["BtnLoadTask"] = ("📝 Atidaryti", "📝 Open Task"),
        ["KpiTotalTasks"] = ("Viso užduočių", "Total Tasks"),
        ["KpiActiveTasks"] = ("Vykdomos", "Active"),
        ["KpiResolvedTasks"] = ("Išspręstos", "Resolved"),
        ["KpiModifiedFiles"] = ("Failai", "Modified Files"),
        ["KpiImages"] = ("Vaizdai", "Images"),
        ["MsgNoHistoryMatches"] = ("Pagal pasirinktus kriterijus užduočių nerasta.", "No tasks match the current filters."),

        // Nustatymų langas (lakoniškos vienos kalbos antraštės ir placeholderiai!)
        ["SettingsPageTitle"] = ("Nustatymai", "Settings"),
        ["SecSettingsUi"] = ("Išvaizda ir kalba", "Appearance & Language"),
        ["SecSettingsAi"] = ("DI asistentas", "AI Assistant"),
        ["SecSettingsSql"] = ("Duomenų bazių ryšiai", "Database Connections"),
        ["SecSettingsStorage"] = ("Saugykla ir katalogai", "Storage & Folders"),
        ["BtnSaveSettings"] = ("💾 Išsaugoti", "💾 Save"),
        ["SecSettingsLegal"] = ("Licencija ir sutikimai", "License & Consents"),
        ["SecSettingsAbout"] = ("Apie programą", "About"),
        ["LblEulaStatus"] = ("Licencinė sutartis", "License agreement"),
        ["MsgEulaAccepted"] = ("Priimta v{0} • {1}", "Accepted v{0} • {1}"),
        ["MsgEulaNotAccepted"] = ("Nepriimta dabartinė redakcija v{0}", "Current revision v{0} not accepted"),
        ["LblAiDataConsent"] = ("Duomenų perdavimas DI tiekėjams", "Data transfer to AI providers"),
        ["LblSqlRiskConsent"] = ("SQL vykdymo rizika", "SQL execution risk"),
        ["MsgConsentGivenAt"] = ("Sutikimas duotas {0}", "Consent given {0}"),
        ["MsgConsentNotGiven"] = ("Sutikimas neduotas", "Consent not given"),
        ["BtnViewEula"] = ("⚖ Licencinė sutartis (EULA)", "⚖ License Agreement (EULA)"),
        ["BtnPrivacyPolicy"] = ("Privatumo politika ↗", "Privacy Policy ↗"),
        ["BtnOpenSourceLicenses"] = ("Atvirojo kodo licencijos", "Open Source Licenses"),
        ["LblVersion"] = ("Versija", "Version"),
        ["LblAuthor"] = ("Autorius", "Author"),
        ["LblDataMode"] = ("Duomenys", "Data"),
        ["MsgDataModePortable"] = ("Portatyvus režimas — šalia exe: {0}", "Portable mode — next to exe: {0}"),
        ["MsgDataModeInstalled"] = ("Vartotojo profilyje: {0}", "User profile: {0}"),
        ["MsgAiConsentRequiredTitle"] = ("Reikalingas sutikimas", "Consent required"),
        ["MsgAiConsentRequired"] = ("Užduoties turinys bus išsiųstas išoriniam DI tiekėjui ({0}).\n\n{1}", "Task content will be sent to an external AI provider ({0}).\n\n{1}"),
        ["MsgSqlConsentRequiredTitle"] = ("SQL vykdymo rizika", "SQL execution risk"),
        ["BtnIAgree"] = ("Sutinku", "I agree"),
        ["BtnCancel"] = ("Atšaukti", "Cancel"),

        ["LblTheme"] = ("Tema", "Theme"),
        ["LblLanguage"] = ("Sąsajos kalba", "Interface Language"),
        ["LblDefaultLayout"] = ("Numatytasis išdėstymas", "Default Layout"),
        ["LblTouchMode"] = ("Liečiamas režimas", "Touch Mode"),

        ["LblAiProvider"] = ("Tiekėjas", "Provider"),
        ["LblAiAuthMode"] = ("Prisijungimo būdas", "Authentication"),
        ["AuthMsAccount"] = ("Microsoft paskyra (SSO)", "Microsoft Account (SSO)"),
        ["AuthLocalCli"] = ("Vietinis CLI agentas", "Local CLI Agent"),
        ["AuthApiKey"] = ("API raktas", "API Key"),
        ["LblMsEmail"] = ("El. paštas", "Email Address"),
        ["PhMsEmail"] = ("vardas@jusu-imone.lt", "name@your-company.com"),
        ["LblModelId"] = ("Modelis", "Model"),
        ["PhModelId"] = ("Pvz.: claude-sonnet-4-5", "e.g. claude-sonnet-4-5"),
        ["LblApiKey"] = ("API raktas", "API Key"),
        ["PhApiKey"] = ("Įveskite API raktą...", "Enter API key..."),
        ["LblCliCmd"] = ("CLI komanda", "CLI Command"),
        ["PhCliCmd"] = ("Pvz.: claude", "e.g. claude"),
        ["LblEndpointUrl"] = ("Tarnybos adresas (URL)", "Service Endpoint (URL)"),
        ["PhEndpointUrl"] = ("Pvz.: http://127.0.0.1:11434/v1/chat/completions", "e.g. http://127.0.0.1:11434/v1/chat/completions"),
        ["BtnTestAi"] = ("🤖 Tikrinti ryšį", "🤖 Test Connection"),
        ["BtnOpenMsSso"] = ("🔐 Prisijungti per Microsoft", "🔐 Sign In with Microsoft"),

        ["LblDefaultSqlProvider"] = ("Numatytoji DB", "Default Database"),
        ["LblEditSqlProfile"] = ("Konfigūruojamas profilis", "Connection Profile"),
        ["LblOdbcDriver"] = ("Tvarkyklė arba DSN", "Driver or DSN"),
        ["PhOdbcDriver"] = ("Pvz.: SQL Anywhere 12", "e.g. SQL Anywhere 12"),
        ["LblServerHost"] = ("Serveris", "Server"),
        ["PhServerHost"] = ("Pvz.: localhost", "e.g. localhost"),
        ["LblPort"] = ("Prievadas", "Port"),
        ["PhPort"] = ("Pvz.: 2638", "e.g. 2638"),
        ["LblDbName"] = ("Duomenų bazė", "Database"),
        ["PhDbName"] = ("Įveskite DB pavadinimą arba kelią...", "Enter database name or file path..."),
        ["LblUsername"] = ("Vartotojas", "Username"),
        ["PhUsername"] = ("Įveskite vartotojo vardą...", "Enter username..."),
        ["LblPassword"] = ("Slaptažodis", "Password"),
        ["PhPassword"] = ("Įveskite slaptažodį...", "Enter password..."),
        ["LblSybaseTds"] = ("ASE TDS režimas", "ASE TDS Mode"),
        ["LblWinAuth"] = ("Windows autentifikacija", "Windows Auth"),
        ["LblCustomConnStr"] = ("Pilna ryšio eilutė", "Connection String"),
        ["PhCustomConnStr"] = ("Neprivaloma pilna prisijungimo eilutė...", "Optional custom connection string..."),

        ["LblObjectBoxDir"] = ("Duomenų bazės katalogas", "Database Folder"),
        ["PhObjectBoxDir"] = ("Pasirinkite duomenų bazės katalogą...", "Select database folder..."),
        ["LblMdExportDir"] = ("Ataskaitų eksporto katalogas", "Markdown Export Folder"),
        ["PhMdExportDir"] = ("Pasirinkite eksporto katalogą...", "Select export folder..."),

        // SQL provaiderių pavadinimai
        ["SqlProv_Sybase12"] = ("Sybase 12 (numatytoji)", "Sybase 12 (default)"),
        ["SqlProv_Sybase17"] = ("Sybase 17", "Sybase 17"),
        ["SqlProv_MsSql"] = ("Microsoft SQL", "Microsoft SQL"),
        ["SqlProv_Postgres"] = ("PostgreSQL", "PostgreSQL"),
        ["SqlProv_Sqlite"] = ("SQLite", "SQLite"),

        // DI provaiderių pavadinimai
        ["AiProv_Claude"] = ("Claude (numatytasis)", "Claude (default)"),
        ["AiProv_Gemini"] = ("Google Gemini", "Google Gemini"),
        ["AiProv_OpenAi"] = ("OpenAI", "OpenAI"),
        ["AiProv_Azure"] = ("Azure AI", "Azure AI"),
        ["AiProv_Grok"] = ("xAI Grok", "xAI Grok"),
        ["AiProv_DeepSeek"] = ("DeepSeek", "DeepSeek"),
        ["AiProv_Ollama"] = ("Ollama (vietinis)", "Ollama (local)"),

        // Dvejetainės peržiūros langas
        // Darbo eiga: TFS, kontrolinis sąrašas, žurnalas, darbalaukis
        ["BtnCopyClaudeContext"] = ("📋 Kopijuoti Claude", "📋 Copy for Claude"),
        ["BtnTaskFolder"] = ("📂 Aplankas", "📂 Folder"),
        ["MsgClaudeContextCopied"] = ("✓ Kontekstas nukopijuotas — įklijuokite į Claude pokalbį", "✓ Context copied — paste it into the Claude chat"),
        ["MsgTaskFolderReady"] = ("✓ Aplankas: {0}", "✓ Folder: {0}"),
        ["Tfs_Modified"] = ("Pakeista", "Modified"),
        ["Tfs_Ready"] = ("Paruošta įkėlimui", "Ready for check-in"),
        ["Tfs_CheckedIn"] = ("Įkelta", "Checked in"),
        ["Tfs_Excluded"] = ("Neįkelti", "Excluded"),
        ["Tfs_ReadyShort"] = ("Paruošta", "Ready"),
        ["LblTfsSummary"] = ("TFS: {0} pakeista • {1} paruošta • {2} įkelta", "TFS: {0} modified • {1} ready • {2} checked in"),
        ["BtnCopyTfsList"] = ("📋 Kopijuoti TFS sąrašą", "📋 Copy TFS list"),
        ["BtnMarkCheckedIn"] = ("✓ Pažymėti įkeltais", "✓ Mark checked in"),
        ["TfsCopyPaths"] = ("Failų keliai su komentaru", "File paths with comment"),
        ["TfsCopyCommand"] = ("tf checkin komanda", "tf checkin command"),
        ["PromptChangesetTitle"] = ("TFS check-in", "TFS check-in"),
        ["PromptChangesetMsg"] = ("Changeset numeris (galima palikti tuščią).\nFailai ({0}):\n{1}", "Changeset number (optional).\nFiles ({0}):\n{1}"),
        ["MsgTfsListCopied"] = ("✓ Nukopijuota failų: {0} — įklijuokite į Pending Changes arba komandinę eilutę", "✓ Copied {0} files — paste into Pending Changes or the command line"),
        ["MsgNoFilesPendingTfs"] = ("Visi failai jau įkelti į TFS", "All files are already checked in"),
        ["MsgFilesCheckedIn"] = ("✓ Pažymėta įkeltais: {0}", "✓ Marked checked in: {0}"),
        ["ActionTfsStatusTitle"] = ("TFS būsena — {0}", "TFS status — {0}"),
        ["SecChecklistJournal"] = ("Darbai, testai ir žurnalas", "Work Items, Tests & Journal"),
        ["LblChecklist"] = ("Kontrolinis sąrašas", "Checklist"),
        ["PhWorkItem"] = ("pvz. Patikrinti sąskaitų sumas po perskaičiavimo", "e.g. Verify invoice totals after recalculation"),
        ["WorkKind_Todo"] = ("Darbas", "To-do"),
        ["WorkKind_Test"] = ("Testas", "Test"),
        ["LblJournal"] = ("Sesijų žurnalas", "Session journal"),
        ["PhJournal"] = ("Kas išsiaiškinta, kas išspręsta, testo rezultatas…", "What was found, solved, test result…"),
        ["Journal_Note"] = ("Pastaba", "Note"),
        ["Journal_Solved"] = ("Išspręsta", "Solved"),
        ["Journal_TestResult"] = ("Testo rezultatas", "Test result"),
        ["Journal_Decision"] = ("Sprendimas", "Decision"),
        ["BtnAddJournal"] = ("➕ Įrašyti", "➕ Add entry"),
        ["BtnPasteJournal"] = ("📋 Įklijuoti iš buferio", "📋 Paste from clipboard"),
        ["MsgClipboardNoText"] = ("Iškarpinėje nėra teksto", "No text in the clipboard"),
        ["MsgNoWorkItems"] = ("Darbų ir testų dar nėra", "No work items or tests yet"),
        ["MsgNoJournal"] = ("Žurnale įrašų dar nėra", "No journal entries yet"),
        ["LblShowAllJournal"] = ("Rodyti visus ({0})", "Show all ({0})"),
        ["LblShowLessJournal"] = ("Rodyti mažiau", "Show less"),
        ["LblReadiness"] = ("{0} atviri • {1} laukia TFS", "{0} open • {1} pending TFS"),
        ["LblReadyToClose"] = ("✓ Paruošta užbaigti", "✓ Ready to close"),
        ["MsgResolveGateTitle"] = ("Užduotis dar neužbaigta", "Task is not finished yet"),
        ["MsgResolveGateBody"] = ("{0}\n\nVis tiek pažymėti „Išspręsta“?", "{0}\n\nMark as Resolved anyway?"),
        ["GateOpenTodos"] = ("• Atvirų darbų: {0}", "• Open to-dos: {0}"),
        ["GateOpenTests"] = ("• Neatliktų testų: {0}", "• Open tests: {0}"),
        ["GateFilesPending"] = ("• Failų, neįkeltų į TFS: {0}", "• Files not checked in: {0}"),
        ["BtnMarkAnyway"] = ("Vis tiek pažymėti", "Mark anyway"),
        ["NavDashboard"] = ("Darbalaukis", "Dashboard"),
        ["PhDashboardSearch"] = ("Paieška: numeris, failas, changeset, tekstas…", "Search: number, file, changeset, text…"),
        ["DashFilterActive"] = ("Aktyvios", "Active"),
        ["DashFilterTfs"] = ("Laukia TFS", "Pending TFS"),
        ["DashFilterOpen"] = ("Atviri darbai", "Open items"),
        ["DashFilterDone"] = ("Užbaigtos", "Done"),
        ["DashFilterAll"] = ("Visos", "All"),
        ["DashTileActive"] = ("Aktyvios užduotys", "Active tasks"),
        ["DashTileTfsFiles"] = ("Failai laukia TFS", "Files pending TFS"),
        ["DashTileOpenTests"] = ("Neatlikti testai", "Open tests"),
        ["DashTileDoneMonth"] = ("Užbaigta šį mėnesį", "Done this month"),
        ["DashNoResults"] = ("Nieko nerasta", "Nothing found"),
        ["DashResultsCount"] = ("Rasta: {0}", "Found: {0}"),
        ["DashSearchAll"] = ("Rodyti visose užduotyse ({0})", "Show in all tasks ({0})"),
        ["SecDashboardTasks"] = ("Užduočių būsena", "Task Status"),
        ["DashCopyContextTip"] = ("Kopijuoti kontekstą Claude", "Copy context for Claude"),
        ["LblTasksRoot"] = ("Užduočių aplankas (Task_<Nr>)", "Tasks folder (Task_<Nr>)"),
        ["PhTasksRoot"] = ("pvz. D:\\Tasks", "e.g. D:\\Tasks"),
        ["BtnOpenExternal"] = ("🚀 Atidaryti programoje", "🚀 Open Externally")
    };

    public string LocalizeStatus(TaskLifecycleStatus status) => status switch
    {
        TaskLifecycleStatus.New => this["Status_New"],
        TaskLifecycleStatus.InProgress => this["Status_InProgress"],
        TaskLifecycleStatus.Testing => this["Status_Testing"],
        TaskLifecycleStatus.Resolved => this["Status_Resolved"],
        TaskLifecycleStatus.Archived => this["Status_Archived"],
        _ => status.ToString()
    };

    public string LocalizePriority(TaskPriority priority) => priority switch
    {
        TaskPriority.Low => this["Prio_Low"],
        TaskPriority.Medium => this["Prio_Medium"],
        TaskPriority.High => this["Prio_High"],
        TaskPriority.Critical => this["Prio_Critical"],
        _ => priority.ToString()
    };

    public string[] GetLocalizedStatuses() => new[]
    {
        this["Status_New"],
        this["Status_InProgress"],
        this["Status_Testing"],
        this["Status_Resolved"],
        this["Status_Archived"]
    };

    public string[] GetLocalizedPriorities() => new[]
    {
        this["Prio_Low"],
        this["Prio_Medium"],
        this["Prio_High"],
        this["Prio_Critical"]
    };

    public string[] GetLocalizedSqlProviders() => new[]
    {
        this["SqlProv_Sybase12"],
        this["SqlProv_Sybase17"],
        this["SqlProv_MsSql"],
        this["SqlProv_Postgres"],
        this["SqlProv_Sqlite"]
    };

    public string[] GetLocalizedAiProviders() => new[]
    {
        this["AiProv_Claude"],
        this["AiProv_Gemini"],
        this["AiProv_OpenAi"],
        this["AiProv_Azure"],
        this["AiProv_Grok"],
        this["AiProv_DeepSeek"],
        this["AiProv_Ollama"]
    };
}
