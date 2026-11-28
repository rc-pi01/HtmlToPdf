namespace HtmlToPdf
{
	/// <summary>
	/// Condizione di attesa per la navigazione.
	/// </summary>
	public enum WaitUntilNavigation
	{
		/// <summary>
		/// Attende l'evento 'load' del browser.
		/// </summary>
		Load = 0,

		/// <summary>
		/// Attende l'evento 'DOMContentLoaded'.
		/// </summary>
		DOMContentLoaded = 1,

		/// <summary>
		/// Attende che non ci siano connessioni di rete per 500ms.
		/// </summary>
		Networkidle0 = 2,

		/// <summary>
		/// Attende che ci siano al massimo 2 connessioni di rete per 500ms.
		/// </summary>
		Networkidle2 = 3
	}
}
