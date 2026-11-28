namespace HtmlToPdf
{
	/// <summary>
	/// Opzioni per la navigazione.
	/// </summary>
	public class NavigationOptions
	{
		/// <summary>
		/// Timeout in millisecondi. Default: 30000 (30 secondi).
		/// </summary>
		public int Timeout
		{
			get; set;
		}

		/// <summary>
		/// Condizioni di attesa per considerare la navigazione completata.
		/// Default: Load.
		/// </summary>
		public WaitUntilNavigation[] WaitUntil
		{
			get; set;
		}

		/// <summary>
		/// Selettore CSS da attendere prima di generare il PDF.
		/// Se specificato, attende che l'elemento sia presente nel DOM.
		/// Esempio: "#report-ready", ".data-loaded", "table.results"
		/// Default: null (nessuna attesa per selettore).
		/// </summary>
		public string WaitForSelector
		{
			get; set;
		}

		/// <summary>
		/// Timeout in millisecondi per WaitForSelector. Default: 30000 (30 secondi).
		/// </summary>
		public int WaitForSelectorTimeout
		{
			get; set;
		}

		/// <summary>
		/// Espressione JavaScript da valutare. Attende che restituisca true.
		/// Utile per attendere che la pagina segnali di essere pronta.
		/// Esempio: "window.pdfReady === true", "document.querySelectorAll('.loading').length === 0"
		/// Default: null (nessuna attesa per funzione).
		/// </summary>
		public string WaitForFunction
		{
			get; set;
		}

		/// <summary>
		/// Timeout in millisecondi per WaitForFunction. Default: 30000 (30 secondi).
		/// </summary>
		public int WaitForFunctionTimeout
		{
			get; set;
		}

		/// <summary>
		/// Se true, attende che JavaScript sia "idle" (nessuna attività per IdleTime ms).
		/// Questo è utile per attendere che tutti gli script asincroni siano completati.
		/// NOTA: Script infiniti (es. setInterval che stampa ogni secondo) NON bloccano
		/// la generazione perché il sistema rileva l'idle tra un'esecuzione e l'altra.
		/// Default: false.
		/// </summary>
		public bool WaitForJavaScriptIdle
		{
			get; set;
		}

		/// <summary>
		/// Tempo di inattività JavaScript (in ms) per considerare la pagina "pronta".
		/// Usato solo se WaitForJavaScriptIdle è true.
		/// Default: 500ms.
		/// </summary>
		public int JavaScriptIdleTime
		{
			get; set;
		}

		/// <summary>
		/// Timeout massimo per WaitForJavaScriptIdle in millisecondi.
		/// Se il timeout scade, la generazione procede comunque (non blocca).
		/// Default: 10000 (10 secondi).
		/// </summary>
		public int JavaScriptIdleTimeout
		{
			get; set;
		}

		/// <summary>
		/// Crea opzioni di navigazione con valori predefiniti.
		/// </summary>
		public NavigationOptions()
		{
			Timeout = 30000;
			WaitUntil = new WaitUntilNavigation[] { WaitUntilNavigation.Load };
			WaitForSelector = null;
			WaitForSelectorTimeout = 30000;
			WaitForFunction = null;
			WaitForFunctionTimeout = 30000;
			WaitForJavaScriptIdle = false;
			JavaScriptIdleTime = 500;
			JavaScriptIdleTimeout = 10000;
		}

		/// <summary>
		/// Ottiene la condizione di attesa più restrittiva dall'array.
		/// </summary>
		/// <returns>La condizione di attesa da utilizzare.</returns>
		internal WaitUntilNavigation GetEffectiveWaitCondition()
		{
			if(WaitUntil == null || WaitUntil.Length == 0)
			{
				return(WaitUntilNavigation.Load);
			}

			WaitUntilNavigation Result = WaitUntil[0];
			foreach(WaitUntilNavigation Condition in WaitUntil)
			{
				if(GetRestrictiveness(Condition) > GetRestrictiveness(Result))
				{
					Result = Condition;
				}
			}
			return(Result);
		}

		/// <summary>
		/// Ordine di restrittività delle condizioni. Non coincide con il valore numerico dell'enum:
		/// 'load' arriva dopo 'DOMContentLoaded' e networkidle0 (0 connessioni) è più severo
		/// di networkidle2 (al massimo 2 connessioni).
		/// </summary>
		private static int GetRestrictiveness(WaitUntilNavigation Condition)
		{
			switch(Condition)
			{
				case WaitUntilNavigation.DOMContentLoaded:
					return(0);
				case WaitUntilNavigation.Load:
					return(1);
				case WaitUntilNavigation.Networkidle2:
					return(2);
				case WaitUntilNavigation.Networkidle0:
					return(3);
				default:
					return(1);
			}
		}
	}
}
