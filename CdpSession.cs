using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace HtmlToPdf
{
	/// <summary>
	/// Rappresenta una sessione CDP con un target specifico.
	/// </summary>
	internal class CdpSession: IDisposable
	{
		private readonly CdpConnection Connection;
		private readonly string SessionId;
		private readonly HashSet<string> LifecycleEvents;
		private readonly object LockObject = new object();
		private bool IsDisposed;
		private readonly HashSet<string> PendingRequestIds;

		/// <summary>
		/// Id del frame principale della pagina. Se impostato, gli eventi del ciclo di vita
		/// degli iframe vengono ignorati (il 'load' o il 'networkIdle' di un iframe
		/// non indicano che la pagina principale sia pronta).
		/// </summary>
		public string MainFrameId
		{
			get; set;
		}

		/// <summary>
		/// Evento sollevato quando si verifica un evento del ciclo di vita.
		/// </summary>
		public event EventHandler<string> LifecycleEvent;

		/// <summary>
		/// Evento sollevato quando inizia una richiesta di rete.
		/// </summary>
		public event EventHandler NetworkRequestStarted;

		/// <summary>
		/// Evento sollevato quando termina una richiesta di rete.
		/// </summary>
		public event EventHandler NetworkRequestFinished;

		/// <summary>
		/// Numero di richieste di rete in corso.
		/// </summary>
		public int PendingNetworkRequests
		{
			get
			{
				lock(LockObject)
				{
					return(PendingRequestIds.Count);
				}
			}
		}

		/// <summary>
		/// Crea una nuova sessione CDP.
		/// </summary>
		/// <param name="CdpConnection">Connessione CDP.</param>
		/// <param name="CdpSessionId">ID della sessione.</param>
		public CdpSession(CdpConnection CdpConnection, string CdpSessionId)
		{
			Connection = CdpConnection;
			SessionId = CdpSessionId;
			LifecycleEvents = new HashSet<string>();
			PendingRequestIds = new HashSet<string>();
			IsDisposed = false;

			Connection.MessageReceived += OnMessageReceived;
		}

		/// <summary>
		/// Invia un comando CDP.
		/// </summary>
		/// <param name="Method">Nome del metodo.</param>
		/// <param name="Parameters">Parametri.</param>
		/// <returns>Tupla con (successo, risultato, messaggio errore).</returns>
		public async Task<Tuple<bool, object, string>> SendAsync(string Method, object Parameters = null)
		{
			CdpConnection CurrentConnection = Connection;
			if(CurrentConnection == null)
			{
				return(new Tuple<bool, object, string>(false, null, "Sessione CDP non connessa."));
			}
			return(await CurrentConnection.SendAsync(Method, Parameters, SessionId).ConfigureAwait(false));
		}

		/// <summary>
		/// Verifica se un evento del ciclo di vita è stato ricevuto.
		/// </summary>
		/// <param name="EventName">Nome dell'evento.</param>
		/// <returns>True se l'evento è stato ricevuto.</returns>
		public bool HasLifecycleEvent(string EventName)
		{
			lock(LockObject)
			{
				return(LifecycleEvents.Contains(EventName));
			}
		}

		/// <summary>
		/// Resetta gli eventi del ciclo di vita.
		/// </summary>
		public void ResetLifecycleEvents()
		{
			lock(LockObject)
			{
				LifecycleEvents.Clear();
				PendingRequestIds.Clear();
			}
		}

		/// <summary>
		/// Gestisce i messaggi ricevuti.
		/// </summary>
		private void OnMessageReceived(object Sender, CdpMessageEventArgs Args)
		{
			if(Args.SessionId != SessionId)
			{
				return;
			}

			switch(Args.Method)
			{
				case "Page.lifecycleEvent":
					HandleLifecycleEvent(Args.Params);
					break;

				case "Network.requestWillBeSent":
					HandleNetworkRequestStarted(GetString(Args.Params, "requestId"));
					break;

				case "Network.loadingFinished":
				case "Network.loadingFailed":
					HandleNetworkRequestFinished(GetString(Args.Params, "requestId"));
					break;
			}
		}

		/// <summary>
		/// Gestisce un evento del ciclo di vita.
		/// </summary>
		private void HandleLifecycleEvent(object Params)
		{
			if(Params == null)
			{
				return;
			}

			try
			{
				Dictionary<string, object> ParamsDict = Params as Dictionary<string, object>;
				if(ParamsDict != null && ParamsDict.ContainsKey("name"))
				{
					string FrameId = GetString(ParamsDict, "frameId");
					string MainId = MainFrameId;
					if(!string.IsNullOrEmpty(MainId) && !string.IsNullOrEmpty(FrameId) && FrameId != MainId)
					{
						return;
					}

					string EventName = ParamsDict["name"] as string;
					if(!string.IsNullOrEmpty(EventName))
					{
						lock(LockObject)
						{
							if(EventName == "init")
							{
								LifecycleEvents.Clear();
							}
							LifecycleEvents.Add(EventName);
						}

						try
						{
							LifecycleEvent?.Invoke(this, EventName);
						}
						catch
						{
						}
					}
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Gestisce l'inizio di una richiesta di rete.
		/// </summary>
		/// <remarks>
		/// Un redirect produce un nuovo requestWillBeSent con lo stesso requestId:
		/// l'insieme evita di contare due volte la stessa richiesta.
		/// </remarks>
		private void HandleNetworkRequestStarted(string RequestId)
		{
			if(!string.IsNullOrEmpty(RequestId))
			{
				lock(LockObject)
				{
					PendingRequestIds.Add(RequestId);
				}
			}
			try
			{
				NetworkRequestStarted?.Invoke(this, EventArgs.Empty);
			}
			catch
			{
			}
		}

		/// <summary>
		/// Gestisce la fine di una richiesta di rete.
		/// </summary>
		private void HandleNetworkRequestFinished(string RequestId)
		{
			if(!string.IsNullOrEmpty(RequestId))
			{
				lock(LockObject)
				{
					PendingRequestIds.Remove(RequestId);
				}
			}
			try
			{
				NetworkRequestFinished?.Invoke(this, EventArgs.Empty);
			}
			catch
			{
			}
		}

		/// <summary>
		/// Legge un valore stringa dai parametri di un evento CDP.
		/// </summary>
		private static string GetString(object Params, string Key)
		{
			Dictionary<string, object> ParamsDict = Params as Dictionary<string, object>;
			object Value;
			if(ParamsDict == null || !ParamsDict.TryGetValue(Key, out Value))
			{
				return(null);
			}
			return(Value as string);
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
				IsDisposed = true;
			}

			if(Disposing)
			{
				try
				{
					if(Connection != null)
					{
						Connection.MessageReceived -= OnMessageReceived;
					}
				}
				catch
				{
				}
			}
		}

		/// <summary>
		/// Distruttore.
		/// </summary>
		~CdpSession()
		{
			Dispose(false);
		}
	}
}
