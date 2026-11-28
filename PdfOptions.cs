namespace HtmlToPdf
{
	/// <summary>
	/// Opzioni per la generazione del PDF.
	/// </summary>
	public class PdfOptions
	{
		private PageOrientation OrientationValue;

		/// <summary>
		/// Orientamento della pagina. Default: Portrait.
		/// </summary>
		public PageOrientation Orientation
		{
			get
			{
				return(OrientationValue);
			}
			set
			{
				OrientationValue = value;
			}
		}

		/// <summary>
		/// Orientamento Landscape (true) o Portrait (false). Default: false.
		/// </summary>
		public bool Landscape
		{
			get
			{
				return(OrientationValue == PageOrientation.Landscape);
			}
			set
			{
				OrientationValue = value ? PageOrientation.Landscape : PageOrientation.Portrait;
			}
		}

		/// <summary>
		/// Formato carta. Default: A4.
		/// </summary>
		public PaperFormat Format
		{
			get; set;
		}

		/// <summary>
		/// Margini della pagina. Default: 10mm su tutti i lati.
		/// </summary>
		public MarginOptions Margins
		{
			get; set;
		}

		/// <summary>
		/// Margini della pagina
		/// </summary>
		public MarginOptions MarginOptions
		{
			get
			{
				return(Margins);
			}
			set
			{
				Margins = value;
			}
		}

		private decimal ScaleValue;

		/// <summary>
		/// Scala del contenuto (0.1 - 2.0). Default: 1.
		/// Valori fuori range vengono automaticamente limitati.
		/// </summary>
		public decimal Scale
		{
			get
			{
				return(ScaleValue);
			}
			set
			{
				if(value < 0.1m)
				{
					ScaleValue = 0.1m;
				}
				else if(value > 2.0m)
				{
					ScaleValue = 2.0m;
				}
				else
				{
					ScaleValue = value;
				}
			}
		}

		/// <summary>
		/// Stampa gli sfondi CSS. Default: true.
		/// </summary>
		public bool PrintBackground
		{
			get; set;
		}

		/// <summary>
		/// Mostra header e footer. Default: false.
		/// </summary>
		public bool DisplayHeaderFooter
		{
			get; set;
		}

		/// <summary>
		/// Template HTML per l'header.
		/// Classi disponibili: date, title, url, pageNumber, totalPages.
		/// </summary>
		public string HeaderTemplate
		{
			get; set;
		}

		/// <summary>
		/// Template HTML per il footer.
		/// Classi disponibili: date, title, url, pageNumber, totalPages.
		/// </summary>
		public string FooterTemplate
		{
			get; set;
		}

		/// <summary>
		/// Intervallo di pagine da stampare (es. "1-5, 8, 11-13"). Default: tutte.
		/// </summary>
		public string PageRanges
		{
			get; set;
		}

		/// <summary>
		/// Preferisce le dimensioni CSS @page rispetto a Format. Default: false.
		/// </summary>
		public bool PreferCssPageSize
		{
			get; set;
		}

		/// <summary>
		/// Genera PDF accessibile (tagged). Default: true.
		/// </summary>
		public bool GenerateTaggedPdf
		{
			get; set;
		}

		/// <summary>
		/// Genera outline del documento. Default: false.
		/// </summary>
		public bool GenerateDocumentOutline
		{
			get; set;
		}

		/// <summary>
		/// Nasconde lo sfondo bianco predefinito e permette PDF con trasparenza. Default: false.
		/// </summary>
		public bool OmitBackground
		{
			get; set;
		}

		/// <summary>
		/// Crea opzioni PDF con valori predefiniti.
		/// </summary>
		public PdfOptions()
		{
			OrientationValue = PageOrientation.Portrait;
			Format = PaperFormat.A4;
			Margins = new MarginOptions("10mm", "10mm", "10mm", "10mm");
			Scale = 1m;
			PrintBackground = true;
			DisplayHeaderFooter = false;
			HeaderTemplate = string.Empty;
			FooterTemplate = string.Empty;
			PageRanges = string.Empty;
			PreferCssPageSize = false;
			GenerateTaggedPdf = true;
			GenerateDocumentOutline = false;
			OmitBackground = false;
		}
	}
}
