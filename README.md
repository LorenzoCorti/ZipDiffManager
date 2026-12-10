# ZipDiff Manager 0.1.0

Applicazione Windows WPF offline per applicare patch ZIP selettive. Nessuna libreria esterna necessaria. .NET 10 LTS, Windows x64 (Windows 10 solo nelle versioni supportate dal runtime; Windows 11). Il sorgente è fornito senza licenza di redistribuzione esplicita: aggiungerla prima di distribuire pubblicamente. L'app non richiede pagamenti o servizi online.

## Compilazione
Installare .NET 10 SDK su Windows. Dalla radice:

```powershell
dotnet build src/ZipDiff.App -c Release
dotnet run --project tests/ZipDiff.Tests -c Release
dotnet run --project src/ZipDiff.App
dotnet publish src/ZipDiff.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o portable
```

Il file `portable/ZipDiffManager.exe` è l'eseguibile previsto. Il runtime viene incluso e può estrarre componenti nativi nella cache temporanea .NET. Non serve installare .NET sul PC finale. Non è firmato digitalmente.

## GitHub
Creare un repository vuoto, caricare tutti i file (inclusa `.github`), aprire Actions e avviare Compilazione e test. Scaricare l'artifact Windows dopo esito positivo. Per una release, creare e pubblicare il tag `v0.1.0` (ad esempio `git tag v0.1.0` e `git push origin v0.1.0`). Il workflow crea la release con ZIP ed EXE. La versione della release deriva dal tag; aggiornare anche il valore del progetto e il titolo GUI nelle versioni successive.

## Utilizzo
Selezionare ZIP e destinazione, analizzare, confermare l'eventuale rimozione della radice comune, controllare le differenze e le selezioni, applicare. Lo storico consente il ripristino. Conservare i backup in `%LOCALAPPDATA%/ZipDiffManager/backups`; non modificarne manualmente i manifest. I file locali non presenti nello ZIP non vengono toccati. I file nuovi e modificati sono preselezionati. Il backup è obbligatorio in questa versione. In caso di conflitto il ripristino si arresta; non esiste sovrascrittura forzata. Le directory vuote create possono rimanere dopo il ripristino.

## Struttura
- `src/ZipDiff.Core/Engine.cs`: modelli, validazione percorsi, confronto, backup, staging, applicazione e ripristino.
- `src/ZipDiff.Core/Diff.cs`: decodifica e allineamento righe.
- `src/ZipDiff.App`: interfaccia WPF e coordinamento operazioni asincrone.
- `tests/ZipDiff.Tests`: test di integrazione eseguibili senza framework esterni (exit code non zero se falliscono).

## Limiti e verifiche necessarie
Questa consegna non è stata compilata né eseguita: ambiente Linux senza SDK .NET. GitHub Actions è predisposto ma non è stato eseguito. Prima di usare su progetti reali, compilare e provare su copie di prova, inclusi file bloccati, annullamento, spazio insufficiente, ripristino e percorsi lunghi. Non è un sistema transazionale del filesystem: controlli dei link e hash riducono i rischi ma non eliminano gare con processi concorrenti; non utilizzare su directory modificate in contemporanea o non fidate. Non vi è isolamento da modifiche ostili ai manifest locali, né protezione completa da hard link e interruzioni improvvise di corrente. Il rollback può fallire e in tal caso preserva i backup e registra l'errore. I limiti ZIP sono 100.000 elementi, 1 GiB per file, 8 GiB totali dichiarati; letture decompresse sono limitate. Non è presente una verifica CRC indipendente dal runtime ZIP. Anteprima testo fino a 4 MB, UTF-8/UTF-16/UTF-32 con BOM (non supporta ancora ANSI senza BOM); per grandi numeri di righe il diff usa allineamento posizionale. CRLF/LF sono normalizzati solo nella vista. Il tema scuro è parziale. Mancano ancora syntax highlighting, diff intrariga, anteprima immagini, ricerca contenuto, solo-locali, inversione, MVVM completo, localizzazione tramite risorse, gestione multipla recenti e impostazioni avanzate. Lo storico mostra una sintesi e i dettagli sono nel manifest. Il visualizzatore usa una griglia allineata con scorrimento condiviso, non due editor modificabili. L'app non esegue il contenuto ZIP.
