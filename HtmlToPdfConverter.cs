using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#if NETFRAMEWORK
using System.Web;
#endif

namespace HtmlToPdf
{
	/// <summary>
	/// Convertitore HTML in PDF tramite Chromium.
	/// </summary>
	public class HtmlToPdfConverter: IDisposable
	{
		private static string ChromiumExecutablePath = "";
		private static readonly object ChromiumPathLock = new object();
		private ChromiumManager Chromium;
		private CdpConnection Connection;
		private CdpSession Session;
		private string MainFrameId;
		private volatile bool IsDisposed;
		private volatile bool IsInitialized;
		private bool BackgroundOverrideActive;

		/// <summary>
		/// Limite di dimensione del PDF generato (500 MB). Modificabile solo internamente (test).
		/// </summary>
		internal static long MaxPdfSizeBytes = 500L * 1024 * 1024;

		/// <summary>
		/// Serializza le operazioni sulla stessa istanza: una sola pagina e una sola sessione CDP
		/// sono condivise da tutte le conversioni, che non possono quindi sovrapporsi.
		/// </summary>
		private readonly SemaphoreSlim OperationLock = new SemaphoreSlim(1, 1);

		/// <summary>
		/// Se true (default) Chrome viene avviato con --allow-file-access-from-files: gli script dell'HTML
		/// possono leggere file locali (XMLHttpRequest/fetch su file://). Se false gli script non possono
		/// leggere file locali; immagini, CSS e script locali referenziati dai tag vengono comunque caricati.
		/// Va impostato prima di InitializeAsync: la modifica successiva non ha effetto sul Chrome già avviato.
		/// </summary>
		public bool AllowLocalFileAccessFromScripts = true;

		/// <summary>
		/// Timeout predefinito per l'esecuzione degli script (in millisecondi). Default: 0.
		/// Impostare a 0 per disabilitare l'attesa fissa e usare WaitForFunction per un controllo preciso.
		/// </summary>
		public uint ScriptWait = 0;

		/// <summary>
		/// Indica se il convertitore è in uno stato sano e può essere riutilizzato.
		/// Verifica che Chrome sia in esecuzione e la connessione WebSocket sia attiva.
		/// </summary>
		public bool IsHealthy
		{
			get
			{
				if(IsDisposed || !IsInitialized)
				{
					return(false);
				}

				// Copie locali: Dispose (anche da un altro thread) può azzerare i campi in qualsiasi momento.
				ChromiumManager CurrentChromium = Chromium;
				if(CurrentChromium == null || !CurrentChromium.IsRunning)
				{
					return(false);
				}

				CdpConnection CurrentConnection = Connection;
				if(CurrentConnection == null || !CurrentConnection.IsConnected)
				{
					return(false);
				}

				return(true);
			}
		}

		/// <summary>
		/// Imposta il percorso dell'eseguibile Chromium.
		/// Deve essere chiamato prima di utilizzare il convertitore.
		/// </summary>
		/// <param name="ExecutablePath">Percorso completo dell'eseguibile Chromium.</param>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se il percorso è valido, false altrimenti.</returns>
		public static bool SetChromiumPath(string ExecutablePath, out string MsgErr)
		{
			MsgErr = "";

			if(string.IsNullOrEmpty(ExecutablePath))
			{
				MsgErr = "Il percorso di Chromium non può essere nullo o vuoto.";
				return(false);
			}

			if(!File.Exists(ExecutablePath))
			{
				MsgErr = "Eseguibile Chromium non trovato: " + ExecutablePath;
				return(false);
			}

			lock(ChromiumPathLock)
			{
				ChromiumExecutablePath = ExecutablePath;
			}
			return(true);
		}

		/// <summary>
		/// Crea un nuovo convertitore HTML in PDF.
		/// </summary>
		public HtmlToPdfConverter()
		{
			IsDisposed = false;
			IsInitialized = false;
		}

		/// <summary>
		/// Inizializza il convertitore avviando Chromium.
		/// </summary>
		/// <param name="TimeoutMs">Timeout in millisecondi per l'avvio.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> InitializeAsync(int TimeoutMs = 30000)
		{
			if(TimeoutMs <= 0)
			{
				return(new Tuple<bool, string>(false, "Il timeout di inizializzazione deve essere maggiore di zero."));
			}

			await OperationLock.WaitAsync().ConfigureAwait(false);
			try
			{
				return(await InitializeCoreAsync(TimeoutMs).ConfigureAwait(false));
			}
			finally
			{
				OperationLock.Release();
			}
		}

