# HtmlToPdf - User Guide

Library for converting HTML content to PDF using Chrome/Chromium in headless mode.

It is available in **two versions** with the same public API: **.NET Framework 4.8** and **.NET 10** (Windows). The source code is shared; the version to reference depends on the host application target.

## Table of Contents

- [Requirements](#requirements)
- [Initial Setup](#initial-setup)
- [Main Methods](#main-methods)
  - [CreatePdf](#createpdf---save-to-file)
  - [CreatePdfStream](#createpdfstream---save-to-memorystream)
  - [CreatePdfBatch](#createpdfbatch---batch-generation)
- [Configuration Options](#configuration-options)
  - [MarginOptions](#marginoptions---page-margins)
  - [NavigationOptions](#navigationoptions---navigation-options)
  - [WaitUntilNavigation](#waituntilnavigation---wait-conditions)
- [Chrome Lifecycle Management](#chrome-lifecycle-management)
- [Practical Examples](#practical-examples)
- [Direct Use of HtmlToPdfConverter](#direct-use-of-htmltopdfconverter)
  - [PdfOptions](#pdfoptions)
- [Environment Usage Guide](#environment-usage-guide)
  - [Usage in Windows Forms Applications](#usage-in-windows-forms-applications)
  - [Usage in ASP.NET 4.8 Applications](#usage-in-aspnet-48-applications)
  - [Usage in ASP.NET Core (.NET 10) Applications on IIS](#usage-in-aspnet-core-net-10-applications-on-iis)
- [Important Notes](#important-notes)
- [Paper Format](#paper-format)
- [Margin Measurement Units](#margin-measurement-units)
- [Technical Notes](#technical-notes)
- [Automated Tests](#automated-tests)
- [Changes in Version 1.6.0](#changes-in-version-160)

---

## Requirements

### Frameworks

The library can be compiled for two targets:

| Version | Project | Output | Build |
|---------|---------|--------|-------|
| **.NET Framework 4.8** | `HtmlToPdf.csproj` | `bin\HtmlToPdf.dll` | `Compila.bat` |
| **.NET 10** (Windows) | `HtmlToPdf.Net10.csproj` | `bin10\HtmlToPdf.dll` | `CompilaNet10.bat` |

- **.NET Framework 4.8**: compatible with **Windows Forms**, **WPF**, **Console**, and **ASP.NET 4.8** (WebForms, MVC) applications.
- **.NET 10**: compatible with **Console**, **Windows Forms**, **WPF**, and **ASP.NET Core** applications on Windows.

> **Note**: the two DLLs are not interchangeable. A .NET Framework 4.8 application must reference `bin\HtmlToPdf.dll`; a .NET 10 application must reference `bin10\HtmlToPdf.dll`.

### Runtime Environments

Unless explicitly stated otherwise, each version of the DLL must work **without differences** in both environments:

- **Windows applications** (Windows Forms, WPF, Console, services), running under an interactive user;
- **IIS web applications** (ASP.NET 4.8 WebForms/MVC for the 4.8 DLL, ASP.NET Core in-process/out-of-process for the .NET 10 DLL), running under the Application Pool identity.

Every change must be evaluated for both. Specifically, under IIS:

- the Application Pool user normally **cannot write** to `Program Files`, the site folder, or other users' profiles: the library only writes to the process temporary folder (`Path.GetTempPath()`);
- **there is no interactive session**: no windows, no prompts; Chrome is always headless;
- the `w3wp.exe` process can be **recycled or terminated at any time**, even with multiple processes running in parallel (overlapped recycling, web garden): Chrome must not outlive it (see [Guaranteed Chrome Termination](#guaranteed-chrome-termination)) and cleanup must not touch Chrome instances belonging to other processes;
- in ASP.NET 4.8, asynchronous page code must be registered with `RegisterAsyncTask` (see [Example 11](#example-11-usage-in-an-aspnet-webforms-aspx-page)).

### Version

Current version: **1.6.0** (identical for both DLLs).

- The version number is defined in `AssemblyInfo.cs` (.NET Framework 4.8) and in the `Version`, `AssemblyVersion`, and `FileVersion` properties of `HtmlToPdf.Net10.csproj` (.NET 10). Both projects must always have the same version number.
- **The version number is changed only upon explicit instruction** from the library maintainer. It must not be modified automatically, even after fixes or new features.

### Browser
- **Google Chrome** or **Chromium** installed on the system
- Alternatively, **chrome-headless-shell.exe** (standalone version) can be used

### Dependencies
- **Newtonsoft.Json** (Json.NET) - for communication with the Chrome DevTools Protocol

---

## Initial Setup

Before using the library, you need to configure the Chrome executable path.

### Automatic Chrome Discovery

```csharp
// Searches for Chrome on the system and automatically sets the path
// The first parameter is the optional path to chrome-headless-shell
// The second parameter (NoChange=true) avoids overwriting if already set
string ChromePath = HtmlToPdf.FindAndSetChromePath("", true);

if (string.IsNullOrEmpty(ChromePath))
{
    Console.WriteLine("Chrome not found on the system!");
}
```

Search order (`FindChromePath`, used by `FindAndSetChromePath`): `chrome-headless-shell.exe` in the specified folder, path registered in `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe`, `C:\Program Files\Google\Chrome\Application`, `C:\Program Files (x86)\Google\Chrome\Application`, `%LOCALAPPDATA%\Google\Chrome\Application` of the current user. `FindChromePath` returns the found path without setting it; with `NoChange = true`, `FindAndSetChromePath` does not modify an already configured path.

### Manual Path Configuration

```csharp
// Direct path configuration
HtmlToPdf.LocalChromePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
```

### Using chrome-headless-shell

```csharp
// If using chrome-headless-shell, specify the directory containing it
// It can be downloaded from: https://googlechromelabs.github.io/chrome-for-testing/#stable
string ChromiumPath = @"C:\Program Files\ChromeHeadlessShell";
HtmlToPdf.FindAndSetChromePath(ChromiumPath, true);
```

---

## Main Methods

### CreatePdf - Save to File

Converts HTML or a URL to PDF and saves directly to a file.

#### Synchronous Version

```csharp
bool CreatePdf
(
    string TxtHtml,           // HTML content to convert (or empty string)
    string TxtUrl,            // URL to convert (or null/empty string)
    string BaseUrl,           // Base URL to resolve relative paths (optional)
    bool ChkLandscape,        // true = landscape orientation, false = portrait
    MarginOptions Margini,    // Page margins (null for default)
    string PdfFile,           // Output PDF file path
    out string MsgErr         // Error message on failure
)
```

#### Synchronous Version with NavigationOptions

```csharp
bool CreatePdf
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    NavigationOptions NavOptions,  // Custom navigation options
    string PdfFile,
    out string MsgErr
)
```

#### Asynchronous Version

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

> **Return value**: `Item1` indicates operation success (`true` = success, `false` = error), `Item2` contains the error message on failure (empty string on success).

Common rules for `CreatePdf`, `CreatePdfStream`, and `CreatePdfBatch`:

- if both `TxtHtml` and `TxtUrl` are provided, **`TxtHtml`** is converted; if both are empty, the conversion fails;
- `TxtUrl` must be an absolute URL with scheme `http`, `https`, `file`, `data`, or `about`;
- **A4** paper format, background graphics printed, 10 mm margins if `Margini` is `null`, `Networkidle0` wait condition if `NavOptions` is `null`;
- synchronous methods internally execute the asynchronous version on a thread pool thread: they can also be called from a thread with a `SynchronizationContext` (UI, ASP.NET) without deadlock risk, though they block the calling thread until completion.

`CreatePdf` writes the file atomically: if conversion or writing fails, any pre-existing file with the same name remains intact (see [Important Notes](#important-notes), item 12).

---

### CreatePdfStream - Save to MemoryStream

Converts HTML or a URL to PDF and writes the result into a `MemoryStream`.

#### Synchronous Version

```csharp
bool CreatePdfStream
(
    string TxtHtml,
    string TxtUrl,
    string BaseUrl,
    bool ChkLandscape,
    MarginOptions Margini,
    MemoryStream MS,          // Destination MemoryStream
    out string MsgErr
)
```

#### Synchronous Version with NavigationOptions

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

#### Asynchronous Version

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

> **Return value**: `Item1` indicates operation success (`true` = success, `false` = error), `Item2` contains the error message on failure (empty string on success).

On success, `MS` contains **only** the PDF (any previous content is cleared) and is positioned at the beginning; if conversion fails, `MS` is left untouched (if writing to the stream itself fails, its contents are not usable). `MS` must be expandable: a `MemoryStream` backed by a fixed byte array produces an error.

---

### CreatePdfBatch - Batch Generation

Generates multiple PDFs sequentially using a single Chrome instance (more efficient).

#### Synchronous Version

```csharp
bool CreatePdfBatch
(
    List<PdfData> PdfList,    // List of PDFs to generate
    out string MsgErr         // First error encountered
)
```

#### Asynchronous Version

```csharp
async Task<Tuple<bool, string>> CreatePdfBatchAsync
(
    List<PdfData> PdfList
)
```

> **Return value**: `Item1` indicates overall success (`true` only if all PDFs were generated), `Item2` contains the first error message encountered (empty string if all PDFs succeeded). Individual results are available in the `Success` and `MsgErr` properties of each `PdfData` item.

Batch behavior:

- items are processed sequentially with the same Chrome instance; an error on one item (page not found, wait timeout, etc.) does not stop the others;
- if Chrome closes or becomes unusable during the batch, remaining unprocessed items are marked as failed with the message `Interruzione batch: Chrome non risponde.`; the next call restarts Chrome;
- a `null` item in the list is reported in the global message (`Errore PDF #n: elemento nullo.`) and skipped;
- if Chrome cannot be started, the error message is copied into every item.

#### PdfData Class

```csharp
public class PdfData
{
    public string TxtHtml = "";           // HTML content
    public string TxtUrl = "";            // URL to convert
    public string BaseUrl = "";           // Base URL
    public bool Landscape = false;        // Orientation
    public MarginOptions Margins = null;  // Margins
    public NavigationOptions NavOptions = null;  // Navigation options
    public MemoryStream MS = null;        // Input/Output: PDF stream (see note)
    public string MsgErr = "";            // Output: error message
    public bool Success = false;          // Output: conversion outcome
}
```

> **Note on the `MS` field**: The `MS` field can be used in two ways:
> - **`null` (recommended)**: The library automatically creates a new `MemoryStream` for each generated PDF
> - **Existing MemoryStream**: If an already-created `MemoryStream` is passed, the library clears it (`SetLength(0)`) and writes the PDF into it
>
> **Important**: The developer is responsible for calling `Dispose()` on the `MemoryStream` instances in `PdfData` after use. The library does not automatically dispose the streams so that callers can access the generated data.

---

## Configuration Options

### MarginOptions - Page Margins

Defines PDF page margins. Values can be specified in different measurement units.

#### Supported Units

| Unit | Example | Description |
|------|---------|-------------|
| px | "20px" | Pixels |
| mm | "10mm" | Millimeters |
| cm | "2.5cm" | Centimeters |
| in | "1in" | Inches |
| pt | "12pt" | Typographic points (1/72 inch) |
| pc | "1pc" | Pica (1/6 inch) |
| (none) | "20" | Interpreted as pixels |

> Allowed values: non-negative number (`.` or `,` decimal separator) optionally followed by one of the listed units; `null` or empty string means 0. A negative, non-numeric value or an unsupported unit (e.g., `"1em"`, `"5%"`) causes **conversion to fail** with a message indicating the invalid margin.

#### Constructors

```csharp
// Default margins (10 pixels on all sides)
var margins = new MarginOptions();

// Same value for all sides
var margins = new MarginOptions("20mm");

// Specific values for each side (Top, Right, Bottom, Left)
var margins = new MarginOptions("15mm", "20mm", "15mm", "20mm");
```

> **Note on defaults**: The parameterless `MarginOptions()` constructor sets 10 **pixels** on all sides. However, when `null` is passed as the `Margini` parameter to `CreatePdf`/`CreatePdfStream`, the library internally uses 10 **millimeters** on all sides (see [Important Notes](#important-notes)).

#### Static Properties

```csharp
// Standard document margins (20mm on all sides)
MarginOptions.Default

// No margins
MarginOptions.None
```

---

### NavigationOptions - Navigation Options

Controls waiting behavior during page loading.

> **Important note**: If `NavigationOptions` is not specified in `CreatePdf`/`CreatePdfStream`, the library automatically uses `WaitUntil = Networkidle0` as the default (safer for dynamic pages).

#### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Timeout` | int | 30000 | General timeout in milliseconds |
| `WaitUntil` | WaitUntilNavigation[] | Load | Navigation wait conditions |
| `WaitForSelector` | string | null | CSS selector to wait for |
| `WaitForSelectorTimeout` | int | 30000 | Timeout for WaitForSelector |
| `WaitForFunction` | string | null | JavaScript expression that must return true |
| `WaitForFunctionTimeout` | int | 30000 | Timeout for WaitForFunction |
| `WaitForJavaScriptIdle` | bool | false | Waits for JavaScript to become idle |
| `JavaScriptIdleTime` | int | 500 | JS inactivity duration to consider the page ready |
| `JavaScriptIdleTimeout` | int | 10000 | Maximum timeout for WaitForJavaScriptIdle |

Constraints: `Timeout`, `WaitForSelectorTimeout`, `WaitForFunctionTimeout`, and `JavaScriptIdleTimeout` must be greater than zero (selector, function, and idle timeouts are validated only when the corresponding wait is active); `JavaScriptIdleTime` cannot be negative. An invalid value causes conversion to fail. If `WaitForSelector` or `WaitForFunction` are not satisfied within the timeout, conversion fails; if `JavaScriptIdleTimeout` expires, PDF generation proceeds anyway. All timeouts are in milliseconds; a single command sent to Chrome cannot exceed 180 seconds.

> **Note on `WaitUntil` default**: The `NavigationOptions` constructor sets `WaitUntil = Load` by default. However, when `null` is passed as `NavigationOptions` to `CreatePdf`/`CreatePdfStream`, the library automatically uses `WaitUntil = Networkidle0`, which is safer for pages with dynamic content.

#### Example

```csharp
var navOptions = new NavigationOptions
{
    WaitUntil = new[] { WaitUntilNavigation.Networkidle0 },
    WaitForFunction = "window.pdfReady === true",
    WaitForFunctionTimeout = 10000
};
```

---

### WaitUntilNavigation - Wait Conditions

Enum defining when navigation is considered complete.

| Value | Description |
|-------|-------------|
| `Load` | Waits for the browser's 'load' event |
| `DOMContentLoaded` | Waits for the 'DOMContentLoaded' event |
| `Networkidle0` | Waits until there are no active network connections for 500ms |
| `Networkidle2` | Waits until there are at most 2 active network connections for 500ms |

**Tip**: For pages with dynamic content (charts, AJAX), use `Networkidle0`.

---

## Chrome Lifecycle Management

The library automatically manages Chrome, reusing it across conversions to improve performance.

### How Chrome Reuse Works

When generating a PDF, the library:
1. **Starts Chrome** (if not already running)
2. **Generates the PDF**
3. **Keeps Chrome alive** for a period, waiting for further requests
4. **Automatically closes Chrome** if no new requests arrive before the timeout

This behavior significantly improves performance: starting Chrome takes time (1-2 seconds), so reusing it for multiple consecutive conversions is much faster.

### Guaranteed Chrome Termination

Every Chrome process started by the library is assigned, immediately after launch, to a **Windows Job Object** with the *kill on job close* option. The job belongs to the process that started Chrome (the Windows application or `w3wp.exe`):

- on normal shutdown (`Shutdown`, idle timeout, `Dispose`, application exit), the library closes the job and Windows terminates Chrome along with all its child processes;
- if the host process terminates abnormally (crash, Task Manager, forced IIS recycle) **without executing any cleanup code**, Windows still closes the job and therefore Chrome: no orphaned Chrome processes remain.

This mechanism is verified in both 64-bit and 32-bit processes (for example, an Application Pool with "Enable 32-Bit Applications"). If the job cannot be created (rare case, e.g., due to environment restrictions), the library continues to work and termination falls back to `Shutdown` and application-exit handlers, as in previous versions. In all cases, `taskkill /T` is only used while the Chrome process handle is still open, so it can never hit an unrelated process with the same PID.

Chrome is launched with `--log-level=3` and **without** `--disable-software-rasterizer`: with that flag combined with `--disable-gpu`, the GPU process failed on every launch and Chrome wrote errors to `debug.log` in its executable directory (for example `C:\Program Files\ChromeHeadlessShell\debug.log`), growing without bound.

### Configuring the Idle Timeout

The idle timeout determines **how long Chrome stays alive** after the last conversion, waiting for new requests.

```csharp
// Default value: 60 seconds (60000 milliseconds)
// Chrome stays alive for 1 minute after the last conversion
HtmlToPdf.IdleTimeoutMs = 60000;

// Example: increase to 5 minutes for applications with frequent conversions
HtmlToPdf.IdleTimeoutMs = 300000;

// Example: reduce to 10 seconds to save memory
HtmlToPdf.IdleTimeoutMs = 10000;

// Example: disable reuse (Chrome is closed after each conversion)
// Useful when generating a single PDF and wanting to free memory immediately
HtmlToPdf.IdleTimeoutMs = 0;
```

**Guidelines for choosing the timeout:**

| Scenario | Recommended Timeout | Reason |
|----------|---------------------|--------|
| Web application with many requests | 2-5 minutes (120000-300000) | Chrome stays ready, fast conversions |
| Desktop application with occasional use | 30-60 seconds (30000-60000) | Good balance between speed and memory |
| Single batch conversion | 0 | Closes Chrome immediately after, frees resources |
| Low-memory server | 10-30 seconds (10000-30000) | Frees memory faster |

### Behavior with timeout = 0 (Reuse Disabled)

When `IdleTimeoutMs = 0` is set, Chrome reuse is **completely disabled**:

1. **On every conversion**: a **new Chrome instance** is started
2. **After every conversion**: Chrome is **closed immediately**
3. **No pool**: no instance is kept in memory

```csharp
// Completely disables Chrome reuse
HtmlToPdf.IdleTimeoutMs = 0;

// From this point on, every call to CreatePdf/CreatePdfStream:
// 1. Starts Chrome (1-2 seconds)
// 2. Generates the PDF
// 3. Closes Chrome immediately
```

Even without a pool, events and state remain valid: for each conversion, `ChromeStarted` (at startup) and `ChromeIdleShutdown` (at shutdown) are raised, `IsChromeActive` is `true` while the conversion is in progress, and `Shutdown()` also closes the Chrome of an in-progress conversion, including one still starting up (the conversion ends with an error). If `IdleTimeoutMs` is set to 0 while a conversion is using the pooled Chrome, Chrome is closed when that conversion completes.

#### Pros and Cons in ASP.NET 4.8

| Aspect | Timeout = 0 (no reuse) | Timeout > 0 (with reuse) |
|--------|------------------------|--------------------------|
| **Memory** | Freed immediately after each PDF | Chrome uses ~100-200 MB while active |
| **Speed** | Slower: +1-2 sec per PDF | Fast: Chrome already ready |
| **App Pool Recycle** | No issues | Chrome is closed automatically |
| **Concurrent Requests** | Each request starts/closes Chrome (serialized) | Requests serialized, Chrome shared |
| **Stability** | Every PDF starts "clean" | Potential memory leaks on long-running usage |

#### When to Use timeout = 0 in ASP.NET 4.8

**Recommended** when:
- PDFs are generated **rarely** (a few times a day)
- The server has **limited RAM** available
- **Stability issues** occur with Chrome staying open for long periods
- **Maximum resource cleanup** after each operation is desired

**Not recommended** when:
- **Many PDFs** are generated sequentially or frequently
- **Response speed** is critical for the user
- **Traffic spikes** occur (e.g., end-of-month reports)

#### Recommended Configuration for ASP.NET 4.8

```csharp
// In Global.asax - Application_Start
protected void Application_Start()
{
    // Configure Chrome once at application startup
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    
    // OPTION 1: Reuse enabled (default, recommended for most cases)
    // Chrome stays active for 2 minutes after the last conversion
    HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
    
    // OPTION 2: Reuse disabled (for low-memory servers)
    // HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 0;
}

// In Global.asax - Application_End (optional, the library already handles shutdown)
protected void Application_End()
{
    // Force Chrome shutdown when the application stops
    HtmlToPdf.HtmlToPdf.Shutdown();
}
```

> **Note**: The library automatically handles Chrome shutdown when IIS recycles the Application Pool or when the application terminates. Calling `Shutdown()` in `Application_End` is not strictly required, but can help achieve a faster, cleaner shutdown.

### Properties

| Property | Type | Description |
|----------|------|-------------|
| `IdleTimeoutMs` | int | Idle timeout in milliseconds. Default: 60000 (60 seconds). Chrome is automatically closed after this period with no conversions. Set to 0 to disable reuse. |
| `IsChromeActive` | bool | `true` only if Chrome is initialized, running, and with an open CDP connection: either the pooled instance or, with `IdleTimeoutMs = 0`, the in-progress conversion's instance. It is `false` during startup and after a Chrome crash (the pool will restart it on the next conversion). |
| `LocalChromePath` | string | Path of the configured Chrome executable |
| `AllowLocalFileAccessFromScripts` | bool | Default `true`. If explicitly set to `false`, HTML scripts cannot read local files (see [Important Notes](#important-notes), item 10). Takes effect from the next conversion: if Chrome is active with the previous setting, it is restarted. |

### Events

| Event | Description |
|-------|-------------|
| `ChromeStarted` | Raised when Chrome is started (in the pool or, with `IdleTimeoutMs = 0`, for each conversion) |
| `ChromeIdleShutdown` | Raised when Chrome is closed: idle timeout, `Shutdown()`, `IdleTimeoutMs = 0` (at the end of each conversion), Chrome no longer usable |

Events are raised **asynchronously**, on a thread pool thread, after the library has released its locks, one at a time and in the order they occur. As a result:

- a handler can itself start a conversion, even a synchronous one, without deadlock risk;
- an exception in a handler is ignored: it does not fail the conversion, does not block other subscribers, and for the idle timer event it does not terminate the process;
- when `CreatePdf` returns control, the `ChromeStarted` handler might not have run yet;
- every `ChromeIdleShutdown` follows its corresponding `ChromeStarted` and never arrives before it. If Chrome is closed (for example via `Shutdown()`) while still starting up, neither event is raised and the waiting conversion fails with an error.

### Management Methods

```csharp
// Forces immediate Chrome shutdown (without waiting for the timeout)
// Useful when the application is about to exit or to free memory.
// Does not wait for in-progress conversions: they are aborted and end with an error (no exception).
HtmlToPdf.Shutdown();

// Cleans up orphaned temporary directories (useful after crashes or forced terminations)
// Deletes only folders older than N hours (default: 2)
int deletedFolders = HtmlToPdf.CleanUpOrphanedTempDirs(2);
```

### CleanUpOrphanedTempDirs - Temporary Directory Cleanup

This method deletes orphaned temporary directories created by the library during previous sessions (`HtmlToPdf_*` Chrome profiles) and leftover temporary HTML files (`HtmlToPdf_*.html`), if older than `MaxAgeHours` hours. It is useful for reclaiming disk space after crashes, forced terminations, or IIS Application Pool recycles.

The method is safe even with multiple processes using the library concurrently (IIS overlapped recycling, multiple applications on the same machine): **it never deletes the profile of a still-running Chrome**, neither from this process nor from others (the profile's `lockfile` is locked), nor the temporary HTML file of an in-progress conversion in this process. A negative `MaxAgeHours` value is treated as 0. Returns the number of deleted directories and files.

#### When to Use It

| Scenario | Recommended | Notes |
|----------|-------------|-------|
| **At application startup** | Yes | Cleans up leftovers from previous crashes or forced terminations |
| **Periodically (scheduled job)** | Yes | For servers with many conversions, prevents folder accumulation |
| **During normal shutdown** | No | The library automatically cleans up its own directories |
| **After a detected crash** | Yes | Reclaims disk space immediately |

#### Practical Example in ASP.NET 4.8

```csharp
// Global.asax.cs
protected void Application_Start()
{
    // Clean up any orphaned directories from previous sessions
    int cleaned = HtmlToPdf.HtmlToPdf.CleanUpOrphanedTempDirs(2);
    if (cleaned > 0)
    {
        System.Diagnostics.Trace.TraceInformation(
            "HtmlToPdf: cleaned " + cleaned + " orphaned temporary directories");
    }
    
    // Configure Chrome
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
}
```

#### Practical Example in Windows Forms

```csharp
// Program.cs
static void Main()
{
    // Cleanup at startup
    HtmlToPdf.HtmlToPdf.CleanUpOrphanedTempDirs(2);
    
    // Configure Chrome
    HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
    
    Application.EnableVisualStyles();
    Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new MainForm());
}
```

> **Safety note**: The method acts only on `HtmlToPdf_*` directories and `HtmlToPdf_*.html` files in the process temporary directory (`Path.GetTempPath()`), only if older than the specified number of hours (default: 2 hours), and never on profiles of a running Chrome, identified by the locked `lockfile`. Under IIS, the temporary directory depends on the Application Pool identity: the method only cleans the current pool's folder.

---

## Practical Examples

### Example 1: Simple HTML Conversion

```csharp
string html = @"
<!DOCTYPE html>
<html>
<head><title>Test</title></head>
<body>
    <h1>Sample Document</h1>
    <p>Document content.</p>
</body>
</html>";

string msgErr;
bool success = HtmlToPdf.CreatePdf(html, null, null, false, null, "output.pdf", out msgErr);

if (!success)
{
    Console.WriteLine("Error: " + msgErr);
}
```

### Example 2: Conversion from URL

```csharp
string msgErr;
bool success = HtmlToPdf.CreatePdf("", "https://www.example.com", null, false, null, "website.pdf", out msgErr);
```

### Example 3: Landscape PDF with Custom Margins

```csharp
var margins = new MarginOptions("15mm", "20mm", "15mm", "20mm");
string msgErr;

bool success = HtmlToPdf.CreatePdf(
    html,           // HTML content
    null,           // no URL
    "",             // no base URL
    true,           // landscape = true
    margins,        // custom margins
    "landscape.pdf",
    out msgErr
);
```

### Example 4: Conversion to MemoryStream

```csharp
using (MemoryStream ms = new MemoryStream())
{
    string msgErr;
    bool success = HtmlToPdf.CreatePdfStream(html, null, null, false, null, ms, out msgErr);
    
    if (success)
    {
        ms.Position = 0;
        // Use the MemoryStream (e.g., send as HTTP response)
        File.WriteAllBytes("output.pdf", ms.ToArray());
    }
}
```

### Example 5: Page with Dynamic Content (JavaScript)

For pages that load content via JavaScript, use `NavigationOptions`:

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

### Example 6: Waiting for a JavaScript Variable

If the page signals readiness with a variable (e.g., `window.pdfReady = true`):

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

### Example 7: Waiting for a Specific Element

To wait until an element is present in the DOM:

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

### Example 8: Batch PDF Generation

```csharp
var pdfList = new List<PdfData>();

// First PDF from HTML
pdfList.Add(new PdfData { TxtHtml = "<html>...</html>" });

// Second PDF from URL
pdfList.Add(new PdfData { TxtUrl = "https://www.example.com" });

// Third PDF in landscape with margins
pdfList.Add(new PdfData 
{ 
    TxtHtml = "<html>...</html>",
    Landscape = true,
    Margins = new MarginOptions("15mm")
});

string msgErr;
bool allOk = HtmlToPdf.CreatePdfBatch(pdfList, out msgErr);

// Check individual results and save PDFs
foreach (var pdf in pdfList)
{
    if (pdf.Success)
    {
        // pdf.MS contains the MemoryStream of the generated PDF
        File.WriteAllBytes("output_" + pdfList.IndexOf(pdf) + ".pdf", pdf.MS.ToArray());
    }
    else
    {
        Console.WriteLine("Error: " + pdf.MsgErr);
    }
}

// IMPORTANT: Dispose streams after use
foreach (var pdf in pdfList)
{
    pdf.MS?.Dispose();
}
```

> **Note**: The library automatically creates `MemoryStream` instances for each `PdfData` if the `MS` field is `null`. However, the developer is responsible for calling `Dispose()` on the streams after use to free memory.

### Example 9: Asynchronous Usage

```csharp
public async Task GeneratePdfAsync()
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
        Console.WriteLine("Error: " + result.Item2);
    }
}
```

### Example 10: Handling Chrome Events

```csharp
// Subscribe to events
HtmlToPdf.ChromeStarted += (sender, e) => 
{
    Console.WriteLine("Chrome started");
};

HtmlToPdf.ChromeIdleShutdown += (sender, e) => 
{
    Console.WriteLine("Chrome closed");   // idle timeout, Shutdown(), IdleTimeoutMs = 0, etc. (async notification)
};

// Configure idle timeout (e.g., 2 minutes)
HtmlToPdf.IdleTimeoutMs = 120000;
```

### Example 11: Usage in an ASP.NET WebForms (.aspx) Page

Example of PDF generation with direct download in an ASPX page:

```aspx
<%@ Page Language="C#" AutoEventWireup="true" Async="true" %>
<%@ Import Namespace="System.IO" %>

<script runat="server">
protected void btnDownload_Click(object sender, EventArgs e)
{
    // Asynchronous work must be registered as a PageAsyncTask (do not use "async void").
    RegisterAsyncTask(new PageAsyncTask(GeneratePdfAsync));
}

private async System.Threading.Tasks.Task GeneratePdfAsync()
{
    string sourceUrl = "https://www.example.com/report.html";

    try
    {
        // NOTE: FindAndSetChromePath should be called ONCE
        // in Application_Start (Global.asax), not here on every request.
        // Shown here only for completeness of the standalone example.
        HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);

        using (MemoryStream pdfStream = new MemoryStream())
        {
            var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(
                null,           // TxtHtml - null because we use the URL
                sourceUrl,      // TxtUrl - URL to convert
                null,           // BaseUrl
                false,          // Landscape
                null,           // Margins (default)
                pdfStream
            );

            if (result.Item1)
            {
                byte[] pdfBytes = pdfStream.ToArray();

                Response.Clear();
                Response.ContentType = "application/pdf";
                Response.AddHeader("Content-Disposition", "attachment; filename=document.pdf");
                Response.AddHeader("Content-Length", pdfBytes.Length.ToString());
                Response.BinaryWrite(pdfBytes);
                Response.Flush();
                Response.SuppressContent = true;
                Context.ApplicationInstance.CompleteRequest();
            }
            else
            {
                // Error handling
                lblError.Text = "Error: " + result.Item2;
                lblError.Visible = true;
            }
        }
    }
    catch (Exception ex)
    {
        lblError.Text = "Error: " + ex.Message;
        lblError.Visible = true;
    }
}
</script>

<html>
<body>
    <form id="form1" runat="server">
        <asp:Button ID="btnDownload" runat="server" Text="Generate PDF" OnClick="btnDownload_Click" />
        <asp:Label ID="lblError" runat="server" ForeColor="Red" Visible="false" />
    </form>
</body>
</html>
```

**Notes for ASP.NET usage:**
- Set `Async="true"` in the `@Page` directive to use asynchronous methods
- `web.config` must specify `<compilation targetFramework="4.8" />` and `<httpRuntime targetFramework="4.8" />`: without them, the page is compiled as .NET 4.0 and `async`/`await` are not available
- Register work with `RegisterAsyncTask(new PageAsyncTask(...))` instead of an `async void` handler
- Use `CreatePdfStreamAsync` (or `CreatePdfBatchAsync` for multiple PDFs) to avoid blocking the request thread
- After `BinaryWrite`, use `Response.Flush()`, `Response.SuppressContent = true`, and `Context.ApplicationInstance.CompleteRequest()` instead of `Response.End()`, which throws `ThreadAbortException`
- A complete example (selecting one or more pages, downloading a PDF or a ZIP) is `TestHtmlToPdf.aspx`, in the solution folder
- **IMPORTANT**: Chrome setup (`FindAndSetChromePath`) must be performed once in `Application_Start` in `Global.asax`, not on every request (see section [Usage in ASP.NET 4.8 Applications](#usage-in-aspnet-48-applications))

---

## Direct Use of HtmlToPdfConverter

The static `HtmlToPdf` class is the recommended entry point: it manages the Chrome pool, request serialization, and automatic shutdown. `HtmlToPdfConverter` is the underlying class, also public, to be used when options not exposed by the facade are needed (paper format, scale, header and footer, page ranges, etc.) or when explicit control over Chrome's lifecycle is required.

Each instance starts **its own Chrome** and must be closed with `Dispose()`. Instances do not participate in the facade's pool, idle timeout, or events. The process still remains tied to the application via Job Object.

```csharp
string msgErr;
if (!HtmlToPdfConverter.SetChromiumPath(HtmlToPdf.FindChromePath(""), out msgErr))
{
    Console.WriteLine(msgErr);
    return;
}

using (HtmlToPdfConverter converter = new HtmlToPdfConverter())
{
    // converter.AllowLocalFileAccessFromScripts = false;   // optional, before InitializeAsync
    var init = await converter.InitializeAsync();           // startup timeout in ms (default 30000)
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

    var pdf = await converter.ConvertHtmlToPdfAsync(html, options, nav);   // Item1 = byte[] or null
    if (pdf.Item1 == null) Console.WriteLine(pdf.Item2);
}
```

| Member | Description |
|--------|-------------|
| `static SetChromiumPath(path, out msgErr)` | Sets the Chrome executable for subsequently created instances (process-wide shared value) |
| `InitializeAsync(timeoutMs = 30000)` | Starts Chrome and opens the working page. Fails if the temporary profile cannot be created |
| `ConvertHtmlToPdfAsync` / `ConvertUrlToPdfAsync` | Return the PDF as `byte[]` (`null` + message on error) |
| `ConvertHtmlToPdfStreamAsync` / `ConvertUrlToPdfStreamAsync` | Return a new `MemoryStream` positioned at the beginning |
| `ConvertHtmlToPdfToStreamAsync` / `ConvertUrlToPdfToStreamAsync` | Write the PDF to a provided stream (must be writable). On error, the stream may contain partial data |
| `ConvertHtmlToFileAsync` / `ConvertUrlToFileAsync` | Write to a file atomically; use default `NavigationOptions` |
| `IsHealthy` | `true` if Chrome is running and the connection is open |
| `AllowLocalFileAccessFromScripts` | See [Important Notes](#important-notes), item 10. Must be set before `InitializeAsync` |
| `ScriptWait` | Additional fixed wait (ms) after the `load` event. Default 0 |
| `Dispose()` | Closes Chrome; aborts in-progress conversions (see note item 1) |

Differences compared to the facade:

- if `NavigationOptions` is `null`, `new NavigationOptions()` is used, i.e., **`WaitUntil = Load`** (the facade uses `Networkidle0`);
- if `PdfOptions` is `null`, `new PdfOptions()` is used: portrait A4, 10 mm margins, background graphics printed, accessible (tagged) PDF;
- conversions on the same instance are executed one at a time; for parallel conversions, use multiple instances.

### PdfOptions

| Property | Default | Description |
|----------|---------|-------------|
| `Format` | `PaperFormat.A4` | Paper format: `A0`-`A6`, `Letter`, `Legal`, `Tabloid`, `Ledger`, or `new PaperFormat(width, height)` in inches (positive values) |
| `Landscape` / `Orientation` | portrait | Orientation (the two properties are equivalent) |
| `Margins` (alias `MarginOptions`) | 10 mm per side | See [MarginOptions](#marginoptions---page-margins) |
| `Scale` | 1 | Content scale, automatically clamped to the range 0.1-2 |
| `PrintBackground` | `true` | Prints CSS background colors and images |
| `OmitBackground` | `false` | Transparent page background instead of white |
| `DisplayHeaderFooter` | `false` | Enables header and footer |
| `HeaderTemplate` / `FooterTemplate` | empty | HTML with special classes `date`, `title`, `url`, `pageNumber`, `totalPages` |
| `PageRanges` | all | Pages to print, e.g., `"1-5, 8, 11-13"`. A range beyond the page count produces an error |
| `PreferCssPageSize` | `false` | Uses CSS `@page` dimensions instead of `Format` |
| `GenerateTaggedPdf` | `true` | Accessible (tagged) PDF |
| `GenerateDocumentOutline` | `false` | PDF bookmarks generated from headings |

---

## Environment Usage Guide

This section describes specific considerations when using the library in different types of applications.

### Usage in Windows Forms Applications

Windows Forms applications are typically **single-user** and have a simpler lifecycle than web applications.

#### Main Considerations

1. **Do not block the UI thread**
   
   Generating a PDF can take several seconds. Always use asynchronous methods or run the conversion on a separate thread to avoid freezing the interface.

   ```csharp
   // WRONG: blocks the user interface
   private void btnGenerate_Click(object sender, EventArgs e)
   {
       string msgErr;
       HtmlToPdf.HtmlToPdf.CreatePdf(html, null, null, false, null, "output.pdf", out msgErr);
   }

   // CORRECT: uses async/await
   private async void btnGenerate_Click(object sender, EventArgs e)
   {
       btnGenerate.Enabled = false;
       lblStatus.Text = "Generating...";
       
       try
       {
           var result = await HtmlToPdf.HtmlToPdf.CreatePdfAsync(
               html, null, null, false, null, "output.pdf");
           
           if (result.Item1)
           {
               MessageBox.Show("PDF generated successfully!");
           }
           else
           {
               MessageBox.Show("Error: " + result.Item2);
           }
       }
       finally
       {
           btnGenerate.Enabled = true;
           lblStatus.Text = "";
       }
   }
   ```

2. **Configuration at application startup**
   
   Configure Chrome once at startup, for example in the main form constructor or in `Program.cs`.

   ```csharp
   // In Program.cs
   static void Main()
   {
       // Configure Chrome at startup
       HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
       
       Application.EnableVisualStyles();
       Application.SetCompatibleTextRenderingDefault(false);
       Application.Run(new MainForm());
   }
   ```

3. **Idle timeout**
   
   For desktop applications with occasional use, the default timeout (60 seconds) is generally adequate. If the user generates PDFs rarely, it can be reduced to free memory faster.

   ```csharp
   // For occasional use: Chrome closes after 30 seconds of inactivity
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 30000;
   
   // For frequent use: Chrome stays active longer
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
   ```

4. **Application shutdown**
   
   The library automatically handles Chrome shutdown when the application exits. However, for a cleaner shutdown, `Shutdown()` can be called explicitly.

   ```csharp
   // In the main form
   protected override void OnFormClosing(FormClosingEventArgs e)
   {
       HtmlToPdf.HtmlToPdf.Shutdown();
       base.OnFormClosing(e);
   }
   ```

5. **Error handling with user feedback**
   
   Always show understandable error messages to the user.

   ```csharp
   var result = await HtmlToPdf.HtmlToPdf.CreatePdfAsync(...);
   if (!result.Item1)
   {
       if (result.Item2.Contains("Chrome non trovato"))
       {
           MessageBox.Show("Google Chrome is not installed. Please install it to generate PDFs.", "Chrome Required", MessageBoxButtons.OK, MessageBoxIcon.Warning);
       }
       else
       {
           MessageBox.Show("Error during generation: " + result.Item2, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
       }
   }
   ```

#### Summary for Windows Forms

| Aspect | Recommendation |
|--------|----------------|
| Methods to use | `CreatePdfAsync` / `CreatePdfStreamAsync` (asynchronous) |
| Chrome configuration | Once in `Program.cs` or in the form constructor |
| Recommended timeout | 30-60 seconds for normal use |
| Shutdown | Optional: `Shutdown()` in `OnFormClosing` |
| UI thread | Never block, always use async/await |

---

### Usage in ASP.NET 4.8 Applications

ASP.NET 4.8 applications introduce additional challenges: **concurrent requests**, **Application Pool recycling**, and **server memory management**.

#### Main Considerations

1. **Configuration in Application_Start**
   
   Configure Chrome **once** at application startup, not on every request.

   ```csharp
   // Global.asax.cs
   protected void Application_Start()
   {
       // Configure Chrome ONCE
       HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
       
       // Set idle timeout (optional)
       HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000; // 2 minutes
   }
   ```

   > **IMPORTANT**: Do not call `FindAndSetChromePath` on every request! This would cause unnecessary overhead.

2. **Always use asynchronous methods**
   
   In ASP.NET it is essential not to block thread pool threads. Always use `Async="true"` on the page and asynchronous methods.

   ```aspx
   <%@ Page Language="C#" Async="true" %>
   ```

   ```csharp
   // CORRECT: asynchronous method registered as PageAsyncTask
   protected void btnGenerate_Click(object sender, EventArgs e)
   {
       RegisterAsyncTask(new PageAsyncTask(async () =>
       {
           var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(...);
       }));
   }
   
   // WRONG: synchronous method blocks the thread
   protected void btnGenerate_Click(object sender, EventArgs e)
   {
       HtmlToPdf.HtmlToPdf.CreatePdfStream(...); // Blocks the thread!
   }
   ```

3. **Concurrent request handling**
   
   The library is **thread-safe** and automatically serializes requests via a semaphore. This means:
   - Requests are processed **one at a time**
   - If 10 concurrent requests arrive, they are queued
   - No conflicts or corruption occur
   
   > **Note**: If the server receives many simultaneous PDF generation requests, users may experience wait times. Consider limiting concurrent requests at the application level or using a queue.

4. **Application Pool recycling**
   
   IIS periodically recycles the Application Pool (by default every 29 hours or when memory exceeds a threshold). The library handles this scenario automatically:
   - Chrome is closed when the Application Pool stops
   - Chrome is also closed if `w3wp.exe` terminates abnormally (crash, forced kill): every Chrome instance is bound to the process that started it via a Windows Job Object (see [Guaranteed Chrome Termination](#guaranteed-chrome-termination))
   - Chrome is restarted on the first request after recycling
   
   For a cleaner shutdown, you can add:

   ```csharp
   // Global.asax.cs
   protected void Application_End()
   {
       HtmlToPdf.HtmlToPdf.Shutdown();
   }
   ```

5. **Memory management**
   
   Chrome consumes about **100-200 MB of RAM** when active. On resource-constrained servers:

   ```csharp
   // Low-RAM server: short timeout
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 30000; // 30 seconds
   
   // High-RAM server with many requests: long timeout
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 300000; // 5 minutes
   
   // Sporadic generation: disable reuse
   HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 0;
   ```

6. **Application Pool permissions and identity**
   
   The Application Pool must have permissions to:
   - Read and execute Chrome/Chromium: use an installation in `Program Files` (Chrome for all users or `chrome-headless-shell` in `C:\Program Files\ChromeHeadlessShell`). Chrome installed only for a single user (`%LOCALAPPDATA%`) is not visible to the pool identity
   - Write to the temporary folder (`%TEMP%` of the pool identity): Chrome profile and temporary HTML files. If not writable, Chrome is not started and the error message indicates the path
   - Create files in the destination folder, if using `CreatePdf` (atomic writing creates a temporary file next to the PDF)
   - Access the network (if converting external URLs)
   
   If permission errors occur, check the Application Pool identity in IIS settings.

7. **HTTP request timeout**
   
   Generating complex PDFs can take time. Ensure the HTTP request timeout is sufficient:

   ```xml
   <!-- Web.config -->
   <system.web>
       <httpRuntime executionTimeout="120" /> <!-- 2 minutes -->
   </system.web>
   ```

8. **Error logging**
   
   In production, always log errors to diagnose issues:

   ```csharp
   var result = await HtmlToPdf.HtmlToPdf.CreatePdfStreamAsync(...);
   if (!result.Item1)
   {
       // Log error (example with log4net, NLog, or System.Diagnostics)
       System.Diagnostics.Trace.TraceError("PDF generation error: " + result.Item2);
       
       // Generic message to the user
       lblError.Text = "An error occurred while generating the PDF.";
   }
   ```

#### Complete Example for ASP.NET 4.8

```csharp
// Global.asax.cs
public class Global : System.Web.HttpApplication
{
    protected void Application_Start()
    {
        // Configure Chrome at startup
        string chromePath = HtmlToPdf.HtmlToPdf.FindAndSetChromePath("", true);
        
        if (string.IsNullOrEmpty(chromePath))
        {
            System.Diagnostics.Trace.TraceError("WARNING: Chrome not found!");
        }
        
        // 2-minute timeout (suitable for most cases)
        HtmlToPdf.HtmlToPdf.IdleTimeoutMs = 120000;
        
        // Subscribe to events for logging (optional)
        HtmlToPdf.HtmlToPdf.ChromeStarted += (s, e) => 
            System.Diagnostics.Trace.TraceInformation("Chrome started");
        HtmlToPdf.HtmlToPdf.ChromeIdleShutdown += (s, e) => 
            System.Diagnostics.Trace.TraceInformation("Chrome closed");
    }

    protected void Application_End()
    {
        HtmlToPdf.HtmlToPdf.Shutdown();
    }
}
```

#### Summary for ASP.NET 4.8

| Aspect | Recommendation |
|--------|----------------|
| Chrome configuration | Once in `Application_Start` |
| Methods to use | `CreatePdfStreamAsync` (asynchronous) |
| Page directive | `Async="true"` |
| Recommended timeout | 60-120 seconds (memory/performance balance) |
| Concurrent requests | Handled automatically (serialized) |
| Shutdown | `Shutdown()` in `Application_End` |
| Permissions | Verify Application Pool identity |
| HTTP timeout | Increase `executionTimeout` if needed |

---

### Usage in ASP.NET Core (.NET 10) Applications on IIS

The same considerations as ASP.NET 4.8 apply (configure once at startup, asynchronous methods, Application Pool permissions, serialized requests), with these differences:

- reference the **.NET 10** DLL (`bin10\HtmlToPdf.dll`) and `Newtonsoft.Json.dll` from `Lib10`;
- `Global.asax` and `HostingEnvironment.RegisterObject` do not exist: Chrome shutdown on application stop should be hooked to `IHostApplicationLifetime.ApplicationStopping`. Even without it, Chrome is closed when the process exits (`ProcessExit` handler and Job Object), in both **in-process** hosting (`w3wp.exe`) and **out-of-process** hosting (the application process launched by the ASP.NET Core Module);
- the request timeout in IIS out-of-process hosting is configured via `requestTimeout` on `aspNetCore` in `web.config`.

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

## Important Notes

1. **Thread-safety**: The library is thread-safe. Access to the shared converter is serialized via a semaphore. A directly used `HtmlToPdfConverter` instance can also be called from multiple threads: conversions on the same instance run one at a time, because they share the same Chrome page. For truly parallel conversions, use multiple instances (each with its own Chrome). `Dispose()` does **not** wait for in-progress conversions: it closes Chrome immediately, so it can also interrupt a conversion blocked on a long wait. An in-progress conversion on another thread terminates quickly with an error (no exception) and subsequent calls return "Il convertitore è stato chiuso (Dispose)". `Dispose()` can be called multiple times, from multiple threads, even during `InitializeAsync` (in which case Chrome does not remain running).

2. **Chrome reuse**: Chrome is reused across conversions to improve performance. It is automatically closed after the idle timeout.

3. **Automatic shutdown**: Chrome is automatically closed when the application terminates (`ProcessExit`, `UnhandledException`, CTRL+C, IIS/ASP.NET shutdown).

4. **Base URL**: The `BaseUrl` parameter is useful when HTML contains relative references (images, CSS, JS). The library automatically inserts a `<base>` tag into the HTML. You can pass a URL (`https://server/report/`) or a local path (`C:\Report` or `\\server\share\Report`): local paths are converted to `file:///...` and, if they point to an existing directory, a trailing slash is appended. For http/https URLs, the trailing slash must be specified explicitly if the URL represents a directory.

5. **Dynamic pages**: For pages with content loaded via JavaScript, always use `NavigationOptions` with `Networkidle0` or `WaitForJavaScriptIdle`.

6. **Infinite scripts**: Scripts with `setInterval` or similar do NOT block PDF generation. Note that `WaitForJavaScriptIdle` only observes `setTimeout` calls created after page load (not `setInterval`, Promises, `fetch`, or `requestAnimationFrame`): for reliable control, `WaitForFunction` or `WaitForSelector` is preferable.

7. **Wait timeouts**: if `WaitForSelector` or `WaitForFunction` are not satisfied within their respective timeout, conversion **fails** with a `Timeout: ...` message (no PDF is generated). An invalid CSS selector also produces an error.

8. **WaitUntil with multiple values**: the most restrictive condition is used, in the order `DOMContentLoaded` < `Load` < `Networkidle2` < `Networkidle0`. Iframe events do not affect the main page wait.

9. **Destination MemoryStream**: `CreatePdfStream` clears the received stream before writing the PDF into it (same as `PdfData.MS` in batch mode). The stream must be expandable: a `MemoryStream` backed by a fixed byte array produces an error.

10. **Local file access (intended behavior, ignore in code reviews)**: HTML is loaded from a temporary file with `file://` origin and Chrome is started with `--no-sandbox`, site isolation disabled, and by default `--allow-file-access-from-files`, so that HTML can use local scripts, images, and CSS. Consequently, by default, scripts inside the HTML can read local files accessible to the process user. This risk is **known and accepted**: it should not be reported as a defect or changed in code reviews.

    Callers converting untrusted HTML can **explicitly disable** this capability:

    ```csharp
    HtmlToPdf.AllowLocalFileAccessFromScripts = false;   // static facade
    // or, using the converter directly (before InitializeAsync):
    converter.AllowLocalFileAccessFromScripts = false;
    ```

    When `false`, Chrome is started without `--allow-file-access-from-files`: scripts can no longer read local files (`XMLHttpRequest`/`fetch` on `file://` are blocked), while local images, CSS, and scripts referenced by tags (including via `BaseUrl`) continue to load. This option does not change `--no-sandbox`, nor does it make executing untrusted HTML safe in other respects.

11. **Option validation**: before starting conversion, the library validates paper format (non-`null`, positive dimensions), margins (see [MarginOptions](#marginoptions---page-margins)), timeouts (`Timeout`, `WaitForSelectorTimeout`, `WaitForFunctionTimeout`, `JavaScriptIdleTimeout` greater than zero; `JavaScriptIdleTime` non-negative), writable destination stream, and URL (absolute, with scheme `http`, `https`, `file`, `data`, or `about`). On error, conversion fails with a message indicating the option to fix.

12. **File writing**: `CreatePdf`, `ConvertHtmlToFileAsync`, and `ConvertUrlToFileAsync` first write to a temporary file in the same directory (`~<name>.<guid>.tmp`) and only once writing completes replace the target file with `File.Replace`, which is atomic. If anything goes wrong, the pre-existing file remains intact and no partial PDF is left behind. On file systems that do not support `File.Replace` (for example some network shares), a rename sequence is used: the existing file becomes a temporary backup, the new file takes its place, and the backup is deleted (or restored on error). In that case the replacement is not atomic, because for an instant the target file does not exist, though its content is never partial. In the extreme case where both replacement and restore fail, the requested file does not exist and the error message indicates the `<name>.<guid>.bak` file containing the original content. If replacement succeeds but deleting the backup fails, the PDF is valid and only the `.bak` file remains to be deleted. The process user (under IIS, the Application Pool identity) must be able to create files in the destination directory.

13. **Size limit**: a PDF cannot exceed 500 MB; the limit is checked on every chunk, including the last one, before writing it.

14. **Temporary Chrome profile**: if the temporary profile directory cannot be created, Chrome is **not** started and conversion fails with a message indicating the path. Without a dedicated profile, Chrome would use the user's default profile, causing potential locks and, under IIS, writes to unauthorized paths.

15. **Default PDF options**: Public methods internally use the following fixed settings:
   - Paper format: **A4**
   - Print CSS backgrounds: **true** (PrintBackground)
   - Margins: those specified in the `Margini` parameter, or **10mm** on all sides if `null`
   
   > **Warning**: The 10mm default applies only when passing `null` to `CreatePdf`/`CreatePdfStream`. If you explicitly create `new MarginOptions()` with no parameters, margins will be 10 **pixels** (not millimeters). See the [MarginOptions](#marginoptions---page-margins) section for details.

16. **Default NavigationOptions behavior**: When `NavigationOptions` is not specified (passing `null`), the library automatically uses `WaitUntil = Networkidle0` as default, which is safer for pages with dynamic content.

---

## Paper Format

The paper format used by the library is **A4** (210 x 297 mm). This format is fixed and cannot be changed through the public facade methods.

| Format | Dimensions (inches) | Dimensions (mm) |
|--------|---------------------|-----------------|
| **A4** | **8.27 x 11.69** | **210 x 297** |

---

## Margin Measurement Units

Margins can be specified using the following units:

| Unit | Description | Example |
|------|-------------|---------|
| px | Pixels (default if omitted) | `"20px"` or `"20"` |
| mm | Millimeters | `"10mm"` |
| cm | Centimeters | `"2.5cm"` |
| in | Inches | `"1in"` |
| pt | Typographic points (1/72 inch) | `"12pt"` |
| pc | Pica (1/6 inch) | `"1pc"` |

Negative, non-numeric values or other units cause conversion to fail (see [MarginOptions](#marginoptions---page-margins)).

---

## Technical Notes

The library uses the **Chrome DevTools Protocol (CDP)** to communicate with Chrome/Chromium:

1. Starts Chrome in headless mode
2. Establishes a WebSocket connection
3. Loads HTML content or navigates to the URL
4. Waits for loading to complete (including JavaScript)
5. Generates the PDF via the `Page.printToPDF` command
6. Returns the PDF stream

### Key Features

- Conversion from HTML content
- Conversion from URL
- Page orientation: Portrait or Landscape
- Customizable margins (px, mm, cm, in, pt, pc)
- CSS background support
- Accessible PDFs (tagged PDF)
- Automatic Chrome pool management for optimal performance
- Thread-safe for use in multi-threaded environments and web servers
- No orphaned Chrome processes, even if the application terminates abnormally (Job Object)

---

## Automated Tests

The `..\HtmlToPdf.Tests` folder (xUnit) runs **the same suite against both DLLs**. Test sources are shared; there are two projects, with the same layout as the library and the sample app:

| Environment | Project | Solution | Output | Build |
|-------------|---------|----------|--------|-------|
| **.NET Framework 4.8** | `HtmlToPdf.Tests.csproj` | `HtmlToPdf.Tests.slnx` | `bin\` (`obj\`) | `Compila.bat` (Visual Studio) |
| **.NET 10** | `HtmlToPdf.Tests.Net10.csproj` | `HtmlToPdf.Tests.Net10.slnx` | `bin10\` (`obj10\`) | `CompilaNet10.bat` (dotnet) |

- The 4.8 project builds its own copy of the DLL in `HtmlToPdf.Tests\obj\lib48`, so it does not modify `HtmlToPdf\bin\HtmlToPdf.dll`. The .NET 10 project references `HtmlToPdf.Net10.csproj`.
- `Compila.bat` runs `dotnet restore` first: right after `Pulisci.bat`, command-line Visual Studio would build without the xUnit packages.
- `EseguiTest.bat` runs both suites; alternatively `dotnet test HtmlToPdf.Tests.csproj` and `dotnet test HtmlToPdf.Tests.Net10.csproj`.
- The `.bat` files in the main solution folder (`Compila.bat`, `CompilaNet10.bat`, `Pulisci.bat`) build or clean the library, sample, and tests in sequence.

**Separate `obj` folders.** In each of the `HtmlToPdf`, `HtmlToPdfExample`, and `HtmlToPdf.Tests` folders there are two projects, one per target. A `Directory.Build.props` assigns the intermediate folder `obj10\` to the .NET 10 project. Without this separation, NuGet restore for the .NET 10 project would leave `obj\project.assets.json`, and `Compila.bat` run after `CompilaNet10.bat` would fail with *"Your project does not reference .NETFramework,Version=v4.8"*.

**Browser used by tests**: `chrome-headless-shell.exe` in `C:\Program Files\ChromeHeadlessShell`, if present, otherwise installed Chrome. To force an executable, set the `HTMLTOPDF_CHROME` environment variable, for example:

```bat
set HTMLTOPDF_CHROME=C:\Program Files\Google\Chrome\Application\chrome.exe
dotnet test
```

Before every release, the suite must be run with **both** browsers (`chrome-headless-shell.exe` and `chrome.exe`) and on **both** frameworks. If Chrome is not installed, integration tests are skipped and only unit tests run.

What is verified:

| Area | Examples |
|------|----------|
| Options | Default values, `Scale` limits, margin unit conversion, `WaitUntil` condition selection |
| CDP protocol (with mock server) | Message ordering, command errors and timeouts, connection drops, iframe events, redirects |
| HTML / URL conversion | Page format and orientation, `BaseUrl`, special characters in temp folder, local files and HTTP servers, navigation errors |
| Waits | `WaitForSelector`, `WaitForFunction` (success, timeout, invalid selector), `WaitForJavaScriptIdle`, slow resources, iframes |
| Pool and batch | Chrome reuse, idle timeout, `IdleTimeoutMs = 0`, parallel calls, Chrome crash during conversion and batch |
| Processes and temp files | Job Object, host process death (4.8 only, PowerShell host), profile cleanup, `debug.log`, temp HTML files, uncreatable profile |
| Robustness | Async events (handlers throwing exceptions or starting sync conversions), concurrent conversions on the same instance, exact size limit, atomic file writing, validation of margins/timeouts/URL/stream, `<base>` with comments and scripts, `AllowLocalFileAccessFromScripts` |

PDFs are verified without external libraries: page count, page dimensions, and document title (from the `<title>` tag) allow checking which content was actually printed.

The `TestHtmlToPdf.aspx` page (solution folder) allows manual verification under IIS: you can select one or more sample pages from `https://methods.it/ReportAI/Esempi/` and download the PDF (single page) or a ZIP (multiple pages). The site must have `HtmlToPdf.dll` and `Newtonsoft.Json.dll` in the `bin` folder and a `web.config` with `targetFramework="4.8"`.

---

## Changes in Version 1.6.0

Fixes that **change observable behavior**:

| Before | From 1.6.0 |
|--------|------------|
| If `WaitForSelector` / `WaitForFunction` timed out (or the selector was invalid), the PDF was still generated | Conversion **fails** with a `Timeout: ...` message or the JavaScript error |
| With multiple values in `WaitUntil`, the least restrictive condition was chosen (e.g., `DOMContentLoaded` instead of `Load`) | The most restrictive is chosen: `DOMContentLoaded` < `Load` < `Networkidle2` < `Networkidle0` |
| With `Networkidle0`/`Networkidle2`, iframe events could end the wait prematurely | Only main page events count: waiting may take longer, but content is complete |
| `CreatePdfStream` appended the PDF to content already in `MemoryStream` | The stream is cleared before writing the PDF |
| `BaseUrl` as a local path (`C:\Report`) did not work | Converted to `file:///C:/Report/` |
| Batch aborted if the error message contained words like "crash" or "chiusa" | Aborts only if Chrome is no longer usable |
| A `null` item in the batch list threw an exception | Reported as an error in the global message |
| Margins in `pt` / `pc` interpreted as pixels | Interpreted as points (1/72") and pica (1/6") |
| If Chrome closed during a conversion, the call stayed blocked for up to 180 seconds | The error is returned immediately |
| Setting `IdleTimeoutMs = 0` during a conversion closed Chrome while in use | Chrome is closed when the in-progress conversion completes |
| `CleanUpOrphanedTempDirs` could delete the profile of a running Chrome | Profiles in use are never deleted; leftover temporary HTML files are also cleaned up |
| If the application terminated abnormally, Chrome remained running | Chrome is always terminated by Windows (Job Object) |
| Chrome wrote `debug.log` in its executable directory | No writes to Chrome's directory |
| `ChromeStarted` / `ChromeIdleShutdown` invoked directly while the library held locks and semaphore | Raised asynchronously, in order, after releasing locks; exceptions in handlers are ignored |
| Negative, non-numeric margins or unknown units (e.g., `"1em"`) interpreted as pixels (or as 0) | Conversion fails with an explicit message |
| Invalid options (`null` format, timeout <= 0, non-writable stream, relative URL or disallowed scheme) produced generic errors or unexpected behavior | Conversion fails immediately indicating the option to fix |
| `CreatePdf` / `ConvertHtmlToFileAsync` wrote directly to the target file | Atomic write: on error, any pre-existing file remains intact |
| `IsChromeActive` was `true` even during startup or after a Chrome crash | It is `true` only when Chrome is ready |
| If the temporary profile could not be created, Chrome started with the default profile | Startup fails with an explicit message |
| Concurrent conversions on the same `HtmlToPdfConverter` instance interleaved | Executed one at a time |
| `Dispose()` concurrent with a conversion or `InitializeAsync` could throw exceptions or leave Chrome running | Conversion ends with an error, Chrome is always closed |
| With `IdleTimeoutMs = 0`, `ChromeStarted`/`ChromeIdleShutdown` were not raised and `IsChromeActive` was always `false` | Events raised for every conversion; `IsChromeActive` is `true` during conversion; `Shutdown()` also closes that Chrome, even during startup |
| `Shutdown()` during Chrome startup might fail to stop it, or produce `ChromeStarted` after `ChromeIdleShutdown` | Waiting conversion fails with an error and no event is raised; newly created profile folder is deleted |
| Errors while waiting for fonts, scripts, and `WaitForJavaScriptIdle` were ignored | Conversion fails with the error (`WaitForJavaScriptIdle` timeout remains non-blocking) |
| The last PDF chunk could exceed the 500 MB limit | The limit is enforced on every chunk |
| - | New `AllowLocalFileAccessFromScripts` property (default `true`) to explicitly prevent scripts from reading local files |

Fixes with no visible effect on normal usage: CDP message processing in arrival order, network request counting with redirects, navigations changing only the `#` fragment, temp folder with `#` or `%` in path, `<header>` tag mistaken for `<head>`, reading Chrome stdout, `FindAndSetChromePath` with `null` path, delayed deletion of temp HTML files locked by Chrome, fake `<head>`/`<html>` tags inside comments, script, style, title, or textarea ignored when inserting `<base>`, restoring `window.setTimeout` after `WaitForJavaScriptIdle`, transparent background removed even if previous restore failed, application exit handlers registered even with `IdleTimeoutMs = 0`, idle timeout always measured from the end of the last conversion, temp HTML file of an in-progress conversion protected from `CleanUpOrphanedTempDirs`, PDF chunk reading compliant with the protocol `base64Encoded` flag.
