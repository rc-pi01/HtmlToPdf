# HtmlToPdf - Guida all'utilizzo

Libreria per la conversione di contenuti HTML in PDF utilizzando Chrome/Chromium in modalità headless.

È disponibile in **due versioni** con la stessa API pubblica: **.NET Framework 4.8** e **.NET 10** (Windows). Il codice sorgente è condiviso; la versione da referenziare dipende dal target dell'applicazione host.

## Indice

- [Requisiti](#requisiti)
- [Configurazione iniziale](#configurazione-iniziale)
- [Metodi principali](#metodi-principali)
  - [CreatePdf](#createpdf---salvataggio-su-file)
  - [CreatePdfStream](#createpdfstream---salvataggio-su-memorystream)
  - [CreatePdfBatch](#createpdfbatch---generazione-batch)
- [Opzioni di configurazione](#opzioni-di-configurazione)
  - [MarginOptions](#marginoptions---margini-pagina)
  - [NavigationOptions](#navigationoptions---opzioni-di-navigazione)
  - [WaitUntilNavigation](#waituntilnavigation---condizioni-di-attesa)
- [Gestione del ciclo di vita di Chrome](#gestione-del-ciclo-di-vita-di-chrome)
- [Esempi pratici](#esempi-pratici)
- [Uso diretto di HtmlToPdfConverter](#uso-diretto-di-htmltopdfconverter)
  - [PdfOptions](#pdfoptions)
- [Guida all'utilizzo per ambiente](#guida-allutilizzo-per-ambiente)
  - [Utilizzo in applicazioni Windows Forms](#utilizzo-in-applicazioni-windows-forms)
  - [Utilizzo in applicazioni ASP.NET 4.8](#utilizzo-in-applicazioni-aspnet-48)
  - [Utilizzo in applicazioni ASP.NET Core (.NET 10) su IIS](#utilizzo-in-applicazioni-aspnet-core-net-10-su-iis)
- [Note importanti](#note-importanti)
- [Formato carta](#formato-carta)
- [Unità di misura per i margini](#unità-di-misura-per-i-margini)
- [Note tecniche](#note-tecniche)
- [Test automatici](#test-automatici)
- [Modifiche della versione 1.6.0](#modifiche-della-versione-160)

---

## Requisiti

### Framework

La libreria è compilabile per due target:

| Versione | Progetto | Output | Compilazione |
|----------|----------|--------|--------------|
| **.NET Framework 4.8** | `HtmlToPdf.csproj` | `bin\HtmlToPdf.dll` | `Compila.bat` |
| **.NET 10** (Windows) | `HtmlToPdf.Net10.csproj` | `bin10\HtmlToPdf.dll` | `CompilaNet10.bat` |

- **.NET Framework 4.8**: compatibile con applicazioni **Windows Forms**, **WPF**, **Console** e **ASP.NET 4.8** (WebForms, MVC).
- **.NET 10**: compatibile con applicazioni **Console**, **Windows Forms**, **WPF** e **ASP.NET Core** su Windows.

> **Nota**: le due DLL non sono intercambiabili. Un'applicazione .NET Framework 4.8 deve referenziare `bin\HtmlToPdf.dll`; un'applicazione .NET 10 deve referenziare `bin10\HtmlToPdf.dll`.

### Ambienti di esecuzione

Salvo indicazione esplicita contraria, ogni versione della DLL deve funzionare **senza differenze** in entrambi gli ambienti:

- **applicazioni Windows** (Windows Forms, WPF, Console, servizi), eseguite con l'utente interattivo;
- **applicazioni web su IIS** (ASP.NET 4.8 WebForms/MVC per la DLL 4.8, ASP.NET Core in-process/out-of-process per la DLL .NET 10), eseguite con l'identità dell'Application Pool.

Ogni modifica va valutata per entrambi. In particolare, sotto IIS:

- l'utente dell'Application Pool di norma **non può scrivere** in `Program Files`, nella cartella del sito o nel profilo di altri utenti: la libreria scrive solo nella cartella temporanea del processo (`Path.GetTempPath()`);
- **non c'è sessione interattiva**: nessuna finestra, nessun prompt; Chrome è sempre headless;
- il processo w3wp.exe può essere **riciclato o terminato in qualsiasi momento**, anche con più processi attivi in parallelo (riciclo sovrapposto, web garden): Chrome non deve sopravvivergli (vedi [Chiusura garantita di Chrome](#chiusura-garantita-di-chrome)) e la pulizia non deve toccare i Chrome degli altri processi;
- in ASP.NET 4.8 il codice asincrono delle pagine va registrato con `RegisterAsyncTask` (vedi [Esempio 11](#esempio-11-utilizzo-in-pagina-aspnet-webforms-aspx)).

### Versione

Versione corrente: **1.6.0** (identica per le due DLL).

- Il numero di versione è definito in `AssemblyInfo.cs` (.NET Framework 4.8) e nelle proprietà `Version`, `AssemblyVersion` e `FileVersion` di `HtmlToPdf.Net10.csproj` (.NET 10). I due progetti devono avere sempre lo stesso numero di versione.
- **Il numero di versione si cambia solo su indicazione esplicita** del responsabile della libreria. Non va modificato in automatico, nemmeno a seguito di correzioni o nuove funzionalità.

### Browser
- **Google Chrome** o **Chromium** installato nel sistema
- In alternativa, è possibile utilizzare **chrome-headless-shell.exe** (versione standalone)

### Dipendenze
- **Newtonsoft.Json** (Json.NET) - per la comunicazione con Chrome DevTools Protocol

---

## Configurazione iniziale

Prima di utilizzare la libreria, è necessario configurare il percorso di Chrome.

### Ricerca automatica di Chrome

```csharp
// Cerca Chrome nel sistema e imposta automaticamente il percorso
// Il primo parametro è il percorso opzionale di chrome-headless-shell
// Il secondo parametro (NoChange=true) evita di sovrascrivere se già impostato
string ChromePath = HtmlToPdf.FindAndSetChromePath("", true);

if (string.IsNullOrEmpty(ChromePath))
{
    Console.WriteLine("Chrome non trovato nel sistema!");
}
```

Ordine di ricerca (`FindChromePath`, usato da `FindAndSetChromePath`): `chrome-headless-shell.exe` nella cartella indicata, percorso registrato in `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe`, `C:\Program Files\Google\Chrome\Application`, `C:\Program Files (x86)\Google\Chrome\Application`, `%LOCALAPPDATA%\Google\Chrome\Application` dell'utente corrente. `FindChromePath` restituisce il percorso trovato senza impostarlo; con `NoChange = true`, `FindAndSetChromePath` non modifica un percorso già impostato.

### Impostazione manuale del percorso

```csharp
// Impostazione diretta del percorso
HtmlToPdf.LocalChromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
```

### Utilizzo di chrome-headless-shell

```csharp
// Se si utilizza chrome-headless-shell, specificare la directory che lo contiene
// Può essere scaricato da: https://googlechromelabs.github.io/chrome-for-testing/#stable
string ChromiumPath = @"C:\Program Files\ChromeHeadlessShell";
HtmlToPdf.FindAndSetChromePath(ChromiumPath, true);
```

---

## Metodi principali

### CreatePdf - Salvataggio su file

Converte HTML o URL in PDF e salva direttamente su file.

#### Versione sincrona

```csharp
bool CreatePdf
(
    string TxtHtml,           // Contenuto HTML da convertire (oppure stringa vuota)
    string TxtUrl,            // URL da convertire (oppure null/stringa vuota)
    string BaseUrl,           // URL base per risolvere percorsi relativi (opzionale)
    bool ChkLandscape,        // true = orientamento orizzontale, false = verticale
    MarginOptions Margini,    // Margini della pagina (null per default)
    string PdfFile,           // Percorso del file PDF di output
    out string MsgErr         // Messaggio di errore in caso di fallimento
)
```

#### Versione sincrona con NavigationOptions

```csharp
bool CreatePdf
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    NavigationOptions NavOptions,  // Opzioni di navigazione personalizzate
    string PdfFile,
    out string MsgErr
)
```

#### Versione asincrona

```csharp
async Task<Tuple<bool, string>> CreatePdfAsync
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    string PdfFile
)

async Task<Tuple<bool, string>> CreatePdfAsync
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    NavigationOptions NavOptions,
    string PdfFile
)
```

> **Valore di ritorno**: `Item1` indica il successo dell'operazione (`true` = successo, `false` = errore), `Item2` contiene il messaggio di errore in caso di fallimento (stringa vuota se successo).

Regole comuni a `CreatePdf`, `CreatePdfStream` e `CreatePdfBatch`:

- se sono indicati sia `TxtHtml` sia `TxtUrl`, viene convertito **`TxtHtml`**; se sono entrambi vuoti la conversione fallisce;
- `TxtUrl` deve essere un URL assoluto con schema `http`, `https`, `file`, `data` o `about`;
- formato carta **A4**, sfondi stampati, margini 10 mm se `Margini` è `null`, attesa `Networkidle0` se `NavOptions` è `null`;
- i metodi sincroni eseguono internamente la versione asincrona su un thread del pool: si possono chiamare anche da un thread con `SynchronizationContext` (UI, ASP.NET) senza rischio di deadlock, ma bloccano il thread chiamante fino al termine.

`CreatePdf` scrive il file in modo atomico: se la conversione o la scrittura falliscono, un eventuale file preesistente con lo stesso nome resta intatto (vedi [Note importanti](#note-importanti), punto 12).

---

### CreatePdfStream - Salvataggio su MemoryStream

Converte HTML o URL in PDF e restituisce il risultato in un MemoryStream.

#### Versione sincrona

```csharp
bool CreatePdfStream
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    MemoryStream MS,          // MemoryStream di destinazione
    out string MsgErr
)
```

#### Versione sincrona con NavigationOptions

```csharp
bool CreatePdfStream
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    NavigationOptions NavOptions,
    MemoryStream MS,
    out string MsgErr
)
```

#### Versione asincrona

```csharp
async Task<Tuple<bool, string>> CreatePdfStreamAsync
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    MemoryStream MS
)

async Task<Tuple<bool, string>> CreatePdfStreamAsync
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    NavigationOptions NavOptions,
    MemoryStream MS
)
```

> **Valore di ritorno**: `Item1` indica il successo dell'operazione (`true` = successo, `false` = errore), `Item2` contiene il messaggio di errore in caso di fallimento (stringa vuota se successo).

In caso di successo `MS` contiene **solo** il PDF (l'eventuale contenuto precedente viene eliminato) ed è posizionato all'inizio; se la conversione fallisce `MS` non viene modificato (se invece fallisce la scrittura nello stream stesso, il suo contenuto non è utilizzabile). `MS` deve essere espandibile: un `MemoryStream` creato su un array di byte fisso produce un errore.

---

### CreatePdfBatch - Generazione batch

Genera più PDF in sequenza utilizzando un'unica istanza di Chrome (più efficiente).

#### Versione sincrona

```csharp
bool CreatePdfBatch
(
    List<PdfData> PdfList,    // Lista di PDF da generare
    out string MsgErr         // Primo errore riscontrato
)
```

#### Versione asincrona

```csharp
async Task<Tuple<bool, string>> CreatePdfBatchAsync
(
    List<PdfData> PdfList
)
```

> **Valore di ritorno**: `Item1` indica il successo globale (`true` solo se tutti i PDF sono stati generati), `Item2` contiene il primo messaggio di errore riscontrato (stringa vuota se tutti i PDF sono stati generati con successo). I risultati individuali sono disponibili nelle proprietà `Success` e `MsgErr` di ogni elemento `PdfData`.

Comportamento del batch:

- gli elementi vengono elaborati in sequenza con lo stesso Chrome; l'errore di un elemento (pagina non trovata, timeout di attesa, ecc.) non interrompe gli altri;
- se invece Chrome si chiude o diventa inutilizzabile durante il batch, gli elementi non ancora elaborati vengono marcati come falliti con il messaggio `Interruzione batch: Chrome non risponde.`; la chiamata successiva riavvia Chrome;
- un elemento `null` nella lista viene segnalato nel messaggio globale (`Errore PDF #n: elemento nullo.`) e saltato;
- se Chrome non può essere avviato, il messaggio d'errore viene copiato in ogni elemento.

#### Classe PdfData

```csharp
public class PdfData
{
    public string TxtHtml = "";           // Contenuto HTML
    public string TxtUrl = "";            // URL da convertire
    public string BaseUrl = "";           // URL base
    public bool Landscape = false;        // Orientamento
    public MarginOptions Margins = null;  // Margini
    public NavigationOptions NavOptions = null;  // Opzioni navigazione
    public MemoryStream MS = null;        // Input/Output: stream del PDF (vedi nota)
    public string MsgErr = "";            // Output: messaggio errore
    public bool Success = false;          // Output: esito conversione
}
```

> **Nota sul campo `MS`**: Il campo `MS` può essere usato in due modi:
> - **`null` (consigliato)**: La libreria crea automaticamente un nuovo `MemoryStream` per ogni PDF generato
> - **MemoryStream esistente**: Se si passa un `MemoryStream` già creato, la libreria lo svuota (`SetLength(0)`) e vi scrive il PDF
>
> **Importante**: Lo sviluppatore è responsabile del `Dispose()` dei `MemoryStream` contenuti nei `PdfData` dopo l'uso. La libreria non dispone automaticamente gli stream per permettere l'accesso ai dati generati.

---

## Opzioni di configurazione

### MarginOptions - Margini pagina

Definisce i margini della pagina PDF. I valori possono essere specificati con diverse unità di misura.

#### Unità supportate

| Unità | Esempio | Descrizione |
|-------|---------|-------------|
| px | "20px" | Pixel |
| mm | "10mm" | Millimetri |
| cm | "2.5cm" | Centimetri |
| in | "1in" | Pollici |
| pt | "12pt" | Punti tipografici (1/72 di pollice) |
| pc | "1pc" | Pica (1/6 di pollice) |
| (nessuna) | "20" | Interpretato come pixel |

> Valori ammessi: numero non negativo (separatore decimale `.` o `,`) seguito facoltativamente da una delle unità indicate; `null` o stringa vuota valgono 0. Un valore negativo, non numerico o con unità non supportata (es. `"1em"`, `"5%"`) fa **fallire la conversione** con un messaggio che indica il margine errato.

#### Costruttori

```csharp
// Margini predefiniti (10 pixel su tutti i lati)
var margini = new MarginOptions();

// Stesso valore per tutti i lati
var margini = new MarginOptions("20mm");

// Valori specifici per ogni lato (Top, Right, Bottom, Left)
var margini = new MarginOptions("15mm", "20mm", "15mm", "20mm");
```

> **Nota sui default**: Il costruttore `MarginOptions()` senza parametri imposta 10 **pixel** su tutti i lati. Tuttavia, quando si passa `null` come parametro `Margini` ai metodi `CreatePdf`/`CreatePdfStream`, la libreria utilizza internamente 10 **millimetri** su tutti i lati (vedi [Note importanti](#note-importanti)).

#### Proprietà statiche

```csharp
// Margini standard per documenti (20mm su tutti i lati)
MarginOptions.Default

// Nessun margine
MarginOptions.None
```

---

### NavigationOptions - Opzioni di navigazione

Controlla il comportamento di attesa durante il caricamento della pagina.

> **Nota importante**: Se non si specifica `NavigationOptions` nei metodi `CreatePdf`/`CreatePdfStream`, la libreria utilizza automaticamente `WaitUntil = Networkidle0` come default (più sicuro per pagine dinamiche).

#### Proprietà

| Proprietà | Tipo | Default | Descrizione |
|-----------|------|---------|-------------|
| `Timeout` | int | 30000 | Timeout generale in millisecondi |
| `WaitUntil` | WaitUntilNavigation[] | Load | Condizioni di attesa per la navigazione |
| `WaitForSelector` | string | null | Selettore CSS da attendere |
| `WaitForSelectorTimeout` | int | 30000 | Timeout per WaitForSelector |
| `WaitForFunction` | string | null | Espressione JavaScript che deve restituire true |
| `WaitForFunctionTimeout` | int | 30000 | Timeout per WaitForFunction |
| `WaitForJavaScriptIdle` | bool | false | Attende che JavaScript sia inattivo |
| `JavaScriptIdleTime` | int | 500 | Tempo di inattività JS per considerare la pagina pronta |
| `JavaScriptIdleTimeout` | int | 10000 | Timeout massimo per WaitForJavaScriptIdle |

Vincoli: `Timeout`, `WaitForSelectorTimeout`, `WaitForFunctionTimeout` e `JavaScriptIdleTimeout` devono essere maggiori di zero (i timeout di selettore, funzione e idle sono verificati solo se la rispettiva attesa è attiva), `JavaScriptIdleTime` non può essere negativo. Un valore non valido fa fallire la conversione. Se `WaitForSelector` o `WaitForFunction` non sono soddisfatti entro il timeout la conversione fallisce; se scade `JavaScriptIdleTimeout` la generazione procede comunque. Tutti i timeout sono in millisecondi; un singolo comando inviato a Chrome non può comunque durare più di 180 secondi.

> **Nota sul default di `WaitUntil`**: Il costruttore `NavigationOptions` imposta `WaitUntil = Load` come default. Tuttavia, quando si passa `null` come `NavigationOptions` ai metodi `CreatePdf`/`CreatePdfStream`, la libreria utilizza automaticamente `WaitUntil = Networkidle0`, che è più sicuro per pagine con contenuti dinamici.

#### Esempio

```csharp
var navOptions = new NavigationOptions
{
    WaitUntil = new[] { WaitUntilNavigation.Networkidle0 },
    WaitForFunction = "window.pdfReady === true",
    WaitForFunctionTimeout = 10000
};
```

---

### WaitUntilNavigation - Condizioni di attesa

Enum che definisce quando considerare completata la navigazione.

| Valore | Descrizione |
|--------|-------------|
| `Load` | Attende l'evento 'load' del browser |
| `DOMContentLoaded` | Attende l'evento 'DOMContentLoaded' |
| `Networkidle0` | Attende che non ci siano connessioni di rete per 500ms |
| `Networkidle2` | Attende che ci siano al massimo 2 connessioni di rete per 500ms |

**Consiglio**: Per pagine con contenuti dinamici (grafici, AJAX), utilizzare `Networkidle0`.

---

## Gestione del ciclo di vita di Chrome

La libreria gestisce automaticamente Chrome, riutilizzandolo tra le conversioni per migliorare le prestazioni.

### Come funziona il riutilizzo di Chrome

Quando si genera un PDF, la libreria:
1. **Avvia Chrome** (se non è già in esecuzione)
2. **Genera il PDF**
3. **Mantiene Chrome attivo** per un certo periodo, in attesa di altre richieste
4. **Chiude Chrome automaticamente** se non arrivano nuove richieste entro il timeout

Questo comportamento migliora notevolmente le prestazioni: avviare Chrome richiede tempo (1-2 secondi), quindi riutilizzarlo per più conversioni consecutive è molto più veloce.

### Chiusura garantita di Chrome

Ogni processo Chrome avviato dalla libreria viene assegnato, subito dopo l'avvio, a un **Job Object di Windows** con l'opzione *kill on job close*. Il job appartiene al processo che ha avviato Chrome (l'applicazione Windows o w3wp.exe):

- alla chiusura normale (`Shutdown`, idle timeout, `Dispose`, fine applicazione) la libreria chiude il job e Windows termina Chrome con tutti i suoi processi figli;
- se il processo host termina in modo anomalo (crash, Task Manager, riciclo forzato di IIS) **senza eseguire alcun codice di chiusura**, Windows chiude comunque il job e quindi Chrome: non restano processi Chrome orfani.

Il meccanismo è verificato sia in processi a 64 bit sia a 32 bit (ad esempio un Application Pool con "Abilita applicazioni a 32 bit"). Se il job non può essere creato (caso raro, ad esempio per restrizioni dell'ambiente), la libreria continua a funzionare e la chiusura resta affidata a `Shutdown` e agli handler di fine applicazione, come nelle versioni precedenti. In ogni caso `taskkill /T` viene usato solo mentre l'handle del processo Chrome è ancora aperto, così da non poter mai colpire un processo estraneo con lo stesso PID.

Chrome viene avviato con `--log-level=3` e **senza** `--disable-software-rasterizer`: con quell'opzione, insieme a `--disable-gpu`, il processo GPU falliva a ogni avvio e Chrome scriveva errori in `debug.log` nella cartella del proprio eseguibile (ad esempio `C:\Program Files\ChromeHeadlessShell\debug.log`), che cresceva senza limiti.

### Configurazione del timeout di inattività

Il timeout di inattività determina **quanto tempo Chrome rimane attivo** dopo l'ultima conversione, in attesa di nuove richieste.

```csharp
// Valore di default: 60 secondi (60000 millisecondi)
// Chrome rimane attivo per 1 minuto dopo l'ultima conversione
HtmlToPdf.IdleTimeoutMs = 60000;

// Esempio: aumentare a 5 minuti per applicazioni con conversioni frequenti
HtmlToPdf.IdleTimeoutMs = 300000;

// Esempio: ridurre a 10 secondi per risparmiare memoria
HtmlToPdf.IdleTimeoutMs = 10000;

// Esempio: disabilitare il riutilizzo (Chrome viene chiuso dopo ogni conversione)
// Utile se si genera un solo PDF e si vuole liberare subito la memoria
HtmlToPdf.IdleTimeoutMs = 0;
```

**Consigli per la scelta del timeout:**

| Scenario | Timeout consigliato | Motivo |
|----------|---------------------|--------|
| Applicazione web con molte richieste | 2-5 minuti (120000-300000) | Chrome rimane pronto, conversioni veloci |
| Applicazione desktop con uso occasionale | 30-60 secondi (30000-60000) | Buon compromesso tra velocità e memoria |
| Singola conversione batch | 0 | Chiude Chrome subito dopo, libera risorse |
| Server con poca memoria | 10-30 secondi (10000-30000) | Libera memoria più rapidamente |

### Comportamento con timeout = 0 (riutilizzo disabilitato)

Quando si imposta `IdleTimeoutMs = 0`, il riutilizzo di Chrome viene **completamente disabilitato**:

1. **Ad ogni conversione**: viene avviata una **nuova istanza di Chrome**
2. **Dopo ogni conversione**: Chrome viene **chiuso immediatamente**
3. **Nessun pool**: non viene mantenuta alcuna istanza in memoria

```csharp
// Disabilita completamente il riutilizzo di Chrome
HtmlToPdf.IdleTimeoutMs = 0;

// Da questo momento, ogni chiamata a CreatePdf/CreatePdfStream:
// 1. Avvia Chrome (1-2 secondi)
// 2. Genera il PDF
// 3. Chiude Chrome immediatamente
```

Anche senza pool restano validi eventi e stato: per ogni conversione vengono notificati `ChromeStarted` (all'avvio) e `ChromeIdleShutdown` (alla chiusura), `IsChromeActive` è `true` mentre la conversione è in corso e `Shutdown()` chiude anche il Chrome della conversione in corso, compreso uno ancora in fase di avvio: la conversione termina con un errore. Se `IdleTimeoutMs` viene portato a 0 mentre una conversione usa il Chrome del pool, Chrome viene chiuso al termine di quella conversione.

#### Vantaggi e svantaggi in ASP.NET 4.8

| Aspetto | Timeout = 0 (no riutilizzo) | Timeout > 0 (con riutilizzo) |
|---------|----------------------------|------------------------------|
| **Memoria** | Liberata subito dopo ogni PDF | Chrome occupa ~100-200 MB finché attivo |
| **Velocità** | Lenta: +1-2 sec per ogni PDF | Veloce: Chrome già pronto |
| **Riciclo App Pool** | Nessun problema | Chrome viene chiuso automaticamente |
| **Richieste simultanee** | Ogni richiesta avvia/chiude Chrome (serializzate) | Richieste serializzate, Chrome condiviso |
| **Stabilità** | Ogni PDF parte "pulito" | Possibili memory leak su uso prolungato |

#### Quando usare timeout = 0 in ASP.NET 4.8

**Consigliato** quando:
- Si generano PDF **raramente** (poche volte al giorno)
- Il server ha **poca memoria RAM** disponibile
- Si verificano **problemi di stabilità** con Chrome attivo a lungo
- Si vuole **massima pulizia** delle risorse dopo ogni operazione

**Sconsigliato** quando:
- Si generano **molti PDF** in sequenza o frequentemente
- La **velocità di risposta** è critica per l'utente
- Si hanno **picchi di richieste** (es. report di fine mese)

#### Configurazione consigliata per ASP.NET 4.8

```csharp
// In Global.asax - Application_Start
protected void Application_Start()
{
    // Configura Chrome una sola volta all'avvio dell'applicazione
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    
    // OPZIONE 1: Riutilizzo abilitato (default, consigliato per la maggior parte dei casi)
    // Chrome rimane attivo 2 minuti dopo l'ultima conversione
    HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
    
    // OPZIONE 2: Riutilizzo disabilitato (per server con poca memoria)
    // HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 0;
}

// In Global.asax - Application_End (opzionale, la libreria gestisce già lo shutdown)
protected void Application_End()
{
    // Forza la chiusura di Chrome quando l'applicazione termina
    HtmlToPdf.HtmlToPdf.Shutdown();
}
```

> **Nota**: La libreria gestisce automaticamente la chiusura di Chrome quando IIS ricicla l'Application Pool o quando l'applicazione termina. Non è strettamente necessario chiamare `Shutdown()` in `Application_End`, ma può essere utile per una chiusura più rapida e pulita.

### Proprietà

| Proprietà | Tipo | Descrizione |
|-----------|------|-------------|
| `IdleTimeoutMs` | int | Timeout di inattività in millisecondi. Default: 60000 (60 secondi). Chrome viene chiuso automaticamente dopo questo periodo senza conversioni. Impostare a 0 per disabilitare il riutilizzo. |
| `IsChromeActive` | bool | `true` solo se Chrome è inizializzato, in esecuzione e con la connessione CDP aperta: quello del pool oppure, con `IdleTimeoutMs = 0`, quello della conversione in corso. È `false` durante l'avvio e dopo un crash di Chrome (il pool lo riavvierà alla conversione successiva) |
| `LocalChromePath` | string | Percorso dell'eseguibile Chrome configurato |
| `AllowLocalFileAccessFromScripts` | bool | Default `true`. Se impostato esplicitamente a `false`, gli script dell'HTML non possono leggere file locali (vedi [Note importanti](#note-importanti), punto 10). Ha effetto dalla conversione successiva: se Chrome è attivo con l'impostazione precedente viene riavviato |

### Eventi

| Evento | Descrizione |
|--------|-------------|
| `ChromeStarted` | Sollevato quando Chrome viene avviato (nel pool o, con `IdleTimeoutMs = 0`, per ogni conversione) |
| `ChromeIdleShutdown` | Sollevato quando Chrome viene chiuso: inattività, `Shutdown()`, `IdleTimeoutMs = 0` (al termine di ogni conversione), Chrome non più utilizzabile |

Gli eventi vengono notificati **in modo asincrono**, su un thread del pool, dopo che la libreria ha rilasciato i propri lock, uno alla volta e nell'ordine in cui si verificano. Di conseguenza:

- un handler può avviare a sua volta una conversione, anche sincrona, senza rischio di deadlock;
- un'eccezione in un handler viene ignorata: non fa fallire la conversione, non blocca gli altri sottoscrittori e, per l'evento generato dal timer di inattività, non termina il processo;
- quando `CreatePdf` restituisce il controllo, l'handler di `ChromeStarted` potrebbe non essere ancora stato eseguito;
- ogni `ChromeIdleShutdown` segue il relativo `ChromeStarted` e non arriva mai prima. Se Chrome viene chiuso (ad esempio con `Shutdown()`) mentre si sta ancora avviando, non viene notificato nessuno dei due eventi e la conversione in attesa termina con un errore.

### Metodi di gestione

```csharp
// Forza la chiusura immediata di Chrome (senza attendere il timeout)
// Utile quando l'applicazione sta per terminare o si vuole liberare memoria.
// Non attende le conversioni in corso: vengono interrotte e terminano con un errore (nessuna eccezione).
HtmlToPdf.Shutdown();

// Pulisce le cartelle temporanee orfane (utile dopo crash o chiusure forzate)
// Elimina solo cartelle più vecchie di N ore (default: 2)
int cartelleCancellate = HtmlToPdf.CleanUpOrphanedTempDirs(2);
```

### CleanUpOrphanedTempDirs - Pulizia cartelle temporanee

Questo metodo elimina le cartelle temporanee orfane create dalla libreria durante sessioni precedenti (profili di Chrome `HtmlToPdf_*`) e i file HTML temporanei rimasti (`HtmlToPdf_*.html`), se più vecchi di `MaxAgeHours` ore. È utile per recuperare spazio disco dopo crash, terminazioni forzate o ricicli dell'Application Pool di IIS.

Il metodo è sicuro anche con più processi che usano la libreria contemporaneamente (riciclo sovrapposto di IIS, più applicazioni sulla stessa macchina): **non elimina mai il profilo di un Chrome ancora in esecuzione**, né di questo processo né di altri (il file `lockfile` del profilo risulta bloccato), né il file HTML temporaneo di una conversione in corso in questo processo. Un valore negativo di `MaxAgeHours` viene trattato come 0. Restituisce il numero di cartelle e file eliminati.

#### Quando usarlo

| Scenario | Consigliato | Note |
|----------|-------------|------|
| **All'avvio dell'applicazione** | ✅ Sì | Pulisce residui di crash o terminazioni forzate precedenti |
| **Periodicamente (job schedulato)** | ✅ Sì | Per server con molte conversioni, previene accumulo di cartelle |
| **Durante lo shutdown normale** | ❌ No | La libreria pulisce automaticamente le proprie cartelle |
| **Dopo un crash rilevato** | ✅ Sì | Recupera spazio disco immediatamente |

#### Esempio pratico in ASP.NET 4.8

```csharp
// Global.asax.cs
protected void Application_Start()
{
    // Pulisce eventuali cartelle orfane da sessioni precedenti
    int cleaned = HtmlToPdf.HtmlToPdf.CleanUpOrphanedTempDirs(2);
    if (cleaned > 0)
    {
        System.Diagnostics.Trace.TraceInformation(
            "HtmlToPdf: pulite " + cleaned + " cartelle temporanee orfane");
    }
    
    // Configura Chrome
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
}
```

#### Esempio pratico in Windows Forms

```csharp
// Program.cs
static void Main()
{
    // Pulizia all'avvio
    HtmlToPdf.HtmlToPdf.CleanUpOrphanedTempDirs(2);
    
    // Configura Chrome
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new MainForm());
}
```

> **Nota sulla sicurezza**: Il metodo agisce solo su cartelle `HtmlToPdf_*` e file `HtmlToPdf_*.html` nella cartella temporanea del processo (`Path.GetTempPath()`), solo se più vecchi del numero di ore specificato (default: 2 ore) e mai sui profili di un Chrome in esecuzione, riconosciuti dal file `lockfile` bloccato. Sotto IIS la cartella temporanea dipende dall'identità dell'Application Pool: il metodo pulisce solo quella del pool corrente.

---

## Esempi pratici

### Esempio 1: Conversione HTML semplice

```csharp
string html = @"
<!DOCTYPE html>
<html>
<head><title>Test</title></head>
<body>
    <h1>Documento di esempio</h1>
    <p>Contenuto del documento.</p>
</body>
</html>";

string msgErr;
bool success = HtmlToPdf.CreatePdf(html, null, null, false, null, "output.pdf", out msgErr);

if (!success)
{
    Console.WriteLine("Errore: " + msgErr);
}
```

### Esempio 2: Conversione da URL

```csharp
string msgErr;
bool success = HtmlToPdf.CreatePdf("", "https://www.example.com", null, false, null, "website.pdf", out msgErr);
```

### Esempio 3: PDF in formato Landscape con margini personalizzati

```csharp
var margini = new MarginOptions("15mm", "20mm", "15mm", "20mm");
string msgErr;

bool success = HtmlToPdf.CreatePdf(
    html,           // contenuto HTML
    null,           // nessun URL
    "",             // nessun base URL
    true,           // landscape = true
    margini,        // margini personalizzati
    "landscape.pdf",
    out msgErr
);
```

### Esempio 4: Conversione in MemoryStream

```csharp
using (MemoryStream ms = new MemoryStream())
{
    string msgErr;
    bool success = HtmlToPdf.CreatePdfStream(html, null, null, false, null, ms, out msgErr);
    
    if (success)
    {
        ms.Position = 0;
        // Usa il MemoryStream (es. invia come response HTTP)
        File.WriteAllBytes("output.pdf", ms.ToArray());
    }
}
```

### Esempio 5: Pagina con contenuti dinamici (JavaScript)

Per pagine che caricano contenuti via JavaScript, utilizzare `NavigationOptions`:

```csharp
var navOptions = new NavigationOptions
{
    WaitUntil = new[] { WaitUntilNavigation.Networkidle0 },
    WaitForJavaScriptIdle = true,
    JavaScriptIdleTime = 500,
    JavaScriptIdleTimeout = 10000
};

string msgErr;
bool success = HtmlToPdf.CreatePdf(html, null, null, false, null, navOptions, "dynamic.pdf", out msgErr);
```

### Esempio 6: Attesa di una variabile JavaScript

Se la pagina segnala la prontezza con una variabile (es. `window.pdfReady = true`):

```csharp
var navOptions = new NavigationOptions
{
    WaitUntil = new[] { WaitUntilNavigation.Networkidle0 },
    WaitForFunction = "window.pdfReady === true",
    WaitForFunctionTimeout = 10000
};

string msgErr;
bool success = HtmlToPdf.CreatePdf(html, null, null, false, null, navOptions, "ready.pdf", out msgErr);
```

### Esempio 7: Attesa di un elemento specifico

Per attendere che un elemento sia presente nel DOM:

```csharp
var navOptions = new NavigationOptions
{
    WaitUntil = new[] { WaitUntilNavigation.Networkidle0 },
    WaitForSelector = "#report-ready",
    WaitForSelectorTimeout = 15000
};

string msgErr;
bool success = HtmlToPdf.CreatePdf(html, null, null, false, null, navOptions, "report.pdf", out msgErr);
```

### Esempio 8: Generazione batch di PDF

```csharp
var listaPdf = new List<PdfData>();

// Primo PDF da HTML
listaPdf.Add(new PdfData { TxtHtml = "<html>...</html>" });

// Secondo PDF da URL
listaPdf.Add(new PdfData { TxtUrl = "https://www.example.com" });

// Terzo PDF in landscape con margini
listaPdf.Add(new PdfData 
{ 
    TxtHtml = "<html>...</html>",
    Landscape = true,
    Margins = new MarginOptions("15mm")
});

string msgErr;
bool tuttiOk = HtmlToPdf.CreatePdfBatch(listaPdf, out msgErr);

// Verifica risultati individuali e salva i PDF
foreach (var pdf in listaPdf)
{
    if (pdf.Success)
    {
        // pdf.MS contiene il MemoryStream del PDF generato
        File.WriteAllBytes("output_" + listaPdf.IndexOf(pdf) + ".pdf", pdf.MS.ToArray());
    }
    else
    {
        Console.WriteLine("Errore: " + pdf.MsgErr);
    }
}

// IMPORTANTE: Dispose degli stream dopo l'uso
foreach (var pdf in listaPdf)
{
    pdf.MS?.Dispose();
}
```

> **Nota**: La libreria crea automaticamente i `MemoryStream` per ogni `PdfData` se il campo `MS` è `null`. Tuttavia, lo sviluppatore è responsabile del `Dispose()` degli stream dopo l'uso per liberare la memoria.

### Esempio 9: Utilizzo asincrono

```csharp
public async Task GeneraPdfAsync()
{
    var result = await HtmlToPdf.CreatePdfAsync(
        html, 
        null, 
        null, 
        false, 
        null, 
        "async_output.pdf"
    );
    
    if (!result.Item1)
    {
        Console.WriteLine("Errore: " + result.Item2);
    }
}
```

### Esempio 10: Gestione eventi Chrome

```csharp
// Sottoscrizione agli eventi
HtmlToPdf.ChromeStarted += (sender, e) => 
{
    Console.WriteLine("Chrome avviato");
};

HtmlToPdf.ChromeIdleShutdown += (sender, e) => 
{
    Console.WriteLine("Chrome chiuso");   // inattività, Shutdown(), IdleTimeoutMs = 0, ecc. (notifica asincrona)
};

// Configurazione timeout di inattività (es. 2 minuti)
HtmlToPdf.IdleTimeoutMs = 120000;
```

### Esempio 11: Utilizzo in pagina ASP.NET WebForms (.aspx)

Esempio di generazione PDF con download diretto in una pagina ASPX:

```aspx
<%@ Page Language="C#" AutoEventWireup="true" Async="true" %>
<%@ Import Namespace="System.IO" %>

<script runat="server">
protected void btnDownload_Click(object sender, EventArgs e)
{
    // Il lavoro asincrono va registrato come PageAsyncTask (non usare "async void").
    RegisterAsyncTask(new PageAsyncTask(GeneraPdfAsync));
}

private async System.Threading.Tasks.Task GeneraPdfAsync()
{
    string sourceUrl = "https://www.example.com/report.html";

    try
    {
        // NOTA: FindAndSetChromePath dovrebbe essere chiamato UNA SOLA VOLTA
        // in Application_Start (Global.asax), non qui ad ogni richiesta.
        // Qui è mostrato solo per completezza dell'esempio standalone.
        HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);

        using (MemoryStream pdfStream = new MemoryStream())
        {
            var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(
                null,           // TxtHtml - null perché usiamo l'URL
                sourceUrl,      // TxtUrl - URL da convertire
                null,           // BaseUrl
                false,          // Landscape
                null,           // Margini (default)
                pdfStream
            );

            if (result.Item1)
            {
                byte[] pdfBytes = pdfStream.ToArray();

                Response.Clear();
                Response.ContentType = "application/pdf";
                Response.AddHeader("Content-Disposition", "attachment; filename=documento.pdf");
                Response.AddHeader("Content-Length", pdfBytes.Length.ToString());
                Response.BinaryWrite(pdfBytes);
                Response.Flush();
                Response.SuppressContent = true;
                Context.ApplicationInstance.CompleteRequest();
            }
            else
            {
                // Gestione errore
                lblError.Text = "Errore: " + result.Item2;
                lblError.Visible = true;
            }
        }
    }
    catch (Exception ex)
    {
        lblError.Text = "Errore: " + ex.Message;
        lblError.Visible = true;
    }
}
</script>

<html>
<body>
    <form id="form1" runat="server">
        <asp:Button ID="btnDownload" runat="server" Text="Genera PDF" OnClick="btnDownload_Click" />
        <asp:Label ID="lblError" runat="server" ForeColor="Red" Visible="false" />
    </form>
</body>
</html>
```

**Note per l'utilizzo in ASP.NET:**
- Impostare `Async="true"` nella direttiva `@Page` per utilizzare i metodi asincroni
- Il `web.config` deve indicare `<compilation targetFramework="4.8" />` e `<httpRuntime targetFramework="4.8" />`: senza, la pagina viene compilata come .NET 4.0 e `async`/`await` non sono disponibili
- Registrare il lavoro con `RegisterAsyncTask(new PageAsyncTask(...))` invece di un gestore `async void`
- Utilizzare `CreatePdfStreamAsync` (o `CreatePdfBatchAsync` per più PDF) per non bloccare il thread della richiesta
- Dopo `BinaryWrite` usare `Response.Flush()`, `Response.SuppressContent = true` e `Context.ApplicationInstance.CompleteRequest()` invece di `Response.End()`, che solleva `ThreadAbortException`
- Un esempio completo (scelta di una o più pagine, download del PDF o di uno ZIP) è `TestHtmlToPdf.aspx`, nella cartella della soluzione
- **IMPORTANTE**: La configurazione di Chrome (`FindAndSetChromePath`) deve essere eseguita una sola volta in `Application_Start` nel `Global.asax`, non ad ogni richiesta (vedi sezione [Utilizzo in applicazioni ASP.NET 4.8](#utilizzo-in-applicazioni-aspnet-48))

---

## Uso diretto di HtmlToPdfConverter

La classe statica `HtmlToPdf` è il punto di accesso consigliato: gestisce il pool di Chrome, la serializzazione delle richieste e la chiusura automatica. `HtmlToPdfConverter` è la classe sottostante, anch'essa pubblica, da usare quando servono opzioni che la facciata non espone (formato carta, scala, intestazione e piè di pagina, intervallo di pagine, ecc.) oppure un controllo esplicito del ciclo di vita di Chrome.

Ogni istanza avvia **un proprio Chrome** e va chiusa con `Dispose()`. Le istanze non partecipano al pool, all'idle timeout né agli eventi della facciata. Il processo resta comunque legato all'applicazione tramite Job Object.

```csharp
string msgErr;
if (!HtmlToPdfConverter.SetChromiumPath(HtmlToPdf.FindChromePath(""), out msgErr))
{
    Console.WriteLine(msgErr);
    return;
}

using (HtmlToPdfConverter converter = new HtmlToPdfConverter())
{
    // converter.AllowLocalFileAccessFromScripts = false;   // facoltativo, prima di InitializeAsync
    var init = await converter.InitializeAsync();           // timeout di avvio in ms (default 30000)
    if (!init.Item1) { Console.WriteLine(init.Item2); return; }

    PdfOptions options = new PdfOptions
    {
        Format = PaperFormat.Letter,
        Landscape = true,
        Margins = new MarginOptions("1cm"),
        DisplayHeaderFooter = true,
        FooterTemplate = "<div style='font-size:8px;width:100%;text-align:center'><span class='pageNumber'></span>/<span class='totalPages'></span></div>",
        PageRanges = "1-3"
    };
    NavigationOptions nav = new NavigationOptions { WaitUntil = new[] { WaitUntilNavigation.Networkidle0 } };

    var pdf = await converter.ConvertHtmlToPdfAsync(html, options, nav);   // Item1 = byte[] o null
    if (pdf.Item1 == null) Console.WriteLine(pdf.Item2);
}
```

| Membro | Descrizione |
|--------|-------------|
| `static SetChromiumPath(path, out msgErr)` | Imposta l'eseguibile di Chrome per le istanze create in seguito (valore condiviso dal processo) |
| `InitializeAsync(timeoutMs = 30000)` | Avvia Chrome e apre la pagina di lavoro. Fallisce se il profilo temporaneo non può essere creato |
| `ConvertHtmlToPdfAsync` / `ConvertUrlToPdfAsync` | Restituiscono il PDF come `byte[]` (`null` + messaggio in caso di errore) |
| `ConvertHtmlToPdfStreamAsync` / `ConvertUrlToPdfStreamAsync` | Restituiscono un nuovo `MemoryStream` posizionato all'inizio |
| `ConvertHtmlToPdfToStreamAsync` / `ConvertUrlToPdfToStreamAsync` | Scrivono il PDF su uno stream fornito (deve essere scrivibile). In caso di errore lo stream può contenere dati parziali |
| `ConvertHtmlToFileAsync` / `ConvertUrlToFileAsync` | Scrivono su file in modo atomico; usano le `NavigationOptions` predefinite |
| `IsHealthy` | `true` se Chrome è in esecuzione e la connessione è aperta |
| `AllowLocalFileAccessFromScripts` | Vedi [Note importanti](#note-importanti), punto 10. Va impostato prima di `InitializeAsync` |
| `ScriptWait` | Attesa fissa aggiuntiva (ms) dopo l'evento `load`. Default 0 |
| `Dispose()` | Chiude Chrome; interrompe le conversioni in corso (vedi punto 1 delle note) |

Differenze rispetto alla facciata:

- se `NavigationOptions` è `null` si usa `new NavigationOptions()`, cioè **`WaitUntil = Load`** (la facciata usa `Networkidle0`);
- se `PdfOptions` è `null` si usa `new PdfOptions()`: A4 verticale, margini 10 mm, sfondi stampati, PDF accessibile (tagged);
- le conversioni sulla stessa istanza vengono eseguite una alla volta; per conversioni in parallelo servono più istanze.

### PdfOptions

| Proprietà | Default | Descrizione |
|-----------|---------|-------------|
| `Format` | `PaperFormat.A4` | Formato carta: `A0`–`A6`, `Letter`, `Legal`, `Tabloid`, `Ledger` oppure `new PaperFormat(larghezza, altezza)` in pollici (valori positivi) |
| `Landscape` / `Orientation` | verticale | Orientamento (le due proprietà sono equivalenti) |
| `Margins` (alias `MarginOptions`) | 10 mm per lato | Vedi [MarginOptions](#marginoptions---margini-pagina) |
| `Scale` | 1 | Scala del contenuto, limitata automaticamente all'intervallo 0,1–2 |
| `PrintBackground` | `true` | Stampa colori e immagini di sfondo CSS |
| `OmitBackground` | `false` | Sfondo della pagina trasparente invece che bianco |
| `DisplayHeaderFooter` | `false` | Abilita intestazione e piè di pagina |
| `HeaderTemplate` / `FooterTemplate` | vuoti | HTML con classi speciali `date`, `title`, `url`, `pageNumber`, `totalPages` |
| `PageRanges` | tutte | Pagine da stampare, es. `"1-5, 8, 11-13"`. Un intervallo oltre il numero di pagine produce un errore |
| `PreferCssPageSize` | `false` | Usa le dimensioni di `@page` del CSS invece di `Format` |
| `GenerateTaggedPdf` | `true` | PDF accessibile (tagged) |
| `GenerateDocumentOutline` | `false` | Segnalibri del PDF generati dai titoli |

---

## Guida all'utilizzo per ambiente

Questa sezione descrive le attenzioni specifiche da avere quando si utilizza la libreria in diversi tipi di applicazione.

### Utilizzo in applicazioni Windows Forms

Le applicazioni Windows Forms sono tipicamente **single-user** e hanno un ciclo di vita più semplice rispetto alle applicazioni web.

#### Attenzioni principali

1. **Non bloccare il thread UI**
   
   La generazione di un PDF può richiedere alcuni secondi. Utilizzare sempre i metodi asincroni o eseguire la conversione in un thread separato per evitare che l'interfaccia si blocchi.

   ```csharp
   // SBAGLIATO: blocca l'interfaccia utente
   private void btnGenera_Click(object sender, EventArgs e)
   {
       string msgErr;
       HtmlToPdf.HtmlToPdf.CreatePdf(html, null, null, false, null, "output.pdf", out msgErr);
   }

   // CORRETTO: usa async/await
   private async void btnGenera_Click(object sender, EventArgs e)
   {
       btnGenera.Enabled = false;
       lblStato.Text = "Generazione in corso...";
       
       try
       {
           var result = await HtmlToPdf.HtmlToPdf.CreatePdfAsync(
               html, null, null, false, null, "output.pdf");
           
           if (result.Item1)
           {
               MessageBox.Show("PDF generato con successo!");
           }
           else
           {
               MessageBox.Show("Errore: " + result.Item2);
           }
       }
       finally
       {
           btnGenera.Enabled = true;
           lblStato.Text = "";
       }
   }
   ```

2. **Configurazione all'avvio dell'applicazione**
   
   Configurare Chrome una sola volta all'avvio, ad esempio nel costruttore del form principale o in `Program.cs`.

   ```csharp
   // In Program.cs
   static void Main()
   {
       // Configura Chrome all'avvio
       HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
       
       Application.EnableVisualStyles();
       Application.SetCompatibleTextRenderingDefault(false);
       Application.Run(new MainForm());
   }
   ```

3. **Timeout di inattività**
   
   Per applicazioni desktop con uso occasionale, il timeout di default (60 secondi) è generalmente adeguato. Se l'utente genera PDF raramente, si può ridurre per liberare memoria più rapidamente.

   ```csharp
   // Per uso occasionale: Chrome si chiude dopo 30 secondi di inattività
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 30000;
   
   // Per uso frequente: Chrome rimane attivo più a lungo
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
   ```

4. **Chiusura dell'applicazione**
   
   La libreria gestisce automaticamente la chiusura di Chrome quando l'applicazione termina. Tuttavia, per una chiusura più pulita, si può chiamare `Shutdown()` esplicitamente.

   ```csharp
   // Nel form principale
   protected override void OnFormClosing(FormClosingEventArgs e)
   {
       HtmlToPdf.HtmlToPdf.Shutdown();
       base.OnFormClosing(e);
   }
   ```

5. **Gestione errori con feedback all'utente**
   
   Mostrare sempre messaggi di errore comprensibili all'utente.

   ```csharp
   var result = await HtmlToPdf.HtmlToPdf.CreatePdfAsync(...);
   if (!result.Item1)
   {
       if (result.Item2.Contains("Chrome non trovato"))
       {
           MessageBox.Show("Google Chrome non è installato. Installarlo per generare PDF.", "Chrome richiesto", MessageBoxButtons.OK, MessageBoxIcon.Warning);
       }
       else
       {
           MessageBox.Show("Errore durante la generazione: " + result.Item2, "Errore", MessageBoxButtons.OK, MessageBoxIcon.Error);
       }
   }
   ```

#### Riepilogo per Windows Forms

| Aspetto | Raccomandazione |
|---------|-----------------|
| Metodi da usare | `CreatePdfAsync` / `CreatePdfStreamAsync` (asincroni) |
| Configurazione Chrome | Una volta in `Program.cs` o nel costruttore del form |
| Timeout consigliato | 30-60 secondi per uso normale |
| Chiusura | Opzionale: `Shutdown()` in `OnFormClosing` |
| Thread UI | Mai bloccare, usare sempre async/await |

---

### Utilizzo in applicazioni ASP.NET 4.8

Le applicazioni ASP.NET 4.8 presentano sfide aggiuntive: **richieste concorrenti**, **riciclo dell'Application Pool**, **gestione della memoria** del server.

#### Attenzioni principali

1. **Configurazione in Application_Start**
   
   Configurare Chrome **una sola volta** all'avvio dell'applicazione, non ad ogni richiesta.

   ```csharp
   // Global.asax.cs
   protected void Application_Start()
   {
       // Configura Chrome UNA SOLA VOLTA
       HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
       
       // Imposta il timeout di inattività (opzionale)
       HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000; // 2 minuti
   }
   ```

   > **IMPORTANTE**: Non chiamare `FindAndSetChromePath` ad ogni richiesta! Questo causerebbe overhead inutile.

2. **Usare sempre i metodi asincroni**
   
   In ASP.NET è fondamentale non bloccare i thread del pool. Usare sempre `Async="true"` nella pagina e i metodi asincroni.

   ```aspx
   <%@ Page Language="C#" Async="true" %>
   ```

   ```csharp
   // CORRETTO: metodo asincrono registrato come PageAsyncTask
   protected void btnGenera_Click(object sender, EventArgs e)
   {
       RegisterAsyncTask(new PageAsyncTask(async () =>
       {
           var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(...);
       }));
   }
   
   // SBAGLIATO: metodo sincrono blocca il thread
   protected void btnGenera_Click(object sender, EventArgs e)
   {
       HtmlToPdf.HtmlToPdf.CreatePdfStream(...); // Blocca il thread!
   }
   ```

3. **Gestione delle richieste concorrenti**
   
   La libreria è **thread-safe** e serializza automaticamente le richieste tramite un semaforo. Questo significa che:
   - Le richieste vengono elaborate **una alla volta**
   - Se arrivano 10 richieste contemporanee, vengono messe in coda
   - Non si verificano conflitti o corruzioni
   
   > **Nota**: Se il server riceve molte richieste simultanee di generazione PDF, gli utenti potrebbero sperimentare tempi di attesa. Considerare di limitare le richieste concorrenti a livello applicativo o di usare una coda.

4. **Riciclo dell'Application Pool**
   
   IIS ricicla periodicamente l'Application Pool (per default ogni 29 ore o quando la memoria supera una soglia). La libreria gestisce automaticamente questo scenario:
   - Chrome viene chiuso quando l'Application Pool si ferma
   - Chrome viene chiuso anche se il processo w3wp.exe termina in modo anomalo (crash, terminazione forzata): ogni Chrome è legato al processo che lo ha avviato tramite un Job Object di Windows (vedi [Chiusura garantita di Chrome](#chiusura-garantita-di-chrome))
   - Chrome viene riavviato alla prima richiesta dopo il riciclo
   
   Per una chiusura più pulita, si può aggiungere:

   ```csharp
   // Global.asax.cs
   protected void Application_End()
   {
       HtmlToPdf.HtmlToPdf.Shutdown();
   }
   ```

5. **Gestione della memoria**
   
   Chrome consuma circa **100-200 MB di RAM** quando è attivo. Su server con risorse limitate:

   ```csharp
   // Server con poca RAM: timeout breve
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 30000; // 30 secondi
   
   // Server con molta RAM e molte richieste: timeout lungo
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 300000; // 5 minuti
   
   // Generazione sporadica: disabilita riutilizzo
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 0;
   ```

6. **Permessi e identità dell'Application Pool**
   
   L'Application Pool deve avere i permessi per:
   - Leggere ed eseguire Chrome/Chromium: usare un'installazione in `Program Files` (Chrome per tutti gli utenti o `chrome-headless-shell` in `C:\Program Files\ChromeHeadlessShell`). Un Chrome installato solo per un utente (`%LOCALAPPDATA%`) non è visibile all'identità del pool
   - Scrivere nella cartella temporanea (`%TEMP%` dell'identità del pool): profilo di Chrome e file HTML temporanei. Se non è scrivibile Chrome non viene avviato e il messaggio indica il percorso
   - Creare file nella cartella di destinazione, se si usa `CreatePdf` (la scrittura atomica crea un file temporaneo accanto al PDF)
   - Accedere alla rete (se si convertono URL esterni)
   
   Se si verificano errori di permessi, verificare l'identità dell'Application Pool nelle impostazioni di IIS.

7. **Timeout delle richieste HTTP**
   
   La generazione di PDF complessi può richiedere tempo. Assicurarsi che il timeout della richiesta HTTP sia sufficiente:

   ```xml
   <!-- Web.config -->
   <system.web>
       <httpRuntime executionTimeout="120" /> <!-- 2 minuti -->
   </system.web>
   ```

8. **Logging degli errori**
   
   In produzione, loggare sempre gli errori per diagnosticare problemi:

   ```csharp
   var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(...);
   if (!result.Item1)
   {
       // Log dell'errore (esempio con log4net, NLog, o System.Diagnostics)
       System.Diagnostics.Trace.TraceError("Errore generazione PDF: " + result.Item2);
       
       // Messaggio generico all'utente
       lblError.Text = "Si è verificato un errore durante la generazione del PDF.";
   }
   ```

#### Esempio completo per ASP.NET 4.8

```csharp
// Global.asax.cs
public class Global : System.Web.HttpApplication
{
    protected void Application_Start()
    {
        // Configura Chrome all'avvio
        string chromePath = HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
        
        if (string.IsNullOrEmpty(chromePath))
        {
            System.Diagnostics.Trace.TraceError("ATTENZIONE: Chrome non trovato!");
        }
        
        // Timeout di 2 minuti (adatto per la maggior parte dei casi)
        HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
        
        // Sottoscrivi agli eventi per logging (opzionale)
        HtmlToPdf.HtmlToPdf.ChromeStarted += (s, e) => 
            System.Diagnostics.Trace.TraceInformation("Chrome avviato");
        HtmlToPdf.HtmlToPdf.ChromeIdleShutdown += (s, e) => 
            System.Diagnostics.Trace.TraceInformation("Chrome chiuso");
    }

    protected void Application_End()
    {
        HtmlToPdf.HtmlToPdf.Shutdown();
    }
}
```

#### Riepilogo per ASP.NET 4.8

| Aspetto | Raccomandazione |
|---------|-----------------|
| Configurazione Chrome | Una volta in `Application_Start` |
| Metodi da usare | `CreatePdfStreamAsync` (asincrono) |
| Direttiva pagina | `Async="true"` |
| Timeout consigliato | 60-120 secondi (bilanciamento memoria/prestazioni) |
| Richieste concorrenti | Gestite automaticamente (serializzate) |
| Chiusura | `Shutdown()` in `Application_End` |
| Permessi | Verificare identità Application Pool |
| Timeout HTTP | Aumentare `executionTimeout` se necessario |

---

### Utilizzo in applicazioni ASP.NET Core (.NET 10) su IIS

Valgono le stesse attenzioni di ASP.NET 4.8 (configurazione una sola volta all'avvio, metodi asincroni, permessi dell'Application Pool, richieste serializzate), con queste differenze:

- referenziare la DLL **.NET 10** (`bin10\HtmlToPdf.dll`) e `Newtonsoft.Json.dll` di `Lib10`;
- non esistono `Global.asax` e `HostingEnvironment.RegisterObject`: la chiusura di Chrome allo stop dell'applicazione va agganciata a `IHostApplicationLifetime.ApplicationStopping`. Anche senza, Chrome viene chiuso alla fine del processo (handler di `ProcessExit` e Job Object), sia in hosting **in-process** (w3wp.exe) sia **out-of-process** (processo dell'applicazione avviato dall'ASP.NET Core Module);
- il timeout della richiesta in IIS out-of-process si configura con `requestTimeout` di `aspNetCore` nel `web.config`.

```csharp
// Program.cs
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

HtmlToPdf.HtmlToPdf.FindAndSetChromePath(@"C:\Program Files\ChromeHeadlessShell", true);
HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
app.Lifetime.ApplicationStopping.Register(() => HtmlToPdf.HtmlToPdf.Shutdown());

app.MapGet("/report.pdf", async () =>
{
    var ms = new MemoryStream();
    var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(null, "https://example.com/report.html", null, false, null, ms);
    return result.Item1
        ? Results.File(ms, "application/pdf", "report.pdf")
        : Results.Problem(result.Item2);
});

app.Run();
```

---

## Note importanti

1. **Thread-safety**: La libreria è thread-safe. L'accesso al convertitore condiviso è serializzato tramite semaforo. Anche un'istanza di `HtmlToPdfConverter` usata direttamente può essere chiamata da più thread: le conversioni sulla stessa istanza vengono eseguite una alla volta, perché condividono la stessa pagina di Chrome. Per conversioni realmente parallele servono più istanze (ognuna con il proprio Chrome). `Dispose()` invece **non** attende le conversioni in corso: chiude subito Chrome, così da poter interrompere anche una conversione bloccata su un'attesa lunga. Una conversione in corso su un altro thread termina rapidamente con un errore (nessuna eccezione) e le chiamate successive restituiscono "Il convertitore è stato chiuso (Dispose)". `Dispose()` può essere chiamato più volte, da più thread, anche durante `InitializeAsync` (in quel caso Chrome non resta in esecuzione).

2. **Riutilizzo di Chrome**: Chrome viene riutilizzato tra le conversioni per migliorare le prestazioni. Viene chiuso automaticamente dopo il timeout di inattività.

3. **Chiusura automatica**: Chrome viene chiuso automaticamente quando l'applicazione termina (ProcessExit, UnhandledException, CTRL+C, shutdown IIS/ASP.NET).

4. **Base URL**: Il parametro `BaseUrl` è utile quando l'HTML contiene riferimenti relativi (immagini, CSS, JS). La libreria inserisce automaticamente un tag `<base>` nell'HTML. Si può passare un URL (`https://server/report/`) oppure un percorso locale (`C:\Report` o `\\server\share\Report`): i percorsi locali vengono convertiti in `file:///...` e, se indicano una cartella esistente, viene aggiunta la barra finale. Per gli URL http/https la barra finale va indicata esplicitamente se l'URL rappresenta una cartella.

5. **Pagine dinamiche**: Per pagine con contenuti caricati via JavaScript, utilizzare sempre `NavigationOptions` con `Networkidle0` o `WaitForJavaScriptIdle`.

6. **Script infiniti**: Script con `setInterval` o simili NON bloccano la generazione del PDF. Si tenga presente che `WaitForJavaScriptIdle` osserva solo i `setTimeout` creati dopo il caricamento della pagina (non `setInterval`, Promise, `fetch` o `requestAnimationFrame`): per un controllo affidabile è preferibile `WaitForFunction` o `WaitForSelector`.

7. **Timeout di attesa**: se `WaitForSelector` o `WaitForFunction` non sono soddisfatti entro il rispettivo timeout, la conversione **fallisce** con un messaggio `Timeout: ...` (il PDF non viene generato). Anche un selettore CSS non valido produce un errore.

8. **WaitUntil con più valori**: viene usata la condizione più restrittiva, nell'ordine `DOMContentLoaded` < `Load` < `Networkidle2` < `Networkidle0`. Gli eventi degli iframe non influiscono sull'attesa della pagina principale.

9. **MemoryStream di destinazione**: `CreatePdfStream` svuota lo stream ricevuto prima di scrivervi il PDF (come avviene per `PdfData.MS` nel batch). Lo stream deve essere espandibile: un `MemoryStream` creato su un array di byte fisso produce un errore.

10. **Accesso ai file locali (comportamento voluto, da ignorare nelle revisioni)**: l'HTML viene caricato da un file temporaneo con origine `file://` e Chrome è avviato con `--no-sandbox`, con l'isolamento dei siti disattivato e, per default, con `--allow-file-access-from-files`, così che l'HTML possa usare script, immagini e CSS locali. Di conseguenza, per default, gli script contenuti nell'HTML possono leggere i file locali accessibili all'utente del processo. Il rischio è **noto e accettato**: non va segnalato come difetto né corretto nelle revisioni del codice.

    Chi converte HTML di cui non controlla il contenuto può **disattivare esplicitamente** questa possibilità:

    ```csharp
    HtmlToPdf.AllowLocalFileAccessFromScripts = false;   // facciata statica
    // oppure, usando direttamente il convertitore (prima di InitializeAsync):
    converter.AllowLocalFileAccessFromScripts = false;
    ```

    Con `false` Chrome viene avviato senza `--allow-file-access-from-files`: gli script non possono più leggere file locali (`XMLHttpRequest`/`fetch` su `file://` vengono bloccati), mentre immagini, CSS e script locali referenziati dai tag (anche tramite `BaseUrl`) continuano a essere caricati. L'opzione non cambia `--no-sandbox`, né consente di eseguire HTML non fidato in sicurezza sotto altri aspetti.

11. **Validazione delle opzioni**: prima di avviare la conversione vengono verificati formato carta (non `null`, dimensioni positive), margini (vedi [MarginOptions](#marginoptions---margini-pagina)), timeout (`Timeout`, `WaitForSelectorTimeout`, `WaitForFunctionTimeout`, `JavaScriptIdleTimeout` maggiori di zero; `JavaScriptIdleTime` non negativo), stream di destinazione scrivibile e URL (assoluto, con schema `http`, `https`, `file`, `data` o `about`). In caso di errore la conversione fallisce con un messaggio che indica l'opzione da correggere.

12. **Scrittura dei file**: `CreatePdf`, `ConvertHtmlToFileAsync` e `ConvertUrlToFileAsync` scrivono prima in un file temporaneo nella stessa cartella (`~<nome>.<guid>.tmp`) e solo a scrittura completata lo sostituiscono al file di destinazione con `File.Replace`, che è atomico. Se qualcosa va storto il file preesistente resta intatto e non rimane un PDF parziale. Sui file system che non supportano `File.Replace` (ad esempio alcune condivisioni di rete) si usa una sequenza di rinomine: il file esistente diventa un backup temporaneo, il nuovo prende il suo posto e il backup viene eliminato (o ripristinato in caso di errore). In quel caso la sostituzione non è atomica, perché per un istante il file di destinazione non esiste, ma il contenuto non è mai parziale. Nel caso estremo in cui falliscano sia la sostituzione sia il ripristino, il file richiesto non esiste e il messaggio d'errore indica il file `<nome>.<guid>.bak` in cui è conservato il contenuto originale. Se riesce la sostituzione ma non l'eliminazione del backup, il PDF è corretto e resta solo il file `.bak` da eliminare. L'utente del processo (sotto IIS, quello dell'Application Pool) deve poter creare file nella cartella di destinazione.

13. **Limite di dimensione**: un PDF non può superare 500 MB; il limite è verificato su ogni blocco, compreso l'ultimo, prima di scriverlo.

14. **Profilo temporaneo di Chrome**: se non è possibile creare la cartella temporanea del profilo, Chrome **non** viene avviato e la conversione fallisce con un messaggio che indica il percorso. Senza un profilo dedicato Chrome userebbe quello predefinito dell'utente, con possibili blocchi e, sotto IIS, scritture in percorsi non consentiti.

15. **Opzioni PDF predefinite**: I metodi pubblici utilizzano internamente le seguenti impostazioni fisse:
   - Formato carta: **A4**
   - Stampa sfondi CSS: **true** (PrintBackground)
   - Margini: quelli specificati nel parametro `Margini`, oppure **10mm** su tutti i lati se `null`
   
   > **Attenzione**: Il default di 10mm si applica solo quando si passa `null` ai metodi `CreatePdf`/`CreatePdfStream`. Se si crea esplicitamente `new MarginOptions()` senza parametri, i margini saranno 10 **pixel** (non millimetri). Vedere la sezione [MarginOptions](#marginoptions---margini-pagina) per i dettagli.

16. **Comportamento default NavigationOptions**: Quando non si specifica `NavigationOptions` (passando `null`), la libreria utilizza automaticamente `WaitUntil = Networkidle0` come default, che è più sicuro per pagine con contenuti dinamici.

---

## Formato carta

Il formato carta utilizzato dalla libreria è **A4** (210 x 297 mm). Questo formato è fisso e non modificabile tramite i metodi pubblici.

| Formato | Dimensioni (pollici) | Dimensioni (mm) |
|---------|---------------------|-----------------|
| **A4** | **8.27 x 11.69** | **210 x 297** |

---

## Unità di misura per i margini

I margini possono essere specificati con le seguenti unità:

| Unità | Descrizione | Esempio |
|-------|-------------|---------|
| px | Pixel (default se non specificato) | `"20px"` o `"20"` |
| mm | Millimetri | `"10mm"` |
| cm | Centimetri | `"2.5cm"` |
| in | Pollici | `"1in"` |
| pt | Punti tipografici (1/72 di pollice) | `"12pt"` |
| pc | Pica (1/6 di pollice) | `"1pc"` |

Valori negativi, non numerici o con altre unità fanno fallire la conversione (vedi [MarginOptions](#marginoptions---margini-pagina)).

---

## Note tecniche

La libreria utilizza il **Chrome DevTools Protocol (CDP)** per comunicare con Chrome/Chromium:

1. Avvia Chrome in modalità headless
2. Stabilisce una connessione WebSocket
3. Carica il contenuto HTML o naviga all'URL
4. Attende il completamento del caricamento (incluso JavaScript)
5. Genera il PDF tramite il comando `Page.printToPDF`
6. Restituisce lo stream del PDF

### Caratteristiche principali

- Conversione da contenuto HTML
- Conversione da URL
- Orientamento pagina: Portrait o Landscape
- Margini personalizzabili (px, mm, cm, in, pt, pc)
- Supporto per sfondi CSS
- PDF accessibili (tagged PDF)
- Gestione automatica del pool Chrome per prestazioni ottimali
- Thread-safe per utilizzo in ambienti multi-thread e web server
- Nessun processo Chrome orfano, anche se l'applicazione termina in modo anomalo (Job Object)

---

## Test automatici

La cartella `..\HtmlToPdf.Tests` (xUnit) esegue **la stessa suite su entrambe le DLL**. I sorgenti dei test sono condivisi; ci sono due progetti, con la stessa organizzazione della libreria e dell'esempio:

| Ambiente | Progetto | Soluzione | Output | Compilazione |
|----------|----------|-----------|--------|--------------|
| **.NET Framework 4.8** | `HtmlToPdf.Tests.csproj` | `HtmlToPdf.Tests.slnx` | `bin\` (`obj\`) | `Compila.bat` (Visual Studio) |
| **.NET 10** | `HtmlToPdf.Tests.Net10.csproj` | `HtmlToPdf.Tests.Net10.slnx` | `bin10\` (`obj10\`) | `CompilaNet10.bat` (dotnet) |

- Il progetto 4.8 compila una propria copia della DLL in `HtmlToPdf.Tests\obj\lib48`, quindi non modifica `HtmlToPdf\bin\HtmlToPdf.dll`. Il progetto .NET 10 referenzia `HtmlToPdf.Net10.csproj`.
- `Compila.bat` esegue prima `dotnet restore`: subito dopo `Pulisci.bat`, Visual Studio da riga di comando compilerebbe senza i pacchetti xUnit.
- `EseguiTest.bat` esegue entrambe le suite; in alternativa `dotnet test HtmlToPdf.Tests.csproj` e `dotnet test HtmlToPdf.Tests.Net10.csproj`.
- I `.bat` nella cartella principale della soluzione (`Compila.bat`, `CompilaNet10.bat`, `Pulisci.bat`) compilano o puliscono in sequenza libreria, esempio e test.

**Cartelle `obj` separate.** In ognuna delle cartelle `HtmlToPdf`, `HtmlToPdfExample` e `HtmlToPdf.Tests` ci sono due progetti, uno per ambiente. Un `Directory.Build.props` assegna al progetto .NET 10 la cartella intermedia `obj10\`. Senza questa separazione il restore NuGet del progetto .NET 10 lascerebbe `obj\project.assets.json`, e `Compila.bat` lanciato dopo `CompilaNet10.bat` fallirebbe con *"Your project does not reference .NETFramework,Version=v4.8"*.

**Browser usato dai test**: `chrome-headless-shell.exe` in `C:\Program Files\ChromeHeadlessShell`, se presente, altrimenti Chrome installato. Per forzare un eseguibile si imposta la variabile d'ambiente `HTMLTOPDF_CHROME`, ad esempio:

```bat
set HTMLTOPDF_CHROME=C:\Program Files\Google\Chrome\Application\chrome.exe
dotnet test
```

Prima di ogni rilascio la suite va eseguita con **entrambi** i browser (`chrome-headless-shell.exe` e `chrome.exe`) e su **entrambi** i framework. Se Chrome non è installato, i test di integrazione vengono saltati e restano eseguiti solo quelli unitari.

Cosa viene verificato:

| Area | Esempi |
|------|--------|
| Opzioni | Valori predefiniti, limiti di `Scale`, conversione delle unità dei margini, scelta della condizione `WaitUntil` |
| Protocollo CDP (con server simulato) | Ordine dei messaggi, errori e timeout dei comandi, caduta della connessione, eventi degli iframe, redirect |
| Conversione HTML / URL | Formato e orientamento delle pagine, `BaseUrl`, caratteri speciali nella cartella temporanea, file e server HTTP locali, errori di navigazione |
| Attese | `WaitForSelector`, `WaitForFunction` (successo, timeout, selettore non valido), `WaitForJavaScriptIdle`, risorse lente, iframe |
| Pool e batch | Riutilizzo di Chrome, idle timeout, `IdleTimeoutMs = 0`, chiamate parallele, crash di Chrome durante conversione e batch |
| Processi e file temporanei | Job Object, morte del processo host (solo 4.8, host PowerShell), pulizia dei profili, `debug.log`, file HTML temporanei, profilo non creabile |
| Robustezza | Eventi asincroni (handler che lanciano eccezioni o avviano conversioni sincrone), conversioni contemporanee sulla stessa istanza, limite di dimensione esatto, scrittura atomica dei file, validazione di margini/timeout/URL/stream, `<base>` con commenti e script, `AllowLocalFileAccessFromScripts` |

I PDF vengono verificati senza librerie esterne: numero di pagine, dimensioni della pagina e titolo del documento (dal tag `<title>`) permettono di capire quale contenuto è stato effettivamente stampato.

La pagina `TestHtmlToPdf.aspx` (cartella della soluzione) permette una verifica manuale sotto IIS: si scelgono una o più pagine di esempio di `https://methods.it/ReportAI/Esempi/` e si scarica il PDF (una pagina) o uno ZIP (più pagine). Il sito deve avere `HtmlToPdf.dll` e `Newtonsoft.Json.dll` nella cartella `bin` e un `web.config` con `targetFramework="4.8"`.

---

## Modifiche della versione 1.6.0

Correzioni che **cambiano il comportamento** osservabile:

| Prima | Dalla 1.6.0 |
|-------|-------------|
| Se `WaitForSelector` / `WaitForFunction` andavano in timeout (o il selettore non era valido) il PDF veniva generato comunque | La conversione **fallisce** con un messaggio `Timeout: ...` o con l'errore JavaScript |
| Con più valori in `WaitUntil` veniva scelta la condizione meno restrittiva (es. `DOMContentLoaded` invece di `Load`) | Viene scelta la più restrittiva: `DOMContentLoaded` < `Load` < `Networkidle2` < `Networkidle0` |
| Con `Networkidle0`/`Networkidle2` gli eventi degli iframe potevano chiudere l'attesa in anticipo | Contano solo gli eventi della pagina principale: l'attesa può durare di più, ma il contenuto è completo |
| `CreatePdfStream` accodava il PDF al contenuto già presente nel `MemoryStream` | Lo stream viene svuotato prima di scrivere il PDF |
| `BaseUrl` come percorso locale (`C:\Report`) non funzionava | Viene convertito in `file:///C:/Report/` |
| Il batch si interrompeva se il messaggio d'errore conteneva parole come "crash" o "chiusa" | Si interrompe solo se Chrome non è più utilizzabile |
| Un elemento `null` nella lista del batch provocava un'eccezione | Viene segnalato come errore nel messaggio globale |
| Margini in `pt` / `pc` interpretati come pixel | Interpretati come punti (1/72") e pica (1/6") |
| Se Chrome si chiudeva durante una conversione la chiamata restava bloccata fino a 180 secondi | L'errore viene restituito subito |
| Impostare `IdleTimeoutMs = 0` durante una conversione chiudeva Chrome mentre era in uso | Chrome viene chiuso al termine della conversione in corso |
| `CleanUpOrphanedTempDirs` poteva eliminare il profilo di un Chrome in esecuzione | I profili in uso non vengono mai eliminati; vengono puliti anche i file HTML temporanei rimasti |
| Se l'applicazione terminava in modo anomalo Chrome restava in esecuzione | Chrome viene sempre terminato da Windows (Job Object) |
| Chrome scriveva `debug.log` nella cartella del proprio eseguibile | Nessuna scrittura nella cartella di Chrome |
| `ChromeStarted` / `ChromeIdleShutdown` invocati direttamente, mentre la libreria teneva lock e semaforo | Notificati in modo asincrono, in ordine, dopo il rilascio dei lock; le eccezioni degli handler vengono ignorate |
| Margini negativi, non numerici o con unità sconosciuta (es. `"1em"`) interpretati come pixel (o come 0) | La conversione fallisce con un messaggio esplicito |
| Opzioni non valide (formato `null`, timeout ≤ 0, stream non scrivibile, URL relativo o con schema non ammesso) producevano errori generici o comportamenti imprevisti | La conversione fallisce subito indicando l'opzione da correggere |
| `CreatePdf` / `ConvertHtmlToFileAsync` scrivevano direttamente sul file di destinazione | Scrittura atomica: in caso di errore il file preesistente resta intatto |
| `IsChromeActive` era `true` anche durante l'avvio o dopo un crash di Chrome | È `true` solo se Chrome è pronto |
| Se non si poteva creare il profilo temporaneo Chrome partiva con il profilo predefinito | L'avvio fallisce con un messaggio esplicito |
| Conversioni contemporanee sulla stessa istanza di `HtmlToPdfConverter` si mescolavano | Vengono eseguite una alla volta |
| `Dispose()` concorrente a una conversione o a `InitializeAsync` poteva causare eccezioni o lasciare Chrome in esecuzione | La conversione termina con un errore, Chrome viene sempre chiuso |
| Con `IdleTimeoutMs = 0` non venivano notificati `ChromeStarted`/`ChromeIdleShutdown` e `IsChromeActive` era sempre `false` | Eventi notificati per ogni conversione; `IsChromeActive` è `true` durante la conversione; `Shutdown()` chiude anche quel Chrome, anche durante l'avvio |
| `Shutdown()` durante l'avvio di Chrome poteva non fermarlo, o produrre `ChromeStarted` dopo `ChromeIdleShutdown` | La conversione in attesa termina con un errore e non viene notificato alcun evento; la cartella del profilo appena creata viene eliminata |
| Errori dell'attesa dei font, degli script e di `WaitForJavaScriptIdle` ignorati | La conversione fallisce con l'errore (il timeout di `WaitForJavaScriptIdle` resta non bloccante) |
| L'ultimo blocco del PDF poteva superare il limite di 500 MB | Il limite è applicato a ogni blocco |
| — | Nuova proprietà `AllowLocalFileAccessFromScripts` (default `true`) per impedire esplicitamente agli script di leggere file locali |

Correzioni senza effetti visibili sull'uso corretto: elaborazione dei messaggi CDP nell'ordine di arrivo, conteggio delle richieste di rete con i redirect, navigazioni che cambiano solo il frammento `#`, cartella temporanea con `#` o `%` nel percorso, tag `<header>` scambiato per `<head>`, lettura dello stdout di Chrome, `FindAndSetChromePath` con percorso `null`, eliminazione ritardata dei file HTML temporanei bloccati da Chrome, tag `<head>`/`<html>` finti dentro commenti, script, style, title o textarea ignorati nell'inserimento di `<base>`, ripristino di `window.setTimeout` dopo `WaitForJavaScriptIdle`, sfondo trasparente rimosso anche se il ripristino precedente era fallito, handler di chiusura dell'applicazione registrati anche con `IdleTimeoutMs = 0`, timeout di inattività calcolato sempre dalla fine dell'ultima conversione, file HTML temporaneo di una conversione in corso protetto da `CleanUpOrphanedTempDirs`, lettura dei blocchi del PDF conforme al flag `base64Encoded` del protocollo.
