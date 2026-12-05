TaskGraber — Suprogramuota visata
=================================

Vienas savarankiškas TaskGraber.exe (Windows 10/11 x64). Diegti nieko nereikia: .NET 10 ir Windows App SDK
yra pačiame faile. Administratoriaus teisių nereikia.

PALEIDIMAS
1. Išarchyvuokite ZIP, pvz. į  %LOCALAPPDATA%\Programs\TaskGraber\
2. Jei Windows SmartScreen rodo „Nežinomas leidėjas“: „Daugiau informacijos“ → „Vis tiek paleisti“.
   Arba prieš paleidimą PowerShell:  Unblock-File .\TaskGraber.exe
3. Paleiskite TaskGraber.exe

DUOMENŲ SAUGOJIMAS
Pirmą kartą paleidus, šalia TaskGraber.exe automatiškai sukuriamas aplankas „Data“:
      TaskGraber\
        TaskGraber.exe
        Data\
          TaskGraber.mdb        (duomenų bazė)
          MarkdownExports\
Programą su duomenimis galima nešiotis USB atmintuke ar kopijuoti tarp kompiuterių. Disko raidės pasikeitimas
netrukdo. Jei šalia exe rašyti negalima (pvz. Program Files), naudojama
  %LOCALAPPDATA%\SuprogramuotaVisata\TaskGraber\Data
Senesnių versijų duomenų bazė (%LOCALAPPDATA%\SuprogramuotaVisata\TaskGraber\objectbox-db) pirmą kartą
nukopijuojama į Data\TaskGraber.mdb automatiškai; originalas paliekamas.

ATNAUJINIMAS
Pakeiskite TaskGraber.exe nauja versija. Aplanko „Data“ neliesti.

PATIKRA
Šalia ZIP Release puslapyje yra .sha256 failas. PowerShell:
    (Get-FileHash .\TaskGraber-<versija>-win-x64.zip -Algorithm SHA256).Hash

© 2026 Suprogramuota visata. Naudojimas pagal licencinę sutartį (EULA), rodomą pirmo paleidimo metu.
info.suprogramuotavisata@gmail.com • coded-universe.com
