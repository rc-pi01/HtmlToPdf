using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HtmlToPdf
{
	/// <summary>
	/// Gestisce la connessione WebSocket al Chrome DevTools Protocol.
	/// Usa Newtonsoft.Json per performance ottimali con PDF grandi (Base64).
	/// </summary>
	internal class CdpConnection: IDisposable
	{
		private ClientWebSocket WebSocket;
		private CancellationTokenSource CancellationSource;
		private readonly ConcurrentDictionary<int, TaskCompletionSource<Tuple<bool, object, string>>> Callbacks;
		private readonly JsonSerializerSettings JsonSettings;
		private int MessageId;
		private bool IsDisposed;
		private volatile bool IsReceiveLoopEnded;
		private Task ReceiveTask;
		private readonly object LockObject = new object();
		private readonly SemaphoreSlim SendSemaphore = new SemaphoreSlim(1, 1);

		/// <summary>
		/// Timeout predefinito per i comandi in millisecondi.
		/// </summary>
		public int CommandTimeout
		{
			get; set;
		}

		/// <summary>
		/// Indica se la connessione è aperta.
		/// </summary>
		public bool IsConnected
		{
			get
			{
				lock(LockObject)
				{
					return(!IsReceiveLoopEnded && WebSocket != null && WebSocket.State == WebSocketState.Open);
				}
			}
		}

		/// <summary>
		/// Evento sollevato quando viene ricevuto un messaggio.
		/// </summary>
		public event EventHandler<CdpMessageEventArgs> MessageReceived;

		/// <summary>
		/// Crea una nuova connessione CDP.
		/// </summary>
		public CdpConnection()
		{
			Callbacks = new ConcurrentDictionary<int, TaskCompletionSource<Tuple<bool, object, string>>>();
			JsonSettings = new JsonSerializerSettings
			{
				NullValueHandling = NullValueHandling.Ignore,
				MaxDepth = 128
			};
			MessageId = 0;
			CommandTimeout = 180000;
			IsDisposed = false;
		}

		/// <summary>
		/// Connette al WebSocket CDP.
		/// </summary>
		/// <param name="Endpoint">URL del WebSocket.</param>
		/// <param name="TimeoutMs">Timeout in millisecondi.</param>
		/// <returns>Tupla con (successo, messaggio errore).</returns>
		public async Task<Tuple<bool, string>> ConnectAsync(string Endpoint, int TimeoutMs = 30000)
		{
			string MsgErr = "";

			if(IsConnected)
			{
				return(new Tuple<bool, string>(true, ""));
			}

			WebSocket = new ClientWebSocket();
			WebSocket.Options.KeepAliveInterval = TimeSpan.Zero;
			CancellationSource = new CancellationTokenSource();

			try
			{
				using(CancellationTokenSource TimeoutCts = new CancellationTokenSource(TimeoutMs))
				using(CancellationTokenSource LinkedCts = CancellationTokenSource.CreateLinkedTokenSource(
					CancellationSource.Token, TimeoutCts.Token))
				{
					await WebSocket.ConnectAsync(new Uri(Endpoint), LinkedCts.Token).ConfigureAwait(false);
				}

				ReceiveTask = Task.Factory.StartNew(
					() => ReceiveLoopAsync(),
					CancellationToken.None,
					TaskCreationOptions.LongRunning,
					TaskScheduler.Default
				).Unwrap();
				return(new Tuple<bool, string>(true, ""));
			}
			catch(OperationCanceledException)
			{
				MsgErr = string.Format("Timeout durante la connessione WebSocket ({0}ms).", TimeoutMs);
				return(new Tuple<bool, string>(false, MsgErr));
			}
			catch(Exception Ex)
			{
				MsgErr = "Errore durante la connessione WebSocket: " + Ex.Message;
				return(new Tuple<bool, string>(false, MsgErr));
			}
		}

		/// <summary>
		/// Invia un comando CDP e attende la risposta.
		/// </summary>
		/// <param name="Method">Nome del metodo CDP.</param>
		/// <param name="Parameters">Parametri del comando.</param>
		/// <returns>Tupla con (successo, risultato, messaggio errore).</returns>
		public async Task<Tuple<bool, object, string>> SendAsync(string Method, object Parameters = null)
		{
			return(await SendAsync(Method, Parameters, null).ConfigureAwait(false));
		}

		/// <summary>
		/// Invia un comando CDP e attende la risposta.
		/// </summary>
		/// <param name="Method">Nome del metodo CDP.</param>
		/// <param name="Parameters">Parametri del comando.</param>
		/// <param name="SessionId">ID della sessione (opzionale).</param>
		/// <returns>Tupla con (successo, risultato, messaggio errore).</returns>
		public async Task<Tuple<bool, object, string>> SendAsync(string Method, object Parameters, string SessionId)
		{
			string MsgErr = "";

			if(!IsConnected)
			{
				MsgErr = "Connessione WebSocket non attiva.";
				return(new Tuple<bool, object, string>(false, null, MsgErr));
			}

			int Id = Interlocked.Increment(ref MessageId);
			TaskCompletionSource<Tuple<bool, object, string>> Tcs = new TaskCompletionSource<Tuple<bool, object, string>>(TaskCreationOptions.RunContinuationsAsynchronously);
			Callbacks[Id] = Tcs;

			// Se il loop di ricezione è terminato tra il controllo IsConnected e la registrazione
			// della callback, nessuno completerebbe più la Tcs: si fallisce subito.
			if(IsReceiveLoopEnded)
			{
				TaskCompletionSource<Tuple<bool, object, string>> RemovedTcs;
				Callbacks.TryRemove(Id, out RemovedTcs);
				return(new Tuple<bool, object, string>(false, null, ConnectionClosedMessage));
			}

			object Message;
			if(string.IsNullOrEmpty(SessionId))
			{
				Message = new
				{
					id = Id,
					method = Method,
					@params = Parameters
				};
			}
			else
			{
				Message = new
				{
					id = Id,
					method = Method,
					@params = Parameters,
					sessionId = SessionId
				};
			}

			string JsonMessage = JsonConvert.SerializeObject(Message, JsonSettings);
			byte[] MessageBytes = Encoding.UTF8.GetBytes(JsonMessage);

			try
			{
				await SendSemaphore.WaitAsync(CancellationSource.Token).ConfigureAwait(false);
				try
				{
					await WebSocket.SendAsync(
						new ArraySegment<byte>(MessageBytes),
						WebSocketMessageType.Text,
						true,
						CancellationSource.Token).ConfigureAwait(false);
				}
				finally
				{
					SendSemaphore.Release();
				}

				using(CancellationTokenSource TimeoutCts = new CancellationTokenSource(CommandTimeout))
				{
					Task TimeoutTask = Task.Delay(-1, TimeoutCts.Token);
					Task CompletedTask = await Task.WhenAny(Tcs.Task, TimeoutTask).ConfigureAwait(false);

					if(CompletedTask == TimeoutTask)
					{
						TaskCompletionSource<Tuple<bool, object, string>> RemovedTcs;
						Callbacks.TryRemove(Id, out RemovedTcs);
						MsgErr = string.Format("Timeout durante l'esecuzione del comando '{0}' ({1}ms).", Method, CommandTimeout);
						return(new Tuple<bool, object, string>(false, null, MsgErr));
					}

					TimeoutCts.Cancel();
				}

				Tuple<bool, object, string> Result = await Tcs.Task.ConfigureAwait(false);
				return(Result);
			}
			catch(Exception Ex)
			{
				TaskCompletionSource<Tuple<bool, object, string>> RemovedTcs;
				Callbacks.TryRemove(Id, out RemovedTcs);
				MsgErr = string.Format("Errore durante l'invio del comando '{0}': {1}", Method, Ex.Message);
				return(new Tuple<bool, object, string>(false, null, MsgErr));
			}
		}

		/// <summary>
		/// Loop di ricezione messaggi WebSocket.
		/// Usa Decoder per gestire correttamente caratteri UTF-8 multi-byte
		/// che potrebbero essere spezzati tra pacchetti di rete.
		/// </summary>
		private async Task ReceiveLoopAsync()
		{
			byte[] Buffer = new byte[262144];
			StringBuilder MessageBuilder = new StringBuilder();
			Decoder Utf8Decoder = Encoding.UTF8.GetDecoder();
			char[] CharBuffer = new char[262144];

			try
			{
				while(!CancellationSource.IsCancellationRequested)
				{
					ClientWebSocket CurrentSocket = WebSocket;

					if(CurrentSocket == null || CurrentSocket.State != WebSocketState.Open)
					{
						break;
					}

					WebSocketReceiveResult Result = await CurrentSocket.ReceiveAsync(
						new ArraySegment<byte>(Buffer),
						CancellationSource.Token).ConfigureAwait(false);

					if(Result.MessageType == WebSocketMessageType.Close)
					{
						break;
					}

					if(Result.MessageType == WebSocketMessageType.Text)
					{
						int CharCount = Utf8Decoder.GetChars(Buffer, 0, Result.Count, CharBuffer, 0, Result.EndOfMessage);
						MessageBuilder.Append(CharBuffer, 0, CharCount);

						if(Result.EndOfMessage)
						{
							string JsonMessage = MessageBuilder.ToString();
							MessageBuilder.Clear();
							// Elaborazione in linea: gli eventi CDP devono essere gestiti nell'ordine di arrivo
							// (es. 'init' prima di 'load', requestWillBeSent prima di loadingFinished).
							// Gli handler sono non bloccanti e le Tcs usano RunContinuationsAsynchronously.
							ProcessMessage(JsonMessage);
						}
					}
				}
			}
			catch(OperationCanceledException)
			{
			}
			catch(Exception)
			{
			}
			finally
			{
				IsReceiveLoopEnded = true;
				FailPendingCallbacks(ConnectionClosedMessage);
			}
		}

		private const string ConnectionClosedMessage = "Connessione con Chrome chiusa.";

		/// <summary>
		/// Completa con errore tutti i comandi in attesa di risposta.
		/// </summary>
		private void FailPendingCallbacks(string MsgErr)
		{
			foreach(int Id in Callbacks.Keys)
			{
				TaskCompletionSource<Tuple<bool, object, string>> Tcs;
				if(Callbacks.TryRemove(Id, out Tcs))
				{
					Tcs.TrySetResult(new Tuple<bool, object, string>(false, null, MsgErr));
				}
			}
		}

		/// <summary>
		/// Elabora un messaggio ricevuto.
		/// Usa JObject per parsing efficiente senza deserializzare l'intero oggetto.
		/// </summary>
		/// <param name="JsonMessage">Messaggio JSON.</param>
		private void ProcessMessage(string JsonMessage)
		{
			try
			{
				JObject Response = JObject.Parse(JsonMessage);

				JToken IdToken = Response["id"];
				if(IdToken != null)
				{
					int Id = IdToken.Value<int>();
					TaskCompletionSource<Tuple<bool, object, string>> Tcs;

					if(Callbacks.TryRemove(Id, out Tcs))
					{
						JToken ErrorToken = Response["error"];
						if(ErrorToken != null)
						{
							string ErrorMessage = ErrorToken["message"]?.Value<string>() ?? "Errore CDP sconosciuto";
							Tcs.TrySetResult(new Tuple<bool, object, string>(false, null, ErrorMessage));
						}
						else
						{
							JToken ResultToken = Response["result"];
							object Result = ResultToken?.ToObject<Dictionary<string, object>>();
							Tcs.TrySetResult(new Tuple<bool, object, string>(true, Result, ""));
						}
					}
				}
				else
				{
					JToken MethodToken = Response["method"];
					if(MethodToken != null)
					{
						string Method = MethodToken.Value<string>();
						JToken ParamsToken = Response["params"];
						object Params = ParamsToken?.ToObject<Dictionary<string, object>>();
						string SessionId = Response["sessionId"]?.Value<string>();

						OnMessageReceived(Method, Params, SessionId);
					}
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Solleva l'evento MessageReceived.
		/// </summary>
		private void OnMessageReceived(string Method, object Params, string SessionId)
		{
			try
			{
				MessageReceived?.Invoke(this, new CdpMessageEventArgs(Method, Params, SessionId));
			}
			catch
			{
			}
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
			if(!IsDisposed)
			{
				if(Disposing)
				{
					try
					{
						CancellationSource?.Cancel();
					}
					catch
					{
					}

					if(ReceiveTask != null)
					{
						try
						{
							if(!ReceiveTask.IsCompleted)
							{
								ReceiveTask.Wait(1000);
							}
						}
						catch
						{
						}
					}

					try
					{
						CancellationSource?.Dispose();
					}
					catch
					{
					}

					try
					{
						SendSemaphore?.Dispose();
					}
					catch
					{
					}

					try
					{
						WebSocket?.Dispose();
					}
					catch
					{
					}

					IsReceiveLoopEnded = true;
					FailPendingCallbacks(ConnectionClosedMessage);
				}

				IsDisposed = true;
			}
		}

		/// <summary>
		/// Distruttore.
		/// </summary>
		~CdpConnection()
		{
			Dispose(false);
		}
	}

	/// <summary>
	/// Argomenti per l'evento MessageReceived.
	/// </summary>
	internal class CdpMessageEventArgs: EventArgs
	{
		/// <summary>
		/// Nome del metodo CDP.
		/// </summary>
		public string Method
		{
			get; private set;
		}

		/// <summary>
		/// Parametri del messaggio.
		/// </summary>
		public object Params
		{
			get; private set;
		}

		/// <summary>
		/// ID della sessione.
		/// </summary>
		public string SessionId
		{
			get; private set;
		}

		/// <summary>
		/// Crea nuovi argomenti.
		/// </summary>
		public CdpMessageEventArgs(string MethodName, object ParamsData, string SessionIdValue)
		{
			Method = MethodName;
			Params = ParamsData;
			SessionId = SessionIdValue;
		}
	}
}
