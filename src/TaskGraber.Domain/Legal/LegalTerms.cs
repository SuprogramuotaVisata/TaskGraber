namespace TaskGraber.Domain.Legal;

/// <summary>
/// „Suprogramuota Visata“ ekosistemos Galutinio vartotojo licencinė sutartis (EULA v2026.11) ir papildomi
/// TaskGraber sutikimai (DI duomenų perdavimas, SQL vykdymo rizika). Struktūra — 9 punktai pagal
/// sv-licensing-and-portal 5 skyrių; tekstas suderintas su Voice it redakcija ir pritaikytas TaskGraber rizikoms.
/// </summary>
public static class LegalTerms
{
    /// <summary>Dabartinė EULA redakcija. Pakeitus — naudotojas privalo sutikti iš naujo.</summary>
    public const string CurrentEulaVersion = "2026.11";

    public const string RightsHolder = "„Suprogramuota visata“ / Dimitrijus Maslovas";
    public const string ContactEmail = "info.suprogramuotavisata@gmail.com";
    public const string Website = "coded-universe.com";

    public static string GetKeyWarning(bool en) => en
        ? "IMPORTANT: The Creator is NOT liable for any unforeseen effects caused by software operation, AI Agent usage, SQL script execution, unforeseen circumstances within the software product, or any harmful impact caused by third parties exploiting these products or AI Agent assistance."
        : "SVARBU: Produkto Kūrėjas NEATSAKO už jokį nenumatytą poveikį, kurį gali sukelti programos veikimas, DI Agento naudojimas, SQL skriptų vykdymas ar programiniame produkte nenumatytos aplinkybės, taip pat už bet kokį žalingą poveikį, jeigu jį sukėlė tretieji asmenys, pasinaudoję šiais Kūrėjo produktais arba DI Agento pagalba.";

    public static string GetEulaAgreementText(bool en) => en
        ? "I confirm that I have read and understood the End User License Agreement (EULA), including the disclaimers regarding AI Agent usage, SQL execution, unforeseen software circumstances and third-party actions, and I unconditionally agree to all terms."
        : "Patvirtinu, kad perskaičiau ir supratau Galutinio vartotojo licencinę sutartį (EULA), įskaitant atsakomybės ribojimo nuostatas dėl DI Agento naudojimo, SQL vykdymo, programiniame produkte nenumatytų aplinkybių bei trečiųjų asmenų veiksmų, ir besąlygiškai sutinku su visomis sąlygomis.";

    public static string GetAiDataConsentText(bool en) => en
        ? "I agree that task content I choose to send (descriptions, execution notes, file names and diffs, SQL scripts and results, screenshots) is transmitted to the selected external AI provider (Anthropic, Google, OpenAI, Microsoft Azure, xAI, DeepSeek) and processed under that provider's terms. I will not send personal data, passwords, API keys or confidential client data. Local Ollama processing does not require this consent."
        : "Sutinku, kad mano pasirinktas siųsti užduoties turinys (aprašymai, vykdymo pastabos, failų pavadinimai ir pokyčiai, SQL skriptai ir rezultatai, ekrano nuotraukos) būtų perduodamas pasirinktam išoriniam DI tiekėjui (Anthropic, Google, OpenAI, Microsoft Azure, xAI, DeepSeek) ir tvarkomas pagal to tiekėjo sąlygas. Įsipareigoju nesiųsti asmens duomenų, slaptažodžių, API raktų ar konfidencialių klientų duomenų. Vietiniam Ollama apdorojimui šis sutikimas nereikalingas.";

    public static string GetSqlRiskConsentText(bool en) => en
        ? "I acknowledge that SQL scripts are executed directly against the database specified in the connection profile. I will use test or development databases, I am solely responsible for any data changes or deletions (INSERT / UPDATE / DELETE / DDL), and I keep up-to-date backups."
        : "Suprantu, kad SQL skriptai vykdomi tiesiogiai ryšio profilyje nurodytoje duomenų bazėje. Naudosiu testines arba kūrimo duomenų bazes, pats atsakau už bet kokius duomenų pakeitimus ar ištrynimus (INSERT / UPDATE / DELETE / DDL) ir turiu naujausias atsargines kopijas.";

