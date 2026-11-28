namespace HtmlToPdf
{
	/// <summary>
	/// Formato carta predefinito per il PDF.
	/// </summary>
	public class PaperFormat
	{
		/// <summary>
		/// Larghezza in pollici.
		/// </summary>
		public decimal Width
		{
			get; private set;
		}

		/// <summary>
		/// Altezza in pollici.
		/// </summary>
		public decimal Height
		{
			get; private set;
		}

		/// <summary>
		/// Crea un nuovo formato carta con dimensioni personalizzate.
		/// </summary>
		/// <param name="PaperWidth">Larghezza in pollici.</param>
		/// <param name="PaperHeight">Altezza in pollici.</param>
		public PaperFormat(decimal PaperWidth, decimal PaperHeight)
		{
			Width = PaperWidth;
			Height = PaperHeight;
		}

		/// <summary>
		/// Formato Letter: 8.5 x 11 pollici.
		/// </summary>
		public static PaperFormat Letter
		{
			get
			{
				return(new PaperFormat(8.5m, 11m));
			}
		}

		/// <summary>
		/// Formato Legal: 8.5 x 14 pollici.
		/// </summary>
		public static PaperFormat Legal
		{
			get
			{
				return(new PaperFormat(8.5m, 14m));
			}
		}

		/// <summary>
		/// Formato Tabloid: 11 x 17 pollici.
		/// </summary>
		public static PaperFormat Tabloid
		{
			get
			{
				return(new PaperFormat(11m, 17m));
			}
		}

		/// <summary>
		/// Formato Ledger: 17 x 11 pollici.
		/// </summary>
		public static PaperFormat Ledger
		{
			get
			{
				return(new PaperFormat(17m, 11m));
			}
		}

		/// <summary>
		/// Formato A0: 33.1102 x 46.811 pollici.
		/// </summary>
		public static PaperFormat A0
		{
			get
			{
				return(new PaperFormat(33.1102m, 46.811m));
			}
		}

		/// <summary>
		/// Formato A1: 23.3858 x 33.1102 pollici.
		/// </summary>
		public static PaperFormat A1
		{
			get
			{
				return(new PaperFormat(23.3858m, 33.1102m));
			}
		}

		/// <summary>
		/// Formato A2: 16.5354 x 23.3858 pollici.
		/// </summary>
		public static PaperFormat A2
		{
			get
			{
				return(new PaperFormat(16.5354m, 23.3858m));
			}
		}

		/// <summary>
		/// Formato A3: 11.6929 x 16.5354 pollici.
		/// </summary>
		public static PaperFormat A3
		{
			get
			{
				return(new PaperFormat(11.6929m, 16.5354m));
			}
		}

		/// <summary>
		/// Formato A4: 8.2677 x 11.6929 pollici.
		/// </summary>
		public static PaperFormat A4
		{
			get
			{
				return(new PaperFormat(8.2677m, 11.6929m));
			}
		}

		/// <summary>
		/// Formato A5: 5.8268 x 8.2677 pollici.
		/// </summary>
		public static PaperFormat A5
		{
			get
			{
				return(new PaperFormat(5.8268m, 8.2677m));
			}
		}

		/// <summary>
		/// Formato A6: 4.1339 x 5.8268 pollici.
		/// </summary>
		public static PaperFormat A6
		{
			get
			{
				return(new PaperFormat(4.1339m, 5.8268m));
			}
		}
	}
}
