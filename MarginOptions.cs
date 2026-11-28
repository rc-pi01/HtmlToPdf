namespace HtmlToPdf
{
	/// <summary>
	/// Opzioni per i margini della pagina PDF.
	/// I valori possono essere specificati con unità: "20px", "1in", "2.5cm", "10mm".
	/// Se viene specificato un numero senza unità, viene interpretato come pixel.
	/// </summary>
	public class MarginOptions
	{
		/// <summary>
		/// Margine superiore.
		/// </summary>
		public string Top
		{
			get; set;
		}

		/// <summary>
		/// Margine inferiore.
		/// </summary>
		public string Bottom
		{
			get; set;
		}

		/// <summary>
		/// Margine sinistro.
		/// </summary>
		public string Left
		{
			get; set;
		}

		/// <summary>
		/// Margine destro.
		/// </summary>
		public string Right
		{
			get; set;
		}

		/// <summary>
		/// Crea opzioni margini con valori predefiniti (10 pixel su tutti i lati).
		/// </summary>
		public MarginOptions()
		{
			Top = "10";
			Bottom = "10";
			Left = "10";
			Right = "10";
		}

		/// <summary>
		/// Crea opzioni margini con lo stesso valore per tutti i lati.
		/// </summary>
		/// <param name="AllMargins">Valore del margine per tutti i lati.</param>
		public MarginOptions(string AllMargins)
		{
			Top = AllMargins;
			Bottom = AllMargins;
			Left = AllMargins;
			Right = AllMargins;
		}

		/// <summary>
		/// Crea opzioni margini con valori specifici.
		/// </summary>
		/// <param name="MarginTop">Margine superiore.</param>
		/// <param name="MarginRight">Margine destro.</param>
		/// <param name="MarginBottom">Margine inferiore.</param>
		/// <param name="MarginLeft">Margine sinistro.</param>
		public MarginOptions(string MarginTop, string MarginRight, string MarginBottom, string MarginLeft)
		{
			Top = MarginTop;
			Right = MarginRight;
			Bottom = MarginBottom;
			Left = MarginLeft;
		}

		/// <summary>
		/// Margini predefiniti per documenti standard (20mm su tutti i lati).
		/// </summary>
		public static MarginOptions Default
		{
			get
			{
				return(new MarginOptions("20mm"));
			}
		}

		/// <summary>
		/// Nessun margine.
		/// </summary>
		public static MarginOptions None
		{
			get
			{
				return(new MarginOptions("0"));
			}
		}
	}
}
