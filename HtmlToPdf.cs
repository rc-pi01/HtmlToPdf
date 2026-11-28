using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace HtmlToPdf
{
	#region Classe HtmlToPdf

	/// <summary>
	/// Classe per la conversione HTML in PDF.
	/// Chrome viene riutilizzato tra le richieste e chiuso automaticamente dopo un periodo di inattività.
	/// Chrome viene chiuso automaticamente anche quando l'applicazione termina.
	/// </summary>
	public static class HtmlToPdf
	{
		/// <summary>
		/// Percorso dell'eseguibile Chrome.
		/// </summary>
		private static string InternalChromePath = "";
		private static readonly object ChromePathLock = new object();

		/// <summary>
		/// Pool interno per il riutilizzo di Chrome.
		/// </summary>
		private static HtmlToPdfConverter PooledConverter = null;

		/// <summary>
		/// Convertitore della conversione in corso quando il pool è disattivato (IdleTimeoutMs &lt;= 0).
		/// </summary>
		private static HtmlToPdfConverter UnpooledConverter = null;

		/// <summary>
		/// True se per il convertitore del pool / senza pool è già stato notificato ChromeStarted:
		/// ChromeIdleShutdown viene notificato solo per un Chrome di cui è stato annunciato l'avvio
		/// (un Chrome chiuso durante l'inizializzazione non produce alcun evento).
		/// </summary>
		private static bool PooledAnnounced = false;
		private static bool UnpooledAnnounced = false;
		private static readonly object PoolLock = new object();
		private static Timer IdleTimer = null;
		private static int InternalIdleTimeoutMs = 60000;
		private static bool ShutdownHandlerRegistered = false;
		private static bool IsInitializing = false;
		private static TaskCompletionSource<bool> InitializationTcs = null;

		/// <summary>
		/// Semaforo per serializzare l'accesso all'istanza condivisa del convertitore.
		/// Previene race condition quando più richieste tentano di usare Chrome contemporaneamente.
		/// </summary>
		private static readonly SemaphoreSlim ConversionSemaphore = new SemaphoreSlim(1, 1);

		/// <summary>
		/// Timeout di inattività in millisecondi. Default: 60000 (60 secondi).
		/// Chrome viene chiuso automaticamente dopo questo periodo senza conversioni.
		/// Impostare a 0 per disabilitare il riutilizzo (comportamento originale).
		/// </summary>
		public static int IdleTimeoutMs
		{
			get
			{
				lock(PoolLock)
				{
					return(InternalIdleTimeoutMs);
				}
			}
			set
			{
				lock(PoolLock)
				{
					InternalIdleTimeoutMs = value;
					if(value <= 0)
					{
						StopIdleTimer();
						// Se una conversione sta usando Chrome non lo si chiude ora:
						// lo farà ReleaseConverter al termine della conversione.
						if(ConversionSemaphore.Wait(0))
						{
							try
							{
								DisposePooledConverter();
							}
							finally
							{
								ConversionSemaphore.Release();
							}
						}
					}
				}
			}
		}

		/// <summary>
		/// Indica se Chrome è attualmente attivo e pronto per le conversioni:
		/// inizializzazione completata, processo in esecuzione e connessione CDP aperta.
		/// </summary>
		public static bool IsChromeActive
		{
			get
			{
				lock(PoolLock)
				{
					if(PooledConverter != null && !IsInitializing && PooledConverter.IsHealthy)
					{
						return(true);
					}
					// Con IdleTimeoutMs <= 0 Chrome esiste solo durante la conversione.
					return(UnpooledConverter != null && UnpooledConverter.IsHealthy);
				}
			}
		}

		/// <summary>
		/// Evento sollevato quando Chrome viene chiuso: idle timeout, Shutdown, IdleTimeoutMs = 0
		/// (con il pool disattivato, al termine di ogni conversione), Chrome non più utilizzabile.
		/// Segue sempre il relativo ChromeStarted; un Chrome chiuso durante l'avvio non produce eventi.
		/// Viene notificato in modo asincrono su un thread del pool, dopo il rilascio dei lock interni:
		/// l'handler può quindi avviare nuove conversioni. Le eccezioni dell'handler vengono ignorate.
		/// </summary>
		public static event EventHandler ChromeIdleShutdown;

		/// <summary>
		/// Evento sollevato quando Chrome viene avviato (nel pool o, con IdleTimeoutMs = 0, per ogni conversione).
		/// Viene notificato in modo asincrono su un thread del pool, dopo il rilascio dei lock interni:
		/// l'handler può quindi avviare nuove conversioni. Le eccezioni dell'handler vengono ignorate
		/// e non influiscono sulla conversione in corso.
		/// </summary>
		public static event EventHandler ChromeStarted;

		private static bool InternalAllowLocalFileAccess = true;

		/// <summary>
		/// Se true (default, comportamento storico) gli script contenuti nell'HTML possono leggere file locali
		/// (XMLHttpRequest/fetch su file://), perché Chrome è avviato con --allow-file-access-from-files.
		/// Impostare a false per impedirlo: immagini, CSS e script locali referenziati dai tag
		/// (anche tramite BaseUrl) vengono comunque caricati.
		/// La modifica ha effetto dalla conversione successiva: se Chrome è attivo con l'impostazione
		/// precedente viene riavviato.
		/// </summary>
		public static bool AllowLocalFileAccessFromScripts
		{
			get
			{
				lock(PoolLock)
				{
					return(InternalAllowLocalFileAccess);
				}
			}
			set
			{
				lock(PoolLock)
				{
					InternalAllowLocalFileAccess = value;
				}
			}
		}

		/// <summary>
		/// Coda delle notifiche: gli eventi vengono consegnati uno alla volta, nell'ordine in cui si verificano.
		/// </summary>
		private static readonly object EventQueueLock = new object();
		private static Task EventQueue = Task.FromResult(true);

		/// <summary>
		/// Percorso dell'eseguibile Chrome (thread-safe).
		/// </summary>
		public static string LocalChromePath
		{
			get
			{
				lock(ChromePathLock)
				{
					return(InternalChromePath);
				}
			}
			set
			{
				lock(ChromePathLock)
				{
					InternalChromePath = value;
				}
			}
		}

		/// <summary>
		/// Regex compilate per le prestazioni.
		/// Il lookahead evita di riconoscere come &lt;head&gt; tag come &lt;header&gt;.
		/// </summary>
		private static readonly System.Text.RegularExpressions.Regex HeadRegex =
			new System.Text.RegularExpressions.Regex(@"<head(?=[\s/>])[^>]*>",
				System.Text.RegularExpressions.RegexOptions.IgnoreCase |
				System.Text.RegularExpressions.RegexOptions.Compiled);

		private static readonly System.Text.RegularExpressions.Regex HtmlRegex =
			new System.Text.RegularExpressions.Regex(@"<html(?=[\s/>])[^>]*>",
				System.Text.RegularExpressions.RegexOptions.IgnoreCase |
				System.Text.RegularExpressions.RegexOptions.Compiled);

		/// <summary>
		/// Ottiene o crea il convertitore dal pool.
		/// </summary>
		/// <returns>Tupla con (convertitore, messaggio errore). Se errore, convertitore è null.</returns>
		private static async Task<Tuple<HtmlToPdfConverter, string>> GetOrCreateConverterAsync()
		{
			string MsgErr = "";

			if(string.IsNullOrEmpty(LocalChromePath))
			{
				MsgErr = "Chrome non trovato nel sistema. Installare Google Chrome.";
				return(new Tuple<HtmlToPdfConverter, string>(null, MsgErr));
			}

			if(!HtmlToPdfConverter.SetChromiumPath(LocalChromePath, out MsgErr))
			{
				return(new Tuple<HtmlToPdfConverter, string>(null, MsgErr));
			}

			int CurrentTimeout;
			bool AllowFileAccess;
			bool NeedToCreate = false;
			HtmlToPdfConverter ConverterToInit = null;
			Task<bool> WaitForInit = null;

			lock(PoolLock)
			{
				CurrentTimeout = InternalIdleTimeoutMs;
				AllowFileAccess = InternalAllowLocalFileAccess;
				StopIdleTimer();

				// AllowLocalFileAccessFromScripts è cambiato: il Chrome attivo usa l'impostazione precedente.
				if(PooledConverter != null && !IsInitializing && PooledConverter.AllowLocalFileAccessFromScripts != AllowFileAccess)
				{
					DisposePooledConverter();
				}

				if(CurrentTimeout > 0 && PooledConverter != null && !IsInitializing)
				{
					if(PooledConverter.IsHealthy)
					{
						return(new Tuple<HtmlToPdfConverter, string>(PooledConverter, ""));
					}
					else
					{
						DisposePooledConverter();
					}
				}

				if(CurrentTimeout > 0 && PooledConverter == null && !IsInitializing)
				{
					IsInitializing = true;
					InitializationTcs = new TaskCompletionSource<bool>();
					PooledConverter = new HtmlToPdfConverter();
					PooledConverter.AllowLocalFileAccessFromScripts = AllowFileAccess;
					ConverterToInit = PooledConverter;
					NeedToCreate = true;
					RegisterShutdownHandler();
				}
				else if(IsInitializing && InitializationTcs != null)
				{
					WaitForInit = InitializationTcs.Task;
				}
			}

			if(CurrentTimeout <= 0)
			{
				HtmlToPdfConverter NewConverter = new HtmlToPdfConverter();
				NewConverter.AllowLocalFileAccessFromScripts = AllowFileAccess;
				lock(PoolLock)
				{
					// Registrato PRIMA dell'inizializzazione: Shutdown() deve poterlo chiudere anche durante l'avvio.
					// Resta visibile a IsChromeActive per tutta la durata della conversione.
					UnpooledConverter = NewConverter;
					UnpooledAnnounced = false;
					// Anche senza pool la chiusura dell'applicazione (ProcessExit, stop di IIS) deve chiudere Chrome.
					RegisterShutdownHandler();
				}

				Tuple<bool, string> InitResult = await NewConverter.InitializeAsync().ConfigureAwait(false);

				lock(PoolLock)
				{
					bool StillRegistered = UnpooledConverter == NewConverter;
					if(!InitResult.Item1 || !StillRegistered)
					{
						if(StillRegistered)
						{
							UnpooledConverter = null;
						}
						try
						{
							NewConverter.Dispose();
						}
						catch
						{
						}
						return(new Tuple<HtmlToPdfConverter, string>(null, InitResult.Item1 ? "Chrome è stato chiuso (Shutdown) durante l'inizializzazione." : InitResult.Item2));
					}

					// Sotto PoolLock: la notifica viene accodata nello stesso ordine delle operazioni sul convertitore.
					UnpooledAnnounced = true;
					OnChromeStarted();
				}
				return(new Tuple<HtmlToPdfConverter, string>(NewConverter, ""));
			}

			if(WaitForInit != null)
			{
				bool InitSuccess = await WaitForInit.ConfigureAwait(false);
				lock(PoolLock)
				{
					if(InitSuccess && PooledConverter != null && PooledConverter.IsHealthy)
					{
						return(new Tuple<HtmlToPdfConverter, string>(PooledConverter, ""));
					}
					else
					{
						return(new Tuple<HtmlToPdfConverter, string>(null, "Errore durante l'inizializzazione di Chrome."));
					}
				}
			}

			if(NeedToCreate && ConverterToInit != null)
			{
				try
				{
					Tuple<bool, string> InitResult = await ConverterToInit.InitializeAsync().ConfigureAwait(false);

					lock(PoolLock)
					{
						// Shutdown() (o IdleTimeoutMs = 0) durante l'avvio ha già rimosso e chiuso il convertitore.
						bool StillPooled = PooledConverter == ConverterToInit;
						if(StillPooled)
						{
							IsInitializing = false;
						}

						if(!InitResult.Item1 || !StillPooled)
						{
							if(StillPooled)
							{
								PooledConverter = null;
							}
							try
							{
								ConverterToInit.Dispose();
							}
							catch
							{
							}
							InitializationTcs?.TrySetResult(false);
							InitializationTcs = null;
							return(new Tuple<HtmlToPdfConverter, string>(null, InitResult.Item1 ? "Chrome è stato chiuso (Shutdown) durante l'inizializzazione." : InitResult.Item2));
						}

						InitializationTcs?.TrySetResult(true);
						InitializationTcs = null;

						// Sotto PoolLock: un Shutdown() successivo accoda ChromeIdleShutdown dopo questa notifica.
						PooledAnnounced = true;
						OnChromeStarted();
					}
				}
				catch(Exception Ex)
				{
					lock(PoolLock)
					{
						IsInitializing = false;
						if(PooledConverter == ConverterToInit)
						{
							try
							{
								PooledConverter.Dispose();
							}
							catch
							{
							}
							PooledConverter = null;
						}
						InitializationTcs?.TrySetResult(false);
						InitializationTcs = null;
					}
					return(new Tuple<HtmlToPdfConverter, string>(null, "Errore critico durante l'inizializzazione di Chrome: " + Ex.Message));
				}
			}

			lock(PoolLock)
			{
				if(PooledConverter == null)
				{
					return(new Tuple<HtmlToPdfConverter, string>(null, "Chrome è stato chiuso durante l'inizializzazione."));
				}
				return(new Tuple<HtmlToPdfConverter, string>(PooledConverter, ""));
			}
		}

		/// <summary>
		/// Rilascia il convertitore (lo restituisce al pool o lo dispone).
		/// Verifica che il convertitore sia ancora sano prima di rimetterlo nel pool.
		/// Se il convertitore è corrotto (Chrome crashato o WebSocket disconnesso),
		/// viene disposto e rimosso dal pool per evitare il "pool avvelenato".
		/// </summary>
		private static void ReleaseConverter(HtmlToPdfConverter Converter)
		{
			if(Converter == null)
			{
				return;
			}

			// Chiamato nei finally prima del rilascio del semaforo: non deve mai sollevare eccezioni.
			try
			{
				lock(PoolLock)
				{
					if(Converter == PooledConverter)
					{
						// IdleTimeoutMs portato a 0 durante la conversione: il pool va svuotato ora.
						if(InternalIdleTimeoutMs <= 0 || !Converter.IsHealthy)
						{
							DisposePooledConverter();
							return;
						}

						// Il timeout di inattività parte dalla fine di questa conversione: un timer eventualmente
						// riarmato durante la conversione (callback concorrente) viene sostituito.
						StopIdleTimer();
						StartIdleTimer();
						return;
					}
				}

				// Convertitore senza pool (IdleTimeoutMs <= 0): Chrome viene chiuso al termine di ogni conversione.
				lock(PoolLock)
				{
					bool WasAnnounced = Converter == UnpooledConverter && UnpooledAnnounced;
					if(Converter == UnpooledConverter)
					{
						UnpooledConverter = null;
						UnpooledAnnounced = false;
					}
					Converter.Dispose();
					// Sotto PoolLock, come le altre notifiche: l'ordine avvio/chiusura resta coerente.
					if(WasAnnounced)
					{
						OnChromeIdleShutdown();
					}
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Avvia il timer di idle.
		/// </summary>
		private static void StartIdleTimer()
		{
			if(IdleTimer == null && InternalIdleTimeoutMs > 0)
			{
				IdleTimer = new Timer(OnIdleTimeout, null, InternalIdleTimeoutMs, Timeout.Infinite);
			}
		}

		/// <summary>
		/// Ferma il timer di idle.
		/// </summary>
		private static void StopIdleTimer()
		{
			if(IdleTimer != null)
			{
				IdleTimer.Dispose();
				IdleTimer = null;
			}
		}

		/// <summary>
		/// Callback chiamato quando scade il timeout di idle.
		/// </summary>
		private static void OnIdleTimeout(object State)
		{
			bool SemaphoreAcquired = false;
			// Callback di un Timer: un'eccezione non gestita qui terminerebbe il processo.
			try
			{
				SemaphoreAcquired = ConversionSemaphore.Wait(0);
				if(!SemaphoreAcquired)
				{
					lock(PoolLock)
					{
						StopIdleTimer();
						StartIdleTimer();
					}
					return;
				}

				lock(PoolLock)
				{
					StopIdleTimer();
					DisposePooledConverter();
				}
			}
			catch
			{
			}
			finally
			{
				if(SemaphoreAcquired)
				{
					ConversionSemaphore.Release();
				}
			}
		}

		/// <summary>
		/// Dispone il convertitore nel pool.
		/// </summary>
		private static void DisposePooledConverter()
		{
			if(PooledConverter != null)
			{
				HtmlToPdfConverter ToDispose = PooledConverter;
				bool WasAnnounced = PooledAnnounced;
				PooledConverter = null;
				PooledAnnounced = false;
				IsInitializing = false;
				// Chi attende l'inizializzazione in corso non deve restare appeso.
				InitializationTcs?.TrySetResult(false);
				InitializationTcs = null;
				try
				{
					ToDispose.Dispose();
				}
				catch
				{
				}
				if(WasAnnounced)
				{
					OnChromeIdleShutdown();
				}
			}
		}

		/// <summary>
		/// Solleva l'evento ChromeIdleShutdown (in modo asincrono).
		/// </summary>
		private static void OnChromeIdleShutdown()
		{
			RaiseEvent(ChromeIdleShutdown);
		}

		/// <summary>
		/// Solleva l'evento ChromeStarted (in modo asincrono).
		/// </summary>
		private static void OnChromeStarted()
		{
			RaiseEvent(ChromeStarted);
		}

		/// <summary>
		/// Accoda la notifica di un evento. Gli eventi vengono sollevati spesso mentre il chiamante
		/// possiede PoolLock o ConversionSemaphore: invocarli direttamente esporrebbe a deadlock
		/// (handler che avvia una conversione sincrona) e a eccezioni che interrompono la conversione
		/// o, dal timer di idle, terminano il processo. La consegna avviene quindi su un thread del pool,
		/// in ordine, isolando ogni sottoscrittore.
		/// </summary>
		private static void RaiseEvent(EventHandler Handler)
		{
			if(Handler == null)
			{
				return;
			}

			lock(EventQueueLock)
			{
				EventQueue = EventQueue.ContinueWith(Previous =>
				{
					foreach(Delegate Subscriber in Handler.GetInvocationList())
					{
						try
						{
							((EventHandler)Subscriber)(null, EventArgs.Empty);
						}
						catch
						{
						}
					}
				}, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
			}
		}

		/// <summary>
		/// Pulisce le cartelle temporanee orfane create da sessioni precedenti.
		/// Utile per recuperare spazio disco dopo crash o terminazioni forzate di IIS.
		/// Elimina solo cartelle più vecchie di 2 ore per sicurezza.
		/// </summary>
		/// <remarks>
		/// Elimina anche i file HTML temporanei (HtmlToPdf_*.html) più vecchi della stessa soglia.
		/// I profili di Chrome ancora in esecuzione (di questo o di altri processi) non vengono mai toccati.
		/// </remarks>
		/// <param name="MaxAgeHours">Età massima in ore delle cartelle da mantenere. Default: 2 ore. Valori negativi valgono 0.</param>
		/// <returns>Numero di cartelle e file eliminati.</returns>
		public static int CleanUpOrphanedTempDirs(int MaxAgeHours = 2)
		{
			int DeletedCount = 0;

			try
			{
				string TempPath = Path.GetTempPath();

				if(!Directory.Exists(TempPath))
				{
					return(0);
				}

				string[] Directories = Directory.GetDirectories(TempPath, "HtmlToPdf_*");
				DateTime CutoffTime = DateTime.Now.AddHours(-Math.Max(0, MaxAgeHours));

				foreach(string DirPath in Directories)
				{
					try
					{
						// Mai eliminare il profilo di un Chrome ancora in esecuzione
						// (avviato da questo processo o da un altro).
						if(ChromiumManager.IsActiveProfile(DirPath) || IsProfileLocked(DirPath))
						{
							continue;
						}

						DirectoryInfo DirInfo = new DirectoryInfo(DirPath);
						if(DirInfo.Exists && DirInfo.CreationTime < CutoffTime)
						{
							DirInfo.Delete(true);
							DeletedCount++;
						}
					}
					catch
					{
					}
				}

				// File HTML temporanei rimasti (es. bloccati da Chrome al momento della cancellazione).
				foreach(string FilePath in Directory.GetFiles(TempPath, "HtmlToPdf_*.html"))
				{
					try
					{
						// Mai il file di una conversione in corso in questo processo.
						if(!HtmlToPdfConverter.IsActiveTempFile(FilePath) && File.GetCreationTime(FilePath) < CutoffTime)
						{
							File.Delete(FilePath);
							DeletedCount++;
						}
					}
					catch
					{
					}
				}
			}
			catch
			{
			}

			return(DeletedCount);
		}

		/// <summary>
		/// Chrome tiene aperto in modo esclusivo il file "lockfile" nella cartella del profilo
		/// finché è in esecuzione: se non si riesce ad aprirlo, il profilo è in uso.
		/// </summary>
		private static bool IsProfileLocked(string DirPath)
		{
			string LockFile = Path.Combine(DirPath, "lockfile");
			if(!File.Exists(LockFile))
			{
				return(false);
			}
			try
			{
				using(new FileStream(LockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
				{
				}
				return(false);
			}
			catch(IOException)
			{
				return(true);
			}
			catch(UnauthorizedAccessException)
			{
				return(true);
			}
		}

		/// <summary>
		/// Registra gli handler per la chiusura automatica dell'applicazione.
		/// Viene chiamato automaticamente alla prima conversione.
		/// </summary>
		private static void RegisterShutdownHandler()
		{
			if(ShutdownHandlerRegistered)
			{
				return;
			}

			ShutdownHandlerRegistered = true;

			AppDomain.CurrentDomain.ProcessExit += OnProcessExit;

			AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

			try
			{
				Console.CancelKeyPress += OnCancelKeyPress;
			}
			catch
			{
			}

#if NETFRAMEWORK
			RegisterAspNetShutdown();
#endif
		}

#if NETFRAMEWORK
		/// <summary>
		/// Registra lo shutdown handler per ASP.NET/IIS.
		/// </summary>
		private static void RegisterAspNetShutdown()
		{
			try
			{
				Type HostingEnvironmentType = Type.GetType("System.Web.Hosting.HostingEnvironment, System.Web, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a");
				if(HostingEnvironmentType == null)
				{
					return;
				}

				System.Reflection.PropertyInfo IsHostedProperty = HostingEnvironmentType.GetProperty("IsHosted", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
				if(IsHostedProperty == null)
				{
					return;
				}

				bool IsHosted = (bool)IsHostedProperty.GetValue(null, null);
				if(!IsHosted)
				{
					return;
				}

				Type RegisteredObjectType = Type.GetType("System.Web.Hosting.IRegisteredObject, System.Web, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b03f5f7f11d50a3a");
				if(RegisteredObjectType == null)
				{
					return;
				}

				System.Reflection.MethodInfo RegisterObjectMethod = HostingEnvironmentType.GetMethod("RegisterObject", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
				if(RegisterObjectMethod == null)
				{
					return;
				}

				object ShutdownObject = new AspNetShutdownHandler();
				RegisterObjectMethod.Invoke(null, new object[] { ShutdownObject });
			}
			catch
			{
			}
		}
#endif

		/// <summary>
		/// Handler per la chiusura del processo.
		/// </summary>
		private static void OnProcessExit(object Sender, EventArgs Args)
		{
			ShutdownInternal();
		}

		/// <summary>
		/// Handler per eccezioni non gestite.
		/// </summary>
		private static void OnUnhandledException(object Sender, UnhandledExceptionEventArgs Args)
		{
			if(Args.IsTerminating)
			{
				ShutdownInternal();
			}
		}

		/// <summary>
		/// Handler per CTRL+C.
		/// </summary>
		private static void OnCancelKeyPress(object Sender, ConsoleCancelEventArgs Args)
		{
			ShutdownInternal();
		}

		/// <summary>
		/// Chiusura interna senza sollevare eventi (per evitare problemi durante lo shutdown).
		/// </summary>
		private static void ShutdownInternal()
		{
			lock(PoolLock)
			{
				if(IdleTimer != null)
				{
					try
					{
						IdleTimer.Dispose();
					}
					catch
					{
					}
					IdleTimer = null;
				}

				if(PooledConverter != null)
				{
					try
					{
						PooledConverter.Dispose();
					}
					catch
					{
					}
					PooledConverter = null;
				}

				if(UnpooledConverter != null)
				{
					try
					{
						UnpooledConverter.Dispose();
					}
					catch
					{
					}
					UnpooledConverter = null;
				}

				PooledAnnounced = false;
				UnpooledAnnounced = false;
				IsInitializing = false;
				InitializationTcs?.TrySetResult(false);
				InitializationTcs = null;
			}
		}

		/// <summary>
		/// Forza la chiusura immediata di Chrome.
		/// Utile per rilasciare risorse quando l'applicazione sta per terminare.
		/// </summary>
		public static void Shutdown()
		{
			lock(PoolLock)
			{
				StopIdleTimer();
				DisposePooledConverter();

				// Con IdleTimeoutMs <= 0: chiude anche il Chrome della conversione in corso
				// (la conversione termina con un errore, senza eccezioni).
				if(UnpooledConverter != null)
				{
					HtmlToPdfConverter ToDispose = UnpooledConverter;
					bool WasAnnounced = UnpooledAnnounced;
					UnpooledConverter = null;
					UnpooledAnnounced = false;
					try
					{
						ToDispose.Dispose();
					}
					catch
					{
					}
					if(WasAnnounced)
					{
						OnChromeIdleShutdown();
					}
				}
			}
		}

		/// <summary>
		/// Metodo principale per creare il PDF.
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public static async Task<Tuple<bool, string>> CreatePdfAsync(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, string PdfFile)
		{
			return await CreatePdfAsync(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, null, PdfFile).ConfigureAwait(false);
		}

		/// <summary>
		/// Metodo principale per creare il PDF con opzioni di navigazione personalizzate.
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// L'accesso al convertitore è serializzato tramite semaforo per evitare race condition.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public static async Task<Tuple<bool, string>> CreatePdfAsync(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, NavigationOptions NavOptions, string PdfFile)
		{
			if(string.IsNullOrEmpty(TxtHtml) && string.IsNullOrEmpty(TxtUrl))
			{
				return(new Tuple<bool, string>(false, "È necessario specificare il contenuto HTML o l'URL da convertire."));
			}

			if(string.IsNullOrEmpty(PdfFile))
			{
				return(new Tuple<bool, string>(false, "È necessario specificare il percorso del file PDF di destinazione."));
			}

			bool SemaphoreAcquired = false;
			HtmlToPdfConverter Converter = null;
			try
			{
				await ConversionSemaphore.WaitAsync().ConfigureAwait(false);
				SemaphoreAcquired = true;

				Tuple<HtmlToPdfConverter, string> ConverterResult = await GetOrCreateConverterAsync().ConfigureAwait(false);
				if(ConverterResult.Item1 == null)
				{
					return(new Tuple<bool, string>(false, ConverterResult.Item2));
				}

				Converter = ConverterResult.Item1;

				Tuple<Stream, string> ConvertResult = await ConvertAsync(Converter, TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, NavOptions).ConfigureAwait(false);
				if(ConvertResult.Item1 == null)
				{
					return(new Tuple<bool, string>(false, ConvertResult.Item2));
				}

				using(Stream SourceStream = ConvertResult.Item1)
				{
					return(await HtmlToPdfConverter.WriteFileAtomicAsync(PdfFile, OutputFile => SourceStream.CopyToAsync(OutputFile)).ConfigureAwait(false));
				}
			}
			catch(Exception Ex)
			{
				return(new Tuple<bool, string>(false, "Errore critico: " + Ex.Message));
			}
			finally
			{
				ReleaseConverter(Converter);
				if(SemaphoreAcquired)
				{
					ConversionSemaphore.Release();
				}
			}
		}

		/// <summary>
		/// Metodo principale per creare il PDF (versione sincrona).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se il PDF è stato creato con successo, false altrimenti.</returns>
		public static bool CreatePdf(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, string PdfFile, out string MsgErr)
		{
			return CreatePdf(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, null, PdfFile, out MsgErr);
		}

		/// <summary>
		/// Metodo principale per creare il PDF con opzioni di navigazione personalizzate (versione sincrona).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se il PDF è stato creato con successo, false altrimenti.</returns>
		public static bool CreatePdf(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, NavigationOptions NavOptions, string PdfFile, out string MsgErr)
		{
			MsgErr = "";

			try
			{
				Task<Tuple<bool, string>> AsyncTask = Task.Run(() => CreatePdfAsync(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, NavOptions, PdfFile));
				Tuple<bool, string> Result = AsyncTask.GetAwaiter().GetResult();
				MsgErr = Result.Item2;
				return(Result.Item1);
			}
			catch(AggregateException Ex)
			{
				MsgErr = Ex.InnerException?.Message ?? Ex.Message;
				return(false);
			}
			catch(Exception Ex)
			{
				MsgErr = Ex.Message;
				return(false);
			}
		}

		/// <summary>
		/// Metodo principale per creare il PDF in un MemoryStream.
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public static async Task<Tuple<bool, string>> CreatePdfStreamAsync(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, MemoryStream MS)
		{
			return await CreatePdfStreamAsync(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, null, MS).ConfigureAwait(false);
		}

		/// <summary>
		/// Metodo principale per creare il PDF in un MemoryStream con opzioni di navigazione personalizzate.
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// L'accesso al convertitore è serializzato tramite semaforo per evitare race condition.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public static async Task<Tuple<bool, string>> CreatePdfStreamAsync(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, NavigationOptions NavOptions, MemoryStream MS)
		{
			if(string.IsNullOrEmpty(TxtHtml) && string.IsNullOrEmpty(TxtUrl))
			{
				return(new Tuple<bool, string>(false, "È necessario specificare il contenuto HTML o l'URL da convertire."));
			}

			if(MS == null)
			{
				return(new Tuple<bool, string>(false, "È necessario specificare il MemoryStream di destinazione."));
			}

			bool SemaphoreAcquired = false;
			HtmlToPdfConverter Converter = null;
			try
			{
				await ConversionSemaphore.WaitAsync().ConfigureAwait(false);
				SemaphoreAcquired = true;

				Tuple<HtmlToPdfConverter, string> ConverterResult = await GetOrCreateConverterAsync().ConfigureAwait(false);
				if(ConverterResult.Item1 == null)
				{
					return(new Tuple<bool, string>(false, ConverterResult.Item2));
				}

				Converter = ConverterResult.Item1;

				Tuple<Stream, string> PdfStreamResult = await ConvertAsync(Converter, TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, NavOptions).ConfigureAwait(false);

				if(PdfStreamResult.Item1 == null)
				{
					return(new Tuple<bool, string>(false, PdfStreamResult.Item2));
				}

				// Come per PdfData.MS nel batch: lo stream contiene solo il nuovo PDF.
				MS.SetLength(0);
				using(Stream SourceStream = PdfStreamResult.Item1)
				{
					await SourceStream.CopyToAsync(MS).ConfigureAwait(false);
				}

				MS.Position = 0;
				return(new Tuple<bool, string>(true, ""));
			}
			catch(Exception Ex)
			{
				return(new Tuple<bool, string>(false, "Errore critico: " + Ex.Message));
			}
			finally
			{
				ReleaseConverter(Converter);
				if(SemaphoreAcquired)
				{
					ConversionSemaphore.Release();
				}
			}
		}

		/// <summary>
		/// Metodo principale per creare il PDF in un MemoryStream (versione sincrona).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se il PDF è stato creato con successo, false altrimenti.</returns>
		public static bool CreatePdfStream(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, MemoryStream MS, out string MsgErr)
		{
			return CreatePdfStream(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, null, MS, out MsgErr);
		}

		/// <summary>
		/// Metodo principale per creare il PDF in un MemoryStream con opzioni di navigazione personalizzate (versione sincrona).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// </summary>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se il PDF è stato creato con successo, false altrimenti.</returns>
		public static bool CreatePdfStream(string TxtHtml, string TxtUrl, string BaseUrl, bool ChkLandscape, MarginOptions Margini, NavigationOptions NavOptions, MemoryStream MS, out string MsgErr)
		{
			MsgErr = "";

			try
			{
				Task<Tuple<bool, string>> AsyncTask = Task.Run(() => CreatePdfStreamAsync(TxtHtml, TxtUrl, BaseUrl, ChkLandscape, Margini, NavOptions, MS));
				Tuple<bool, string> Result = AsyncTask.GetAwaiter().GetResult();
				MsgErr = Result.Item2;
				return(Result.Item1);
			}
			catch(AggregateException Ex)
			{
				MsgErr = Ex.InnerException?.Message ?? Ex.Message;
				return(false);
			}
			catch(Exception Ex)
			{
				MsgErr = Ex.Message;
				return(false);
			}
		}

		/// <summary>
		/// Conversione comune a CreatePdf, CreatePdfStream e CreatePdfBatch:
		/// A4, sfondi stampati, margini indicati (10mm se null), attesa Networkidle0 se NavOptions è null.
		/// Se TxtHtml è valorizzato ha la precedenza su TxtUrl.
		/// </summary>
		/// <returns>Tupla con (stream del PDF posizionato all'inizio, messaggio errore). Se errore, stream è null.</returns>
		private static async Task<Tuple<Stream, string>> ConvertAsync(HtmlToPdfConverter Converter, string TxtHtml, string TxtUrl, string BaseUrl, bool Landscape, MarginOptions Margini, NavigationOptions NavOptions)
		{
			PdfOptions PdfOpts = new PdfOptions
			{
				Format = PaperFormat.A4,
				Landscape = Landscape,
				PrintBackground = true
			};
			if(Margini != null)
			{
				PdfOpts.Margins = Margini;
			}

			if(NavOptions == null)
			{
				NavOptions = new NavigationOptions
				{
					WaitUntil = new[] { WaitUntilNavigation.Networkidle0 }
				};
			}

			string ProcessedHtml = AddBaseUrl(TxtHtml, BaseUrl);
			if(!string.IsNullOrEmpty(ProcessedHtml))
			{
				return(await Converter.ConvertHtmlToPdfStreamAsync(ProcessedHtml, PdfOpts, NavOptions).ConfigureAwait(false));
			}
			return(await Converter.ConvertUrlToPdfStreamAsync(TxtUrl, PdfOpts, NavOptions).ConfigureAwait(false));
		}

		private static string AddBaseUrl(string TxtHtml, string BaseUrl)
		{
			if(string.IsNullOrEmpty(TxtHtml))
			{
				return("");
			}
			if(string.IsNullOrEmpty(BaseUrl))
			{
				return(TxtHtml);
			}

			BaseUrl = NormalizeBaseUrl(BaseUrl);

#if NETFRAMEWORK
			string EscapedBaseUrl = System.Web.HttpUtility.HtmlAttributeEncode(BaseUrl);
#else
			string EscapedBaseUrl = EncodingHelper.HtmlAttributeEncode(BaseUrl);
#endif
			string BaseTag = "<base href=\"" + EscapedBaseUrl + "\">";

			System.Text.RegularExpressions.Match HeadTag = FindMarkupTag(HeadRegex, TxtHtml);
			if(HeadTag != null)
			{
				int InsertAt = HeadTag.Index + HeadTag.Length;
				return(TxtHtml.Substring(0, InsertAt) + BaseTag + TxtHtml.Substring(InsertAt));
			}

			System.Text.RegularExpressions.Match HtmlTag = FindMarkupTag(HtmlRegex, TxtHtml);
			if(HtmlTag != null)
			{
				int InsertAt = HtmlTag.Index + HtmlTag.Length;
				return(TxtHtml.Substring(0, InsertAt) + "<head>" + BaseTag + "</head>" + TxtHtml.Substring(InsertAt));
			}

			return("<!DOCTYPE html><html><head>" + BaseTag + "</head><body>" + TxtHtml + "</body></html>");
		}

		/// <summary>
		/// Parti del documento il cui contenuto non è markup: commenti e contenuto di script, style,
		/// title e textarea. Un "&lt;head&gt;" al loro interno (es. in una stringa JavaScript) non è un tag.
		/// </summary>
		private static readonly System.Text.RegularExpressions.Regex NonMarkupRegex =
			new System.Text.RegularExpressions.Regex(@"<!--.*?(?:-->|$)|<(script|style|title|textarea)\b[^>]*>.*?(?:</\1\s*>|$)",
				System.Text.RegularExpressions.RegexOptions.IgnoreCase |
				System.Text.RegularExpressions.RegexOptions.Singleline |
				System.Text.RegularExpressions.RegexOptions.Compiled);

		/// <summary>
		/// Primo tag che corrisponde a TagRegex al di fuori di commenti e di script/style/title/textarea.
		/// </summary>
		/// <returns>Il tag trovato, oppure null.</returns>
		private static System.Text.RegularExpressions.Match FindMarkupTag(System.Text.RegularExpressions.Regex TagRegex, string Html)
		{
			System.Text.RegularExpressions.MatchCollection Excluded = NonMarkupRegex.Matches(Html);
			foreach(System.Text.RegularExpressions.Match Candidate in TagRegex.Matches(Html))
			{
				bool IsInside = false;
				foreach(System.Text.RegularExpressions.Match Range in Excluded)
				{
					// Il tag di apertura di script/style/... è markup: conta solo il contenuto successivo.
					if(Candidate.Index > Range.Index && Candidate.Index < Range.Index + Range.Length)
					{
						IsInside = true;
						break;
					}
				}
				if(!IsInside)
				{
					return(Candidate);
				}
			}
			return(null);
		}

		/// <summary>
		/// Converte un percorso locale (es. "C:\Report" o "\\server\share") in URL file:///
		/// e aggiunge la barra finale se indica una cartella esistente: senza barra i percorsi
		/// relativi verrebbero risolti rispetto alla cartella superiore.
		/// Gli URL http/https vengono lasciati invariati.
		/// </summary>
		private static string NormalizeBaseUrl(string BaseUrl)
		{
			Uri BaseUri;
			if(!Uri.TryCreate(BaseUrl, UriKind.Absolute, out BaseUri) || !BaseUri.IsFile)
			{
				return(BaseUrl);
			}

			string Result = BaseUri.AbsoluteUri;
			try
			{
				if(!Result.EndsWith("/") && Directory.Exists(BaseUri.LocalPath))
				{
					Result += "/";
				}
			}
			catch
			{
			}
			return(Result);
		}

		/// <summary>
		/// Cerca il percorso dell'eseguibile di Chrome nel sistema.
		/// </summary>
		/// <param name="PathChromeHeadlessShell">Eventuale directory contenente chrome-headless-shell.exe</param>
		/// <returns>Il percorso completo di chrome.exe o di chrome-headless-shell.exe oppure stringa vuota se non trovato.</returns>
		public static string FindChromePath(string PathChromeHeadlessShell)
		{
			if(!string.IsNullOrWhiteSpace(PathChromeHeadlessShell))
			{
				string FullPath = System.IO.Path.Combine(PathChromeHeadlessShell, "chrome-headless-shell.exe");
				if(File.Exists(FullPath))
				{
					return(FullPath);
				}
			}

			try
			{
				string ChiaveRegistry = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
				using(RegistryKey Key = Registry.LocalMachine.OpenSubKey(ChiaveRegistry))
				{
					if(Key != null)
					{
						string RegistryPath = Key.GetValue(null) as string;
						if(File.Exists(RegistryPath))
						{
							return(RegistryPath);
						}
					}
				}
			}
			catch
			{
			}

			string[] PercorsiStandard = new string[]
			{
				@"C:\Program Files\Google\Chrome\Application\chrome.exe",
				@"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
				System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
			};

			foreach(string Percorso in PercorsiStandard)
			{
				if(File.Exists(Percorso))
				{
					return(Percorso);
				}
			}

			return("");
		}

		/// <summary>
		/// Cerca e imposta il percorso di Chrome.
		/// </summary>
		/// <param name="PathChromeHeadlessShell">Eventuale directory contenente chrome-headless-shell.exe</param>
		/// <param name="NoChange">Se true e il percorso è già impostato, non lo modifica.</param>
		/// <returns>Il percorso trovato o stringa vuota se non trovato.</returns>
		public static string FindAndSetChromePath(string PathChromeHeadlessShell, bool NoChange)
		{
			if(!string.IsNullOrEmpty(LocalChromePath) && NoChange)
			{
				return(LocalChromePath);
			}
			string ChromePath = FindChromePath(PathChromeHeadlessShell);
			if(ChromePath != "")
			{
				LocalChromePath = ChromePath;
			}
			return(ChromePath);
		}

		/// <summary>
		/// Genera una lista di PDF utilizzando un'unica istanza di Chrome (più efficiente per batch).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// Ogni elemento della lista viene aggiornato con MS (stream del PDF) e MsgErr.
		/// L'accesso al convertitore è serializzato tramite semaforo per evitare race condition.
		/// </summary>
		/// <param name="PdfList">Lista di PdfData da processare.</param>
		/// <returns>Tupla con (successo globale, messaggio errore). Successo è true solo se tutti i PDF sono stati generati.</returns>
		public static async Task<Tuple<bool, string>> CreatePdfBatchAsync(List<PdfData> PdfList)
		{
			if(PdfList == null || PdfList.Count == 0)
			{
				return(new Tuple<bool, string>(false, "La lista dei PDF è vuota."));
			}

			bool SemaphoreAcquired = false;
			HtmlToPdfConverter Converter = null;
			try
			{
				await ConversionSemaphore.WaitAsync().ConfigureAwait(false);
				SemaphoreAcquired = true;

				Tuple<HtmlToPdfConverter, string> ConverterResult = await GetOrCreateConverterAsync().ConfigureAwait(false);
				if(ConverterResult.Item1 == null)
				{
					string InitError = ConverterResult.Item2;
					foreach(PdfData Item in PdfList)
					{
						if(Item != null)
						{
							Item.MsgErr = InitError;
							Item.Success = false;
						}
					}
					return(new Tuple<bool, string>(false, InitError));
				}

				Converter = ConverterResult.Item1;

				bool AllSuccess = true;
				string FirstError = "";

				for(int Index = 0; Index < PdfList.Count; Index++)
				{
					PdfData Item = PdfList[Index];
					if(Item == null)
					{
						AllSuccess = false;
						if(string.IsNullOrEmpty(FirstError))
						{
							FirstError = "Errore PDF #" + (Index + 1) + ": elemento nullo.";
						}
						continue;
					}
					Item.MsgErr = "";
					Item.Success = false;

					try
					{
						if(string.IsNullOrEmpty(Item.TxtHtml) && string.IsNullOrEmpty(Item.TxtUrl))
						{
							Item.MsgErr = "È necessario specificare il contenuto HTML o l'URL da convertire.";
							Item.Success = false;
							AllSuccess = false;
							if(string.IsNullOrEmpty(FirstError))
							{
								FirstError = "Errore PDF #" + (Index + 1) + ": " + Item.MsgErr;
							}
							continue;
						}

						if(Item.MS == null)
						{
							Item.MS = new MemoryStream();
						}
						else
						{
							Item.MS.SetLength(0);
							Item.MS.Position = 0;
						}

						Tuple<Stream, string> PdfStreamResult = await ConvertAsync(Converter, Item.TxtHtml, Item.TxtUrl, Item.BaseUrl, Item.Landscape, Item.Margins, Item.NavOptions).ConfigureAwait(false);

						if(PdfStreamResult.Item1 == null)
						{
							Item.MsgErr = PdfStreamResult.Item2;
							Item.Success = false;
							AllSuccess = false;
							if(string.IsNullOrEmpty(FirstError))
							{
								FirstError = "Errore PDF #" + (Index + 1) + ": " + Item.MsgErr;
							}

							// Si interrompe solo se Chrome è davvero inutilizzabile: il testo del messaggio
							// può contenere l'URL della pagina e non è affidabile.
							if(!Converter.IsHealthy)
							{
								AbortRemainingItems(PdfList, Index + 1);
								break;
							}
						}
						else
						{
							using(Stream SourceStream = PdfStreamResult.Item1)
							{
								await SourceStream.CopyToAsync(Item.MS).ConfigureAwait(false);
							}
							Item.MS.Position = 0;
							Item.Success = true;
						}
					}
					catch(Exception Ex)
					{
						Item.MsgErr = "Errore critico: " + Ex.Message;
						Item.Success = false;
						AllSuccess = false;
						if(string.IsNullOrEmpty(FirstError))
						{
							FirstError = "Errore PDF #" + (Index + 1) + ": " + Item.MsgErr;
						}

						if(!Converter.IsHealthy)
						{
							AbortRemainingItems(PdfList, Index + 1);
							break;
						}
					}
				}

				return(new Tuple<bool, string>(AllSuccess, FirstError));
			}
			catch(Exception Ex)
			{
				string CriticalError = "Errore critico: " + Ex.Message;
				foreach(PdfData Item in PdfList)
				{
					if(Item != null && !Item.Success)
					{
						Item.MsgErr = CriticalError;
					}
				}
				return(new Tuple<bool, string>(false, CriticalError));
			}
			finally
			{
				ReleaseConverter(Converter);
				if(SemaphoreAcquired)
				{
					ConversionSemaphore.Release();
				}
			}
		}

		/// <summary>
		/// Marca come falliti gli elementi del batch non ancora elaborati.
		/// </summary>
		private static void AbortRemainingItems(List<PdfData> PdfList, int StartIndex)
		{
			string AbortMessage = "Interruzione batch: Chrome non risponde.";
			for(int SubIndex = StartIndex; SubIndex < PdfList.Count; SubIndex++)
			{
				if(PdfList[SubIndex] != null)
				{
					PdfList[SubIndex].Success = false;
					PdfList[SubIndex].MsgErr = AbortMessage;
				}
			}
		}

		/// <summary>
		/// Genera una lista di PDF utilizzando un'unica istanza di Chrome (versione sincrona).
		/// Chrome viene riutilizzato tra le chiamate e chiuso dopo il timeout di inattività.
		/// Ogni elemento della lista viene aggiornato con MS (stream del PDF) e MsgErr.
		/// </summary>
		/// <param name="PdfList">Lista di PdfData da processare.</param>
		/// <param name="MsgErr">Messaggio di errore globale in caso di fallimento.</param>
		/// <returns>True se tutti i PDF sono stati generati con successo, false altrimenti.</returns>
		public static bool CreatePdfBatch(List<PdfData> PdfList, out string MsgErr)
		{
			MsgErr = "";

			try
			{
				Task<Tuple<bool, string>> AsyncTask = Task.Run(() => CreatePdfBatchAsync(PdfList));
				Tuple<bool, string> Result = AsyncTask.GetAwaiter().GetResult();
				MsgErr = Result.Item2;
				return(Result.Item1);
			}
			catch(AggregateException Ex)
			{
				MsgErr = Ex.InnerException?.Message ?? Ex.Message;
				return(false);
			}
			catch(Exception Ex)
			{
				MsgErr = Ex.Message;
				return(false);
			}
		}
	}

	#endregion

	#region Classe PdfData

	/// <summary>
	/// Dati per la generazione di un PDF.
	/// </summary>
	public class PdfData
	{
		public string TxtHtml = "";
		public string TxtUrl = "";
		public string BaseUrl = "";
		public bool Landscape = false;
		public MarginOptions Margins = null;
		public NavigationOptions NavOptions = null;
		public MemoryStream MS = null;
		public string MsgErr = "";
		public bool Success = false;

		/// <summary>
		/// Crea una nuova istanza di PdfData con valori predefiniti.
		/// </summary>
		public PdfData()
		{
		}
	}

	#endregion

#if NETFRAMEWORK
	#region Classe AspNetShutdownHandler

	/// <summary>
	/// Handler per la chiusura automatica in ASP.NET/IIS.
	/// Implementa IRegisteredObject per ricevere notifiche di shutdown.
	/// </summary>
	internal class AspNetShutdownHandler: System.Web.Hosting.IRegisteredObject
	{
		public AspNetShutdownHandler()
		{
		}

		/// <summary>
		/// Chiamato da IIS quando l'applicazione sta per terminare.
		/// </summary>
		/// <param name="immediate">True se lo shutdown è immediato.</param>
		public void Stop(bool immediate)
		{
			HtmlToPdf.Shutdown();

			try
			{
				System.Web.Hosting.HostingEnvironment.UnregisterObject(this);
			}
			catch
			{
			}
		}
	}

	#endregion
#endif
}
