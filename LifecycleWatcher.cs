using System;
using System.Threading;
using System.Threading.Tasks;

namespace HtmlToPdf
{
	/// <summary>
	/// Monitora gli eventi del ciclo di vita della pagina.
	/// </summary>
	internal class LifecycleWatcher: IDisposable
	{
		private readonly CdpSession Session;
		private readonly WaitUntilNavigation WaitCondition;
		private readonly int TimeoutMs;
		private readonly TaskCompletionSource<bool> CompletionSource;
		private readonly CancellationTokenSource CancellationSource;
		private readonly object LockObject = new object();
		private bool IsDisposed;
		private bool IsCompleted;
		private Task NetworkIdleTask;
		private DateTime LastNetworkActivity;

		/// <summary>
		/// Crea un nuovo watcher del ciclo di vita.
		/// </summary>
		/// <param name="CdpSession">Sessione CDP.</param>
		/// <param name="NavigationWaitCondition">Condizione di attesa.</param>
		/// <param name="WaitTimeoutMs">Timeout in millisecondi.</param>
		public LifecycleWatcher(CdpSession CdpSession, WaitUntilNavigation NavigationWaitCondition, int WaitTimeoutMs)
		{
			Session = CdpSession;
			WaitCondition = NavigationWaitCondition;
			TimeoutMs = WaitTimeoutMs;
			CompletionSource = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			CancellationSource = new CancellationTokenSource();
			IsDisposed = false;
			IsCompleted = false;
			LastNetworkActivity = DateTime.UtcNow;

			Session.LifecycleEvent += OnLifecycleEvent;
			Session.NetworkRequestStarted += OnNetworkRequestStarted;
			Session.NetworkRequestFinished += OnNetworkRequestFinished;

			CheckCompletion();

			if(!IsCompleted && (WaitCondition == WaitUntilNavigation.Networkidle0 || WaitCondition == WaitUntilNavigation.Networkidle2))
			{
				if(Session.HasLifecycleEvent("load"))
				{
					StartNetworkIdleCheck();
				}
			}
		}

		/// <summary>
		/// Attende il completamento con timeout.
		/// </summary>
		/// <returns>Tupla con (successo, messaggio errore). Se successo è true, MsgErr è vuoto.</returns>
		public async Task<Tuple<bool, string>> WaitAsync()
		{
			string MsgErr = "";
			Task TimeoutTask = Task.Delay(TimeoutMs);
			Task CompletedTask = await Task.WhenAny(CompletionSource.Task, TimeoutTask).ConfigureAwait(false);

			if(CompletedTask == TimeoutTask)
			{
				MsgErr = string.Format("Timeout durante l'attesa della navigazione ({0}ms).", TimeoutMs);
				return(new Tuple<bool, string>(false, MsgErr));
			}

			try
			{
				await CompletionSource.Task.ConfigureAwait(false);
				return(new Tuple<bool, string>(true, ""));
			}
			catch(TaskCanceledException)
			{
				MsgErr = "L'attesa della navigazione è stata annullata.";
				return(new Tuple<bool, string>(false, MsgErr));
			}
		}

		/// <summary>
		/// Gestisce gli eventi del ciclo di vita.
		/// </summary>
		private void OnLifecycleEvent(object Sender, string EventName)
		{
			CheckCompletion();

			if(EventName == "load" && (WaitCondition == WaitUntilNavigation.Networkidle0 || WaitCondition == WaitUntilNavigation.Networkidle2))
			{
				StartNetworkIdleCheck();
			}
		}

		/// <summary>
		/// Gestisce l'inizio di una richiesta di rete.
		/// </summary>
		private void OnNetworkRequestStarted(object Sender, EventArgs Args)
		{
			lock(LockObject)
			{
				LastNetworkActivity = DateTime.UtcNow;
			}
		}

		/// <summary>
		/// Gestisce la fine di una richiesta di rete.
		/// </summary>
		private void OnNetworkRequestFinished(object Sender, EventArgs Args)
		{
			lock(LockObject)
			{
				LastNetworkActivity = DateTime.UtcNow;
			}
			StartNetworkIdleCheck();
		}

		/// <summary>
		/// Avvia il controllo di network idle usando Task.Delay.
		/// </summary>
		private void StartNetworkIdleCheck()
		{
			lock(LockObject)
			{
				if(IsCompleted || IsDisposed)
				{
					return;
				}

				if(!Session.HasLifecycleEvent("load"))
				{
					return;
				}

				if(NetworkIdleTask == null || NetworkIdleTask.IsCompleted)
				{
					NetworkIdleTask = CheckNetworkIdleAsync();
				}
			}
		}

		/// <summary>
		/// Controlla periodicamente se la rete è idle.
		/// </summary>
		private async Task CheckNetworkIdleAsync()
		{
			try
			{
				while(!CancellationSource.Token.IsCancellationRequested)
				{
					await Task.Delay(500, CancellationSource.Token).ConfigureAwait(false);

					lock(LockObject)
					{
						if(IsCompleted || IsDisposed)
						{
							return;
						}

						int MaxConnections = (WaitCondition == WaitUntilNavigation.Networkidle0) ? 0 : 2;
						TimeSpan TimeSinceLastActivity = DateTime.UtcNow - LastNetworkActivity;

						if(Session.HasLifecycleEvent("load") &&
						   Session.PendingNetworkRequests <= MaxConnections &&
						   TimeSinceLastActivity.TotalMilliseconds >= 500)
						{
							IsCompleted = true;
							CompletionSource.TrySetResult(true);
							return;
						}
					}
				}
			}
			catch(TaskCanceledException)
			{
			}
			catch(OperationCanceledException)
			{
			}
		}

		/// <summary>
		/// Verifica se la condizione di completamento è soddisfatta.
		/// </summary>
		private void CheckCompletion()
		{
			lock(LockObject)
			{
				if(IsCompleted || IsDisposed)
				{
					return;
				}

				bool Completed = false;

				switch(WaitCondition)
				{
					case WaitUntilNavigation.Load:
						Completed = Session.HasLifecycleEvent("load");
						break;

					case WaitUntilNavigation.DOMContentLoaded:
						Completed = Session.HasLifecycleEvent("DOMContentLoaded");
						break;

					case WaitUntilNavigation.Networkidle0:
						Completed = Session.HasLifecycleEvent("networkIdle");
						break;

					case WaitUntilNavigation.Networkidle2:
						Completed = Session.HasLifecycleEvent("networkAlmostIdle");
						break;
				}

				if(Completed)
				{
					IsCompleted = true;
					CompletionSource.TrySetResult(true);
				}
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
					Session.LifecycleEvent -= OnLifecycleEvent;
					Session.NetworkRequestStarted -= OnNetworkRequestStarted;
					Session.NetworkRequestFinished -= OnNetworkRequestFinished;
				}
				catch
				{
				}

				try
				{
					CancellationSource.Cancel();
				}
				catch
				{
				}

				try
				{
					CancellationSource.Dispose();
				}
				catch
				{
				}

				if(!CompletionSource.Task.IsCompleted)
				{
					CompletionSource.TrySetCanceled();
				}
			}
		}

		/// <summary>
		/// Distruttore.
		/// </summary>
		~LifecycleWatcher()
		{
			Dispose(false);
		}
	}
}