		private async Task<Tuple<bool, string>> InitializeCoreAsync(int TimeoutMs)
		{
			string MsgErr = "";

			if(IsDisposed)
			{
				return(new Tuple<bool, string>(false, "Il convertitore è stato chiuso (Dispose)."));
			}

			if(IsInitialized)
			{
				return(new Tuple<bool, string>(true, ""));
			}

			string CurrentChromiumPath;
			lock(ChromiumPathLock)
			{
				CurrentChromiumPath = ChromiumExecutablePath;
			}

			if(string.IsNullOrEmpty(CurrentChromiumPath))
			{
				MsgErr = "Percorso Chromium non configurato. Chiamare SetChromiumPath() prima di inizializzare.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			try
			{
				Chromium = new ChromiumManager();
				Chromium.AllowFileAccessFromFiles = AllowLocalFileAccessFromScripts;
				bool StartResult = Chromium.Initialize(CurrentChromiumPath, out MsgErr);
				if(!StartResult)
				{
					Cleanup();
					return(new Tuple<bool, string>(false, MsgErr));
				}

				Tuple<bool, string> ChromiumStartResult = await Chromium.StartAsync(TimeoutMs).ConfigureAwait(false);
				if(!ChromiumStartResult.Item1)
				{
					Cleanup();
					return(new Tuple<bool, string>(false, ChromiumStartResult.Item2));
				}

				Connection = new CdpConnection();
				Tuple<bool, string> ConnectResult = await Connection.ConnectAsync(Chromium.Endpoint, TimeoutMs).ConfigureAwait(false);
				if(!ConnectResult.Item1)
				{
					Cleanup();
					return(new Tuple<bool, string>(false, ConnectResult.Item2));
				}

				Tuple<bool, string> CreatePageResult = await CreatePageAsync().ConfigureAwait(false);
				if(!CreatePageResult.Item1)
				{
					Cleanup();
					return(new Tuple<bool, string>(false, CreatePageResult.Item2));
				}

				// Dispose chiamato durante l'inizializzazione: le risorse appena create vanno chiuse.
				if(IsDisposed)
				{
					Cleanup();
					return(new Tuple<bool, string>(false, "Il convertitore è stato chiuso (Dispose) durante l'inizializzazione."));
				}

				IsInitialized = true;
				return(new Tuple<bool, string>(true, ""));
			}
			catch(Exception Ex)
			{
				Cleanup();
				MsgErr = "Errore durante l'inizializzazione del convertitore: " + Ex.Message;
				return(new Tuple<bool, string>(false, MsgErr));
			}
		}

		/// <summary>
		/// Crea una nuova pagina nel browser.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> CreatePageAsync()
		{
			Tuple<bool, object, string> SendResult = await Connection.SendAsync("Target.createTarget", new
			{
				url = "about:blank"
			}).ConfigureAwait(false);

			if(!SendResult.Item1)
			{
				return(new Tuple<bool, string>(false, SendResult.Item3));
			}

			Dictionary<string, object> ResultDict = SendResult.Item2 as Dictionary<string, object>;
			if(ResultDict == null || !ResultDict.ContainsKey("targetId"))
			{
				return(new Tuple<bool, string>(false, "Impossibile creare una nuova pagina."));
			}

			string TargetId = ResultDict["targetId"] as string;

			Tuple<bool, object, string> AttachSendResult = await Connection.SendAsync("Target.attachToTarget", new
			{
				targetId = TargetId,
				flatten = true
			}).ConfigureAwait(false);

			if(!AttachSendResult.Item1)
			{
				return(new Tuple<bool, string>(false, AttachSendResult.Item3));
			}

			Dictionary<string, object> AttachDict = AttachSendResult.Item2 as Dictionary<string, object>;
			if(AttachDict == null || !AttachDict.ContainsKey("sessionId"))
			{
				return(new Tuple<bool, string>(false, "Impossibile connettersi alla pagina."));
			}

			string SessionId = AttachDict["sessionId"] as string;

			Session = new CdpSession(Connection, SessionId);

			Tuple<bool, object, string> PageEnableResult = await Session.SendAsync("Page.enable", null).ConfigureAwait(false);
			if(!PageEnableResult.Item1)
			{
				return(new Tuple<bool, string>(false, PageEnableResult.Item3));
			}

			Tuple<bool, object, string> FrameTreeResult = await Session.SendAsync("Page.getFrameTree", null).ConfigureAwait(false);
			if(FrameTreeResult.Item1)
			{
				// Gli oggetti annidati della risposta sono JObject, non Dictionary.
				MainFrameId = GetNestedString(FrameTreeResult.Item2, "frameTree", "frame", "id");
			}
			if(string.IsNullOrEmpty(MainFrameId))
			{
				// Per un target di tipo pagina l'id del frame principale coincide con il targetId.
				MainFrameId = TargetId;
			}
			Session.MainFrameId = MainFrameId;

			Tuple<bool, object, string> LifecycleResult = await Session.SendAsync("Page.setLifecycleEventsEnabled", new
			{
				enabled = true
			}).ConfigureAwait(false);
			if(!LifecycleResult.Item1)
			{
				return(new Tuple<bool, string>(false, LifecycleResult.Item3));
			}

			Tuple<bool, object, string> NetworkResult = await Session.SendAsync("Network.enable", null).ConfigureAwait(false);
			if(!NetworkResult.Item1)
			{
				return(new Tuple<bool, string>(false, NetworkResult.Item3));
			}

			Tuple<bool, object, string> RuntimeResult = await Session.SendAsync("Runtime.enable", null).ConfigureAwait(false);
			if(!RuntimeResult.Item1)
			{
				return(new Tuple<bool, string>(false, RuntimeResult.Item3));
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Converte HTML in PDF.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (byte array PDF, messaggio errore). Se errore, byte array è null.</returns>
		public async Task<Tuple<byte[], string>> ConvertHtmlToPdfAsync(string HtmlContent, PdfOptions Options = null)
		{
			return(await ConvertHtmlToPdfAsync(HtmlContent, Options, null).ConfigureAwait(false));
		}

		/// <summary>
		/// Converte HTML in PDF.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (byte array PDF, messaggio errore). Se errore, byte array è null.</returns>
		public async Task<Tuple<byte[], string>> ConvertHtmlToPdfAsync(string HtmlContent, PdfOptions Options, NavigationOptions NavigationOptions)
		{
			using(MemoryStream PdfStream = new MemoryStream())
			{
				Tuple<bool, string> Result = await ConvertHtmlToPdfToStreamAsync(HtmlContent, PdfStream, Options, NavigationOptions).ConfigureAwait(false);
				if(!Result.Item1)
				{
					return(new Tuple<byte[], string>(null, Result.Item2));
				}
				return(new Tuple<byte[], string>(PdfStream.ToArray(), ""));
			}
		}

		/// <summary>
		/// Converte una URL in PDF.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (byte array PDF, messaggio errore). Se errore, byte array è null.</returns>
		public async Task<Tuple<byte[], string>> ConvertUrlToPdfAsync(string Url, PdfOptions Options = null)
		{
			return(await ConvertUrlToPdfAsync(Url, Options, null).ConfigureAwait(false));
		}

		/// <summary>
		/// Converte una URL in PDF.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (byte array PDF, messaggio errore). Se errore, byte array è null.</returns>
		public async Task<Tuple<byte[], string>> ConvertUrlToPdfAsync(string Url, PdfOptions Options, NavigationOptions NavigationOptions)
		{
			using(MemoryStream PdfStream = new MemoryStream())
			{
				Tuple<bool, string> Result = await ConvertUrlToPdfToStreamAsync(Url, PdfStream, Options, NavigationOptions).ConfigureAwait(false);
				if(!Result.Item1)
				{
					return(new Tuple<byte[], string>(null, Result.Item2));
				}
				return(new Tuple<byte[], string>(PdfStream.ToArray(), ""));
			}
		}

		/// <summary>
		/// Converte HTML in PDF e salva su file.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="OutputPath">Percorso del file di output.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> ConvertHtmlToFileAsync(string HtmlContent, string OutputPath, PdfOptions Options = null)
		{
			Tuple<byte[], string> Result = await ConvertHtmlToPdfAsync(HtmlContent, Options).ConfigureAwait(false);
			if(Result.Item1 == null)
			{
				return(new Tuple<bool, string>(false, Result.Item2));
			}

			Tuple<bool, string> WriteResult = await WriteFileAsync(OutputPath, Result.Item1).ConfigureAwait(false);
			if(!WriteResult.Item1)
			{
				return(WriteResult);
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Converte una URL in PDF e salva su file.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="OutputPath">Percorso del file di output.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> ConvertUrlToFileAsync(string Url, string OutputPath, PdfOptions Options = null)
		{
			Tuple<byte[], string> Result = await ConvertUrlToPdfAsync(Url, Options).ConfigureAwait(false);
			if(Result.Item1 == null)
			{
				return(new Tuple<bool, string>(false, Result.Item2));
			}

			Tuple<bool, string> WriteResult = await WriteFileAsync(OutputPath, Result.Item1).ConfigureAwait(false);
			if(!WriteResult.Item1)
			{
				return(WriteResult);
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Converte HTML in PDF e restituisce uno Stream.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (MemoryStream PDF, messaggio errore). Se errore, stream è null.</returns>
		public async Task<Tuple<Stream, string>> ConvertHtmlToPdfStreamAsync(string HtmlContent, PdfOptions Options = null)
		{
			return(await ConvertHtmlToPdfStreamAsync(HtmlContent, Options, null).ConfigureAwait(false));
		}

		/// <summary>
		/// Converte HTML in PDF e restituisce uno Stream.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (MemoryStream PDF, messaggio errore). Se errore, stream è null.</returns>
		public async Task<Tuple<Stream, string>> ConvertHtmlToPdfStreamAsync(string HtmlContent, PdfOptions Options, NavigationOptions NavigationOptions)
		{
			MemoryStream PdfStream = new MemoryStream();
			Tuple<bool, string> Result = await ConvertHtmlToPdfToStreamAsync(HtmlContent, PdfStream, Options, NavigationOptions).ConfigureAwait(false);
			if(!Result.Item1)
			{
				PdfStream.Dispose();
				return(new Tuple<Stream, string>(null, Result.Item2));
			}
			PdfStream.Position = 0;
			return(new Tuple<Stream, string>(PdfStream, ""));
		}

		/// <summary>
		/// Converte HTML in PDF e scrive direttamente su uno Stream di destinazione.
		/// Ottimizzato per evitare allocazioni LOH: scrive i chunk direttamente senza buffer intermedi.
		/// </summary>
		/// <param name="HtmlContent">Contenuto HTML da convertire.</param>
		/// <param name="OutputStream">Stream di destinazione dove scrivere il PDF.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> ConvertHtmlToPdfToStreamAsync(string HtmlContent, Stream OutputStream, PdfOptions Options = null, NavigationOptions NavigationOptions = null)
		{
			string MsgErr = "";

			bool InitCheck = EnsureInitialized(out MsgErr);
			if(!InitCheck)
			{
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(string.IsNullOrEmpty(HtmlContent))
			{
				MsgErr = "Il contenuto HTML non può essere nullo o vuoto.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(OutputStream == null)
			{
				MsgErr = "Lo stream di destinazione non può essere nullo.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(NavigationOptions == null)
			{
				NavigationOptions = new NavigationOptions();
			}

			NavigationOptions NavOptions = NavigationOptions;
			return(await RunConversionAsync(() => LoadHtmlContentAsync(HtmlContent, NavOptions), "Errore durante la conversione HTML in PDF: ", Options, NavOptions, OutputStream).ConfigureAwait(false));
		}

		/// <summary>
		/// Converte una URL in PDF e restituisce uno Stream.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <returns>Tupla con (MemoryStream PDF, messaggio errore). Se errore, stream è null.</returns>
		public async Task<Tuple<Stream, string>> ConvertUrlToPdfStreamAsync(string Url, PdfOptions Options = null)
		{
			return(await ConvertUrlToPdfStreamAsync(Url, Options, null).ConfigureAwait(false));
		}

		/// <summary>
		/// Converte una URL in PDF e restituisce uno Stream.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (MemoryStream PDF, messaggio errore). Se errore, stream è null.</returns>
		public async Task<Tuple<Stream, string>> ConvertUrlToPdfStreamAsync(string Url, PdfOptions Options, NavigationOptions NavigationOptions)
		{
			MemoryStream PdfStream = new MemoryStream();
			Tuple<bool, string> Result = await ConvertUrlToPdfToStreamAsync(Url, PdfStream, Options, NavigationOptions).ConfigureAwait(false);
			if(!Result.Item1)
			{
				PdfStream.Dispose();
				return(new Tuple<Stream, string>(null, Result.Item2));
			}
			PdfStream.Position = 0;
			return(new Tuple<Stream, string>(PdfStream, ""));
		}

		/// <summary>
		/// Converte una URL in PDF e scrive direttamente su uno Stream di destinazione.
		/// Ottimizzato per evitare allocazioni LOH: scrive i chunk direttamente senza buffer intermedi.
		/// </summary>
		/// <param name="Url">URL da convertire.</param>
		/// <param name="OutputStream">Stream di destinazione dove scrivere il PDF.</param>
		/// <param name="Options">Opzioni per la generazione del PDF.</param>
		/// <param name="NavigationOptions">Opzioni di navigazione.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> ConvertUrlToPdfToStreamAsync(string Url, Stream OutputStream, PdfOptions Options = null, NavigationOptions NavigationOptions = null)
		{
			string MsgErr = "";

			bool InitCheck = EnsureInitialized(out MsgErr);
			if(!InitCheck)
			{
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(string.IsNullOrEmpty(Url))
			{
				MsgErr = "L'URL non può essere nullo o vuoto.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			Uri ParsedUrl;
			if(!Uri.TryCreate(Url, UriKind.Absolute, out ParsedUrl) || Array.IndexOf(AllowedUrlSchemes, ParsedUrl.Scheme.ToLowerInvariant()) < 0)
			{
				MsgErr = "URL non valido: '" + Url + "'. Indicare un URL assoluto con schema " + string.Join(", ", AllowedUrlSchemes) + ".";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(OutputStream == null)
			{
				MsgErr = "Lo stream di destinazione non può essere nullo.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			if(NavigationOptions == null)
			{
				NavigationOptions = new NavigationOptions();
			}

			NavigationOptions NavOptions = NavigationOptions;
			return(await RunConversionAsync(() => NavigateToUrlAsync(Url, NavOptions), "Errore durante la conversione URL in PDF: ", Options, NavOptions, OutputStream).ConfigureAwait(false));
		}

		/// <summary>
		/// Sequenza comune a tutte le conversioni: caricamento della pagina, attese configurate
		/// (font, script, selettore, funzione, idle JavaScript) e generazione del PDF sullo stream.
		/// </summary>
		/// <param name="LoadPageAsync">Carica la pagina (HTML tramite file temporaneo oppure URL).</param>
		/// <param name="ErrorPrefix">Prefisso del messaggio in caso di eccezione.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> RunConversionAsync(Func<Task<Tuple<bool, string>>> LoadPageAsync, string ErrorPrefix, PdfOptions Options, NavigationOptions NavigationOptions, Stream OutputStream)
		{
			if(Options == null)
			{
				Options = new PdfOptions();
			}

			string ValidationError = ValidateOptions(Options, NavigationOptions, OutputStream);
			if(ValidationError != null)
			{
				return(new Tuple<bool, string>(false, ValidationError));
			}

			// Una sola conversione alla volta per istanza: pagina e sessione CDP sono condivise.
			await OperationLock.WaitAsync().ConfigureAwait(false);
			try
			{
				string MsgErr;
				if(!EnsureInitialized(out MsgErr))
				{
					return(new Tuple<bool, string>(false, MsgErr));
				}

				return(await RunConversionCoreAsync(LoadPageAsync, ErrorPrefix, Options, NavigationOptions, OutputStream).ConfigureAwait(false));
			}
			finally
			{
				OperationLock.Release();
			}
		}

		/// <summary>
		/// Schemi ammessi per gli URL da convertire.
		/// </summary>
		private static readonly string[] AllowedUrlSchemes = new string[] { "http", "https", "file", "data", "about" };

		/// <summary>
		/// Verifica le opzioni prima di avviare la conversione.
		/// </summary>
		/// <returns>Messaggio di errore, oppure null se le opzioni sono valide.</returns>
		private static string ValidateOptions(PdfOptions Options, NavigationOptions NavigationOptions, Stream OutputStream)
		{
			if(!OutputStream.CanWrite)
			{
				return("Lo stream di destinazione non è scrivibile.");
			}

			if(Options.Format == null)
			{
				return("Formato carta non specificato (PdfOptions.Format è null).");
			}
			if(Options.Format.Width <= 0 || Options.Format.Height <= 0)
			{
				return("Dimensioni del formato carta non valide: " + Options.Format.Width.ToString(CultureInfo.InvariantCulture) + " x " + Options.Format.Height.ToString(CultureInfo.InvariantCulture) + " pollici.");
			}

			MarginOptions Margins = Options.Margins ?? new MarginOptions();
			string[] MarginNames = new string[] { "superiore", "inferiore", "sinistro", "destro" };
			string[] MarginValues = new string[] { Margins.Top, Margins.Bottom, Margins.Left, Margins.Right };
			for(int Index = 0; Index < MarginValues.Length; Index++)
			{
				decimal Inches;
				string MarginError;
				if(!TryConvertToInches(MarginValues[Index], out Inches, out MarginError))
				{
					return("Margine " + MarginNames[Index] + " non valido: " + MarginError);
				}
			}

			if(NavigationOptions.Timeout <= 0)
			{
				return("NavigationOptions.Timeout deve essere maggiore di zero.");
			}
			if(!string.IsNullOrEmpty(NavigationOptions.WaitForSelector) && NavigationOptions.WaitForSelectorTimeout <= 0)
			{
				return("NavigationOptions.WaitForSelectorTimeout deve essere maggiore di zero.");
			}
			if(!string.IsNullOrEmpty(NavigationOptions.WaitForFunction) && NavigationOptions.WaitForFunctionTimeout <= 0)
			{
				return("NavigationOptions.WaitForFunctionTimeout deve essere maggiore di zero.");
			}
			if(NavigationOptions.WaitForJavaScriptIdle && (NavigationOptions.JavaScriptIdleTime < 0 || NavigationOptions.JavaScriptIdleTimeout <= 0))
			{
				return("NavigationOptions.JavaScriptIdleTime non può essere negativo e JavaScriptIdleTimeout deve essere maggiore di zero.");
			}

			return(null);
		}

		private async Task<Tuple<bool, string>> RunConversionCoreAsync(Func<Task<Tuple<bool, string>>> LoadPageAsync, string ErrorPrefix, PdfOptions Options, NavigationOptions NavigationOptions, Stream OutputStream)
		{
			try
			{
				Session.ResetLifecycleEvents();

				Tuple<bool, string> LoadResult = await LoadPageAsync().ConfigureAwait(false);
				if(!LoadResult.Item1)
				{
					return(LoadResult);
				}

				Tuple<bool, string> FontsResult = await WaitForFontsAsync().ConfigureAwait(false);
				if(!FontsResult.Item1)
				{
					return(FontsResult);
				}

				Tuple<bool, string> ScriptsResult = await WaitForScriptsAsync().ConfigureAwait(false);
				if(!ScriptsResult.Item1)
				{
					return(ScriptsResult);
				}

				if(!string.IsNullOrEmpty(NavigationOptions.WaitForSelector))
				{
					Tuple<bool, string> SelectorResult = await WaitForSelectorAsync(NavigationOptions.WaitForSelector, NavigationOptions.WaitForSelectorTimeout).ConfigureAwait(false);
					if(!SelectorResult.Item1)
					{
						return(SelectorResult);
					}
				}

				if(!string.IsNullOrEmpty(NavigationOptions.WaitForFunction))
				{
					Tuple<bool, string> FunctionResult = await WaitForFunctionAsync(NavigationOptions.WaitForFunction, NavigationOptions.WaitForFunctionTimeout).ConfigureAwait(false);
					if(!FunctionResult.Item1)
					{
						return(FunctionResult);
					}
				}

				if(NavigationOptions.WaitForJavaScriptIdle)
				{
					Tuple<bool, string> IdleResult = await WaitForJavaScriptIdleAsync(NavigationOptions.JavaScriptIdleTime, NavigationOptions.JavaScriptIdleTimeout).ConfigureAwait(false);
					if(!IdleResult.Item1)
					{
						return(IdleResult);
					}
				}

				return(await GeneratePdfToStreamAsync(Options, OutputStream).ConfigureAwait(false));
			}
			catch(Exception Ex)
			{
				return(new Tuple<bool, string>(false, ErrorPrefix + Ex.Message));
			}
		}

		/// <summary>
		/// Carica contenuto HTML nella pagina scrivendo un file temporaneo
		/// e navigando ad esso tramite URL file://.
		/// Questo stabilisce un'origine file:// sulla pagina, permettendo
		/// il caricamento di risorse file:// (script, immagini, CSS).
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> LoadHtmlContentAsync(string HtmlContent, NavigationOptions Options)
		{
			string TempHtmlFile = null;

			try
			{
				TempHtmlFile = Path.Combine(Path.GetTempPath(), "HtmlToPdf_" + Guid.NewGuid().ToString("N") + ".html");
				ActiveTempFiles[Path.GetFullPath(TempHtmlFile)] = true;
				File.WriteAllText(TempHtmlFile, HtmlContent, Encoding.UTF8);

				// Uri codifica i caratteri speciali del percorso ('#', '%', spazi...).
				string FileUrl = new Uri(TempHtmlFile).AbsoluteUri;

				Tuple<bool, object, string> NavigateResult = await Session.SendAsync("Page.navigate", new
				{
					url = FileUrl
				}).ConfigureAwait(false);

				if(!NavigateResult.Item1)
				{
					return(new Tuple<bool, string>(false, NavigateResult.Item3));
				}

				Dictionary<string, object> ResultDict = NavigateResult.Item2 as Dictionary<string, object>;
				if(ResultDict != null && ResultDict.ContainsKey("errorText"))
				{
					string ErrorText = ResultDict["errorText"] as string;
					if(!string.IsNullOrEmpty(ErrorText) && ErrorText != "net::ERR_HTTP_RESPONSE_CODE_FAILURE")
					{
						string MsgErr = "Errore durante il caricamento del contenuto HTML: " + ErrorText;
						return(new Tuple<bool, string>(false, MsgErr));
					}
				}

				using(LifecycleWatcher Watcher = new LifecycleWatcher(Session, Options.GetEffectiveWaitCondition(), Options.Timeout))
				{
					Tuple<bool, string> WaitResult = await Watcher.WaitAsync().ConfigureAwait(false);
					if(!WaitResult.Item1)
					{
						return(new Tuple<bool, string>(false, WaitResult.Item2));
					}
				}

				return(new Tuple<bool, string>(true, ""));
			}
			catch(Exception Ex)
			{
				return(new Tuple<bool, string>(false, "Errore durante il caricamento del contenuto HTML: " + Ex.Message));
			}
			finally
			{
				if(!string.IsNullOrEmpty(TempHtmlFile))
				{
					bool Removed;
					ActiveTempFiles.TryRemove(Path.GetFullPath(TempHtmlFile), out Removed);
					DeleteFileWithRetry(TempHtmlFile);
				}
			}
		}

		/// <summary>
		/// File HTML temporanei delle conversioni in corso in questo processo: CleanUpOrphanedTempDirs non li elimina.
		/// </summary>
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> ActiveTempFiles =
			new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// Indica se il file è il file HTML temporaneo di una conversione in corso in questo processo.
		/// </summary>
		internal static bool IsActiveTempFile(string FilePath)
		{
			return(ActiveTempFiles.ContainsKey(Path.GetFullPath(FilePath)));
		}

		/// <summary>
		/// Elimina un file temporaneo. Chrome (in particolare chrome.exe) può tenerlo aperto
		/// ancora per qualche istante: in quel caso si riprova in background.
		/// </summary>
		private static void DeleteFileWithRetry(string FilePath)
		{
			try
			{
				File.Delete(FilePath);
				return;
			}
			catch
			{
			}

			Task.Run(async () =>
			{
				int DelayMs = 200;
				for(int Attempt = 0; Attempt < 6; Attempt++)
				{
					await Task.Delay(DelayMs).ConfigureAwait(false);
					try
					{
						File.Delete(FilePath);
						return;
					}
					catch
					{
						DelayMs = Math.Min(DelayMs * 2, 2000);
					}
				}
			});
		}

		/// <summary>
		/// Naviga a un URL.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> NavigateToUrlAsync(string Url, NavigationOptions Options)
		{
			Tuple<bool, object, string> NavigateSendResult = await Session.SendAsync("Page.navigate", new
			{
				url = Url
			}).ConfigureAwait(false);

			if(!NavigateSendResult.Item1)
			{
				return(new Tuple<bool, string>(false, NavigateSendResult.Item3));
			}

			Dictionary<string, object> ResultDict = NavigateSendResult.Item2 as Dictionary<string, object>;
			if(ResultDict != null && ResultDict.ContainsKey("errorText"))
			{
				string ErrorText = ResultDict["errorText"] as string;
				if(!string.IsNullOrEmpty(ErrorText) && ErrorText != "net::ERR_HTTP_RESPONSE_CODE_FAILURE")
				{
					string MsgErr = "Errore di navigazione verso " + Url + ": " + ErrorText;
					return(new Tuple<bool, string>(false, MsgErr));
				}
			}

			// Senza loaderId la navigazione è "same-document" (cambia solo il frammento #):
			// non arriveranno eventi del ciclo di vita e il documento è già caricato.
			if(ResultDict != null && !ResultDict.ContainsKey("loaderId"))
			{
				return(new Tuple<bool, string>(true, ""));
			}

			using(LifecycleWatcher Watcher = new LifecycleWatcher(Session, Options.GetEffectiveWaitCondition(), Options.Timeout))
			{
				Tuple<bool, string> WaitResult = await Watcher.WaitAsync().ConfigureAwait(false);
				if(!WaitResult.Item1)
				{
					return(new Tuple<bool, string>(false, WaitResult.Item2));
				}
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Attende il caricamento dei font.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> WaitForFontsAsync()
		{
			Tuple<bool, object, string> Result = await Session.SendAsync("Runtime.evaluate", new
			{
				// Restituisce un valore serializzabile: FontFaceSet non lo è.
				expression = "document.fonts.ready.then(() => true)",
				awaitPromise = true
			}).ConfigureAwait(false);

			string EvalError = GetEvaluateError(Result);
			if(EvalError != null)
			{
				return(new Tuple<bool, string>(false, "Errore durante l'attesa del caricamento dei font: " + EvalError));
			}
			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Attende il completamento del caricamento della finestra (window load).
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> WaitForScriptsAsync()
		{
			if(ScriptWait == 0)
			{
				return(new Tuple<bool, string>(true, ""));
			}
			Tuple<bool, object, string> Result = await Session.SendAsync("Runtime.evaluate", new
			{
				expression = @"
			(document.readyState === 'complete'
				? Promise.resolve()
				: new Promise(resolve => window.addEventListener('load', () => resolve(), {once: true}))
			).then(() => new Promise(resolve => setTimeout(resolve, " + ScriptWait.ToString() + ")))",
				awaitPromise = true
			}).ConfigureAwait(false);

			string EvalError = GetEvaluateError(Result);
			if(EvalError != null)
			{
				return(new Tuple<bool, string>(false, "Errore durante l'attesa degli script: " + EvalError));
			}
			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Attende che un selettore CSS sia presente nel DOM.
		/// </summary>
		/// <param name="Selector">Selettore CSS da attendere.</param>
		/// <param name="TimeoutMs">Timeout in millisecondi.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> WaitForSelectorAsync(string Selector, int TimeoutMs)
		{
			if(string.IsNullOrEmpty(Selector))
			{
				return(new Tuple<bool, string>(true, ""));
			}

#if NETFRAMEWORK
			string EscapedSelector = HttpUtility.JavaScriptStringEncode(Selector);
#else
			string EscapedSelector = EncodingHelper.JavaScriptStringEncode(Selector);
#endif

			string Script = @"
				new Promise((resolve, reject) => {
					const selector = '" + EscapedSelector + @"';
					const timeout = " + TimeoutMs.ToString() + @";

					if (document.querySelector(selector)) {
						resolve(true);
						return;
					}

					const timeoutId = setTimeout(() => {
						observer.disconnect();
						reject(new Error('Timeout: elemento non trovato: ' + selector));
					}, timeout);

					const observer = new MutationObserver((mutations, obs) => {
						if (document.querySelector(selector)) {
							clearTimeout(timeoutId);
							obs.disconnect();
							resolve(true);
						}
					});

					observer.observe(document.body || document.documentElement, {
						childList: true,
						subtree: true,
						attributes: true
					});
				})";

			Tuple<bool, object, string> Result = await Session.SendAsync("Runtime.evaluate", new
			{
				expression = Script,
				awaitPromise = true
			}).ConfigureAwait(false);

			string EvalError = GetEvaluateError(Result);
			if(EvalError != null)
			{
				if(EvalError.Contains("Timeout"))
				{
					return(new Tuple<bool, string>(false, "Timeout: selettore '" + Selector + "' non trovato entro " + TimeoutMs + "ms."));
				}
				return(new Tuple<bool, string>(false, "Errore durante l'attesa del selettore '" + Selector + "': " + EvalError));
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Attende che un'espressione JavaScript restituisca true.
		/// </summary>
		/// <param name="Expression">Espressione JavaScript da valutare.</param>
		/// <param name="TimeoutMs">Timeout in millisecondi.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> WaitForFunctionAsync(string Expression, int TimeoutMs)
		{
			if(string.IsNullOrEmpty(Expression))
			{
				return(new Tuple<bool, string>(true, ""));
			}

#if NETFRAMEWORK
			string EscapedExpression = HttpUtility.JavaScriptStringEncode(Expression);
#else
			string EscapedExpression = EncodingHelper.JavaScriptStringEncode(Expression);
#endif

			string Script = @"
				new Promise((resolve, reject) => {
					const expression = '" + EscapedExpression + @"';
					const timeout = " + TimeoutMs.ToString() + @";
					const pollInterval = 100;

					const evaluate = () => {
						try {
							return eval(expression);
						} catch (e) {
							return false;
						}
					};

					if (evaluate()) {
						resolve(true);
						return;
					}

					const timeoutId = setTimeout(() => {
						clearInterval(intervalId);
						reject(new Error('Timeout: condizione non soddisfatta'));
					}, timeout);

					const intervalId = setInterval(() => {
						if (evaluate()) {
							clearTimeout(timeoutId);
							clearInterval(intervalId);
							resolve(true);
						}
					}, pollInterval);
				})";

			Tuple<bool, object, string> Result = await Session.SendAsync("Runtime.evaluate", new
			{
				expression = Script,
				awaitPromise = true
			}).ConfigureAwait(false);

			string EvalError = GetEvaluateError(Result);
			if(EvalError != null)
			{
				if(EvalError.Contains("Timeout"))
				{
					return(new Tuple<bool, string>(false, "Timeout: condizione '" + Expression + "' non soddisfatta entro " + TimeoutMs + "ms."));
				}
				return(new Tuple<bool, string>(false, "Errore durante l'attesa della condizione '" + Expression + "': " + EvalError));
			}

			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Attende che JavaScript sia "idle" (nessuna attività per un certo periodo).
		/// Questo metodo NON si blocca su script infiniti (es. setInterval) perché
		/// rileva l'idle tra un'esecuzione e l'altra.
		/// </summary>
		/// <param name="IdleTimeMs">Tempo di inattività richiesto in ms.</param>
		/// <param name="TimeoutMs">Timeout massimo in ms.</param>
		/// <returns>Tupla con (successo, messaggio errore). Successo anche se timeout (non blocca).</returns>
		private async Task<Tuple<bool, string>> WaitForJavaScriptIdleAsync(int IdleTimeMs, int TimeoutMs)
		{
			string Script = @"
				new Promise((resolve) => {
					const idleTime = " + IdleTimeMs.ToString() + @";
					const timeout = " + TimeoutMs.ToString() + @";
					let lastActivity = Date.now();
					let checkInterval;
					let timeoutId;

					const markActivity = () => { lastActivity = Date.now(); };

					const originalSetTimeout = window.setTimeout;
					window.setTimeout = function(fn, delay, ...args) {
						return originalSetTimeout.call(window, function() {
							markActivity();
							if (typeof fn === 'function') fn.apply(this, args);
							else eval(fn);
						}, delay);
					};

					const cleanup = () => {
						clearInterval(checkInterval);
						clearTimeout(timeoutId);
						// Ripristina setTimeout originale: la pagina resta come prima dell'attesa.
						window.setTimeout = originalSetTimeout;
					};

					checkInterval = setInterval(() => {
						const elapsed = Date.now() - lastActivity;
						if (elapsed >= idleTime) {
							cleanup();
							resolve(true);
						}
					}, 100);

					timeoutId = originalSetTimeout.call(window, () => {
						cleanup();
						resolve(false);
					}, timeout);

					markActivity();
				})";

			Tuple<bool, object, string> Result = await Session.SendAsync("Runtime.evaluate", new
			{
				expression = Script,
				awaitPromise = true
			}).ConfigureAwait(false);

			// Il timeout dell'idle non è un errore (la Promise si risolve con false e la generazione procede);
			// lo sono invece il fallimento del comando CDP o un'eccezione JavaScript.
			string EvalError = GetEvaluateError(Result);
			if(EvalError != null)
			{
				return(new Tuple<bool, string>(false, "Errore durante l'attesa dell'inattività JavaScript: " + EvalError));
			}
			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Imposta (Transparent = true) o rimuove lo sfondo trasparente predefinito della pagina.
		/// </summary>
		private async Task<Tuple<bool, string>> SetTransparentBackgroundAsync(bool Transparent)
		{
			Tuple<bool, object, string> Result;
			if(Transparent)
			{
				Result = await Session.SendAsync("Emulation.setDefaultBackgroundColorOverride", new
				{
					color = new
					{
						r = 0,
						g = 0,
						b = 0,
						a = 0
					}
				}).ConfigureAwait(false);
			}
			else
			{
				Result = await Session.SendAsync("Emulation.setDefaultBackgroundColorOverride", null).ConfigureAwait(false);
			}

			if(!Result.Item1)
			{
				return(new Tuple<bool, string>(false, "Errore durante l'impostazione dello sfondo: " + Result.Item3));
			}
			BackgroundOverrideActive = Transparent;
			return(new Tuple<bool, string>(true, ""));
		}

		/// <summary>
		/// Genera il PDF e lo scrive direttamente su uno Stream di destinazione.
		/// Evita allocazioni LOH non necessarie scrivendo i chunk direttamente.
		/// </summary>
		/// <param name="Options">Opzioni PDF.</param>
		/// <param name="OutputStream">Stream di destinazione dove scrivere il PDF.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> GeneratePdfToStreamAsync(PdfOptions Options, Stream OutputStream)
		{
			string MsgErr = "";

			decimal PaperWidth = Options.Format.Width;
			decimal PaperHeight = Options.Format.Height;

			MarginOptions Margins = Options.Margins ?? new MarginOptions();
			decimal MarginTop = ConvertToInches(Margins.Top);
			decimal MarginBottom = ConvertToInches(Margins.Bottom);
			decimal MarginLeft = ConvertToInches(Margins.Left);
			decimal MarginRight = ConvertToInches(Margins.Right);

			// Lo sfondo trasparente resta attivo sulla pagina finché non viene rimosso: se un ripristino
			// precedente è fallito va rimosso ora, altrimenti si applicherebbe anche a questa conversione.
			if(Options.OmitBackground || BackgroundOverrideActive)
			{
				Tuple<bool, string> BackgroundResult = await SetTransparentBackgroundAsync(Options.OmitBackground).ConfigureAwait(false);
				if(!BackgroundResult.Item1)
				{
					return(BackgroundResult);
				}
			}

			Dictionary<string, object> PrintParams = new Dictionary<string, object>
			{
				{ "landscape", Options.Orientation == PageOrientation.Landscape },
				{ "displayHeaderFooter", Options.DisplayHeaderFooter },
				{ "headerTemplate", Options.HeaderTemplate ?? string.Empty },
				{ "footerTemplate", Options.FooterTemplate ?? string.Empty },
				{ "printBackground", Options.PrintBackground },
				{ "scale", (double)Options.Scale },
				{ "paperWidth", (double)PaperWidth },
				{ "paperHeight", (double)PaperHeight },
				{ "marginTop", (double)MarginTop },
				{ "marginBottom", (double)MarginBottom },
				{ "marginLeft", (double)MarginLeft },
				{ "marginRight", (double)MarginRight },
				{ "pageRanges", Options.PageRanges ?? string.Empty },
				{ "preferCSSPageSize", Options.PreferCssPageSize },
				{ "transferMode", "ReturnAsStream" },
				{ "generateTaggedPDF", Options.GenerateTaggedPdf },
				{ "generateDocumentOutline", Options.GenerateDocumentOutline }
			};

			Tuple<bool, object, string> PrintSendResult = await Session.SendAsync("Page.printToPDF", PrintParams).ConfigureAwait(false);

			if(Options.OmitBackground)
			{
				// Se il ripristino fallisce BackgroundOverrideActive resta true e lo sfondo
				// verrà rimosso all'inizio della prossima generazione.
				await SetTransparentBackgroundAsync(false).ConfigureAwait(false);
			}

			if(!PrintSendResult.Item1)
			{
				return(new Tuple<bool, string>(false, PrintSendResult.Item3));
			}

			Dictionary<string, object> ResultDict = PrintSendResult.Item2 as Dictionary<string, object>;
			if(ResultDict == null || !ResultDict.ContainsKey("stream"))
			{
				MsgErr = "Errore durante la generazione del PDF: stream non ricevuto.";
				return(new Tuple<bool, string>(false, MsgErr));
			}

			string StreamHandle = ResultDict["stream"] as string;

			Tuple<bool, string> ReadResult = await ReadStreamToOutputAsync(StreamHandle, OutputStream).ConfigureAwait(false);
			return(ReadResult);
		}

		/// <summary>
		/// Legge uno stream CDP e scrive direttamente su uno Stream di destinazione.
		/// Ottimizzato per evitare allocazioni LOH: scrive i chunk decodificati direttamente
		/// senza creare array intermedi di grandi dimensioni.
		/// </summary>
		/// <param name="Handle">Handle dello stream CDP.</param>
		/// <param name="OutputStream">Stream di destinazione.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private async Task<Tuple<bool, string>> ReadStreamToOutputAsync(string Handle, Stream OutputStream)
		{
			string MsgErr = "";
			bool Eof = false;
			const int ChunkSize = 1048576;
			long TotalBytesWritten = 0;

			try
			{
				while(!Eof)
				{
					Tuple<bool, object, string> ReadSendResult = await Session.SendAsync("IO.read", new
					{
						handle = Handle,
						size = ChunkSize
					}).ConfigureAwait(false);

					if(!ReadSendResult.Item1)
					{
						await CloseStreamAsync(Handle).ConfigureAwait(false);
						return(new Tuple<bool, string>(false, ReadSendResult.Item3));
					}

					Dictionary<string, object> ResultDict = ReadSendResult.Item2 as Dictionary<string, object>;
					if(ResultDict == null)
					{
						await CloseStreamAsync(Handle).ConfigureAwait(false);
						MsgErr = "Errore durante la lettura dello stream PDF.";
						return(new Tuple<bool, string>(false, MsgErr));
					}

					if(ResultDict.ContainsKey("eof"))
					{
						Eof = Convert.ToBoolean(ResultDict["eof"]);
					}

					if(ResultDict.ContainsKey("data"))
					{
						string Data = ResultDict["data"] as string;
						if(!string.IsNullOrEmpty(Data))
						{
							// Il protocollo indica se il blocco è in base64 (sempre, per i PDF); in caso contrario è testo.
							object Base64Flag;
							bool IsBase64 = !ResultDict.TryGetValue("base64Encoded", out Base64Flag) || Convert.ToBoolean(Base64Flag);
							byte[] Bytes = IsBase64 ? Convert.FromBase64String(Data) : Encoding.UTF8.GetBytes(Data);
							// Controllo prima della scrittura: anche l'ultimo blocco (eof = true) non deve superare il limite.
							if(TotalBytesWritten + Bytes.Length > MaxPdfSizeBytes)
							{
								await CloseStreamAsync(Handle).ConfigureAwait(false);
								MsgErr = "PDF troppo grande (limite: " + (MaxPdfSizeBytes / 1024 / 1024) + " MB).";
								return(new Tuple<bool, string>(false, MsgErr));
							}
							await OutputStream.WriteAsync(Bytes, 0, Bytes.Length).ConfigureAwait(false);
							TotalBytesWritten += Bytes.Length;
						}
					}
				}

				await CloseStreamAsync(Handle).ConfigureAwait(false);
				return(new Tuple<bool, string>(true, ""));
			}
			catch(Exception Ex)
			{
				try
				{
					await CloseStreamAsync(Handle).ConfigureAwait(false);
				}
				catch
				{
				}
				MsgErr = "Errore durante la lettura dello stream PDF: " + Ex.Message;
				return(new Tuple<bool, string>(false, MsgErr));
			}
		}

		/// <summary>
		/// Chiude uno stream CDP.
		/// </summary>
		private async Task CloseStreamAsync(string Handle)
		{
			try
			{
				await Session.SendAsync("IO.close", new
				{
					handle = Handle
				}).ConfigureAwait(false);
			}
			catch
			{
			}
		}

		/// <summary>
		/// Formato ammesso per i margini: numero non negativo (separatore decimale '.' o ',')
		/// seguito facoltativamente da un'unità tra in, cm, mm, pt, pc, px.
		/// </summary>
		private static readonly System.Text.RegularExpressions.Regex MarginRegex =
			new System.Text.RegularExpressions.Regex(@"^(?<num>\d+(?:[.,]\d+)?|[.,]\d+)\s*(?<unit>[a-z%]*)$",
				System.Text.RegularExpressions.RegexOptions.Compiled);

		/// <summary>
		/// Converte un valore con unità in pollici. Il valore deve essere già stato validato
		/// con TryConvertToInches (in caso contrario restituisce 0).
		/// </summary>
		private static decimal ConvertToInches(string Value)
		{
			decimal Inches;
			string MsgErr;
			return(TryConvertToInches(Value, out Inches, out MsgErr) ? Inches : 0m);
		}

		/// <summary>
		/// Converte un valore con unità in pollici. Valore vuoto = 0; numero senza unità = pixel.
		/// </summary>
		/// <returns>False, con il motivo in MsgErr, se il valore è negativo, non numerico o con unità sconosciuta.</returns>
		internal static bool TryConvertToInches(string Value, out decimal Inches, out string MsgErr)
		{
			Inches = 0m;
			MsgErr = "";

			if(string.IsNullOrWhiteSpace(Value))
			{
				return(true);
			}

			string Normalized = Value.Trim().ToLowerInvariant();
			if(Normalized.StartsWith("-"))
			{
				MsgErr = "'" + Value + "' è negativo.";
				return(false);
			}

			System.Text.RegularExpressions.Match ValueMatch = MarginRegex.Match(Normalized);
			if(!ValueMatch.Success)
			{
				MsgErr = "'" + Value + "' non è un valore numerico valido (esempi: \"10mm\", \"1.5cm\", \"20px\", \"20\").";
				return(false);
			}

			decimal NumericValue = decimal.Parse(ValueMatch.Groups["num"].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

			switch(ValueMatch.Groups["unit"].Value)
			{
				case "in":
					Inches = NumericValue;
					return(true);
				case "cm":
					Inches = NumericValue / 2.54m;
					return(true);
				case "mm":
					Inches = NumericValue / 25.4m;
					return(true);
				case "pt":
					Inches = NumericValue / 72m;
					return(true);
				case "pc":
					Inches = NumericValue / 6m;
					return(true);
				case "px":
				case "":
					Inches = NumericValue / 96m;
					return(true);
				default:
					MsgErr = "unità '" + ValueMatch.Groups["unit"].Value + "' non supportata in '" + Value + "' (ammesse: in, cm, mm, pt, pc, px).";
					return(false);
			}
		}

		/// <summary>
		/// Restituisce l'errore di un comando Runtime.evaluate, o null se è andato a buon fine.
		/// Una Promise rifiutata non produce un errore CDP ma un campo "exceptionDetails"
		/// nel risultato, che va quindi controllato esplicitamente.
		/// </summary>
		private static string GetEvaluateError(Tuple<bool, object, string> Result)
		{
			if(!Result.Item1)
			{
				return(string.IsNullOrEmpty(Result.Item3) ? "Errore CDP sconosciuto" : Result.Item3);
			}

			Dictionary<string, object> ResultDict = Result.Item2 as Dictionary<string, object>;
			if(ResultDict == null || !ResultDict.ContainsKey("exceptionDetails"))
			{
				return(null);
			}

			string Description = GetNestedString(ResultDict, "exceptionDetails", "exception", "description");
			if(string.IsNullOrEmpty(Description))
			{
				Description = GetNestedString(ResultDict, "exceptionDetails", "text");
			}
			return(string.IsNullOrEmpty(Description) ? "Eccezione JavaScript" : Description);
		}

		/// <summary>
		/// Legge una stringa annidata da un risultato CDP (Dictionary al primo livello, JObject sotto).
		/// </summary>
		private static string GetNestedString(object Root, params string[] Keys)
		{
			object Current = Root;
			foreach(string Key in Keys)
			{
				Dictionary<string, object> Dict = Current as Dictionary<string, object>;
				JObject Obj = Current as JObject;
				if(Dict != null)
				{
					object Value;
					Current = Dict.TryGetValue(Key, out Value) ? Value : null;
				}
				else if(Obj != null)
				{
					Current = Obj[Key];
				}
				else
				{
					return(null);
				}
			}

			JValue Leaf = Current as JValue;
			if(Leaf != null)
			{
				return(Leaf.Value as string);
			}
			return(Current as string);
		}

		/// <summary>
		/// Scrive un file in modo asincrono.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		private Task<Tuple<bool, string>> WriteFileAsync(string FilePath, byte[] Data)
		{
			return(WriteFileAtomicAsync(FilePath, OutputStream => OutputStream.WriteAsync(Data, 0, Data.Length)));
		}

		/// <summary>
		/// Scrive un file in modo atomico: il contenuto viene scritto in un file temporaneo nella stessa
		/// cartella e solo a scrittura completata sostituisce il file di destinazione. In caso di errore
		/// l'eventuale file preesistente resta intatto e non rimane un PDF parziale.
		/// </summary>
		/// <param name="FilePath">Percorso del file di destinazione.</param>
		/// <param name="WriteContent">Scrive il contenuto sullo stream ricevuto.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		internal static async Task<Tuple<bool, string>> WriteFileAtomicAsync(string FilePath, Func<Stream, Task> WriteContent)
		{
			string TempFile = null;
			try
			{
				string FullPath = Path.GetFullPath(FilePath);
				TempFile = Path.Combine(Path.GetDirectoryName(FullPath), "~" + Path.GetFileName(FullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");

				using(FileStream OutputFileStream = new FileStream(TempFile, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
				{
					await WriteContent(OutputFileStream).ConfigureAwait(false);
					await OutputFileStream.FlushAsync().ConfigureAwait(false);
				}

				if(File.Exists(FullPath))
				{
					try
					{
						// Sostituzione atomica sullo stesso volume.
						File.Replace(TempFile, FullPath, null);
					}
					catch(IOException)
					{
						// File.Replace non è supportato da alcuni file system (es. alcune condivisioni di rete).
						ReplaceByRename(TempFile, FullPath);
					}
				}
				else
				{
					File.Move(TempFile, FullPath);
				}
				TempFile = null;
				return(new Tuple<bool, string>(true, ""));
			}
			catch(Exception Ex)
			{
				string MsgErr = "Errore durante la scrittura del file: " + Ex.Message;
				return(new Tuple<bool, string>(false, MsgErr));
			}
			finally
			{
				if(TempFile != null)
				{
					try
					{
						File.Delete(TempFile);
					}
					catch
					{
					}
				}
			}
		}

		/// <summary>
		/// Sostituzione di ripiego quando File.Replace non è disponibile: il file esistente viene rinominato
		/// in un file di backup, il nuovo file viene rinominato al suo posto e il backup eliminato.
		/// Non è atomica (per un istante il file di destinazione non esiste), ma il contenuto è sempre
		/// completo: o quello vecchio o quello nuovo, mai una copia parziale. Se la seconda rinomina fallisce
		/// il file originale viene ripristinato.
		/// </summary>
		internal static void ReplaceByRename(string SourceFile, string DestinationFile)
		{
			ReplaceByRename(SourceFile, DestinationFile, File.Move);
		}

		/// <param name="MoveFile">Operazione di rinomina (sostituibile solo nei test).</param>
		/// <exception cref="IOException">Se la sostituzione fallisce. Se fallisce anche il ripristino,
		/// il messaggio indica il file di backup in cui è conservato il contenuto originale.</exception>
		internal static void ReplaceByRename(string SourceFile, string DestinationFile, Action<string, string> MoveFile)
		{
			string BackupFile = DestinationFile + "." + Guid.NewGuid().ToString("N") + ".bak";
			MoveFile(DestinationFile, BackupFile);
			try
			{
				MoveFile(SourceFile, DestinationFile);
			}
			catch(Exception ReplaceEx)
			{
				try
				{
					MoveFile(BackupFile, DestinationFile);
				}
				catch(Exception RestoreEx)
				{
					// Né sostituito né ripristinato: il file richiesto non esiste, l'originale è nel backup.
					throw new IOException("Impossibile sostituire '" + DestinationFile + "' (" + ReplaceEx.Message +
						") e impossibile ripristinare il file originale (" + RestoreEx.Message +
						"). Il contenuto originale è conservato in '" + BackupFile + "'.", ReplaceEx);
				}
				throw;
			}

			try
			{
				File.Delete(BackupFile);
			}
			catch
			{
				// Il file di destinazione è corretto; resta solo un backup da eliminare manualmente.
			}
		}

		/// <summary>
		/// Verifica che il convertitore sia inizializzato.
		/// </summary>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se inizializzato, false altrimenti.</returns>
		private bool EnsureInitialized(out string MsgErr)
		{
			MsgErr = "";
			if(IsDisposed)
			{
				MsgErr = "Il convertitore è stato chiuso (Dispose).";
				return(false);
			}
			if(!IsInitialized)
			{
				MsgErr = "Il convertitore non è stato inizializzato. Chiamare InitializeAsync() prima dell'uso.";
				return(false);
			}
			return(true);
		}

		/// <summary>
		/// Pulisce le risorse.
		/// </summary>
		private void Cleanup()
		{
			if(Session != null)
			{
				try
				{
					Session.Dispose();
				}
				catch
				{
				}
				Session = null;
			}

			if(Connection != null)
			{
				try
				{
					Connection.Dispose();
				}
				catch
				{
				}
				Connection = null;
			}

			if(Chromium != null)
			{
				try
				{
					Chromium.Dispose();
				}
				catch
				{
				}
				Chromium = null;
			}

			IsInitialized = false;
		}

		/// <summary>
		/// Rilascia le risorse.
		/// </summary>
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		/// <summary>
		/// Rilascia le risorse.
		/// </summary>
		/// <param name="Disposing">True se chiamato da Dispose().</param>
		/// <remarks>
		/// Dispose NON attende le conversioni in corso: chiude subito Chrome, così da poter interrompere
		/// anche una conversione bloccata su un'attesa lunga (es. HtmlToPdf.Shutdown durante lo stop di IIS).
		/// Una conversione in corso su un altro thread termina rapidamente con un errore (nessuna eccezione);
		/// le chiamate successive restituiscono "Il convertitore è stato chiuso (Dispose)".
		/// Può essere chiamato più volte e da più thread.
		/// </remarks>
		protected virtual void Dispose(bool Disposing)
		{
			if(Interlocked.Exchange(ref DisposeState, 1) != 0)
			{
				return;
			}

			// Prima di chiudere le risorse: chi controlla IsHealthy/EnsureInitialized vede subito lo stato chiuso.
			IsDisposed = true;

			if(Disposing)
			{
				Cleanup();
			}
		}

		private int DisposeState;

		/// <summary>
		/// Distruttore.
		/// </summary>
		~HtmlToPdfConverter()
		{
			Dispose(false);
		}
	}
}
