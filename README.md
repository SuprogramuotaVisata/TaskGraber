# TaskGraber — Suprogramuota Visata (Coded Universe)

**TaskGraber** yra C# **.NET 10 MAUI** Windows darbalaukio aplikacija, skirta užduočių registravimui, vykdymo bei sprendimų kontroliavimui, Git/TFS `+++`/`---` Diff pokyčių analizei, testinių T-SQL užklausų vykdymui, DI agentų konsultacijoms ir greitai istorijos paieškai.

---

## Architektūra (DDD ir SOLID)

Sprendimas (`D:\Net\TaskGraber\TaskGraber.sln`) suprojektuotas pagal **Domain-Driven Design (DDD)** ir **SOLID** principus:

1. **`src/TaskGraber.Domain`** — grynas domeno sluoksnis:
   - Agregato šaknis `TaskRecord`, modifikuotų failų įrašai `TaskModifiedFileEntry`, dvejetainių priedų modelis `BinaryAttachmentBlob`, DI pokalbių žinutės `AiChatMessageRecord`, SQL testų įrašai `SqlTestExecutionRecord`, istorijos žurnalas `TaskHistoryEventRecord` ir `AppSettingsRecord`.
   - Atsskirtos SOLID sąsajos (`ITaskRepository`, `IBinaryAttachmentRepository`, `IAiChatRepository`, `ISqlExecutionRepository`, `ITaskHistoryRepository`, `ISettingsRepository`, `IObjectBoxDatabaseInspector`, `IDiffService`, `ISqlTestRunnerService`, `IAiAgentClientService`, `IMarkdownTaskExporter`).
   - Reaktyvus dvikalbis **LT / EN** vertimų modulis (`LocalizationManager`).
2. **`src/TaskGraber.Application`** — aplikacijos ir verslo scenarijų sluoksnis:
   - `TaskWorkspaceService` — failų bazinių versijų fiksavimas, buferio (Clipboard) vaizdų apdorojimas ir daugiakriterinė istorijos paieška su analitikos rodikliais.
   - `MarkdownTaskExporterService` — struktūrizuoto `Task_Nr<Tasko numeris>.md` generavimas (YAML frontmatter DI agentams + lentelės, T-SQL skriptai, CSV rezultatai, eksportuotų ekranvaizdžių keliai ir `- [x]` / `- [ ]` darbų sąrašai).
3. **`src/TaskGraber.Infrastructure`** — duomenų saugyklos ir išorinės integracijos:
   - `ObjectBoxNoSqlStore` — `objectbox-db` NoSQL dokumentų ir dvejetainių (`byte[]`) paveiksliukų / failų saugykla su SHA-256 vientisumo kontrole.
   - `GitTfsDiffService` — automatinis projekto atpažinimas ir spalvotų `+++` / `---` pokyčių skaičiavimas lyginant su `Git HEAD` arba išsaugotu baziniu snapshot'u.
   - `MultiProviderSqlRunnerService` — **Sybase SQL Anywhere 12** (Default), **Sybase SQL Anywhere 17**, **Microsoft SQL Server**, **PostgreSQL** ir **SQLite** T-SQL vykdymas bei CSV eksportas.
   - `AiAgentClientService` — **Claude (Default)** su Microsoft el. pašto SSO / instaliuotu `claude` CLI agentu arba API raktu, taip pat **Google Gemini**, **OpenAI**, **Azure Microsoft AI**, **xAI Grok**, **DeepSeek** ir **Ollama**.
4. **`src/TaskGraber.Maui`** — „Suprogramuota Visata“ dizaino sistemos UI sluoksnis:
   - Dark / Light temos pagal **WCAG 2.1 AAA** kontrasto reikalavimus ir `.keep-dark` inžineriniai kodo blokai.
   - Visose formose UI elementai sugrupuoti į suskleidžiamus blokus (`CollapsibleSectionCard`) su perjungimu tarp **Kortelių (`Cards`)** ir **Lentelės (`Table`)** vaizdo.
5. **`tests/TaskGraber.Tests`** — automatiniai xUnit testai.

---

## Vieno failo (`Self-Contained Single-File EXE`) surinkimas

```powershell
pwsh -ExecutionPolicy Bypass -File .\publish-single-exe.ps1
```

Galutinis savarankiškas vykdomasis failas sugeneruojamas adresu:
`D:\Net\TaskGraber\dist\SingleFile\TaskGraber.exe`

---

## Versijos išleidimas (GitHub Releases)

Vienintelis versijos šaltinis — `src/TaskGraber.Maui/TaskGraber.csproj` (`ApplicationDisplayVersion`, `ApplicationVersion`).

1. Pakelkite `ApplicationDisplayVersion` (pvz. `1.1.0`) ir `ApplicationVersion` (build numeris +1), padarykite commit.
2. Sukurkite ir išsiųskite žymą:
   ```powershell
   git tag v1.1.0
   git push origin main v1.1.0
   ```
3. GitHub Actions (`.github/workflows/release.yml`) patikrina, ar žyma sutampa su csproj versija, paleidžia testus, surenka vieną savarankišką `TaskGraber.exe` ir sukuria Release su `TaskGraber-1.1.0-win-x64.zip` bei `.sha256`.

Rankinis surinkimas be Release: **Actions → Release → Run workflow** (ZIP lieka kaip artefaktas 14 dienų).

## Naudojimas be diegimo (pvz. darbo kompiuteryje)

1. Atsisiųskite ZIP iš Releases ir išarchyvuokite, pvz. į `%LOCALAPPDATA%\Programs\TaskGraber\` (administratoriaus teisių nereikia).
2. Jei SmartScreen rodo „Nežinomas leidėjas“ — „Daugiau informacijos → Vis tiek paleisti“, arba `Unblock-File .\TaskGraber.exe`.
3. **Duomenys šalia exe:** paleidus automatiškai sukuriamas aplankas `Data` šalia `TaskGraber.exe`, jame — duomenų bazė `TaskGraber.mdb` ir Markdown eksportai (tinka USB atmintukui, disko raidės pasikeitimas netrukdo). Jei šalia exe rašyti negalima, naudojamas `%LOCALAPPDATA%\SuprogramuotaVisata\TaskGraber\Data`. Senesnių versijų `objectbox-db\data.mdb` pirmą kartą nukopijuojama automatiškai. Aktyvi vieta matoma **Nustatymai → Apie programą**.