    public static string GetFullEulaText(bool en) => en ? FullEulaEn : FullEulaLt;

    private const string FullEulaEn =
        "END USER LICENSE AGREEMENT (EULA) — SUPROGRAMUOTA VISATA (CODED UNIVERSE) — TaskGraber\n" +
        "Revision v" + CurrentEulaVersion + " | Rights Holder & Creator: Suprogramuota visata / Dimitrijus Maslovas (" + ContactEmail + ", " + Website + ")\n\n" +
        "1. LICENSE GRANT & RESTRICTIONS\n" +
        "The Creator grants the User a limited, non-exclusive, non-transferable, non-sublicensable and revocable license to install and use the Software in accordance with this Agreement. Reverse engineering, decompilation, disassembly, modification of binary or source code, bypassing licensing mechanisms or unlawful use is strictly prohibited.\n\n" +
        "2. DISCLAIMER OF WARRANTIES (\"AS IS\" & \"AS AVAILABLE\")\n" +
        "THE SOFTWARE IS PROVIDED \"AS IS\" AND \"AS AVAILABLE\", WITHOUT WARRANTIES OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING WITHOUT LIMITATION WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE, ACCURACY, NON-INFRINGEMENT OR UNINTERRUPTED / ERROR-FREE OPERATION.\n\n" +
        "3. ARTIFICIAL INTELLIGENCE (AI) AGENT USAGE & UNFORESEEN EFFECTS\n" +
        "The Software may use built-in or external AI Agents (Anthropic Claude, Google Gemini, OpenAI, Microsoft Azure, xAI, DeepSeek, Ollama, etc.). AI models are probabilistic and may generate inaccurate, incomplete or misleading outputs (\"hallucinations\"), including incorrect code, SQL or task conclusions. THE CREATOR SHALL NOT BE LIABLE FOR ANY UNFORESEEN EFFECTS, ERRORS, DATA ALTERATION OR DAMAGES ARISING FROM AI AGENT USAGE. The User must independently review and verify (Human-in-the-Loop) all AI outputs before relying on or executing them.\n\n" +
        "4. UNFORESEEN SOFTWARE CIRCUMSTANCES & TECHNICAL RISKS\n" +
        "The Creator assumes no liability for any direct or indirect unforeseen effects, including data loss or corruption in the local task database, effects of SQL scripts executed against connected databases, incorrect Git / TFS diff results, file system or clipboard conflicts, OS / hardware incompatibilities, network interruptions, third-party API outages, latent software bugs or Force Majeure events.\n\n" +
        "5. THIRD-PARTY MISUSE & MALICIOUS EXPLOITATION\n" +
        "THE CREATOR SHALL NOT BE LIABLE FOR ANY HARMFUL, UNLAWFUL OR UNFORESEEN IMPACT, CYBER INCIDENTS, DATA BREACHES OR LOSSES CAUSED BY THIRD PARTIES USING, MISUSING OR EXPLOITING THE CREATOR'S PRODUCTS, API KEYS, DATABASE CONNECTIONS, INTERFACES OR AI AGENT ASSISTANCE (including unauthorized access, prompt injection, spoofing or unlawful content generation).\n\n" +
        "6. LIMITATION OF LIABILITY & MAXIMUM CAP\n" +
        "To the maximum extent permitted by applicable law, the Creator shall never be liable for indirect, incidental, special, punitive or consequential damages (lost profits, business interruption, loss of data or goodwill). The Creator's total cumulative liability for all claims shall not exceed the amount actually paid by the User to the Creator for the Software license during the three (3) months preceding the claim (or EUR 0.00 for free / personal versions).\n\n" +
        "7. INDEMNIFICATION (HOLD HARMLESS)\n" +
        "The User agrees to defend, indemnify and hold harmless the Creator from any third-party claims, damages, liabilities and legal expenses arising from the User's use of the Software or AI Agent, User content, executed SQL scripts or violation of this Agreement.\n\n" +
        "8. DATA BACKUPS, SECURITY & INTELLECTUAL PROPERTY\n" +
        "All intellectual property rights belong exclusively to the Creator. The User is solely responsible for safeguarding API keys, database credentials and devices, and for maintaining regular backups of the task database and connected databases.\n\n" +
        "9. TERMINATION, SEVERABILITY & GOVERNING LAW\n" +
        "Breach of any term automatically terminates this license. Unenforceable clauses shall not affect the remaining provisions. Governed by the laws of the Republic of Lithuania; disputes shall be resolved in the competent courts of the Republic of Lithuania.";

