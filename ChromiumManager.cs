using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace HtmlToPdf
{
	/// <summary>
	/// Gestisce il processo Chromium.
	/// </summary>
	internal class ChromiumManager: IDisposable
	{
		private Process ChromiumProcess;
		private string WebSocketEndpoint;
		private bool IsDisposed;
		private readonly object LockObject = new object();
		private int ChromiumProcessId;
		private string TempUserDataDir;
		private ProcessJob Job;

		/// <summary>
		/// Se true Chrome viene avviato con --allow-file-access-from-files (gli script delle pagine
		/// file:// possono leggere altri file locali). Va impostato prima di StartAsync.
		/// </summary>
		public bool AllowFileAccessFromFiles = true;

		/// <summary>
		/// Profili temporanei in uso da istanze di Chrome avviate da questo processo.
		/// CleanUpOrphanedTempDirs non deve eliminarli.
		/// </summary>
		private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> ActiveProfiles =
			new System.Collections.Concurrent.ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

		/// <summary>
		/// Indica se la cartella è il profilo di un Chrome avviato da questo processo e non ancora chiuso.
		/// </summary>
		internal static bool IsActiveProfile(string DirPath)
		{
			return(ActiveProfiles.ContainsKey(Path.GetFullPath(DirPath).TrimEnd(Path.DirectorySeparatorChar)));
		}

		/// <summary>
		/// Percorso dell'eseguibile Chromium.
		/// </summary>
		public string ChromiumPath
		{
			get; private set;
		}

		/// <summary>
		/// Indica se il processo è in esecuzione.
		/// </summary>
		public bool IsRunning
		{
			get
			{
				lock(LockObject)
				{
					if(ChromiumProcess == null)
					{
						return(false);
					}
					try
					{
						return(!ChromiumProcess.HasExited);
					}
					catch
					{
						return(false);
					}
				}
			}
		}

		/// <summary>
		/// Endpoint WebSocket per la connessione CDP.
		/// </summary>
		public string Endpoint
		{
			get
			{
				return(WebSocketEndpoint);
			}
		}

		/// <summary>
		/// Crea un nuovo gestore Chromium.
		/// </summary>
		public ChromiumManager()
		{
			IsDisposed = false;
		}

		/// <summary>
		/// Inizializza il gestore con il percorso di Chromium.
		/// </summary>
		/// <param name="ExecutablePath">Percorso dell'eseguibile Chromium.</param>
		/// <param name="MsgErr">Messaggio di errore in caso di fallimento.</param>
		/// <returns>True se inizializzato correttamente, false altrimenti.</returns>
		public bool Initialize(string ExecutablePath, out string MsgErr)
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

			ChromiumPath = ExecutablePath;
			return(true);
		}

		/// <summary>
		/// Avvia il processo Chromium in modalità headless.
		/// </summary>
		/// <param name="TimeoutMs">Timeout in millisecondi per l'avvio.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> StartAsync(int TimeoutMs = 30000)
		{
			if(IsRunning)
			{
				return(new Tuple<bool, string>(true, ""));
			}

			// Già chiuso: non si crea nulla (profilo, processo) che nessuno ripulirebbe più.
			if(IsDisposed)
			{
				return(new Tuple<bool, string>(false, "Avvio di Chromium annullato (Dispose)."));
			}

			string ProfileError;
			if(!CreateTempUserDataDir(out ProfileError))
			{
				return(new Tuple<bool, string>(false, ProfileError));
			}

			string[] Arguments = GetDefaultArguments();
			string ArgumentString = string.Join(" ", Arguments);

			ProcessStartInfo StartInfo = new ProcessStartInfo
			{
				FileName = ChromiumPath,
				Arguments = ArgumentString,
				UseShellExecute = false,
				RedirectStandardError = true,
				RedirectStandardOutput = true,
				CreateNoWindow = true
			};

			ChromiumProcess = new Process
			{
				StartInfo = StartInfo,
				EnableRaisingEvents = true
			};

			TaskCompletionSource<Tuple<bool, string>> EndpointTcs = new TaskCompletionSource<Tuple<bool, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
			Regex EndpointRegex = new Regex(@"DevTools listening on (ws://[^\s]+)", RegexOptions.Compiled);

			ChromiumProcess.ErrorDataReceived += (Sender, Args) =>
			{
				if(!string.IsNullOrEmpty(Args.Data))
				{
					Match RegexMatch = EndpointRegex.Match(Args.Data);
					if(RegexMatch.Success)
					{
						WebSocketEndpoint = RegexMatch.Groups[1].Value;
						EndpointTcs.TrySetResult(new Tuple<bool, string>(true, ""));
					}
				}
			};

			ChromiumProcess.Exited += (Sender, Args) =>
			{
				EndpointTcs.TrySetResult(new Tuple<bool, string>(false, "Il processo Chromium è terminato inaspettatamente."));
			};

			try
			{
				// Anche stdout è rediretto: va letto, altrimenti a buffer pieno Chrome si blocca in scrittura.
				ChromiumProcess.OutputDataReceived += (Sender, Args) =>
				{
				};

				// Avvio e controllo di Dispose sotto lo stesso lock di Stop()/Dispose(): un Dispose concorrente
				// o avviene prima (e l'avvio viene annullato) o vede il processo e lo ferma.
				lock(LockObject)
				{
					if(IsDisposed)
					{
						// Dispose è avvenuto dopo la creazione del profilo: Dispose può averlo già eliminato
						// oppure no (se lo ha preceduto), quindi va ripulito qui. Il processo non è mai partito.
						try
						{
							ChromiumProcess.Dispose();
						}
						catch
						{
						}
						ChromiumProcess = null;
						DeleteTempUserDataDir();
						return(new Tuple<bool, string>(false, "Avvio di Chromium annullato (Dispose)."));
					}
					ChromiumProcess.Start();
					ChromiumProcessId = ChromiumProcess.Id;
					// Subito dopo l'avvio, prima che Chrome crei i processi figli: così anche i figli
					// entrano nel job e muoiono insieme al processo host.
					Job = ProcessJob.TryCreateFor(ChromiumProcess);
				}
				ChromiumProcess.BeginErrorReadLine();
				ChromiumProcess.BeginOutputReadLine();

				Task TimeoutTask = Task.Delay(TimeoutMs);
				Task CompletedTask = await Task.WhenAny(EndpointTcs.Task, TimeoutTask).ConfigureAwait(false);

				if(CompletedTask == TimeoutTask)
				{
					Stop();
					string TimeoutError = string.Format("Timeout durante l'avvio di Chromium ({0}ms).", TimeoutMs);
					return(new Tuple<bool, string>(false, TimeoutError));
				}

				Tuple<bool, string> Result = await EndpointTcs.Task.ConfigureAwait(false);
				if(!Result.Item1)
				{
					Stop();
				}
				return(Result);
			}
			catch(Exception Ex)
			{
				Stop();
				string StartError = "Errore durante l'avvio di Chromium: " + Ex.Message;
				return(new Tuple<bool, string>(false, StartError));
			}
		}

		/// <summary>
		/// Ferma il processo Chromium e tutti i suoi processi figli.
		/// Prima chiude il Job Object (Windows termina tutti i processi del job),
		/// poi usa taskkill come ripiego, per una terminazione più affidabile in ambiente IIS.
		/// Gestisce anche processi zombie che non rispondono a Kill().
		/// L'albero viene terminato PRIMA di chiudere l'handle del processo principale:
		/// finché l'handle è aperto Windows non riassegna il PID, quindi taskkill /T
		/// non può colpire un processo estraneo che abbia ereditato lo stesso PID.
		/// </summary>
		public void Stop()
		{
			lock(LockObject)
			{
				if(Job != null)
				{
					try
					{
						Job.Dispose();
					}
					catch
					{
					}
					Job = null;
				}

				if(ChromiumProcess != null)
				{
					try
					{
						if(!ChromiumProcess.HasExited)
						{
							ChromiumProcess.WaitForExit(2000);
						}
						if(!ChromiumProcess.HasExited)
						{
							KillProcessTreeWithTaskkill(ChromiumProcessId);
						}
						if(!ChromiumProcess.HasExited)
						{
							ChromiumProcess.Kill();
						}
						ChromiumProcess.WaitForExit(2000);
					}
					catch
					{
					}
					finally
					{
						try
						{
							ChromiumProcess.Dispose();
						}
						catch
						{
						}
						ChromiumProcess = null;
					}
				}

				WebSocketEndpoint = null;
				ChromiumProcessId = 0;
			}
		}

		/// <summary>
		/// Termina un processo e tutti i suoi processi figli usando taskkill.
		/// Più affidabile di WMI in ambiente IIS e non richiede permessi speciali.
		/// </summary>
		/// <param name="ProcessId">ID del processo da terminare.</param>
		private void KillProcessTreeWithTaskkill(int ProcessId)
		{
			if(ProcessId <= 0)
			{
				return;
			}

			try
			{
				ProcessStartInfo TaskkillInfo = new ProcessStartInfo
				{
					FileName = "taskkill",
					Arguments = "/F /PID " + ProcessId.ToString() + " /T",
					CreateNoWindow = true,
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true
				};

				using(Process TaskkillProcess = Process.Start(TaskkillInfo))
				{
					if(TaskkillProcess != null)
					{
						TaskkillProcess.WaitForExit(3000);
					}
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Ottiene gli argomenti predefiniti per Chromium.
		/// </summary>
		/// <returns>Array di argomenti.</returns>
		private string[] GetDefaultArguments()
		{
			List<string> Arguments = new List<string>
			{
				"--headless=new",
				// Non usare --disable-software-rasterizer: insieme a --disable-gpu il processo GPU
				// fallisce a ogni avvio e Chrome scrive errori in debug.log nella cartella
				// dell'eseguibile (es. C:\Program Files\ChromeHeadlessShell\debug.log).
				"--disable-gpu",
				"--mute-audio",
				"--disable-extensions",
				"--disable-background-networking",
				"--disable-background-timer-throttling",
				"--disable-backgrounding-occluded-windows",
				"--disable-breakpad",
				"--disable-client-side-phishing-detection",
				"--disable-component-extensions-with-background-pages",
				"--disable-component-update",
				"--disable-default-apps",
				"--disable-dev-shm-usage",
				"--disable-hang-monitor",
				"--disable-infobars",
				"--disable-ipc-flooding-protection",
				"--disable-popup-blocking",
				"--disable-prompt-on-repost",
				"--disable-renderer-backgrounding",
				"--disable-sync",
				"--disable-translate",
				"--disable-features=TranslateUI,BlinkGenPropertyTrees,IsolateOrigins,site-per-process",
				"--enable-features=NetworkService,NetworkServiceInProcess",
				"--export-tagged-pdf",
				"--force-color-profile=srgb",
				"--metrics-recording-only",
				"--no-first-run",
				"--no-sandbox",
				"--password-store=basic",
				"--use-mock-keychain",
				"--remote-debugging-port=0",
				"--disable-crash-reporter",
				"--disable-in-process-stack-traces",
				"--disable-logging",
				"--log-level=3", // solo errori fatali nel log di Chrome
				"--disable-notifications",
				"--disable-vulkan",
				"--no-zygote",
				"--no-default-browser-check"
			};

			if(AllowFileAccessFromFiles)
			{
				Arguments.Add("--allow-file-access-from-files");
			}

			Arguments.Add("--user-data-dir=\"" + TempUserDataDir + "\"");
			Arguments.Add("about:blank");
			return(Arguments.ToArray());
		}

		/// <summary>
		/// Crea la cartella temporanea del profilo di Chrome. Senza un profilo dedicato Chrome userebbe
		/// quello predefinito dell'utente (lock, interferenze, scritture non consentite sotto IIS):
		/// se la creazione fallisce l'avvio deve fallire.
		/// </summary>
		private bool CreateTempUserDataDir(out string MsgErr)
		{
			MsgErr = "";
			string DirPath = Path.Combine(Path.GetTempPath(), "HtmlToPdf_" + Guid.NewGuid().ToString("N"));
			try
			{
				Directory.CreateDirectory(DirPath);
				TempUserDataDir = DirPath;
				ActiveProfiles[Path.GetFullPath(TempUserDataDir).TrimEnd(Path.DirectorySeparatorChar)] = true;
				return(true);
			}
			catch(Exception Ex)
			{
				TempUserDataDir = null;
				MsgErr = "Impossibile creare la cartella temporanea del profilo di Chrome '" + DirPath + "': " + Ex.Message;
				return(false);
			}
		}

		/// <summary>
		/// Elimina la directory temporanea dei dati utente.
		/// </summary>
		private void DeleteTempUserDataDir()
		{
			if(string.IsNullOrEmpty(TempUserDataDir))
			{
				return;
			}

			string DirToDelete = TempUserDataDir;
			TempUserDataDir = null;

			// Chrome è già stato fermato: da qui in poi il profilo è eliminabile anche da CleanUpOrphanedTempDirs.
			bool Removed;
			ActiveProfiles.TryRemove(Path.GetFullPath(DirToDelete).TrimEnd(Path.DirectorySeparatorChar), out Removed);

			Task.Run(() =>
			{
				int RetryCount = 0;
				int MaxRetries = 5;
				int DelayMs = 200;

				while(RetryCount < MaxRetries)
				{
					try
					{
						if(Directory.Exists(DirToDelete))
						{
							Directory.Delete(DirToDelete, true);
						}
						return;
					}
					catch
					{
						RetryCount++;
						if(RetryCount < MaxRetries)
						{
							System.Threading.Thread.Sleep(DelayMs);
							DelayMs = Math.Min(DelayMs * 2, 2000);
						}
					}
				}
			});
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
		protected virtual void Dispose(bool Disposing)
		{
			lock(LockObject)
			{
				if(IsDisposed)
				{
					return;
				}
				// Impostato prima di Stop e sotto il lock usato da StartAsync per avviare il processo.
				IsDisposed = true;
			}

			if(Disposing)
			{
				Stop();
				DeleteTempUserDataDir();
			}
		}

		/// <summary>
		/// Distruttore.
		/// </summary>
		~ChromiumManager()
		{
			Dispose(false);
		}
	}
}
