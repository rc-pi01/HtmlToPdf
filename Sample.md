# HtmlToPdf - Usage Examples

Collection of practical examples for using the **HtmlToPdf** library in Console/Desktop and Web (ASP.NET WebForms) applications.

---

## Table of Contents

- [1. Initial Chrome/Chromium Setup](#1-initial-chromechromium-setup)
- [2. Convert an HTML String to a PDF File](#2-convert-an-html-string-to-a-pdf-file)
- [3. Convert a Local HTML File with BaseUrl](#3-convert-a-local-html-file-with-baseurl)
- [4. Convert a URL to a PDF File](#4-convert-a-url-to-a-pdf-file)
- [5. Landscape Orientation, Custom Margins, and MemoryStream](#5-landscape-orientation-custom-margins-and-memorystream)
- [6. Dynamic Pages with JavaScript (WaitForFunction)](#6-dynamic-pages-with-javascript-waitforfunction)
- [7. Batch Generation of Multiple PDFs](#7-batch-generation-of-multiple-pdfs)
- [8. Usage in ASP.NET WebForms (.aspx) with PDF or ZIP Download](#8-usage-in-aspnet-webforms-aspx-with-pdf-or-zip-download)

---

## 1. Initial Chrome/Chromium Setup

Before generating any PDF, you need to locate the Chrome or `chrome-headless-shell` executable. If the specified folder does not exist, passing an empty string makes the library search for Chrome automatically on the system.

```csharp
using System;
using System.IO;

string ProgramFiles = Environment.GetEnvironmentVariable("ProgramW6432");
string ChromiumPath = Path.Combine(ProgramFiles, "ChromeHeadlessShell");
if (!Directory.Exists(ChromiumPath))
{
	ChromiumPath = "";
}

// Configure the Chromium path (NoChange = true avoids overwriting if already set)
HtmlToPdf.HtmlToPdf.FindAndSetChromePath(ChromiumPath, true);

if (string.IsNullOrEmpty(HtmlToPdf.HtmlToPdf.LocalChromePath))
{
	Console.WriteLine("ERROR: Chrome/Chromium not found.");
	return;
}
```

---

## 2. Convert an HTML String to a PDF File

Basic example that converts an HTML page with CSS and tables directly into a portrait PDF file.

```csharp
string HtmlContent = @"
<!DOCTYPE html>
<html>
<head>
	<meta charset='UTF-8'>
	<title>Sample Document</title>
	<style>
		body { font-family: Arial, sans-serif; margin: 40px; line-height: 1.6; }
		h1 { color: #2c3e50; border-bottom: 2px solid #3498db; padding-bottom: 10px; }
		table { width: 100%; border-collapse: collapse; margin: 20px 0; }
		th, td { border: 1px solid #bdc3c7; padding: 10px; text-align: left; }
		th { background-color: #3498db; color: white; }
	</style>
</head>
<body>
	<h1>Sample Document</h1>
	<p>Document generated with HtmlToPdf.</p>
	<table>
		<tr><th>Item</th><th>Value</th></tr>
		<tr><td>Element 1</td><td>100</td></tr>
		<tr><td>Element 2</td><td>200</td></tr>
	</table>
</body>
</html>";

string MsgErr;
string OutputPath = "sample_html.pdf";
bool Ok = HtmlToPdf.HtmlToPdf.CreatePdf(HtmlContent, null, null, false, null, OutputPath, out MsgErr);
if (!Ok)
{
	Console.WriteLine("ERROR during conversion: " + MsgErr);
}
else
{
	Console.WriteLine("PDF generated: " + Path.GetFullPath(OutputPath));
}
```

---

## 3. Convert a Local HTML File with BaseUrl

When HTML content is read from a file on disk and contains relative references to local images, stylesheets, or scripts, you can pass the source folder as `BaseUrl`.

```csharp
string HtmlFile = @"C:\Samples\template.html";
string BaseFolder = @"C:\Samples";
string HtmlContent = File.Exists(HtmlFile) ? File.ReadAllText(HtmlFile) : "";

string MsgErr;
string OutputPath = "sample_local.pdf";
bool Ok = HtmlToPdf.HtmlToPdf.CreatePdf(HtmlContent, null, BaseFolder, false, null, OutputPath, out MsgErr);
if (!Ok)
{
	Console.WriteLine("ERROR during conversion: " + MsgErr);
}
```

---

## 4. Convert a URL to a PDF File

To convert an existing web page, leave `TxtHtml` empty and set `TxtUrl`. The fourth parameter (`ChkLandscape`) controls orientation (`false` = portrait, `true` = landscape).

```csharp
string Url = "https://example.com/reports/summary.html";
string OutputPath = "sample_url.pdf";
string MsgErr;

bool Ok = HtmlToPdf.HtmlToPdf.CreatePdf("", Url, null, false, null, OutputPath, out MsgErr);
if (!Ok)
{
	Console.WriteLine("ERROR during conversion: " + MsgErr);
}
else
{
	Console.WriteLine("PDF generated from URL: " + Path.GetFullPath(OutputPath));
}
```

---

## 5. Landscape Orientation, Custom Margins, and MemoryStream

You can set different margins for each side (`Top`, `Right`, `Bottom`, `Left`) and get the output in a `MemoryStream` instead of writing directly to a file.

```csharp
string HtmlContent = @"
<!DOCTYPE html>
<html>
<head><meta charset='UTF-8'><title>Landscape Report</title></head>
<body>
	<h1 style='text-align:center;'>Landscape Format Report</h1>
	<p style='text-align:center;'>Horizontal document with custom margins.</p>
</body>
</html>";

var Margins = new HtmlToPdf.MarginOptions("15mm", "20mm", "15mm", "20mm");
string MsgErr;

using (MemoryStream MS = new MemoryStream())
{
	bool Ok = HtmlToPdf.HtmlToPdf.CreatePdfStream(HtmlContent, null, "", true, Margins, MS, out MsgErr);
	if (!Ok)
	{
		Console.WriteLine("ERROR during conversion: " + MsgErr);
		return;
	}

	MS.Position = 0;
	File.WriteAllBytes("sample_landscape.pdf", MS.ToArray());
}
```

---

## 6. Dynamic Pages with JavaScript (WaitForFunction)

If a page loads data asynchronously or runs a continuous `setInterval` (so JavaScript is never "idle"), have the page signal readiness via a global variable (e.g., `window.pdfReady = true`) and wait for it using `NavigationOptions.WaitForFunction`.

```csharp
string DynamicHtml = @"<!DOCTYPE html>
<html lang='en'>
<head><meta charset='UTF-8'><title>Dynamic Report</title></head>
<body>
	<h1>Dynamic Report</h1>
	<div id='status'>Loading...</div>
	<div id='timer-output'></div>
	<script>
		// Continuous timer: does NOT block PDF generation
		setInterval(() => {
			document.getElementById('timer-output').textContent = new Date().toLocaleTimeString();
		}, 1000);

		// Simulated async data loading (ready after 2 seconds)
		setTimeout(() => {
			document.getElementById('status').textContent = 'Ready';
			window.pdfReady = true;
		}, 2000);
	</script>
</body>
</html>";

var NavOptions = new HtmlToPdf.NavigationOptions
{
	WaitUntil = new[] { HtmlToPdf.WaitUntilNavigation.Networkidle0 },
	WaitForFunction = "window.pdfReady === true",
	WaitForFunctionTimeout = 10000
};

string MsgErr;
bool Ok = HtmlToPdf.HtmlToPdf.CreatePdf(DynamicHtml, null, null, false, null, NavOptions, "sample_dynamic.pdf", out MsgErr);
if (!Ok)
{
	Console.WriteLine("ERROR during conversion: " + MsgErr);
}
```

---

## 7. Batch Generation of Multiple PDFs

When generating multiple PDFs sequentially (from HTML, from URLs, or with different options), `CreatePdfBatch` reuses the same Chrome instance for all items in the list. Each `PdfData` receives its own `MemoryStream` and outcome.

```csharp
var PdfList = new List<HtmlToPdf.PdfData>
{
	new HtmlToPdf.PdfData
	{
		TxtHtml = "<html><body><h1>Document 1</h1></body></html>"
	},
	new HtmlToPdf.PdfData
	{
		TxtUrl = "https://example.com/reports/monthly.html"
	},
	new HtmlToPdf.PdfData
	{
		TxtHtml = "<html><body><h1>Document 3 (Landscape)</h1></body></html>",
		Landscape = true,
		Margins = new HtmlToPdf.MarginOptions("15mm", "20mm", "15mm", "20mm")
	}
};

string MsgErr;
try
{
	bool AllOk = HtmlToPdf.HtmlToPdf.CreatePdfBatch(PdfList, out MsgErr);
	if (!AllOk)
	{
		Console.WriteLine("At least one PDF failed: " + MsgErr);
	}

	for (int i = 0; i < PdfList.Count; i++)
	{
		var Item = PdfList[i];
		if (Item.Success)
		{
			File.WriteAllBytes("batch_" + i + ".pdf", Item.MS.ToArray());
		}
		else
		{
			Console.WriteLine("Error on item " + i + ": " + Item.MsgErr);
		}
	}
}
finally
{
	// Always dispose MemoryStreams created by the batch
	foreach (var Item in PdfList)
	{
		Item.MS?.Dispose();
	}
}
```

---

## 8. Usage in ASP.NET WebForms (.aspx) with PDF or ZIP Download

Complete example of an asynchronous ASP.NET 4.8 page that converts one or more user-selected pages using `CreatePdfBatchAsync`:
- if **a single page** is selected, it returns the `.pdf` file directly;
- if **multiple pages** are selected, it creates an in-memory `.zip` archive containing all PDFs (plus `Errors.txt` if any failed).

### `Web.config` Configuration

To use `async`/`await` in an `.aspx` page on .NET Framework 4.8, you must set `targetFramework="4.8"` on both `<compilation>` and `<httpRuntime>`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <system.web>
    <compilation debug="false" targetFramework="4.8" />
    <httpRuntime targetFramework="4.8" executionTimeout="300" />
  </system.web>
</configuration>
```

### `SamplePdf.aspx` Page

```aspx
<%@ Page Language="C#" AutoEventWireup="true" Async="true" %>
<%@ Assembly Name="System.IO.Compression, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089" %>
<%@ Import Namespace="System" %>
<%@ Import Namespace="System.Collections.Generic" %>
<%@ Import Namespace="System.IO" %>
<%@ Import Namespace="System.IO.Compression" %>
<%@ Import Namespace="System.Text" %>
<%@ Import Namespace="System.Threading.Tasks" %>
<%@ Import Namespace="System.Web.UI" %>
<%@ Import Namespace="System.Web.UI.WebControls" %>
<!DOCTYPE html>
<html>
<head runat="server">
	<title>HTML to PDF Export</title>
</head>
<body>
	<form id="form1" runat="server">
		<h1>PDF Export</h1>
		<asp:CheckBoxList ID="chkPages" runat="server" />
		<br />
		<asp:CheckBox ID="chkLandscape" runat="server" Text="Landscape orientation" />
		<br /><br />
		<asp:Button ID="btnDownload" runat="server" Text="Generate and Download" OnClick="btnDownload_Click" />
		<br /><br />
		<asp:Label ID="lblError" runat="server" ForeColor="Red" Visible="false" />
	</form>
</body>
</html>

<script runat="server">
	private const string BaseDocsUrl = "https://example.com/reports/";

	private static readonly string[] AvailablePages = new string[]
	{
		"summary",
		"details",
		"overview"
	};

	protected void Page_Load(object sender, EventArgs e)
	{
		if (!IsPostBack)
		{
			foreach (string PageName in AvailablePages)
			{
				ListItem Item = new ListItem(PageName, PageName);
				Item.Selected = (PageName == "summary");
				chkPages.Items.Add(Item);
			}
		}
	}

	protected void btnDownload_Click(object sender, EventArgs e)
	{
		// In ASP.NET WebForms, asynchronous work must be registered with RegisterAsyncTask
		RegisterAsyncTask(new PageAsyncTask(GeneratePdfAsync));
	}

	private async Task GeneratePdfAsync()
	{
		lblError.Visible = false;

		List<string> Selected = new List<string>();
		foreach (ListItem Item in chkPages.Items)
		{
			if (Item.Selected)
			{
				Selected.Add(Item.Value);
			}
		}

		if (Selected.Count == 0)
		{
			ShowError("Please select at least one page.");
			return;
		}

		try
		{
			// Note: in production, call FindAndSetChromePath once in Global.asax (Application_Start)
			string ProgramFiles = Environment.GetEnvironmentVariable("ProgramW6432");
			string ChromiumPath = Path.Combine(ProgramFiles, "ChromeHeadlessShell");
			if (!Directory.Exists(ChromiumPath))
			{
				ChromiumPath = "";
			}
			global::HtmlToPdf.HtmlToPdf.FindAndSetChromePath(ChromiumPath, true);

			List<global::HtmlToPdf.PdfData> PdfList = new List<global::HtmlToPdf.PdfData>();
			foreach (string PageName in Selected)
			{
				PdfList.Add(new global::HtmlToPdf.PdfData
				{
					TxtUrl = BaseDocsUrl + PageName + ".html",
					Landscape = chkLandscape.Checked,
					Margins = new global::HtmlToPdf.MarginOptions()
				});
			}

			try
			{
				Tuple<bool, string> Result = await global::HtmlToPdf.HtmlToPdf.CreatePdfBatchAsync(PdfList);

				if (PdfList.Count == 1)
				{
					if (!PdfList[0].Success)
					{
						ShowError("Error generating PDF: " + PdfList[0].MsgErr);
						return;
					}
					SendFile(PdfList[0].MS.ToArray(), "application/pdf", Selected[0] + ".pdf");
					return;
				}

				if (!PdfList.Exists(Item => Item.Success))
				{
					ShowError("No PDF generated: " + Result.Item2);
					return;
				}

				SendFile(CreateZip(Selected, PdfList), "application/zip", "reports.zip");
			}
			finally
			{
				foreach (global::HtmlToPdf.PdfData Item in PdfList)
				{
					Item.MS?.Dispose();
				}
			}
		}
		catch (Exception Ex)
		{
			ShowError("Error generating PDF: " + Ex.Message);
		}
	}

	private static byte[] CreateZip(List<string> Pages, List<global::HtmlToPdf.PdfData> PdfList)
	{
		using (MemoryStream ZipStream = new MemoryStream())
		{
			using (ZipArchive Archive = new ZipArchive(ZipStream, ZipArchiveMode.Create, true))
			{
				StringBuilder Errors = new StringBuilder();
				for (int i = 0; i < PdfList.Count; i++)
				{
					if (PdfList[i].Success)
					{
						ZipArchiveEntry Entry = Archive.CreateEntry(Pages[i] + ".pdf", CompressionLevel.Fastest);
						using (Stream Dest = Entry.Open())
						{
							PdfList[i].MS.Position = 0;
							PdfList[i].MS.CopyTo(Dest);
						}
					}
					else
					{
						Errors.AppendLine(Pages[i] + ": " + PdfList[i].MsgErr);
					}
				}

				if (Errors.Length > 0)
				{
					ZipArchiveEntry ErrorEntry = Archive.CreateEntry("Errors.txt");
					using (StreamWriter Writer = new StreamWriter(ErrorEntry.Open(), Encoding.UTF8))
					{
						Writer.Write(Errors.ToString());
					}
				}
			}
			return ZipStream.ToArray();
		}
	}

	private void SendFile(byte[] Content, string ContentType, string FileName)
	{
		Response.Clear();
		Response.ContentType = ContentType;
		Response.AddHeader("Content-Disposition", "attachment; filename=" + FileName);
		Response.AddHeader("Content-Length", Content.Length.ToString());
		Response.BinaryWrite(Content);
		Response.Flush();
		Response.SuppressContent = true;
		Context.ApplicationInstance.CompleteRequest();
	}

	private void ShowError(string Message)
	{
		lblError.Text = Server.HtmlEncode(Message);
		lblError.Visible = true;
	}
</script>
```