    private const string FullEulaLt =
        "GALUTINIO VARTOTOJO LICENCINĖ SUTARTIS (EULA) — SUPROGRAMUOTA VISATA — TaskGraber\n" +
        "Redakcija v" + CurrentEulaVersion + " | Kūrėjas ir teisių turėtojas: „Suprogramuota visata“ / Dimitrijus Maslovas (" + ContactEmail + ", " + Website + ")\n\n" +
        "1. LICENCIJOS SUTEIKIMAS IR NAUDOJIMO APRIBOJIMAI\n" +
        "Kūrėjas suteikia Naudotojui ribotą, neišskirtinę, neperleidžiamą, nesublicencijuojamą ir atšaukiamą licenciją diegti ir naudoti Programinę įrangą tik teisėtiems tikslams pagal šios Sutarties sąlygas. Griežtai draudžiama dekompiliuoti, apgręžti inžineriją (reverse engineering), modifikuoti kodą, apeiti licencijavimo apsaugą ar naudoti produktą neteisėtai veiklai.\n\n" +
        "2. GARANTIJŲ NEBUVIMAS („TOKIA, KOKIA YRA“ / „AS IS“)\n" +
        "PROGRAMINĖ ĮRANGA TEIKIAMA „TOKIA, KOKIA YRA“ („AS IS“) IR „TOKIA, KOKIA PRIEINAMA“, BE JOKIŲ TIESIOGINIŲ AR NETIESIOGINIŲ GARANTIJŲ DĖL TINKAMUMO KONKREČIAM TIKSLUI, TIKSLUMO, NEPERTRAUKIAMO VEIKIMO AR KLAIDŲ NEBUVIMO. Visą naudojimo ir suderinamumo riziką prisiima Naudotojas.\n\n" +
        "3. DIRBTINIO INTELEKTO (DI) AGENTO NAUDOJIMAS IR NENUMATYTAS POVEIKIS\n" +
        "Programinėje įrangoje gali būti naudojami integruoti ar trečiųjų šalių DI agentai (Anthropic Claude, Google Gemini, OpenAI, Microsoft Azure, xAI, DeepSeek, Ollama ir kt.). DI modeliai veikia tikimybiniu principu ir gali pateikti netikslius ar klaidinančius rezultatus („haliucinacijas“), įskaitant klaidingą kodą, SQL ar užduoties išvadas. KŪRĖJAS NEATSAKO UŽ JOKĮ NENUMATYTĄ POVEIKĮ, KLAIDAS AR ŽALĄ, KURIĄ SUKĖLĖ DI AGENTO NAUDOJIMAS. Naudotojas privalo pats peržiūrėti ir patikrinti (Human-in-the-Loop) visus DI rezultatus prieš juos naudodamas.\n\n" +
        "4. PROGRAMINIAME PRODUKTE NENUMATYTOS APLINKYBĖS IR TECHNINĖ RIZIKA\n" +
        "Kūrėjas neatsako už jokį tiesioginį ar netiesioginį nenumatytą poveikį, įskaitant duomenų praradimą ar sugadinimą vietinėje užduočių duomenų bazėje, prijungtose duomenų bazėse vykdytų SQL skriptų pasekmes, netikslius Git / TFS pokyčių rezultatus, failų sistemos ar iškarpinės konfliktus, operacinės sistemos ar įrangos nesuderinamumą, ryšio trikdžius, trečiųjų šalių API paslaugų sutrikimus, nenumatytas programines klaidas bei nenugalimos jėgos (Force Majeure) aplinkybes.\n\n" +
        "5. TREČIŲJŲ ASMENŲ VEIKSMAI IR ŽALINGO PASINAUDOJIMO ATSAKOMYBĖS RIBOJIMAS\n" +
        "KŪRĖJAS NEPRISIIMA JOKIOS ATSAKOMYBĖS UŽ JOKĮ ŽALINGĄ, NETEISĖTĄ AR NENUMATYTĄ POVEIKĮ, DUOMENŲ NUTEKĖJIMĄ, KIBERNETINIUS INCIDENTUS AR KITOKIUS NUOSTOLIUS, JEIGU JUOS SUKĖLĖ TRETIEJI ASMENYS, PASINAUDOJĘ ŠIAIS KŪRĖJO PRODUKTAIS, API RAKTAIS, DUOMENŲ BAZIŲ RYŠIAIS ARBA DI AGENTO PAGALBA (įskaitant nesankcionuotą prieigą, kenkėjiškas komandas / prompt injection, tapatybės klastojimą ar piktnaudžiavimą programos funkcijomis).\n\n" +
        "6. BENDRAS ATSAKOMYBĖS RIBOJIMAS IR MAKSIMALI RIBA\n" +
        "Didžiausia teisės aktų leidžiama apimtimi Kūrėjas neatsako už jokius netiesioginius, atsitiktinius, specialiuosius ar pasekminius nuostolius (negautą pelną, verslo sustabdymą, duomenų ar reputacijos praradimą). Maksimali bendra Kūrėjo atsakomybė visais atvejais ribojama suma, kurią Naudotojas faktiškai sumokėjo Kūrėjui už šio produkto licenciją per paskutinius 3 (tris) mėnesius (arba 0,00 EUR naudojant nemokamą versiją).\n\n" +
        "7. KŪRĖJO APSAUGA NUO PRETENZIJŲ (INDEMNIFICATION)\n" +
        "Naudotojas įsipareigoja apsaugoti Kūrėją ir atlyginti jam visus nuostolius bei teisines išlaidas dėl bet kokių trečiųjų šalių pretenzijų ar ieškinių, kylančių iš Naudotojo vykdomo Programinės įrangos ar DI agento naudojimo, Naudotojo turinio, vykdytų SQL skriptų arba šios Sutarties pažeidimo.\n\n" +
        "8. DUOMENŲ ATSARGINĖS KOPIJOS IR INTELEKTINĖ NUOSAVYBĖ\n" +
        "Visos autoriaus ir intelektinės nuosavybės teisės į Programinę įrangą priklauso Kūrėjui. Naudotojas privalo saugoti savo API raktus, duomenų bazių prisijungimo duomenis bei įrenginius ir reguliariai daryti užduočių bei prijungtų duomenų bazių atsargines kopijas.\n\n" +
        "9. GALIOJIMAS, ATSKIRIAMUMAS IR TAIKYTINA TEISĖ\n" +
        "Pažeidus šios Sutarties sąlygas, teisė naudoti Programinę įrangą pasibaigia automatiškai. Atskirų nuostatų negaliojimas nedaro negaliojančių likusių sąlygų. Sutarčiai taikoma Lietuvos Respublikos teisė, o ginčai sprendžiami kompetentingame Lietuvos Respublikos teisme.";
}
