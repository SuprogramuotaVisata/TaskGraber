# TaskGraber — darbas su git ir versijų išleidimas

Versija keliama ir leidimas daromas **automatiškai**, kai pakeitimai patenka į `main`.
Ranka reikia tik dirbti savo šakoje, padaryti commit, išsiųsti šaką ir sujungti pull request.

## 1. Kaip veikia automatika

Vienintelis versijos šaltinis — `src/TaskGraber.Maui/TaskGraber.csproj`:

| Laukas | Reikšmė | Pavyzdys |
|---|---|---|
| `ApplicationDisplayVersion` | Versija `MAJOR.MINOR.PATCH`, rodoma programoje ir leidimo pavadinime | `1.1.4` |
| `ApplicationVersion` | Build numeris, didėja kiekvienam leidimui | `5` |

Kai kas nors patenka į `main` (PR sujungimas arba tiesioginis push), GitHub Actions `Release` workflow:

1. Žiūri `csproj` versiją:
   - jei žyma `vX.Y.Z` jau yra (versija išleista) — pakelia **PATCH** (`1.1.4` → `1.1.5`), praleisdamas jau užimtas žymas;
   - jei žymos dar nėra (versiją pakėlėte ranka, pvz. į `1.2.0`) — naudoja ją tokią, kokia yra.
   - `ApplicationVersion` visada tampa didesnis už ankstesnio leidimo.
2. Paleidžia testus ir surenka vieną savarankišką `TaskGraber.exe` (`publish-single-exe.ps1`).
3. **Tik jei viskas pavyko:** įrašo commit `Release vX.Y.Z [skip release]` į `main`, sukuria žymą `vX.Y.Z` ir GitHub Release su `TaskGraber-X.Y.Z-win-x64.zip` ir `.sha256`.

Nepavykus testams ar surinkimui, niekas nepakeičiamas: nei versija, nei žyma, nei leidimas.

Leidimas **nedaromas**, kai:
- pakeisti tik `*.md` failai ar `docs/` aplankas;
- commit žinutėje yra `[skip release]`;
- surinkimo metu į `main` atkeliavo naujas commit — tada leidimą padaro to naujo commit paleidimas.

> **Svarbu:** žymų (`git tag`) ranka nekurkite ir `csproj` versijos kiekvienam leidimui nekeiskite — tai daro workflow.

## 2. Kasdienis darbas (pataisymas ar nauja funkcija)

```powershell
# 1. Atsinaujinkite main (jame gali būti workflow įrašytas versijos commit)
git switch main
git pull

# 2. Nauja šaka darbui
git switch -c fix/trumpas-aprasymas

# 3. Dirbkite, tada patikrinkite
dotnet build src/TaskGraber.Maui
dotnet test tests/TaskGraber.Tests

# 4. Commit
git add -A
git commit -m "Trumpai: kas pakeista ir kodėl"

# 5. Išsiųskite šaką
git push -u origin fix/trumpas-aprasymas

# 6. Atidarykite pull request
gh pr create --base main --fill
```

7. Peržiūrėkite PR GitHub'e ir spauskite **Merge pull request**.
8. Po sujungimo **Actions → Release** automatiškai išleidžia naują PATCH versiją (~6 min.).
   Eigą galima stebėti: `gh run watch` arba GitHub → Actions.
9. Atsinaujinkite vietinį `main`, kad gautumėte versijos commit:
   ```powershell
   git switch main
   git pull
   ```

Šakų pavadinimai: `fix/...` — pataisymai, `feature/...` — naujos funkcijos, `docs/...` — dokumentacija.

## 3. MINOR arba MAJOR leidimas

**Būdas A — per GitHub (rekomenduojama):**
GitHub → **Actions → Release → Run workflow** → šaka `main`, **bump** = `minor` (`1.1.4` → `1.2.0`) arba `major` (`1.1.4` → `2.0.0`).

Arba komandine eilute:
```powershell
gh workflow run Release --ref main -f bump=minor
```

**Būdas B — kartu su pakeitimais:** savo šakoje `csproj` faile nustatykite `ApplicationDisplayVersion` (pvz. `1.2.0`), padarykite commit ir PR. Sujungus workflow pamatys, kad `v1.2.0` dar nėra, ir išleis būtent ją.

## 4. Pakeitimas be naujo leidimo

Įrašykite `[skip release]` į commit žinutę (PR sujungimo atveju — į merge commit žinutę):
```powershell
git commit -m "Tvarkomi komentarai [skip release]"
```
Vien dokumentacijos (`*.md`, `docs/`) pakeitimai leidimo nepaleidžia ir be šios žymos.

## 5. Vietinis surinkimas (be leidimo)

```powershell
.\publish-single-exe.ps1
```
Paleidžia testus ir sukuria `dist\SingleFile\TaskGraber.exe`. Aplankas `dist\SingleFile\Data` (duomenų bazė) neištrinamas.

Surinkti GitHub'e be leidimo galima paleidus workflow iš kitos nei `main` šakos — ZIP lieka prie paleidimo kaip artefaktas 14 dienų:
```powershell
gh workflow run Release --ref fix/trumpas-aprasymas
```

## 6. Kai kas nepavyko

| Situacija | Ką daryti |
|---|---|
| Release workflow raudonas | `gh run view --log-failed` arba Actions → paleidimas. Pataisykite šakoje, sujunkite — bus naujas bandymas. Versija ir žyma nepakeistos. |
| „main pasikeitė surinkimo metu“ | Nieko — eilėje laukiantis paleidimas išleis versiją su naujausiu turiniu. |
| Leidime rasta klaida | Pataisykite ir sujunkite PR — išeis nauja PATCH versija. Senų žymų ir leidimų netrinkite. |
| `git pull` rodo konfliktą `TaskGraber.csproj` versijos eilutėse | Palikite didesnę versiją (iš `main`), tada `git add` ir tęskite. |
| Ranka sukurta žyma be leidimo (pvz. `v1.1.3`) | Galima palikti — workflow ją praleis. Ištrinti: `git push origin :refs/tags/v1.1.3` ir `git tag -d v1.1.3`. |

## 7. Atsisiuntimas ir atnaujinimas pas naudotoją

1. GitHub → **Releases** → naujausias `TaskGraber-X.Y.Z-win-x64.zip`.
2. Išskleiskite ir pakeiskite seną `TaskGraber.exe` nauju. Aplanko `Data` šalia exe **neliesti** — jame duomenų bazė `TaskGraber.mdb`.
3. Versija matoma **Nustatymai → Apie programą**.
